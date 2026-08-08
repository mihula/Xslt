using System.Runtime.CompilerServices;
using Xslt.Transform.Runtime;
using Xslt.Transform.Templates;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Accumulators;

/// <summary>
/// The accumulator values of one run (XSLT 3.0 section 18.2). Each tree gets, per accumulator and on first use, a table with the value before
/// and the value after every node (indexed by node number), computed in one pass over the tree in document order and then cached: the
/// values of a tree are a snapshot and never change. A tree that is being processed by an accumulator that needs its own values is XTDE3400.
/// </summary>
internal sealed class AccumulatorState
{
    private static readonly ConditionalWeakTable<RunState, AccumulatorState> States = new();

    private sealed class Table(ISequence[] before, ISequence[] after)
    {
        public ISequence[] Before { get; } = before;
        public ISequence[] After { get; } = after;
    }

    private sealed class TreeData
    {
        /// <summary>The accumulators applicable to the tree; null when all of them are.</summary>
        public HashSet<QName>? Applicable;
        /// <summary>The computed tables; a null value marks a table that is being computed.</summary>
        public readonly Dictionary<object, Table?> Tables = new(ReferenceEqualityComparer.Instance);   // S6: by definition, two packages may declare accumulators of the same name
        /// <summary>For a copy made with copy-accumulators="yes": the tree it was copied from and, per node of the copy, the node number of its original (-1 for none).</summary>
        public XdmDocument? OriginDoc;
        public int[]? Origin;
    }

    /// <summary>
    /// Records that <paramref name="copy"/> is a copy of <paramref name="source"/> made with <c>copy-accumulators="yes"</c>: the nodes of the copy
    /// report the accumulator values of the nodes they were copied from, and the same accumulators are applicable.
    /// </summary>
    public void NoteCopy(XdmDocument copy, INode source)
    {
        if (source is not XdmNode s) return;
        var origin = new int[copy.NodeCount];
        Array.Fill(origin, -1);
        var pairs = new Stack<(XdmNode Copy, XdmNode Source)>();
        pairs.Push((copy.Root, s));
        while (pairs.Count > 0)
        {
            var (c, o) = pairs.Pop();
            origin[c.Index] = o.Index;
            var cc = c.Children.OfType<XdmNode>().ToList();
            var oc = o.Children.OfType<XdmNode>().ToList();
            if (cc.Count != oc.Count) continue;   // the copy is not a faithful image of this subtree: its nodes get their own values
            for (int i = 0; i < cc.Count; i++) pairs.Push((cc[i], oc[i]));
        }
        var data = Data(copy);
        data.Applicable = Data(s.Document).Applicable;
        data.OriginDoc = s.Document;
        data.Origin = origin;
    }

    /// <summary>
    /// S8b: like <see cref="NoteCopy"/> for fn:snapshot: <paramref name="shallow"/> pairs copied ancestors with their originals, and the
    /// subtree <paramref name="deepCopy"/> is paired with <paramref name="deepSource"/> node by node.
    /// </summary>
    public void NoteSnapshot(XdmDocument copy, IReadOnlyList<(XdmNode Copy, XdmNode Source)> shallow, XdmNode? deepCopy, XdmNode? deepSource)
    {
        if (shallow.Count == 0 && deepSource == null) return;
        var sourceDoc = (shallow.Count > 0 ? shallow[0].Source : deepSource!).Document;
        var origin = new int[copy.NodeCount];
        Array.Fill(origin, -1);
        foreach (var (c, o) in shallow) origin[c.Index] = o.Index;
        if (deepCopy != null && deepSource != null)
        {
            var pairs = new Stack<(XdmNode Copy, XdmNode Source)>();
            pairs.Push((deepCopy, deepSource));
            while (pairs.Count > 0)
            {
                var (c, o) = pairs.Pop();
                origin[c.Index] = o.Index;
                var cc = c.Children.OfType<XdmNode>().ToList();
                var oc = o.Children.OfType<XdmNode>().ToList();
                if (cc.Count != oc.Count) continue;
                for (int i = 0; i < cc.Count; i++) pairs.Push((cc[i], oc[i]));
            }
        }
        var data = Data(copy);
        data.Applicable = Data(sourceDoc).Applicable;
        data.OriginDoc = sourceDoc;
        data.Origin = origin;
    }

    private readonly RunState _run;
    private readonly Dictionary<XdmDocument, TreeData> _trees = new(ReferenceEqualityComparer.Instance);

    private AccumulatorState(RunState run) { _run = run; }

    public static AccumulatorState For(RunState run) => States.GetValue(run, static r => new AccumulatorState(r));

    /// <summary>
    /// Fixes the accumulators that are applicable to the tree of <paramref name="root"/> (<c>use-accumulators</c> of <c>xsl:source-document</c>
    /// and <c>xsl:merge-source</c>); null makes all of them applicable. Has no effect on values that were already computed.
    /// </summary>
    public void SetApplicable(XdmNode root, IEnumerable<QName>? names) => Data(root.Document).Applicable = names == null ? null : [.. names];

    private TreeData Data(XdmDocument doc)
    {
        if (_trees.TryGetValue(doc, out var d)) return d;
        d = new TreeData { Applicable = DefaultApplicable(doc) };
        _trees[doc] = d;
        return d;
    }

    /// <summary>
    /// Documents loaded by doc() and temporary trees have every accumulator; the principal source tree (the global context item) has those
    /// that the initial mode names in use-accumulators.
    /// </summary>
    private HashSet<QName>? DefaultApplicable(XdmDocument doc)
    {
        if (_run.GlobalContext.ContextItem is not XdmNode principal || !ReferenceEquals(principal.Document, doc)) return null;
        // Started at a named template or function there is no initial mode to ask: every accumulator applies (W3C mode-1511 to mode-1514).
        var t = _run.Transformation;
        if ((t.InitialTemplate != null || t.InitialFunction != null) && t.InitialMode == null && t.InitialMatchSelection == null) return null;
        var mode = _run.Transformation.InitialMode is { } im ? ModeNames.Normalize(im) : ModeNames.Default;
        var info = _run.Model.ModeTable.Get(mode);
        return info.UseAllAccumulators ? null : [.. info.UseAccumulators];
    }

    /// <summary>The value of the accumulator before (or after) <paramref name="node"/>; an attribute or namespace node has the value of its parent element before it is processed.</summary>
    public ISequence Get(AccumulatorDefinition def, INode node, bool after)
    {
        if (node is NamespaceNode ns) { node = ns.Element; after = false; }
        if (node is XdmNode { Kind: NodeKind.Attribute } attr) { node = attr.Parent!; after = false; }
        if (node is not XdmNode x) throw new XsltDynamicException("XTDE3362", "Accumulator values are not available for a node of this kind of tree");
        var data = Data(x.Document);
        if (data.Applicable != null && !data.Applicable.Contains(def.Name))
            throw new XsltDynamicException("XTDE3362", $"The accumulator '{def.Name}' is not applicable to the tree that contains the context node");
        if (data.Origin != null && data.Origin[x.Index] >= 0) return Get(def, data.OriginDoc!.GetNode(data.Origin[x.Index]), after);
        var table = TableFor(def, x.Document, data);
        // P6.0b: a table that is still being built (an end-phase rule asking for the value before its own node) answers for the nodes already
        // reached; asking for one that is not yet computed is a real cycle (evaluate-046).
        return (after ? table.After[x.Index] : table.Before[x.Index])
            ?? throw new XsltDynamicException("XTDE3400", $"Circular reference: the accumulator '{def.Name}' depends on its own value");
    }

    private readonly Dictionary<(object, XdmDocument), Table> _building = [];

    private Table TableFor(AccumulatorDefinition def, XdmDocument doc, TreeData data)
    {
        if (data.Tables.TryGetValue(def, out var t))
            return t ?? (_building.TryGetValue((def, doc), out var inProgress) ? inProgress : null) ?? throw new XsltDynamicException("XTDE3400", $"Circular reference: the accumulator '{def.Name}' depends on its own value");
        data.Tables[def] = null;
        try
        {
            t = Compute(def, doc);
            data.Tables[def] = t;
            return t;
        }
        catch
        {
            data.Tables.Remove(def);
            throw;
        }
    }

    private Table Compute(AccumulatorDefinition def, XdmDocument doc)
    {
        var before = new ISequence[doc.NodeCount];
        var after = new ISequence[doc.NodeCount];
        var table = new Table(before, after);
        _building[(def, doc)] = table;
        var root = doc.Root;
        var run = _run;
        var baseDc = run.GlobalContext.WithFocus(root, 1, 1);
        var holder = run.Current;
        var savedCurrent = holder.Value;
        var savedTunnel = run.Tunnel;
        run.Tunnel = null;
        try
        {
            holder.Value = root;
            ISequence value = def.Initial.Evaluate(baseDc);
            if (def.Type != null) value = def.Type.Convert(value, "XPTY0004", $"The initial value of accumulator '{def.Name}'");

            ISequence Apply(INode node, bool end, ISequence current)
            {
                AccumulatorRule? rule = null;
                run.Budget?.Tick();
                holder.Value = node;   // current() in a match pattern is the node being matched
                for (int i = def.Rules.Length - 1; i >= 0 && rule == null; i--)
                {
                    var r = def.Rules[i];
                    if (r.EndPhase != end) continue;
                    foreach (var p in r.Match)
                        if (p.Matches(node, baseDc)) { rule = r; break; }
                }
                if (rule == null) return current;
                var dc = baseDc.WithFocus(node, 1, 1);
                dc.SetVariable(AccumulatorDefinition.ValueName, current);
                holder.Value = node;
                var result = rule.Select != null
                    ? rule.Select.Evaluate(dc)
                    : rule.Body != null ? rule.Body.Evaluate(new ExecContext(run, dc, ModeNames.Default, null)) : Seq.Empty;
                return def.Type != null ? def.Type.Convert(result, "XPTY0004", $"The value of accumulator '{def.Name}'") : result;
            }

            // Depth-first traversal in document order; attribute and namespace nodes are not visited (they take the value of their element).
            var stack = new Stack<(XdmNode Node, IEnumerator<INode> Children)>();
            value = Apply(root, false, value);
            before[root.Index] = value;
            stack.Push((root, root.Children.GetEnumerator()));
            while (stack.Count > 0)
            {
                var (node, children) = stack.Peek();
                if (children.MoveNext())
                {
                    var child = (XdmNode)children.Current;
                    value = Apply(child, false, value);
                    before[child.Index] = value;
                    stack.Push((child, child.Children.GetEnumerator()));
                }
                else
                {
                    stack.Pop();
                    value = Apply(node, true, value);
                    after[node.Index] = value;
                }
            }
        }
        finally { holder.Value = savedCurrent; run.Tunnel = savedTunnel; _building.Remove((def, doc)); }
        return table;
    }
}
