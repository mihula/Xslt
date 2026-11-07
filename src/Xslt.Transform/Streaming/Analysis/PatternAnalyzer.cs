using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// Patterns as operands of the instruction rules (A4): the rule of XSLT 3.0 19.8.10 (a pattern has posture grounded and sweep motionless when it is a
/// motionless pattern, roaming and free-ranging otherwise; <see cref="PatternShape"/> decides) and the match type of a template rule pattern (19.2:
/// the context item type of a template rule is the static type of the nodes its pattern can match).
/// </summary>
internal static class PatternAnalyzer
{
    /// <summary>The posture and sweep of a pattern: grounded motionless, not streamable, or unknown when the shape rule cannot decide.</summary>
    public static PostureSweep Analyze(Expr pattern, PostureSweepAnalyzer analyzer, Env env, UType contextType = UType.Any) =>
        PatternShape.IsMotionlessPattern(pattern, analyzer, env, contextType) switch
        {
            Tri.Yes => PostureSweep.GroundedMotionless,
            Tri.No => PostureSweep.NotStreamable,
            _ => PostureSweep.Unknown,
        };

    /// <summary>
    /// The node kinds a pattern matches (the context item type in a template rule): the kinds of the last step of each alternative of a union
    /// (<c>/</c> is the document node, <c>@a</c> an attribute, <c>text()</c> text nodes, <c>item</c> an element). An unrecognised shape gives
    /// <see cref="UType.Node"/>: the widest type that still makes every node rule applicable.
    /// </summary>
    public static UType MatchType(Expr pattern)
    {
        CompileGuard.Check();
        switch (pattern)
        {
            case Binary { Op: BinaryOp.Union } u: return MatchType(u.Left) | MatchType(u.Right);
            case ContextItem: return UType.Node;
            case Filter f: return MatchType(f.Primary);
            case Path p:
                {
                    if (p.Steps.Length == 0) return p.Rooted ? UType.Document : UType.Node;
                    if (p.Steps[^1].AxisStep is not { } a) return UType.Node;
                    var kinds = AxisPostures.TestKinds(a.Axis, a.Test);
                    var reach = AxisPostures.Reach(a.Axis, UType.Any) & kinds;
                    var t = reach != UType.None ? reach : kinds;
                    return t == UType.None ? UType.Node : t;
                }
            default: return UType.Node;
        }
    }
}
