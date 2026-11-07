using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.XPath.Xdm.Streaming;

/// <summary>Simple attribute predicate: [@local] (Value null) or [@local = 'value'] (string comparison).</summary>
internal readonly record struct AttributeFilter(string Namespace, string Local, string? Value);

/// <summary>One step of a streamable path: child/descendant/descendant-or-self/self/attribute axis, a node test and
/// optional attribute filters (all must hold). No positional predicates.</summary>
internal readonly record struct StreamStep(Axis Axis, NodeTest Test, AttributeFilter[]? Filters = null);

/// <summary>
/// Lazily yields, in document order, the nodes selected by a simple location path, driving a <see cref="StreamingCursor"/>
/// positioned before the document. Evaluation is a small NFA: each open element carries a bit mask of "steps already
/// satisfied" (kept in the pooled frame), so nested/overlapping descendant steps are handled in one pass without
/// duplicates. Subtrees that cannot contribute any more are skipped with XmlReader.Skip (so
/// <c>/a/b/c</c> never reads below non-matching branches' children beyond what XmlReader must scan).
/// <para>Limits: at most 63 steps; the attribute step must be last; attribute filters only on element steps;
/// positional or arbitrary predicates are rejected with XTSE3430. The path is evaluated from the document node
/// (rooted and relative paths behave the same).
/// Results: element/text/comment/PI handles are valid until the next <see cref="MoveNext"/>; attribute results are
/// valid while their element is open. The attribute filter comparison does not allocate if the token source supports
/// chunked attribute reads (XmlReader does for most readers); otherwise it allocates the value string.</para>
/// </summary>
internal sealed class StreamSelect
{
    private readonly StreamingCursor _c;
    private readonly StreamStep[] _steps;
    private readonly NameMatcher[] _matchers;
    private readonly ulong _childMask;
    private readonly int _k;
    private bool _attrMode, _attrFirst, _skipCurrent;
    private int _attrIdx;
    private StreamNode? _attrResult;
    private bool _started;

    internal StreamSelect(StreamingCursor cursor, IReadOnlyList<StreamStep> steps)
    {
        _c = cursor;
        var norm = Normalize(steps);
        _steps = norm;
        _k = norm.Length;
        if (_k > MaxSteps) throw Errors.Streamability("paths with more than 63 steps are not supported");
        var table = cursor.NameTable;
        _matchers = new NameMatcher[_k];
        for (int i = 0; i < _k; i++)
        {
            var s = _steps[i];
            if (s.Axis is Axis.Child or Axis.Descendant or Axis.DescendantOrSelf) _childMask |= 1UL << i;
            _matchers[i] = NameMatcher.Create(s.Test, table, s.Axis == Axis.Attribute);
            if (s.Filters != null)
                _steps[i] = s with { Filters = s.Filters.Select(f => new AttributeFilter(Atom(table, f.Namespace), Atom(table, f.Local), f.Value)).ToArray() };
        }
    }

    private static string Atom(System.Xml.XmlNameTable? t, string s) => t?.Add(s) ?? s;

    /// <summary>Compiles a parsed XPath <see cref="Path"/> (e.g. <c>//item[@id='x']</c>); throws XTSE3430 if it is not streamable.</summary>
    internal static StreamSelect FromPath(StreamingCursor cursor, Path path) => new(cursor, ToSteps(path));

    /// <summary>Maximum number of steps (after normalisation) a path may have.</summary>
    public const int MaxSteps = 63;

    /// <summary>Axes StreamSelect can drive: child, descendant, descendant-or-self, self; attribute as the last step only.</summary>
    internal static bool IsDrivableAxis(Axis axis) =>
        axis is Axis.Child or Axis.Descendant or Axis.DescendantOrSelf or Axis.Self or Axis.Attribute;

    /// <summary>True when <see cref="FromPath"/> would accept <paramref name="path"/> (same code path, no cursor needed). The path is
    /// evaluated from the document node: a plan builder must only use it for paths rooted at the document (or relative to it).
    /// Accepted predicates: [@a], [@a='v'] (either operand order, general or value comparison with a string literal) and 'and' of those.
    /// <paramref name="reason"/> carries the refusal message.</summary>
    internal static bool CanDrive(Path path, out string? reason)
    {
        try { return CanDrive(ToSteps(path), out reason); }
        catch (XPathDynamicException e) { reason = e.Message; return false; }
    }

    /// <summary>True when <see cref="StreamSelect(StreamingCursor, IReadOnlyList{StreamStep})"/> would accept <paramref name="steps"/>.</summary>
    internal static bool CanDrive(IReadOnlyList<StreamStep> steps, out string? reason)
    {
        try
        {
            if (Normalize(steps).Length > MaxSteps) throw Errors.Streamability("paths with more than 63 steps are not supported");
            reason = null; return true;
        }
        catch (XPathDynamicException e) { reason = e.Message; return false; }
    }

    private static List<StreamStep> ToSteps(Path path)
    {
        if (path.Start != null) throw Errors.Streamability("paths with an explicit start expression are not supported");
        var steps = new List<StreamStep>();
        foreach (var ps in path.Steps)
        {
            if (ps.AxisStep is not { } st) throw Errors.Streamability("expression steps are not supported");
            var filters = new List<AttributeFilter>();
            foreach (var p in st.Predicates) CollectFilter(p, filters);
            steps.Add(new StreamStep(st.Axis, st.Test, filters.Count == 0 ? null : filters.ToArray()));
        }
        return steps;
    }

    private static void CollectFilter(Expr e, List<AttributeFilter> into)
    {
        StackGuard.CheckExpression();
        switch (e)
        {
            case Binary { Op: BinaryOp.And } and:
                CollectFilter(and.Left, into); CollectFilter(and.Right, into); return;
            case Binary { Op: BinaryOp.GenEq or BinaryOp.ValEq } eq:
                if (TryAttr(eq.Left, out var a) && eq.Right is Literal { Value: XsString or XsUntypedAtomic } l1) { into.Add(a with { Value = l1.Value.StringValue }); return; }
                if (TryAttr(eq.Right, out a) && eq.Left is Literal { Value: XsString or XsUntypedAtomic } l2) { into.Add(a with { Value = l2.Value.StringValue }); return; }
                break;
            default:
                if (TryAttr(e, out var ex)) { into.Add(ex); return; }
                break;
        }
        throw Errors.Streamability("only attribute existence/equality-with-string predicates (and 'and') are streamable; positional or general predicates are not");
    }

    private static bool TryAttr(Expr e, out AttributeFilter f)
    {
        f = default;
        if (e is Path { Start: null, Rooted: false, Steps: [{ AxisStep: { Axis: Axis.Attribute, Test.Kind: NodeTestKind.Name, Predicates.Length: 0 } st }] })
        {
            f = new AttributeFilter(st.Test.Name.Namespace, st.Test.Name.Local, null);
            return true;
        }
        return false;
    }

    private static StreamStep[] Normalize(IReadOnlyList<StreamStep> input)
    {
        var res = new List<StreamStep>();
        for (int i = 0; i < input.Count; i++)
        {
            var s = input[i];
            if (!StreamAxes.IsSupported(s.Axis) || s.Axis is Axis.Parent or Axis.Ancestor or Axis.AncestorOrSelf or Axis.FollowingSibling)
                throw Errors.Streamability($"the {s.Axis.ToString().ToLowerInvariant()} axis is not supported by StreamSelect (child, descendant, descendant-or-self, self and attribute only)");
            if (s.Axis == Axis.Attribute && (i != input.Count - 1 || s.Filters is { Length: > 0 }))
                throw Errors.Streamability("the attribute step must be the last step and cannot have predicates");
            // descendant-or-self::node() / child::T  ==>  descendant::T  (also / descendant::T)
            if (res.Count > 0 && res[^1] is { Axis: Axis.DescendantOrSelf, Test.Kind: NodeTestKind.AnyNode, Filters: null or { Length: 0 } }
                && s.Axis is Axis.Child or Axis.Descendant)
            {
                res[^1] = s with { Axis = Axis.Descendant };
                continue;
            }
            res.Add(s);
        }
        return res.ToArray();
    }

    // ------------------------------------------------------------------ evaluation

    /// <summary>Current result (see the class remarks for its validity).</summary>
    public StreamNode Current => _attrResult ?? _c.Current;

    public bool MoveNext()
    {
        var c = _c;
        var src = c.Source;
        for (; ; )
        {
            if (_attrMode)
            {
                bool has = _attrFirst ? src.MoveToFirstAttribute() : src.MoveToNextAttribute();
                _attrFirst = false;
                while (has)
                {
                    int idx = _attrIdx++;
                    if (!src.IsNamespaceDeclaration && _matchers[_k - 1].Matches(NodeKind.Attribute, src.NamespaceUri, src.LocalName))
                    {
                        var f = c.Top;
                        _attrResult = c.MakeAttribute(f, new QName(src.NamespaceUri, src.LocalName, src.Prefix), src.Value, f.Seq + 1 + idx);
                        return true;
                    }
                    has = src.MoveToNextAttribute();
                }
                src.MoveToElement();
                _attrMode = false;
            }
            _attrResult = null;
            if (_skipCurrent) { _skipCurrent = false; c.Skip(); }
            if (!c.MoveNext()) return false;
            ulong mask;
            ulong final = 1UL << _k;
            switch (c.CurrentKind)
            {
                case NodeKind.Document:
                    mask = Closure(1UL, NodeKind.Document, "", "", false);
                    c.Top.StateMask = mask;
                    if ((mask & final) != 0 && !_started) { _started = true; return true; }   // empty path: "."
                    _started = true;
                    continue;
                case NodeKind.Element:
                {
                    ulong parent = c.ParentFrameOfCurrent.StateMask;
                    mask = Transition(parent, NodeKind.Element, c.CurrentNamespace, c.CurrentLocalName, true);
                    c.Top.StateMask = mask;
                    if (_k > 0 && (mask & (1UL << (_k - 1))) != 0 && _steps[_k - 1].Axis == Axis.Attribute)
                    { _attrMode = true; _attrFirst = true; _attrIdx = 0; }
                    // no step can still select below this element: skip its subtree (after the attribute phase)
                    if ((mask & _childMask) == 0) _skipCurrent = true;
                    if ((mask & final) != 0) return true;
                    continue;
                }
                default:
                {
                    ulong parent = c.ParentFrameOfCurrent.StateMask;
                    mask = Transition(parent, c.CurrentKind, c.CurrentNamespace, c.CurrentLocalName, false);
                    if ((mask & final) != 0) return true;
                    continue;
                }
            }
        }
    }

    public IEnumerable<StreamNode> AsEnumerable()
    {
        while (MoveNext()) yield return Current;
    }

    private bool StepMatches(int j, NodeKind kind, string ns, string local)
    {
        var s = _steps[j];
        if (!_matchers[j].Matches(kind, ns, local)) return false;
        if (s.Filters is { Length: > 0 } fs)
        {
            if (kind != NodeKind.Element) return false;
            foreach (var f in fs)
            {
                if (f.Value == null) { if (_c.GetAttribute(f.Local, f.Namespace) == null) return false; }
                else if (!_c.AttributeEquals(f.Local, f.Namespace, f.Value)) return false;
            }
        }
        return true;
    }

    private ulong Transition(ulong parent, NodeKind kind, string ns, string local, bool container)
    {
        ulong m = 0;
        for (ulong p = parent; p != 0; p &= p - 1)
        {
            int j = System.Numerics.BitOperations.TrailingZeroCount(p);
            if (j >= _k) continue;
            switch (_steps[j].Axis)
            {
                case Axis.Child:
                    if (StepMatches(j, kind, ns, local)) m |= 1UL << (j + 1);
                    break;
                case Axis.Descendant:
                case Axis.DescendantOrSelf:
                    if (StepMatches(j, kind, ns, local)) m |= 1UL << (j + 1);
                    if (container) m |= 1UL << j;
                    break;
            }
        }
        return Closure(m, kind, ns, local, container);
    }

    /// <summary>Applies self / descendant-or-self steps to the node itself (epsilon moves).</summary>
    private ulong Closure(ulong m, NodeKind kind, string ns, string local, bool container)
    {
        for (int j = 0; j < _k; j++)
        {
            if ((m & (1UL << j)) == 0) continue;
            var ax = _steps[j].Axis;
            if (ax is Axis.Self or Axis.DescendantOrSelf && StepMatches(j, kind, ns, local)) m |= 1UL << (j + 1);
        }
        return m;
    }
}
