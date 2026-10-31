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
            case "exists": case "empty":
                {
                    if (!TryStart(p, c, out var start, out int ticks) || !ShapeAllows(p.Steps, ordered: false)) return false;
                    for (int t = 0; t < ticks; t++) c.TickBudget();
                    bool found = FirstNode(start, p.Steps, 0, c, out _);
                    result = XsBoolean.Of(f.Name.Local == "exists" ? found : !found);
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

    /// <summary><c>descendant-or-self::node()/child::name</c> without predicates, written <c>//name</c>: evaluated as <c>descendant::name</c> (as in <see cref="EvalPath"/>).</summary>
    private static bool IsDescendantFold(PathStep[] steps, int i) =>
        steps[i].AxisStep is { Axis: Axis.DescendantOrSelf, Test.Kind: NodeTestKind.AnyNode, Predicates.Length: 0 }
        && i + 1 < steps.Length && steps[i + 1].AxisStep is { Axis: Axis.Child, Predicates.Length: 0 };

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
            if (st.Predicates.Length != 0 || st.Axis == Axis.Namespace) return false;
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
        foreach (var m in NodeAxes.Select(node, st.Axis))
        {
            if (!AtomicTypes.Matches(m, st.Test, st.Axis, schema)) continue;
            if (next >= steps.Length) { found = m; return true; }
            if (FirstNode(m, steps, next, c, out found)) return true;
        }
        found = null;
        return false;
    }
}
