using Xslt.XPath;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.Transform.Templates;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Keys;

/// <summary>The nodes of one key value, in document order (nodes are added while the tree is traversed in document order).</summary>
internal sealed class KeyBucket
{
    // Most buckets of a selective key hold one node: it is kept inline and the list is only created for the second node (or on demand).
    private INode? _first;
    private List<INode>? _list;
    private ISequence? _sequence;

    /// <summary>The nodes in document order.</summary>
    public List<INode> Nodes => _list ??= _first == null ? [] : [_first];

    /// <summary>The nodes as a sequence, built once and shared by all lookups.</summary>
    public ISequence Sequence => _sequence ??= _list == null && _first != null ? _first : Seq.Of(Nodes);

    public void Add(INode node)
    {
        if (_list == null)
        {
            if (_first == null) { _first = node; return; }
            if (_first.IsSameNode(node)) return;   // the same node reached through two use values or definitions
            _list = [_first, node];
        }
        else
        {
            if (_list.Count > 0 && _list[^1].IsSameNode(node)) return;
            _list.Add(node);
        }
        _sequence = null;
    }
}

/// <summary>The index of one key in one tree: key value to nodes. Built once per (tree, key name) by a single traversal.</summary>
internal sealed class KeyIndex
{
    public required AtomicMap<KeyBucket> Map { get; init; }
    /// <summary>Composite keys (XSLT 3.0): a trie with one level per key component.</summary>
    public CompositeTrie? Composite { get; init; }
}

/// <summary>Key indexes of one run, per tree and key name. Indexes are built lazily on first use, so unused keys cost nothing.</summary>
internal sealed class KeyIndexes
{
    private readonly Dictionary<object, Dictionary<KeySet, KeyIndex?>> _byTree = new(ReferenceEqualityComparer.Instance);

    /// <summary>The root of the tree containing <paramref name="node"/> (the tree identity is the owning XdmDocument where available).</summary>
    public static INode RootOf(INode node)
    {
        if (node is XdmNode xn) return xn.Root;
        var root = node;
        while (root.Parent is { } p) root = p;
        return root;
    }

    private static object TreeId(INode root) => root is XdmNode xn ? xn.Document : root;

    public KeyIndex Get(RunState run, KeySet set, INode root)
    {
        object id = TreeId(root);
        if (!_byTree.TryGetValue(id, out var perTree)) _byTree[id] = perTree = new(ReferenceEqualityComparer.Instance);   // S6: two packages may declare keys of the same name, so the index belongs to the key set
        if (perTree.TryGetValue(set, out var index))
            return index ?? throw new XsltDynamicException("XTDE0640", $"Circular reference: the key '{set.Name}' is used in its own definition");
        perTree[set] = null;   // marks "being built"
        try
        {
            index = Build(run, set, root);
            perTree[set] = index;
            return index;
        }
        catch
        {
            perTree.Remove(set);
            throw;
        }
    }

    private static KeyIndex Build(RunState run, KeySet set, INode root)
    {
        var map = new AtomicMap<KeyBucket>(set.Collation, nanEqualsNan: false);
        var trie = set.Composite ? new CompositeTrie(set.Collation) : null;
        var dc = run.GlobalContext.WithFocus(root, 1, 1);
        var ctx = new ExecContext(run, dc, ModeNames.Default, null);
        var holder = run.Current;
        var savedCurrent = holder.Value;
        int kinds = 0;   // node kinds some match pattern can match: attributes (and everything else) are only visited when needed
        foreach (var def in set.Definitions) foreach (var p in def.Match) kinds |= p.IndexKinds;
        bool visitAttributes = (kinds & (1 << (int)NodeKind.Attribute)) != 0;
        try
        {
            // One document-order walk of the tree (an element, its namespaces, its attributes, then its content): no per-element child list.
            IndexNode(set, root, visitAttributes, dc, ctx, holder, map, trie);
            foreach (var node in NodeAxes.Descendant(root))
                IndexNode(set, node, visitAttributes, dc, ctx, holder, map, trie);
        }
        finally { holder.Value = savedCurrent; }
        return new KeyIndex { Map = map, Composite = trie };
    }

    private static void IndexNode(KeySet set, INode node, bool visitAttributes, DynamicContext dc, ExecContext ctx, CurrentHolder holder, AtomicMap<KeyBucket> map, CompositeTrie? trie)
    {
        Index(set, node, dc, ctx, holder, map, trie);
        if (node.Kind != NodeKind.Element) return;
        if (set.MatchesNamespaces)
            foreach (var ns in NodeAxes.Namespaces(node)) Index(set, ns, dc, ctx, holder, map, trie);
        if (visitAttributes)
            foreach (var a in node.Attributes) Index(set, a, dc, ctx, holder, map, trie);
    }

    private static void Index(KeySet set, INode node, DynamicContext dc, ExecContext ctx, CurrentHolder holder, AtomicMap<KeyBucket> map, CompositeTrie? trie)
    {
        ctx.Run.Budget?.Tick();
        foreach (var def in set.Definitions)
        {
            bool matches = false;
            foreach (var p in def.Match)
            {
                if ((p.IndexKinds & (1 << (int)node.Kind)) == 0) continue;
                if (p.IndexName is { } name && !(node.HasName && node.Name == name)) continue;
                if (p.Matches(node, dc)) { matches = true; break; }
            }
            if (!matches) continue;

            dc.ContextItem = node; dc.Position = 1; dc.Size = 1;
            holder.Value = node;
            var values = def.Use != null ? def.Use.Evaluate(dc) : def.Body!.Evaluate(ctx);
            if (trie != null) { trie.Add(Atomics.Atomize(values), node); continue; }
            if (values.Count == 1 && values[0] is not XdmArray && !Atomics.IsTyped(values[0]))
                map.GetOrAdd(Atomics.AtomizeItem(values[0]), static () => new KeyBucket(), out _).Add(node);
            else
                foreach (var v in Atomics.Atomize(values))
                    map.GetOrAdd(v, static () => new KeyBucket(), out _).Add(node);
        }
    }
}

/// <summary>The buckets of composite keys: each key component selects a child level, the bucket sits at the end of the sequence.</summary>
internal sealed class CompositeTrie(XPathCollation collation)
{
    private readonly AtomicMap<CompositeTrie> _next = new(collation, nanEqualsNan: false);
    private KeyBucket? _bucket;

    public void Add(IReadOnlyList<IAtomicValue> key, INode node)
    {
        var t = this;
        foreach (var v in key) t = t._next.GetOrAdd(v, () => new CompositeTrie(collation), out _);
        (t._bucket ??= new KeyBucket()).Add(node);
    }

    public KeyBucket? Find(IReadOnlyList<IAtomicValue> key)
    {
        var t = this;
        foreach (var v in key)
            if (!t._next.TryGetValue(v, out t!)) return null;
        return t._bucket;
    }
}
