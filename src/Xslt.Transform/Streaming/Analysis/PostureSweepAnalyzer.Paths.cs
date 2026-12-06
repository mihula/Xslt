using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Streaming.Analysis;

// Path, Filter, SimpleMap, axis steps and predicates (XSLT 3.0 19.8.8.7 to 19.8.8.10; docs/streaming-analysis.md 1.4).
// A violation is reported where its rule fails (sx-Path, sx-AxisStep, sx-Filter); a result that is only a consequence of an operand that already
// failed is returned without a second report. Anything undecidable (an Unknown operand, an unknown type) is Unknown.
internal sealed partial class PostureSweepAnalyzer
{
    private partial PostureSweep WalkPaths(Expr e, in Focus focus, Env env) => e switch
    {
        Path p => WalkPath(p, focus, env),
        Filter f => WalkFilter(f, focus, env),
        SimpleMap m => WalkSimpleMap(m, focus, env),
        _ => PostureSweep.Unknown,
    };

    private static void Fail(Env env, string rule, string message) => env.Violations.Add(rule, message, env.Declaration);

    // ---- A ! B (19.8.8.7 note: the posture of B assessed with the context posture and type of A; the sweep is the wider)

    private PostureSweep WalkSimpleMap(SimpleMap m, in Focus focus, Env env)
    {
        var left = Walk(m.Left, focus, env);
        if (left.IsUnknown) return PostureSweep.Unknown;
        if (left.IsViolation) return PostureSweep.NotStreamable;
        var leftType = PathExprInfo.TypeOf(m.Left, focus.ItemType);
        var right = Walk(m.Right, new Focus(left.Posture, leftType), env);
        if (right.IsUnknown) return PostureSweep.Unknown;
        if (right.IsViolation) return PostureSweep.NotStreamable;
        // The right operand is higher-order (19.3): it is evaluated once per item of the left. With a grounded left no item of the left is a streamed node, so a
        // right operand that still returns streamed nodes (a reference to a streaming parameter, as in `(1 to 5) ! $n`) returns the same streamed node for every
        // item, which is no peer sequence in document order: 19.8.8.7 gives it the posture of the right operand, but the stream cannot deliver it more than once
        // (su-shallow-descent-903). A grounded left that is a single item would be fine, but the cardinality is not known statically.
        if (left.IsGrounded && !right.IsGrounded)
        {
            Fail(env, "sx-MapExpr", $"the right operand of '!' returns streamed nodes ({right}) independently of its grounded left operand, so it is evaluated more than once");
            return PostureSweep.NotStreamable;
        }
        return PostureSweep.Of(right.Posture, SweepOps.Max(left.Sweep, right.Sweep));
    }

    // ---- filter B[P] (19.8.8.10)

    private PostureSweep WalkFilter(Filter f, in Focus focus, Env env)
    {
        var b = Walk(f.Primary, focus, env);
        if (b.IsUnknown) return PostureSweep.Unknown;
        if (b.IsViolation) return PostureSweep.NotStreamable;
        var baseType = PathExprInfo.TypeOf(f.Primary, focus.ItemType);
        var posture = b.Posture;
        var unknown = false;
        foreach (var pred in f.Predicates)
        {
            if (posture == Posture.Grounded) continue; // a grounded base carries no streaming restriction
            // Rule 1: a crawling base with a numeric predicate that does not depend on the focus: striding, the sweep of the base.
            if (posture == Posture.Crawling && PathExprInfo.TypeOf(pred, baseType, asPredicate: true).IsNumericOnly()
                && !PathExprInfo.Any(pred, PathExprInfo.IsFocusDependent, true))
            {
                posture = Posture.Striding;
                continue;
            }
            // Rule 2: a motionless predicate (assessed with the posture of the base as context posture): the posture and sweep of the base.
            var r = Walk(pred, new Focus(posture, baseType), env);
            if (r.IsUnknown) { unknown = true; continue; }
            if (r.IsViolation) return PostureSweep.NotStreamable; // reported inside the predicate
            if (r.Sweep != Sweep.Motionless)
            {
                // Rule 3: roaming, free-ranging.
                Fail(env, "sx-Filter", $"the predicate of a filter expression is not motionless (sweep {r.Sweep.ToString().ToLowerInvariant()}) with a {posture.ToString().ToLowerInvariant()} base");
                return PostureSweep.NotStreamable;
            }
        }
        return unknown ? PostureSweep.Unknown : PostureSweep.Of(posture, b.Sweep);
    }

    // ---- path A/B (19.8.8.8)

    private PostureSweep WalkPath(Path p, in Focus focus, Env env)
    {
        p = CollapseDescendantSteps(p, focus);
        Posture posture;
        var sweep = Sweep.Motionless;
        UType type;
        var rootDropped = false;

        if (p.Start != null)
        {
            // The context item expression is the context posture, motionless (the same as the rule for the other expressions; kept here so that a path starting with "." does not depend on it).
            var start = p.Start is ContextItem ? PostureSweep.Of(focus.Posture, Sweep.Motionless) : Walk(p.Start, focus, env);
            if (start.IsUnknown) return PostureSweep.Unknown;
            if (start.IsViolation) return PostureSweep.NotStreamable;
            posture = start.Posture;
            sweep = start.Sweep;
            type = PathExprInfo.TypeOf(p.Start, focus.ItemType);
        }
        else if (p.Rooted)
        {
            // A leading "/" is (root(self::node()) treat as document-node())/ ; root(X) is X when X is statically a document node in striding
            // posture, otherwise head(X/ancestor-or-self::node()), which is climbing from every non-grounded context.
            type = UType.Document;
            if (focus.Posture == Posture.Grounded) posture = Posture.Grounded;
            else if (focus.Posture == Posture.Roaming)
            {
                Fail(env, "sx-Path", "a leading / in a context whose posture is roaming");
                return PostureSweep.NotStreamable;
            }
            else if (focus.ItemType == UType.Document && focus.Posture == Posture.Striding) { posture = Posture.Striding; rootDropped = true; }
            else posture = Posture.Climbing;
        }
        else
        {
            posture = focus.Posture;
            type = focus.ItemType;
        }

        for (var i = 0; i < p.Steps.Length; i++)
        {
            var step = p.Steps[i];
            PostureSweep r;
            UType stepType;
            string? failure = null;

            if (step.AxisStep is { } axisStep)
            {
                r = WalkAxisStep(axisStep, posture, type, env, out stepType, out failure);
                if (r.IsUnknown) return PostureSweep.Unknown;
                if (r.IsViolation)
                {
                    if (failure == null) return PostureSweep.NotStreamable; // a predicate failed and was reported there
                    // Scanning expression: a roaming provisional posture of a path A/B (so B is not the first step) that is a motionless pattern is
                    // crawling (striding if no element can be selected), the sweep consuming.
                    var scanning = i >= 1 ? IsScanningPrefix(p, i + 1, rootDropped, focus.ItemType, env) : Tri.No;
                    if (scanning == Tri.Unknown) return PostureSweep.Unknown;
                    if (scanning == Tri.No)
                    {
                        Fail(env, "sx-AxisStep", failure);
                        return PostureSweep.NotStreamable;
                    }
                    r = PostureSweep.Of(stepType.Intersects(UType.Element) ? Posture.Crawling : Posture.Striding, Sweep.Consuming);
                }
            }
            else
            {
                var expr = step.Expression!;
                r = Walk(expr, new Focus(posture, type), env);
                if (r.IsUnknown) return PostureSweep.Unknown;
                if (r.IsViolation) return PostureSweep.NotStreamable;
                stepType = PathExprInfo.TypeOf(expr, type);
            }

            posture = r.Posture;
            sweep = SweepOps.Max(sweep, r.Sweep);
            type = stepType;
        }
        return PostureSweep.Of(posture, sweep);
    }

    /// <summary>
    /// <c>a//b</c> is <c>a/descendant-or-self::node()/child::b</c>; when b has no positional predicate that is <c>a/descendant::b</c>, which is what the
    /// streaming test suites assume (<c>ITEM[1]//text()</c> is crawling, not a roaming child step on a crawling context, and the note in 19.8.8.8 itself
    /// proposes the rewrite of <c>.//section/head</c> as <c>descendant::section/head</c>). Done for every path, so that the posture of the first step
    /// after <c>//</c> does not depend on the scanning-expression test.
    /// </summary>
    private static Path CollapseDescendantSteps(Path p, in Focus focus)
    {
        var steps = p.Steps;
        List<PathStep>? result = null;
        for (int i = 0; i < steps.Length; i++)
        {
            if (i + 1 < steps.Length && steps[i].AxisStep is { Axis: Axis.DescendantOrSelf, Test.Kind: NodeTestKind.AnyNode, Predicates.Length: 0 }
                && steps[i + 1].AxisStep is { Axis: Axis.Child } child && child.Predicates.All(pr => PatternShape.IsNonPositional(pr, UType.Any) != Tri.No))
            {
                result ??= steps[..i].ToList();
                result.Add(new PathStep(child with { Axis = Axis.Descendant }, null));
                i++;
                continue;
            }
            result?.Add(steps[i]);
        }
        return result == null ? p : p with { Steps = result.ToArray() };
    }

    /// <summary>Is the first <paramref name="count"/> steps of the path a scanning expression: a relative path that is syntactically a motionless pattern (19.8.8.8)?</summary>
    private Tri IsScanningPrefix(Path p, int count, bool rootDropped, UType contextType, Env env)
    {
        // A leading "." is the context item itself: .//a/b is treated like self::node()//a/b (the suite's streamable-037/039 and the streaming tests use .//a/b
        // as guaranteed-streamable, although the note in 19.8.8.8 calls it "not a scanning expression").
        // a path that starts at the streaming parameter of a declared-streamable function ($n//x in a deep-descent function, W3C function-5016)
        // is a scanning expression too: its steps are what the pattern rule looks at.
        if (p.Start != null && p.Start is not ContextItem && !(p.Start is VarRef sv && env.Variables.ContainsKey(sv.Name))) return Tri.No;
        if (p.Rooted && !rootDropped) return Tri.No;
        return PatternShape.IsMotionlessPattern(new Path(null, p.Rooted, p.Steps[..count]), this, env, contextType);
    }

    // ---- axis step (19.8.8.9): the rules 1 to 6 of docs/streaming-analysis.md 1.4

    /// <summary>
    /// The posture and sweep of an axis step in a context of the given posture and type. <paramref name="failure"/> is the message of a definite
    /// violation of the step itself (not reported here: the path may turn it into a scanning expression), null when the step is accepted, unknown, or
    /// failed because of a predicate whose violation was already reported.
    /// </summary>
    private PostureSweep WalkAxisStep(Step step, Posture contextPosture, UType contextType, Env env, out UType stepType, out string? failure)
    {
        failure = null;
        var localType = AxisPostures.StepType(step.Axis, step.Test, contextType);
        stepType = localType;
        // 1. grounded context
        if (contextPosture == Posture.Grounded) return PostureSweep.GroundedMotionless;
        // 2. roaming context
        if (contextPosture == Posture.Roaming) { failure = "an axis step in a context whose posture is roaming"; return PostureSweep.NotStreamable; }
        // 3. the step can never select anything
        if (stepType == UType.None) return PostureSweep.GroundedMotionless;

        var selectsElements = stepType.Intersects(UType.Element);
        var table = AxisPostures.Lookup(contextPosture, step.Axis, selectsElements);

        // 4. a numeric predicate that does not depend on the focus on descendant steps from a striding context: striding, consuming
        if (contextPosture == Posture.Striding && step.Axis is Axis.Descendant or Axis.DescendantOrSelf
            && step.Predicates.Any(pred => PathExprInfo.TypeOf(pred, localType, asPredicate: true).IsNumericOnly() && !PathExprInfo.Any(pred, PathExprInfo.IsFocusDependent, true)))
            return PostureSweep.Of(Posture.Striding, Sweep.Consuming);

        if (table.IsViolation)
        {
            failure = $"the {AxisName(step.Axis)} axis cannot be streamed from a {contextPosture.ToString().ToLowerInvariant()} context";
            return table;
        }

        // 5. a predicate that is not motionless (assessed in the focus of the step)
        var unknown = false;
        foreach (var pred in step.Predicates)
        {
            var r = Walk(pred, new Focus(table.Posture, stepType), env);
            if (r.IsUnknown) { unknown = true; continue; }
            if (r.IsViolation) return PostureSweep.NotStreamable; // reported inside the predicate
            if (r.Sweep != Sweep.Motionless)
            {
                failure = $"a predicate of the {AxisName(step.Axis)} step is not motionless (sweep {r.Sweep.ToString().ToLowerInvariant()})";
                return PostureSweep.NotStreamable;
            }
        }
        if (unknown) return PostureSweep.Unknown;

        // 6. the table
        return table;
    }

    private static string AxisName(Axis a) => a switch
    {
        Axis.DescendantOrSelf => "descendant-or-self",
        Axis.AncestorOrSelf => "ancestor-or-self",
        Axis.FollowingSibling => "following-sibling",
        Axis.PrecedingSibling => "preceding-sibling",
        _ => a.ToString().ToLowerInvariant(),
    };
}
