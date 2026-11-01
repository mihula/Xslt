using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>One row of the axis table of XSLT 3.0 19.8.8.9 (docs/streaming-analysis.md 1.4).</summary>
/// <param name="Context">The posture of the context (the base of the step).</param>
/// <param name="Axes">The axes the row covers.</param>
/// <param name="SelectsElements">null: the row does not depend on whether the step selects elements; otherwise the required value.</param>
/// <param name="Result">The posture of the result of the step.</param>
/// <param name="Sweep">The sweep of the step.</param>
internal readonly record struct AxisRow(Posture Context, Axis[] Axes, bool? SelectsElements, Posture Result, Sweep Sweep);

/// <summary>
/// The axis/posture table as data (so a test can walk it), and the static type of an axis step: <c>K(axis, context item type)</c> intersected with
/// the node kinds of the node test (19.1). Any combination that has no row is roaming and free-ranging.
/// </summary>
internal static class AxisPostures
{
    private static readonly Axis[] Up = [Axis.Parent, Axis.AncestorOrSelf, Axis.Ancestor];
    private static readonly Axis[] Down = [Axis.Descendant, Axis.DescendantOrSelf];

    /// <summary>The table of 19.8.8.9 for a non-grounded, non-roaming context posture (grounded context: rule 1, roaming context: rule 2, both outside the table).</summary>
    public static IReadOnlyList<AxisRow> Rows { get; } =
    [
        new(Posture.Climbing, [Axis.Self, Axis.Parent, Axis.AncestorOrSelf, Axis.Ancestor], null, Posture.Climbing, Sweep.Motionless),
        new(Posture.Climbing, [Axis.Attribute, Axis.Namespace], null, Posture.Striding, Sweep.Motionless),
        new(Posture.Striding, Up, null, Posture.Climbing, Sweep.Motionless),
        new(Posture.Striding, [Axis.Self, Axis.Attribute, Axis.Namespace], null, Posture.Striding, Sweep.Motionless),
        new(Posture.Striding, [Axis.Child], null, Posture.Striding, Sweep.Consuming),
        new(Posture.Striding, Down, true, Posture.Crawling, Sweep.Consuming),
        new(Posture.Striding, Down, false, Posture.Striding, Sweep.Consuming),
        new(Posture.Crawling, Up, null, Posture.Climbing, Sweep.Motionless),
        new(Posture.Crawling, [Axis.Attribute, Axis.Namespace], null, Posture.Striding, Sweep.Motionless),
        new(Posture.Crawling, [Axis.Self], true, Posture.Crawling, Sweep.Motionless),
        new(Posture.Crawling, [Axis.Self], false, Posture.Striding, Sweep.Motionless),
    ];

    /// <summary>The posture and sweep of an axis step (without predicates) from a context posture; <see cref="PostureSweep.NotStreamable"/> when the table has no row (roaming).</summary>
    public static PostureSweep Lookup(Posture context, Axis axis, bool selectsElements)
    {
        if (context == Posture.Grounded) return PostureSweep.GroundedMotionless;
        if (context == Posture.Roaming) return PostureSweep.NotStreamable;
        foreach (var r in Rows)
            if (r.Context == context && Array.IndexOf(r.Axes, axis) >= 0 && (r.SelectsElements is null || r.SelectsElements == selectsElements))
                return PostureSweep.Of(r.Result, r.Sweep);
        return PostureSweep.NotStreamable;
    }

    private const UType Content = UType.Element | UType.Text | UType.Comment | UType.ProcessingInstruction;

    /// <summary>K(axis, CIT) of 19.1: the node kinds an axis can reach from a context item of the given type.</summary>
    public static UType Reach(Axis axis, UType cit)
    {
        var hasContainer = cit.Intersects(UType.CanHaveChildren);
        var exactlyDocument = cit == UType.Document;
        return axis switch
        {
            Axis.Self => cit,
            Axis.Attribute => cit.Intersects(UType.Element) ? UType.Attribute : UType.None,
            Axis.Namespace => cit.Intersects(UType.Element) ? UType.Namespace : UType.None,
            Axis.Child or Axis.Descendant => hasContainer ? Content : UType.None,
            Axis.DescendantOrSelf => (hasContainer ? Content : UType.None) | cit,
            Axis.Following or Axis.Preceding or Axis.FollowingSibling or Axis.PrecedingSibling => exactlyDocument ? UType.None : Content,
            Axis.Parent or Axis.Ancestor => exactlyDocument ? UType.None : UType.Element | UType.Document,
            Axis.AncestorOrSelf => (exactlyDocument ? UType.None : UType.Element | UType.Document) | cit,
            _ => UType.Node,
        };
    }

    /// <summary>The node kinds a node test accepts on an axis (a name or wildcard test selects the principal node kind of the axis).</summary>
    public static UType TestKinds(Axis axis, NodeTest test) => test.Kind switch
    {
        // P6.4b: a namespace node's name is its prefix in no namespace, so a name test in a namespace (ex:foo, ex:*) never matches on the namespace axis.
        NodeTestKind.Name or NodeTestKind.PrefixWildcard when axis == Axis.Namespace && NamespaceNodeNeverMatches(test) => UType.None,
        NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard =>
            axis == Axis.Attribute ? UType.Attribute : axis == Axis.Namespace ? UType.Namespace : UType.Element,
        NodeTestKind.AnyNode => UType.Node,
        NodeTestKind.Text => UType.Text,
        NodeTestKind.Comment => UType.Comment,
        NodeTestKind.PI => UType.ProcessingInstruction,
        NodeTestKind.Document => UType.Document,
        NodeTestKind.Element or NodeTestKind.SchemaElement => UType.Element,   // SC8: the schema kind tests have the kind of element() and attribute() (the analysis is not schema-aware)
        NodeTestKind.Attribute or NodeTestKind.SchemaAttribute => UType.Attribute,
        NodeTestKind.NamespaceNode => UType.Namespace,
        _ => UType.Node,
    };

    /// <summary>True for a Name test with a namespace or a <c>ns:*</c> test (the expanded name of a namespace node has no namespace).</summary>
    internal static bool NamespaceNodeNeverMatches(NodeTest test) =>
        test.Kind == NodeTestKind.PrefixWildcard ? !string.IsNullOrEmpty(test.Namespace) : test.Kind == NodeTestKind.Name && test.Name.Namespace.Length > 0;

    /// <summary>The static type of the axis step <c>axis::test</c> (ignoring predicates) in a context item of type <paramref name="cit"/>.</summary>
    public static UType StepType(Axis axis, NodeTest test, UType cit)
    {
        // A context of type Any (unknown) reaches everything the axis can reach from nodes; the non-node part has no nodes to navigate.
        return Reach(axis, cit) & TestKinds(axis, test);
    }
}
