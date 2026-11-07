using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>A three-valued answer: the analysis only rejects on <see cref="No"/> where a definite rule applies; <see cref="Unknown"/> is accepted.</summary>
internal enum Tri { No, Yes, Unknown }

/// <summary>
/// The shape rules of patterns (XSLT 3.0 19.8.10, docs/streaming-analysis.md 1.8), exposed for the template rule (A4) and shared with the
/// scanning expression test of paths (19.8.8.8: a scanning expression is a relative path that is, syntactically, a motionless pattern).
/// A pattern is motionless iff it contains no rooted path (a path rooted at a function call or variable; a leading <c>/</c> or <c>//</c> is fine), every
/// top-level predicate is non-positional and motionless when assessed with context posture striding, and no variable reference is bound to a
/// streaming parameter.
/// </summary>
internal static class PatternShape
{
    private static readonly HashSet<Axis> PatternAxes = [Axis.Child, Axis.Attribute, Axis.Descendant, Axis.DescendantOrSelf, Axis.Self, Axis.Namespace];

    /// <summary>
    /// Is the pattern (given as the XPath expression the pattern parser produced: a path, a union of paths, a filter) motionless?
    /// <paramref name="contextType"/> is the static type assumed for the context item of a relative pattern (U{*} in a predicate pattern).
    /// </summary>
    public static Tri IsMotionlessPattern(Expr pattern, PostureSweepAnalyzer analyzer, Env env, UType contextType = UType.Any)
    {
        CompileGuard.Check();
        if (PathExprInfo.ReferencesAny(pattern, env.Variables)) return Tri.No;
        switch (pattern)
        {
            case ContextItem: return Tri.Yes;
            case FunctionCall or VarRef: return Tri.No;   // id('x'), $var: a rooted path
            case Binary { Op: BinaryOp.Union } u:
                return And(IsMotionlessPattern(u.Left, analyzer, env, contextType), IsMotionlessPattern(u.Right, analyzer, env, contextType));
            case Path p:
                {
                    if (p.Start != null) return IsRootedStart(p.Start) ? Tri.No : Tri.Unknown;
                    var result = Tri.Yes;
                    var t = p.Rooted ? UType.Document : contextType;
                    foreach (var st in p.Steps)
                    {
                        if (st.AxisStep is not { } a) return Tri.No;
                        if (!PatternAxes.Contains(a.Axis)) return Tri.No;
                        t = AxisPostures.StepType(a.Axis, a.Test, t);
                        foreach (var pred in a.Predicates)
                            result = And(result, IsMotionlessNonPositionalPredicate(pred, t, analyzer, env));
                        if (result == Tri.No) return Tri.No;
                    }
                    return result;
                }
            case Filter f:
                {
                    if (IsRootedStart(f.Primary)) return Tri.No;
                    // .[predicate]: the predicates are top-level predicates of the pattern, assessed against the context type.
                    if (f.Primary is ContextItem)
                    {
                        var r = Tri.Yes;
                        foreach (var pred in f.Predicates) r = And(r, IsMotionlessNonPositionalPredicate(pred, contextType, analyzer, env));
                        return r;
                    }
                    return Tri.Unknown;
                }
            default: return Tri.Unknown;
        }
    }

    /// <summary>A path rooted at a function call or a variable reference (<c>id('x')</c>, <c>$doc//p</c>): the "RootedPath" of the pattern grammar.</summary>
    private static bool IsRootedStart(Expr start) => start is FunctionCall or VarRef || (start is Filter { Primary: FunctionCall or VarRef });

    /// <summary>
    /// The predicate rule of a top-level pattern predicate: non-positional (no call of position, last or function-lookup outside nested predicates, and
    /// a static type that cannot be numeric) and motionless when assessed with context posture striding and the given context item type.
    /// </summary>
    public static Tri IsMotionlessNonPositionalPredicate(Expr predicate, UType contextType, PostureSweepAnalyzer analyzer, Env env)
    {
        var nonPositional = IsNonPositional(predicate, contextType);
        if (nonPositional == Tri.No) return Tri.No;
        return And(nonPositional, IsMotionless(predicate, new Focus(Posture.Striding, contextType), analyzer, env));
    }

    /// <summary>Non-positional (19.8.10): no position/last/function-lookup call outside a nested predicate, and a static type that does not intersect the numeric types (<see cref="Tri.Unknown"/> if the type is not known).</summary>
    public static Tri IsNonPositional(Expr predicate, UType contextType)
    {
        if (PathExprInfo.Any(predicate, e => e is FunctionCall f && (PathExprInfo.IsFnCall(f, "position") || PathExprInfo.IsFnCall(f, "last") || PathExprInfo.IsFnCall(f, "function-lookup")), true))
            return Tri.No;
        var type = PathExprInfo.TypeOf(predicate, contextType, asPredicate: true);
        if (type == UType.Any) return Tri.Unknown;
        return type.Intersects(UType.Numeric) ? Tri.No : Tri.Yes;
    }

    /// <summary>
    /// The expression is motionless when assessed in the focus: no definite violation and sweep motionless. Assessed on a scratch environment so that
    /// the violations of the assessment are not reported (the real walk reports them once).
    /// </summary>
    public static Tri IsMotionless(Expr e, in Focus focus, PostureSweepAnalyzer analyzer, Env env)
    {
        // A pattern predicate is an outermost expression of a pattern: current() in it is climbing, motionless (19.8.9).
        using var scope = analyzer.EnterScope(e, focus, isPattern: true);
        var r = analyzer.Walk(e, focus, Scratch(env));
        if (r.IsUnknown) return Tri.Unknown;
        return r.IsViolation || r.Sweep != Sweep.Motionless ? Tri.No : Tri.Yes;
    }

    /// <summary>A copy of the environment with its own (discarded) violation list.</summary>
    public static Env Scratch(Env env)
    {
        var copy = new Env(env.Cc, new ViolationList(), env.Declaration);
        foreach (var kv in env.Variables) copy.Variables[kv.Key] = kv.Value;
        return copy;
    }

    public static Tri And(Tri a, Tri b) => a == Tri.No || b == Tri.No ? Tri.No : a == Tri.Unknown || b == Tri.Unknown ? Tri.Unknown : Tri.Yes;
}
