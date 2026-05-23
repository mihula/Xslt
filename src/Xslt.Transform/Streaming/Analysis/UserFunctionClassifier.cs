using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.User;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>The streamability category of a stylesheet function (XSLT 3.0 10.3.2, 19.8.5). Implementation-defined categories count as unclassified.</summary>
internal enum FunctionCategory { Unclassified, Absorbing, Inspection, Filter, ShallowDescent, DeepDescent, Ascent }

/// <summary>
/// A5: the rules of stylesheet function streamability (XSLT 3.0 19.8.5; docs/streaming-analysis.md 1.7): what a category promises about the
/// body (<see cref="BodyViolation"/>), how a reference to the streaming parameter is analysed (<see cref="ParameterValue"/>), the signature rule
/// (<see cref="SignatureViolation"/>) and the call rule (<see cref="ApplyCall"/>). Pure functions over posture/sweep values, so they can be tested
/// without a stylesheet; <see cref="Install"/> plugs them into the expression walker (the hooks of A3).
/// </summary>
internal static class UserFunctionClassifier
{
    public static FunctionCategory Parse(string? streamability) => streamability?.Trim() switch
    {
        "absorbing" => FunctionCategory.Absorbing,
        "inspection" => FunctionCategory.Inspection,
        "filter" => FunctionCategory.Filter,
        "shallow-descent" => FunctionCategory.ShallowDescent,
        "deep-descent" => FunctionCategory.DeepDescent,
        "ascent" => FunctionCategory.Ascent,
        _ => FunctionCategory.Unclassified,
    };

    public static string RuleName(FunctionCategory c) => c switch
    {
        FunctionCategory.Absorbing => "su-absorbing",
        FunctionCategory.Inspection => "su-inspection",
        FunctionCategory.Filter => "su-filter",
        FunctionCategory.ShallowDescent => "su-shallow-descent",
        FunctionCategory.DeepDescent => "su-deep-descent",
        FunctionCategory.Ascent => "su-ascent",
        _ => "su-unclassified",
    };

    public static FunctionCategory CategoryOf(UserFunction f) => Parse(f.Streamability);

    // ---- installation of the hooks

    /// <summary>Gives the analyzer the declared signatures and the call rules of the stylesheet functions of <paramref name="cc"/>.</summary>
    public static void Install(CompileContext cc, PostureSweepAnalyzer analyzer)
    {
        analyzer.FindStylesheetFunction = (name, arity) =>
            cc.UserFunctions.TryGetValue((name, arity), out var slot) && slot.Winner is { } f
                ? new UserFunctionInfo(f.ParameterTypes.Select(t => t?.Parsed).ToArray(), f.ResultType?.Parsed)
                : null;
        analyzer.ClassifiedCall = (call, focus, env, args) =>
        {
            if (!cc.UserFunctions.TryGetValue((call.Name, call.Args.Length), out var slot) || slot.Winner is not { } f) return null;
            var cat = CategoryOf(f);
            if (cat == FunctionCategory.Unclassified) return null;
            var types = f.ParameterTypes.Select(t => t?.Parsed).ToArray();
            var a0 = StaticTypes.Infer(call.Args[0], focus.ItemType, env);
            var result = ApplyCall(cat, args, types, call.Args.Select(e => CallSupport.EstimateType(e, focus.ItemType)).ToArray(), a0);
            if (result.IsViolation)
                env.Violations.Add(RuleName(cat), $"the call of {call.Name.Local}#{call.Args.Length}() violates the {FormatCategory(cat)} call rule (arguments {string.Join(", ", args)})", env.Declaration);
            return result;
        };
    }

    private static string FormatCategory(FunctionCategory c) => RuleName(c)["su-".Length..];

    // ---- signature rule and parameter binding

    /// <summary>True when the declared type allows at most one item and every item is a node (the signature rule of all categories but absorbing).</summary>
    public static bool IsSingleNode(SequenceType? t) =>
        t is { IsAnyItem: false, IsEmptySequence: false, AtomicType: null, Function: null, Map: null, Array: null, KindTest: not null } && t.Occurrence is ' ' or '?';

    /// <summary>The reason a declared-streamable function violates the signature rule, or null.</summary>
    public static string? SignatureViolation(FunctionCategory cat, SequenceType?[] parameterTypes)
    {
        if (cat == FunctionCategory.Unclassified) return null;
        if (parameterTypes.Length == 0) return "a function with a streamability category needs a parameter";
        if (cat != FunctionCategory.Absorbing && !IsSingleNode(parameterTypes[0]))
            return "the first parameter of a function with this category must be declared as a single node";
        return null;
    }

    /// <summary>The posture and sweep of a reference to the streaming parameter inside the body (1.7).</summary>
    public static PostureSweep ParameterValue(FunctionCategory cat, SequenceType? firstParameterType) => cat switch
    {
        FunctionCategory.Absorbing => PostureSweep.Of(Posture.Striding, firstParameterType is { Occurrence: '*' or '+' } || firstParameterType == null ? Sweep.Consuming : Sweep.Motionless),
        FunctionCategory.Ascent => PostureSweep.Of(Posture.Climbing, Sweep.Motionless),
        FunctionCategory.Unclassified => PostureSweep.GroundedMotionless,
        _ => PostureSweep.Of(Posture.Striding, Sweep.Motionless),
    };

    // ---- body rule

    /// <summary>
    /// The posture and sweep of a value converted to a declared type (19.4: type-adjusted): a streamed value that is atomized (atomic declared
    /// type) or inspected (function, map, array) becomes grounded with the adjusted sweep; a value that keeps its nodes is unchanged. The static
    /// type of the value is not tracked, so absorption is taken as inspection (the lenient reading: an attribute or text node has no subtree).
    /// </summary>
    public static PostureSweep TypeAdjust(PostureSweep v, SequenceType? declared)
    {
        if (v.IsUnknown || v.IsGrounded || v.IsViolation) return v;
        var usage = CallSupport.UsageFromType(declared);
        if (usage == Usage.Navigation) return v;
        return GeneralRules.Apply([new Operand(v, usage, MayHaveChildren: false)]);
    }

    /// <summary>The reason a body (already type-adjusted) does not keep the promise of its category, or null (also when the value is unknown).</summary>
    public static string? BodyViolation(FunctionCategory cat, PostureSweep body)
    {
        if (body.IsUnknown) return null;
        var (p, s) = (body.Posture, body.Sweep);
        switch (cat)
        {
            case FunctionCategory.Absorbing:
                return p != Posture.Grounded || s == Sweep.Freeranging ? "the body of an absorbing function must be grounded with a motionless or consuming sweep" : null;
            case FunctionCategory.Inspection:
                return p != Posture.Grounded || s != Sweep.Motionless ? "the body of an inspection function must be grounded and motionless" : null;
            case FunctionCategory.Filter:
                return p != Posture.Striding || s != Sweep.Motionless ? "the body of a filter function must be striding and motionless" : null;
            case FunctionCategory.ShallowDescent:
                return p != Posture.Striding || s == Sweep.Freeranging ? "the body of a shallow-descent function must be striding with a motionless or consuming sweep" : null;
            case FunctionCategory.DeepDescent:
                return p != Posture.Crawling || s == Sweep.Freeranging ? "the body of a deep-descent function must be crawling with a motionless or consuming sweep" : null;
            case FunctionCategory.Ascent:
                return p is not (Posture.Climbing or Posture.Grounded) || s != Sweep.Motionless ? "the body of an ascent function must be climbing or grounded and motionless" : null;
            default: return null;
        }
    }

    // ---- call rule

    /// <summary>
    /// The posture and sweep of a call of a function with category <paramref name="cat"/> (at least one argument). <paramref name="args"/> are the
    /// values of the arguments, <paramref name="parameterTypes"/> the declared parameter types (null entries: no <c>as</c>), <paramref name="argTypes"/>
    /// the static types of the arguments (for the absorption-to-inspection adjustment) and <paramref name="firstArgumentType"/> the static type A of
    /// the first argument. A failure is <see cref="PostureSweep.NotStreamable"/>.
    /// </summary>
    public static PostureSweep ApplyCall(FunctionCategory cat, IReadOnlyList<PostureSweep> args, SequenceType?[] parameterTypes, UType[] argTypes, UType firstArgumentType)
    {
        if (cat == FunctionCategory.Unclassified || args.Count == 0) return PostureSweep.GroundedMotionless;
        var first = args[0];
        List<Operand> Others() =>
            Enumerable.Range(1, args.Count - 1).Select(i => new Operand(args[i], i < parameterTypes.Length ? CallSupport.UsageFromType(parameterTypes[i]) : Usage.Absorption,
                argTypes[i].Intersects(UType.CanHaveChildren))).ToList();
        PostureSweep General(Usage firstUsage)
        {
            var ops = new List<Operand> { new(first, firstUsage, argTypes[0].Intersects(UType.CanHaveChildren)) };
            ops.AddRange(Others());
            return GeneralRules.Apply(ops);
        }

        switch (cat)
        {
            case FunctionCategory.Absorbing:
                if (!first.IsUnknown && first.Posture == Posture.Crawling) return PostureSweep.NotStreamable;
                return General(Usage.Absorption);
            case FunctionCategory.Inspection:
                return General(Usage.Inspection);
            case FunctionCategory.Filter:
                return General(Usage.Transmission);
            case FunctionCategory.Ascent:
            {
                var r = General(Usage.Inspection);
                if (r.IsUnknown) return r;
                if (r.IsViolation || r.Sweep != Sweep.Motionless) return PostureSweep.NotStreamable;
                return first.IsGrounded && r.Posture == Posture.Grounded && args.All(a => a.IsGrounded) ? PostureSweep.GroundedMotionless : PostureSweep.Of(Posture.Climbing, Sweep.Motionless);
            }
            default: return Descent(cat, args, parameterTypes, argTypes, firstArgumentType);
        }
    }

    private static PostureSweep Descent(FunctionCategory cat, IReadOnlyList<PostureSweep> args, SequenceType?[] parameterTypes, UType[] argTypes, UType a)
    {
        var first = args[0];
        if (first.IsUnknown || args.Any(x => x.IsUnknown)) return PostureSweep.Unknown;
        var t0 = parameterTypes.Length > 0 ? parameterTypes[0] : null;
        // (P0, S0): the first argument adjusted to the declared parameter type.
        var p0s0 = TypeAdjust(first, t0);
        if (p0s0.IsUnknown) return p0s0;
        if (p0s0.Posture is not (Posture.Striding or Posture.Grounded) || p0s0.IsViolation) return PostureSweep.NotStreamable;
        // (P1, S1): the other arguments by the general rules.
        var others = Enumerable.Range(1, args.Count - 1).Select(i => new Operand(args[i], i < parameterTypes.Length ? CallSupport.UsageFromType(parameterTypes[i]) : Usage.Absorption,
            argTypes[i].Intersects(UType.CanHaveChildren))).ToList();
        var p1s1 = GeneralRules.Apply(others);
        if (p1s1.IsUnknown) return p1s1;
        if (p1s1.Posture != Posture.Grounded || p1s1.IsViolation) return PostureSweep.NotStreamable;
        if (p0s0.Sweep == Sweep.Consuming && p1s1.Sweep == Sweep.Consuming) return PostureSweep.NotStreamable;
        var wider = SweepOps.Max(p0s0.Sweep, p1s1.Sweep);
        if (p0s0.Posture == Posture.Grounded) return PostureSweep.Of(Posture.Grounded, wider);
        var resultPosture = cat == FunctionCategory.DeepDescent ? Posture.Crawling : p0s0.Posture;
        bool noChildren = !(UTypeOfDeclared(t0).Intersects(UType.CanHaveChildren)) || !a.Intersects(UType.CanHaveChildren);
        return PostureSweep.Of(resultPosture, noChildren ? p0s0.Sweep : Sweep.Consuming);
    }

    private static UType UTypeOfDeclared(SequenceType? t) => t == null ? UType.Any : CallSupport.UTypeOf(t);
}
