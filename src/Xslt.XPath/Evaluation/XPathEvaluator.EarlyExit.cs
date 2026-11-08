using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// Early exit for questions about the first node of a path (performance track item 3, docs/solution-review.md B3): <c>exists(P)</c>, <c>empty(P)</c>,
/// <c>head(P)</c> and <c>(P)[1]</c> over a path of predicate-free axis steps stop at the first match instead of building the whole node sequence
/// (<c>exists(//item)</c> over a million elements allocated 54 MB). Only shapes whose result is independent of evaluation order are taken; everything
/// else, and every error case (a context item that is not a node, a root that is not a document), falls through to the general evaluator.
/// </summary>
internal static partial class XPathEvaluator
{
    private const string FnNamespace = "http://www.w3.org/2005/xpath-functions";

    /// <summary>
    /// Tries the early-exit forms of <c>exists</c>, <c>empty</c> and <c>head</c> applied to a path. Returns false when the call is not one of them or the path
    /// has a shape that is not handled; the caller then evaluates the call as usual.
    /// </summary>
    private static bool TryFirstNodeCall(FunctionCall f, DynamicContext c, out ISequence result)
    {
        result = Seq.Empty;
        if (f.Args[0] is not Path p || f.Name.Namespace != FnNamespace || c.XPath10Compatibility) return false;
        switch (f.Name.Local)
        {
            case "exists": case "empty": case "boolean": case "not":
                {
                    if (!TryExists(p, c, out bool found)) return false;
                    result = XsBoolean.Of(f.Name.Local is "exists" or "boolean" ? found : !found);   // the effective boolean value of a node sequence is "not empty"
                    return true;
                }
            case "head":
                {
                    if (f.Name.Local != "head" || !TryFirstInOrder(p, c, out result)) return false;
                    return true;
                }
            default: return false;
        }
    }

    /// <summary>Whether the path selects any node, found without building the node sequence; false when the shape is not handled (the caller evaluates the path as usual).</summary>
    private static bool TryExists(Path p, DynamicContext c, out bool found)
    {
        found = false;
        if (c.XPath10Compatibility || !TryStart(p, c, out var start, out int ticks) || !ShapeAllows(p.Steps, ordered: false)) return false;
        for (int t = 0; t < ticks; t++) c.TickBudget();
        found = FirstNode(start, p.Steps, 0, c, out _);
        return true;
    }

    /// <summary>The effective boolean value of an expression; a path of axis steps is answered by <see cref="TryExists"/>.</summary>
    private static bool EvalEbv(Expr e, DynamicContext c) =>
        e is Path p && TryExists(p, c, out bool found) ? found : Atomics.EffectiveBooleanValue(Eval(e, c));

    /// <summary><c>(P)[1]</c> over a single forward axis step: the first node in document order, or the empty sequence.</summary>
    private static bool TryFirstFilter(Filter f, DynamicContext c, out ISequence result)
    {
        result = Seq.Empty;
        return f.Primary is Path p && f.Predicates[0] is Literal { Value: XsInteger { Value: 1 } } && !c.XPath10Compatibility && TryFirstInOrder(p, c, out result);
    }

    private static bool TryFirstInOrder(Path p, DynamicContext c, out ISequence result)
    {
        result = Seq.Empty;
        if (!TryStart(p, c, out var start, out int ticks) || !ShapeAllows(p.Steps, ordered: true)) return false;
        for (int t = 0; t < ticks; t++) c.TickBudget();
        if (FirstNode(start, p.Steps, 0, c, out var node)) result = node!;
        return true;
    }

    /// <summary>The start node of a path with no start expression (rooted, or relative to a node context item); false in every other case, including the error cases.</summary>
    private static bool TryStart(Path p, DynamicContext c, out INode start, out int ticks)
    {
        start = null!; ticks = 0;
        if (p.Start != null || c.ContextItem is not INode cn) return false;
        INode root = cn;
        if (p.Rooted)
        {
            for (var par = root.Parent; par != null; par = par.Parent) root = par;
            if (root.Kind != NodeKind.Document) return false;
        }
        start = root;
        for (int i = 0; i < p.Steps.Length; i++) { ticks++; if (IsDescendantFold(p.Steps, i)) i++; }   // as EvalPath: one budget step per loop turn
        return true;
    }

    /// <summary>
    /// <c>descendant-or-self::node()/child::name</c>, written <c>//name</c>: evaluated as <c>descendant::name</c> (as in <see cref="EvalPath"/>). The child step may carry predicates
    /// only when none of them depends on position or size (<see cref="IsPositionFree"/>): then the filter gives the same nodes per parent and per ancestor.
    /// </summary>
    private static bool IsDescendantFold(PathStep[] steps, int i) =>
        steps[i].AxisStep is { Axis: Axis.DescendantOrSelf, Test.Kind: NodeTestKind.AnyNode, Predicates.Length: 0 }
        && i + 1 < steps.Length && steps[i + 1].AxisStep is { Axis: Axis.Child } child && PositionFree(child.Predicates);

    private static bool PositionFree(Expr[] predicates)
    {
        foreach (var p in predicates) if (!IsPositionFree(p)) return false;
        return true;
    }

    /// <summary>
    /// True for a predicate that is certainly boolean (a comparison, <c>and</c>/<c>or</c>, a path of axis steps whose value is a node sequence, a boolean function) and does not
    /// call <c>position()</c> or <c>last()</c> at its own focus: such a predicate keeps a node or drops it without looking at the other nodes. Everything else (a number, a
    /// variable, an unknown shape) answers false, and the caller keeps the general evaluation.
    /// </summary>
    private static bool IsPositionFree(Expr e)
    {
        switch (e)
        {
            case Path p: return IsNodePath(p);
            case Binary { Op: BinaryOp.And or BinaryOp.Or or (>= BinaryOp.GenEq and <= BinaryOp.ValGe) } b: return NoPositionCall(b.Left) && NoPositionCall(b.Right);
            case FunctionCall f when f.Name.Namespace == FnNamespace:
                if (f.Name.Local is not ("not" or "exists" or "empty" or "boolean" or "contains" or "starts-with" or "ends-with" or "matches" or "true" or "false")) return false;
                foreach (var a in f.Args) if (!NoPositionCall(a)) return false;
                return true;
            default: return false;
        }
    }

    /// <summary>A relative or rooted path of axis steps only: its predicates have a focus of their own.</summary>
    private static bool IsNodePath(Path p)
    {
        if (p.Start != null) return false;
        foreach (var st in p.Steps) if (st.AxisStep is null) return false;
        return true;
    }

    /// <summary>Conservative: false when the expression might read the position or size of the focus it is evaluated in.</summary>
    private static bool NoPositionCall(Expr e)
    {
        switch (e)
        {
            case Literal or VarRef or ContextItem: return true;
            case Path p: return IsNodePath(p);
            case Binary b: return NoPositionCall(b.Left) && NoPositionCall(b.Right);
            case Unary u: return NoPositionCall(u.Operand);
            case FunctionCall f:
                if (f.Name.Local is "position" or "last" || f.Name.Namespace != FnNamespace) return false;
                foreach (var a in f.Args) if (!NoPositionCall(a)) return false;
                return true;
            default: return false;
        }
    }

    private static Step StepAt(PathStep[] steps, int i, out int next)
    {
        if (IsDescendantFold(steps, i)) { var n = steps[i + 1].AxisStep!.Value; next = i + 2; return new Step(Axis.Descendant, n.Test, n.Predicates); }
        next = i + 1;
        return steps[i].AxisStep!.Value;
    }

    /// <summary>
    /// All steps are axis steps without predicates. Later steps (after the first) may only be child, attribute or self, which map distinct nodes to disjoint results,
    /// so no node is visited twice and the work never exceeds the full evaluation. With <paramref name="ordered"/> the answer depends on document order, so only one
    /// forward step is accepted: from a single node a forward axis enumerates in document order.
    /// </summary>
    private static bool ShapeAllows(PathStep[] steps, bool ordered)
    {
        if (steps.Length == 0) return false;
        for (int i = 0, k = 0; i < steps.Length; k++)
        {
            if (steps[i].AxisStep is null) return false;
            var st = StepAt(steps, i, out int next);
            if (st.Axis == Axis.Namespace || (st.Predicates.Length != 0 && ordered)) return false;   // unordered: a predicate is applied per input node, as the general evaluator does
            if (k > 0 && st.Axis is not (Axis.Child or Axis.Attribute or Axis.Self)) return false;
            if (ordered && (k > 0 || NodeAxes.IsReverse(st.Axis))) return false;
            i = next;
        }
        return true;
    }

    /// <summary>Depth-first search for the first node reached by the steps from <paramref name="node"/>; axis order of the first step is the order of the answer.</summary>
    private static bool FirstNode(INode node, PathStep[] steps, int i, DynamicContext c, out INode? found)
    {
        var st = StepAt(steps, i, out int next);
        var schema = AtomicTypes.UsesSchema(st.Test) ? c.Schema : null;
        if (st.Predicates.Length == 0)
        {
            foreach (var m in NodeAxes.Select(node, st.Axis))
            {
                if (!AtomicTypes.Matches(m, st.Test, st.Axis, schema)) continue;
                if (next >= steps.Length) { found = m; return true; }
                if (FirstNode(m, steps, next, c, out found)) return true;
            }
        }
        else
        {
            foreach (var m in StepNodes(node, st, c, schema))
            {
                if (next >= steps.Length) { found = m; return true; }
                if (FirstNode(m, steps, next, c, out found)) return true;
            }
        }
        found = null;
        return false;
    }

    /// <summary>The nodes of one step with predicates from one input node, in axis order, positions counted per input node (as <see cref="EvalAxisStep"/>); the focus is restored.</summary>
    private static List<INode> StepNodes(INode node, in Step st, DynamicContext c, Xslt.XPath.Schema.ISchemaContext? schema)
    {
        var list = new List<INode>();
        foreach (var m in NodeAxes.Select(node, st.Axis))
            if (AtomicTypes.Matches(m, st.Test, st.Axis, schema)) list.Add(m);
        var si = c.ContextItem; int sp = c.Position, ss = c.Size;
        foreach (var pred in st.Predicates)
        {
            ApplyPredicate(list, pred, c);
            if (list.Count == 0) break;
        }
        c.ContextItem = si; c.Position = sp; c.Size = ss;
        return list;
    }

    /// <summary>
    /// Every node of a path of an unordered shape, produced one at a time (no document order, no duplicates); used by <c>some</c> and <c>every</c>, which stop at the first
    /// decisive item. Null when the shape or the context is not handled.
    /// </summary>
    private static IEnumerable<INode>? LazyPathNodes(Path p, DynamicContext c)
    {
        if (c.XPath10Compatibility || p.Steps.Length == 0 || p.Steps[0].AxisStep is not { Axis: Axis.Descendant or Axis.DescendantOrSelf }) return null;
        if (!TryStart(p, c, out var start, out int ticks) || !ShapeAllows(p.Steps, ordered: false)) return null;
        for (int t = 0; t < ticks; t++) c.TickBudget();
        return LazyNodes(start, p.Steps, 0, c);
    }

    private static IEnumerable<INode> LazyNodes(INode node, PathStep[] steps, int i, DynamicContext c)
    {
        var st = StepAt(steps, i, out int next);
        var schema = AtomicTypes.UsesSchema(st.Test) ? c.Schema : null;
        if (st.Predicates.Length == 0)
        {
            foreach (var m in NodeAxes.Select(node, st.Axis))
            {
                if (!AtomicTypes.Matches(m, st.Test, st.Axis, schema)) continue;
                if (next >= steps.Length) { yield return m; continue; }
                foreach (var r in LazyNodes(m, steps, next, c)) yield return r;
            }
        }
        else
        {
            foreach (var m in StepNodes(node, st, c, schema))
            {
                if (next >= steps.Length) { yield return m; continue; }
                foreach (var r in LazyNodes(m, steps, next, c)) yield return r;
            }
        }
    }
}
