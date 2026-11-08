using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.XPath;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Patterns;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Grouping;

/// <summary>
/// <c>xsl:for-each-group</c> with its four grouping modes. Value-based grouping hashes the grouping keys
/// (<see cref="AtomicMap{T}"/>), positional grouping makes one pass over the population, so forming the groups is O(N);
/// sorting the groups afterwards is O(G log G).
/// </summary>
internal sealed partial class ForEachGroupInstruction : Instruction
{
    private enum Mode { GroupBy, GroupAdjacent, StartingWith, EndingWith }

    private sealed class Group(ISequence? key)
    {
        public ISequence? Key { get; } = key;
        private IItem? _first;
        private List<IItem>? _more;   // created only for the second item: most groups of a near-unique key have one item
        public IItem First => _first!;
        public void Add(IItem item)
        {
            if (_first == null) _first = item;
            else (_more ??= new List<IItem>(4)).Add(item);
        }
        public ISequence ToSequence()
        {
            if (_more == null) return _first!;
            var arr = new IItem[_more.Count + 1];
            arr[0] = _first!;
            _more.CopyTo(arr, 1);
            return Seq.Of(arr);
        }
        public int LastIndex = -1;
        /// <summary>The composite key (XSLT 3.0 <c>composite="yes"</c>), whole sequence; null otherwise.</summary>
        public ISequence? KeySeq { get; init; }
    }

    private readonly XPathExpression _select;
    private readonly Mode _mode;
    private readonly XPathExpression? _keyExpr;
    private readonly Pattern[]? _patterns;
    private readonly Avt? _collation;
    private readonly XPathCollation _defaultCollation;
    private readonly string _baseUri;
    private readonly Sorter? _sorter;
    private readonly SequenceConstructor _body;
    private readonly bool _composite;

    private ForEachGroupInstruction(XPathExpression select, Mode mode, XPathExpression? keyExpr, Pattern[]? patterns, Avt? collation,
        XPathCollation defaultCollation, string baseUri, Sorter? sorter, SequenceConstructor body, bool composite)
    {
        _composite = composite;
        _select = select; _mode = mode; _keyExpr = keyExpr; _patterns = patterns; _collation = collation;
        _defaultCollation = defaultCollation; _baseUri = baseUri; _sorter = sorter; _body = body;
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.XPath(CompileContext.RequiredAttr(el, "select"), scope, el);
        string[] names = ["group-by", "group-adjacent", "group-starting-with", "group-ending-with"];
        var present = names.Where(n => el.Attribute(n) != null).ToArray();
        if (present.Length != 1)
            throw new XsltStaticException("XTSE1080", "xsl:for-each-group requires exactly one of group-by, group-adjacent, group-starting-with and group-ending-with");
        var mode = present[0] switch
        {
            "group-by" => Mode.GroupBy,
            "group-adjacent" => Mode.GroupAdjacent,
            "group-starting-with" => Mode.StartingWith,
            _ => Mode.EndingWith,
        };
        if (el.Attribute("collation") != null && mode is Mode.StartingWith or Mode.EndingWith)
            throw new XsltStaticException("XTSE1090", "The collation attribute of xsl:for-each-group is only allowed with group-by and group-adjacent");

        XPathExpression? keyExpr = null;
        Pattern[]? patterns = null;
        string attrText = el.Attribute(present[0])!.Value;
        if (mode is Mode.GroupBy or Mode.GroupAdjacent) keyExpr = cc.XPath(attrText, scope, el);
        else
        {
            if (CurrentGroupFunction().IsMatch(attrText))
                throw new XsltStaticException("XTSE1060", "current-group() must not be used in a pattern");
            if (CurrentGroupingKeyFunction().IsMatch(attrText))
                throw new XsltStaticException("XTSE1070", "current-grouping-key() must not be used in a pattern");
            patterns = Pattern.Compile(cc, attrText, scope, el);
        }

        var sorter = Sorter.Compile(cc, el, scope);
        var body = cc.Body(el.Nodes().Where(n => !Sorter.IsSort(n)), scope);
        bool composite = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && CompileContext.YesNo(el, "composite", false);
        return new ForEachGroupInstruction(select, mode, keyExpr, patterns, cc.OptionalAvt(el, "collation", scope),
            CollationScope.DefaultFor(el, scope), scope.Ns.BaseUri, sorter, body, composite);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var items = _select.Evaluate(ctx.Dc);
        if (items.Count == 0) return;
        var state = DynamicState.For(ctx.Run);
        ctx = ctx.WithoutCurrentRule();   // the current template rule is absent inside xsl:for-each-group (XSLT 2.0 section 6.6)

        var groups = FormGroups(ctx, items);
        int g = groups.Count;
        var firsts = new IItem[g];
        for (int i = 0; i < g; i++) firsts[i] = groups[i].First;
        var firstSeq = Seq.Of(firsts);

        var savedGroup = state.CurrentGroup;
        var savedKey = state.CurrentGroupingKey;
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        try
        {
            int[]? order = _sorter?.Order(ctx, firstSeq, i => Enter(state, groups[i]));
            for (int k = 0; k < g; k++)
            {
                ctx.Run.Budget?.Tick();
                int gi = order == null ? k : order[k];
                var group = groups[gi];
                Enter(state, group);
                var first = group.First;
                dc.ContextItem = first; dc.Position = k + 1; dc.Size = g;
                holder.Value = first;
                _body.Execute(ctx, output);
            }
        }
        finally
        {
            state.CurrentGroup = savedGroup;
            state.CurrentGroupingKey = savedKey;
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
    }

    private static void Enter(DynamicState state, Group group)
    {
        state.CurrentGroup = group.ToSequence();
        state.CurrentGroupingKey = group.KeySeq ?? group.Key;
    }

    private List<Group> FormGroups(ExecContext ctx, ISequence items)
    {
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        int n = items.Count;
        var groups = new List<Group>();
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        try
        {
            switch (_mode)
            {
                case Mode.GroupBy when _composite:
                {
                    var map = new CompositeMap<Group>(ResolveCollation(ctx));
                    for (int i = 0; i < n; i++)
                    {
                        var item = items[i];
                        SetFocus(dc, holder, item, i, n);
                        var key = Atomics.Atomize(_keyExpr!.Evaluate(dc));
                        var group = map.GetOrAdd(key, () => new Group(Seq.Of(key.Cast<IItem>().ToList())), out bool added);
                        if (added) groups.Add(group);
                        group.Add(item);
                    }
                    break;
                }
                case Mode.GroupAdjacent when _composite:
                {
                    var map = new CompositeMap<Group>(ResolveCollation(ctx));
                    Group? current = null;
                    IReadOnlyList<IAtomicValue>? currentKey = null;
                    for (int i = 0; i < n; i++)
                    {
                        var item = items[i];
                        SetFocus(dc, holder, item, i, n);
                        var key = Atomics.Atomize(_keyExpr!.Evaluate(dc));
                        if (current == null || !map.SameKey(currentKey!, key))
                        {
                            current = new Group(Seq.Of(key.Cast<IItem>().ToList()));
                            currentKey = key;
                            groups.Add(current);
                        }
                        current.Add(item);
                    }
                    break;
                }
                case Mode.GroupBy:
                {
                    var map = new AtomicMap<Group>(ResolveCollation(ctx), nanEqualsNan: true);
                    var trie = _composite ? new CompositeKeyTrie(ResolveCollation(ctx)) : null;
                    var pending = new PendingKey();
                    for (int i = 0; i < n; i++)
                    {
                        var item = items[i];
                        SetFocus(dc, holder, item, i, n);
                        if (trie != null)
                        {
                            var ck = Atomics.Atomize(_keyExpr!.Evaluate(dc));
                            var cg = trie.GetOrAdd(ck, () => new Group(null) { KeySeq = Seq.Of(ck.Cast<IItem>().ToArray()) }, out bool cadded);
                            if (cadded) groups.Add(cg);
                            cg.Add(item);
                            continue;
                        }
                        var kv = _keyExpr!.Evaluate(dc);
                        if (kv.Count == 1 && kv[0] is not XdmArray && !Atomics.IsTyped(kv[0]))
                        {
                            AddToGroup(map, groups, Atomics.AtomizeItem(kv[0]), item, i, ref pending);
                            continue;
                        }
                        foreach (var key in Atomics.Atomize(kv))
                            AddToGroup(map, groups, key, item, i, ref pending);
                    }
                    break;
                }
                case Mode.GroupAdjacent:
                {
                    var map = new AtomicMap<Group>(ResolveCollation(ctx), nanEqualsNan: true);
                    Group? current = null;
                    for (int i = 0; i < n; i++)
                    {
                        var item = items[i];
                        SetFocus(dc, holder, item, i, n);
                        var keys = Atomics.Atomize(_keyExpr!.Evaluate(dc));
                        if (_composite)
                        {
                            if (current == null || !SameComposite(map, current.KeySeq!, keys))
                            {
                                current = new Group(null) { KeySeq = Seq.Of(keys.Cast<IItem>().ToArray()) };
                                groups.Add(current);
                            }
                            current.Add(item);
                            continue;
                        }
                        if (keys.Length != 1)
                            throw new XsltDynamicException("XTTE1100", "The group-adjacent expression must return exactly one atomic value per item");
                        var key = keys[0];
                        if (current == null || !map.SameKey((IAtomicValue)current.Key!, key))
                        {
                            current = new Group(key);
                            groups.Add(current);
                        }
                        current.Add(item);
                    }
                    break;
                }
                default:
                {
                    bool starting = _mode == Mode.StartingWith;
                    Group? current = null;
                    for (int i = 0; i < n; i++)
                    {
                        var item = items[i];
                        if (item is not INode && ctx.Run.Model.ProcessorVersion != XsltProcessorVersion.Xslt30)
                            throw new XsltDynamicException("XTTE1120", "With group-starting-with and group-ending-with the population must consist of nodes");
                        SetFocus(dc, holder, item, i, n);
                        bool match = MatchesAny(item, dc);
                        if (starting)
                        {
                            if (current == null || match) { current = new Group(null); groups.Add(current); }
                            current.Add(item);
                        }
                        else
                        {
                            if (current == null) { current = new Group(null); groups.Add(current); }
                            current.Add(item);
                            if (match) current = null;
                        }
                    }
                    break;
                }
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
        return groups;
    }

    /// <summary>The key of the group being created, read by the one factory delegate shared by all lookups (no closure per item).</summary>
    private sealed class PendingKey
    {
        public IAtomicValue Key = null!;
        public readonly Func<Group> Create;
        public PendingKey() { Create = () => new Group(Key); }
    }

    private static void AddToGroup(AtomicMap<Group> map, List<Group> groups, IAtomicValue key, IItem item, int index, ref PendingKey pending)
    {
        pending.Key = key;
        var group = map.GetOrAdd(key, pending.Create, out bool added);
        if (added) groups.Add(group);
        if (group.LastIndex != index) { group.Add(item); group.LastIndex = index; }
    }

    private bool MatchesAny(IItem item, DynamicContext dc)
    {
        foreach (var p in _patterns!)
            if (p.Matches(item, dc)) return true;
        return false;
    }

    private static void SetFocus(DynamicContext dc, CurrentHolder holder, IItem item, int index, int size)
    {
        dc.ContextItem = item; dc.Position = index + 1; dc.Size = size;
        holder.Value = item;
    }

    private XPathCollation ResolveCollation(ExecContext ctx)
    {
        if (_collation == null) return _defaultCollation;
        string uri = _collation.Evaluate(ctx).Trim();
        return Collations.TryResolve(uri, _baseUri)
            ?? throw new XsltDynamicException("XTDE1110", $"The collation '{uri}' is not supported");
    }

    [GeneratedRegex(@"(^|[^\w.-])current-group\s*\(")]
    private static partial Regex CurrentGroupFunction();

    [GeneratedRegex(@"(^|[^\w.-])current-grouping-key\s*\(")]
    private static partial Regex CurrentGroupingKeyFunction();
}
