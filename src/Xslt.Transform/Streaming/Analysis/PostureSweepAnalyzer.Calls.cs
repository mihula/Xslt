using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// A3: function calls and references (XSLT 3.0 19.8.8.11 to 19.8.8.15, 19.8.9): built-in functions through <see cref="FunctionStreamabilityTable"/>
/// plus the special rules (current, last, position, root, outermost, fold-left, for-each, for-each-pair, current-group, accumulator-before/after),
/// constructor functions, extension functions (Unknown), stylesheet functions (the "unclassified" call rule; A5 plugs the declared categories in
/// through <see cref="ClassifiedCall"/> and the declared types through <see cref="FindStylesheetFunction"/>), dynamic and partial calls, named references.
/// The operand values come from <see cref="Walk"/>; the rules themselves are in the <c>Apply*</c> methods so they can be tested with given operand values.
/// </summary>
internal sealed partial class PostureSweepAnalyzer
{
    private readonly Stack<OutermostScope> _scopes = new();

    /// <summary>A5: the declared parameter and result types of a stylesheet function (null: not known or not a stylesheet function).</summary>
    public Func<QName, int, UserFunctionInfo?>? FindStylesheetFunction { get; set; }

    /// <summary>A5: the call rule of a declared-streamable stylesheet function (19.8.5), or null to fall back to the unclassified rule.</summary>
    public Func<FunctionCall, Focus, Env, IReadOnlyList<PostureSweep>, PostureSweep?>? ClassifiedCall { get; set; }

    /// <summary>
    /// Walks an outermost XPath expression (an instruction attribute, an AVT part, a pattern predicate). It records the expression, its focus and
    /// the call-site facts so that <c>current()</c>, <c>current-group()</c> and <c>accumulator-after()</c> inside it can find them (19.8.9).
    /// </summary>
    public PostureSweep WalkOutermost(Expr e, Focus focus, Env env, bool isPattern = false, CallSiteContext? site = null)
    {
        using var _ = EnterScope(e, focus, isPattern, site);
        return Walk(e, focus, env);
    }

    /// <summary>Makes <paramref name="root"/> the outermost expression until the result is disposed (used by <see cref="WalkOutermost"/> and by tests of single call rules).</summary>
    internal IDisposable EnterScope(Expr root, Focus focus, bool isPattern = false, CallSiteContext? site = null)
    {
        _scopes.Push(new OutermostScope(root, focus, isPattern, site));
        return new ScopeExit(_scopes);
    }

    private sealed class ScopeExit(Stack<OutermostScope> scopes) : IDisposable
    {
        public void Dispose() => scopes.Pop();
    }

    private OutermostScope? Scope => _scopes.Count > 0 ? _scopes.Peek() : null;

    private partial PostureSweep WalkCalls(Expr e, in Focus focus, Env env)
    {
        var f = focus;
        switch (e)
        {
            case FunctionCall c:
                return ApplyFunctionCall(c, c.Args.Select(a => Walk(a, f, env)).ToList(), f, env);
            case DynamicCall d:
                return ApplyDynamicCall(d, Walk(d.Target, f, env), d.Args.Select(a => Walk(a, f, env)).ToList(), f);
            case PartialCall p:
                return ApplyPartialCall(p, p.Args.Where(a => a is not ArgumentPlaceholder).Select(a => Walk(a, f, env)).ToList(), f, env);
            case NamedFunctionRef n:
                return ApplyNamedFunctionRef(n, f, env);
            default:
                return PostureSweep.Unknown;
        }
    }

    // ---- helpers

    private static Operand Op(PostureSweep v, Usage u, UType type, bool higherOrder = false) =>
        new(v, u, type.Intersects(UType.CanHaveChildren), higherOrder);

    private static PostureSweep ContextValue(in Focus focus) => PostureSweep.Of(focus.Posture, Sweep.Motionless);

    /// <summary>The value of <c>/</c> (<c>root(.) treat as document-node()</c>) in a focus: itself for a striding document node, climbing otherwise (19.8.9 root()).</summary>
    private static PostureSweep RootOfContext(in Focus focus)
    {
        if (focus.Posture == Posture.Grounded) return PostureSweep.GroundedMotionless;
        if (focus.Posture == Posture.Striding && focus.ItemType == UType.Document) return new PostureSweep(Posture.Striding, Sweep.Motionless);
        return PostureSweep.Of(focus.Posture == Posture.Roaming ? Posture.Roaming : Posture.Climbing, Sweep.Motionless);
    }

    // ---- function calls

    /// <summary>The rule for a call of a built-in, constructor, extension or stylesheet function, given the posture and sweep of each argument (19.8.8.11, 19.8.9).</summary>
    internal PostureSweep ApplyFunctionCall(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus, Env env)
    {
        var ns = call.Name.Namespace;
        var local = call.Name.Local;
        int n = call.Args.Length;

        if (ns == FunctionStreamabilityTable.Fn && ApplySpecial(call, args, focus, env) is { } special) return special;

        if (FunctionStreamabilityTable.Classify(ns, local, n) == FunctionClass.NotBuiltIn)
            return ApplyStylesheetOrExtension(call, args, focus, env);

        // Built-in or constructor: usage per argument from the table, plus the implicit operand of a short form.
        var operands = new List<Operand>();
        var implicitOp = FunctionStreamabilityTable.ImplicitOperand(ns, local, n);
        int full = implicitOp?.FullArity ?? n;
        var usages = FunctionStreamabilityTable.ArgumentUsages(ns, local, full) ?? [];
        for (int i = 0; i < n; i++)
            operands.Add(Op(args[i], i < usages.Length ? usages[i] : Usage.Absorption, CallSupport.EstimateType(call.Args[i], focus.ItemType)));
        // fn:error() / error(x) / error(x, y) are deliberately NOT given the implicit `.` operand that the spec's Appendix list shows (19.8.9): that list is internally
        // inconsistent (error() "equivalent to error(x, x, x, x, x, .)", error(x) to a 5-argument call, error(x, x) to a 3-argument call; the function has at most three
        // parameters), no test of the suite depends on it, and applying it would reject every short-form error() call in a streaming context (the navigation
        // usage of a striding `.` is free-ranging) with no real streaming problem: the call never reads the context item. A rejection needs a definite rule.
        if (implicitOp is { } imp && !(ns == FunctionStreamabilityTable.Fn && local == "error"))
        {
            var value = imp.Kind == ImplicitArgument.Root ? RootOfContext(focus) : ContextValue(focus);
            var type = imp.Kind == ImplicitArgument.Root ? UType.Document : focus.ItemType;
            operands.Add(Op(value, full - 1 < usages.Length ? usages[full - 1] : Usage.Absorption, type));
        }
        bool atMostOne = ns == FunctionStreamabilityTable.Fn && FunctionStreamabilityTable.ResultAtMostOne.Contains(local);
        return GeneralRules.Apply(operands, atMostOne);
    }

    private PostureSweep? ApplySpecial(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus, Env env)
    {
        int n = call.Args.Length;
        switch (call.Name.Local)
        {
            case "position" when n == 0:
            case "current-grouping-key" when n == 0:
            case "current-merge-group" when n <= 1:
            case "current-merge-key" when n == 0:
                return PostureSweep.GroundedMotionless;

            case "last" when n == 0:
                return focus.Posture is Posture.Striding or Posture.Crawling or Posture.Roaming ? PostureSweep.NotStreamable : PostureSweep.GroundedMotionless;

            case "current" when n == 0:
                return Current(call, focus);

            case "current-group" when n == 0:
                return CurrentGroup(call);

            case "accumulator-before" when n == 1:
                return args[0].IsUnknown ? PostureSweep.Unknown : args[0].IsGrounded && args[0].Sweep == Sweep.Motionless ? PostureSweep.GroundedMotionless : PostureSweep.NotStreamable;

            case "accumulator-after" when n == 1:
                return AccumulatorAfter(call, args[0], focus);

            case "root" when n <= 1:
                return Root(call, args, focus);

            case "outermost" when n == 1:
            {
                var r = GeneralRules.Apply([Op(args[0], Usage.Transmission, CallSupport.EstimateType(call.Args[0], focus.ItemType))]);
                // A crawling argument gives a striding result (outermost nodes are peers).
                return !r.IsUnknown && r.Posture == Posture.Crawling ? PostureSweep.Of(Posture.Striding, r.Sweep) : r;
            }

            case "fold-left" when n == 3:
                return HigherOrderSequence(call, args, focus, [(0, 1)], 2, [Usage.Absorption]);
            case "for-each" when n == 2:
                return HigherOrderSequence(call, args, focus, [(0, 0)], 1, []);
            case "for-each-pair" when n == 3:
                return HigherOrderSequence(call, args, focus, [(0, 0), (1, 1)], 2, []);
        }
        return null;
    }

    private PostureSweep Current(FunctionCall call, Focus focus)
    {
        var scope = Scope;
        if (scope is { IsPattern: true }) return new PostureSweep(Posture.Climbing, Sweep.Motionless);
        if (scope == null) return focus.Posture == Posture.Grounded ? PostureSweep.GroundedMotionless : PostureSweep.Unknown;
        if (scope.Focus.Posture == Posture.Grounded) return PostureSweep.GroundedMotionless;
        var higher = CallSupport.HigherOrderOnPath(scope.Root, call);
        if (higher == null) return PostureSweep.Unknown;
        return higher == true ? new PostureSweep(Posture.Climbing, Sweep.Motionless) : PostureSweep.Of(focus.Posture, Sweep.Motionless);
    }

    private PostureSweep CurrentGroup(FunctionCall call)
    {
        var scope = Scope;
        if (scope?.Site is not { Select: { } select } site) return PostureSweep.Unknown;
        if (!site.GroupBodyDirect) return PostureSweep.NotStreamable;
        if (CallSupport.HigherOrderOnPath(scope.Root, call) == true) return PostureSweep.NotStreamable;
        return select;
    }

    private PostureSweep AccumulatorAfter(FunctionCall call, PostureSweep name, Focus focus)
    {
        if (name.IsUnknown) return PostureSweep.Unknown;
        if (!name.IsStreamable || name.Sweep != Sweep.Motionless) return PostureSweep.NotStreamable;
        if (focus.Posture == Posture.Grounded) return PostureSweep.GroundedMotionless;
        if (!focus.ItemType.Intersects(UType.CanHaveChildren)) return PostureSweep.GroundedMotionless;
        var scope = Scope;
        if (scope?.Site?.AccumulatorAfter is not { } pos) return PostureSweep.Unknown;
        if (pos.Rule == AccumulatorRulePhase.Start) return PostureSweep.NotStreamable;
        if (pos.Rule == AccumulatorRulePhase.End) return PostureSweep.GroundedMotionless;
        if (!pos.InSequenceConstructor || !pos.SameFocusContainer) return PostureSweep.NotStreamable;
        if (CallSupport.HigherOrderOnPath(scope.Root, call) == true) return PostureSweep.NotStreamable;
        // No earlier sibling has consumed the subtree: reading the accumulator value after it consumes it.
        return pos.PrecedingSiblingConsuming ? PostureSweep.GroundedMotionless : PostureSweep.GroundedConsuming;
    }

    private PostureSweep Root(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus)
    {
        PostureSweep x;
        UType type;
        if (call.Args.Length == 0) { x = ContextValue(focus); type = focus.ItemType; }
        else { x = args[0]; type = CallSupport.EstimateType(call.Args[0], focus.ItemType); }
        if (x.IsUnknown) return PostureSweep.Unknown;
        if (x.IsViolation) return PostureSweep.NotStreamable;
        if (x.IsGrounded) return x;
        // root(X) is X for a striding document node, otherwise head(X/ancestor-or-self::node()): climbing.
        if (type == UType.Document && x.Posture == Posture.Striding) return x;
        return PostureSweep.Of(Posture.Climbing, x.Sweep);
    }

    /// <summary>
    /// fold-left, for-each and for-each-pair: the sequence operands have the type-determined usage of the matching parameter of the function
    /// operand (an atomic type gives absorption, item()* navigation). Without a known signature the call is Unknown unless the sequences are grounded.
    /// </summary>
    private PostureSweep HigherOrderSequence(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus, (int Arg, int Param)[] sequences, int functionArg, Usage[] others)
    {
        var operands = new List<Operand>();
        var seqArgs = sequences.Select(s => s.Arg).ToHashSet();
        for (int i = 0; i < call.Args.Length; i++)
        {
            var type = CallSupport.EstimateType(call.Args[i], focus.ItemType);
            if (i == functionArg) { operands.Add(Op(args[i], Usage.Inspection, type)); continue; }
            if (!seqArgs.Contains(i)) { operands.Add(Op(args[i], Usage.Absorption, type)); continue; }
            var usage = ParameterUsage(call.Args[functionArg], sequences.First(s => s.Arg == i).Param);
            if (usage == null)
            {
                if (args[i].IsGrounded) usage = Usage.Absorption; // grounded: the usage is irrelevant
                else if (!args[i].IsUnknown) return PostureSweep.Unknown;
                else usage = Usage.Absorption;
            }
            operands.Add(Op(args[i], usage.Value, type));
        }
        return GeneralRules.Apply(operands);
    }

    /// <summary>The usage a function operand determines for its parameter number <paramref name="index"/>, from its declared type; null when the signature is not known.</summary>
    private Usage? ParameterUsage(Expr function, int index)
    {
        switch (function)
        {
            case InlineFunction f: return index < f.Params.Length ? CallSupport.UsageFromType(f.Params[index].Type) : null;
            case NamedFunctionRef r when FindStylesheetFunction?.Invoke(r.Name, r.Arity) is { } info && index < info.ParameterTypes.Length:
                return CallSupport.UsageFromType(info.ParameterTypes[index]);
            default: return null;
        }
    }

    private PostureSweep ApplyStylesheetOrExtension(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus, Env env)
    {
        int n = call.Args.Length;
        var info = FindStylesheetFunction?.Invoke(call.Name, n);
        if (info == null && !env.Cc.UserFunctions.ContainsKey((call.Name, n))) return ApplyExtension(call, args, focus, env); // extension function: implementation-defined
        if (n == 0) return PostureSweep.GroundedMotionless;
        if (ClassifiedCall?.Invoke(call, focus, env, args) is { } classified) return classified;

        // Unclassified: general rules with the usage determined by the declared parameter types.
        var operands = new List<Operand>();
        for (int i = 0; i < n; i++)
        {
            var type = CallSupport.EstimateType(call.Args[i], focus.ItemType);
            if (info == null || i >= info.ParameterTypes.Length)
            {
                if (!args[i].IsGrounded) return PostureSweep.Unknown; // declared types not available
                operands.Add(Op(args[i], Usage.Absorption, type));
            }
            else operands.Add(Op(args[i], CallSupport.UsageFromType(info.ParameterTypes[i]), type));
        }
        return GeneralRules.Apply(operands);
    }

    /// <summary>
    /// A call of a host extension function (EX5). Anything not declared <see cref="Xslt.XPath.Extensions.ExtensionStreamability.Motionless"/> is Unknown (accepted by
    /// the analysis, never executed streamed). A motionless function absorbs every argument (the call conversion atomizes) and gives a grounded, motionless
    /// result; one that reads the focus (declares an ExtensionContext) is only classified over a grounded focus.
    /// </summary>
    private PostureSweep ApplyExtension(FunctionCall call, IReadOnlyList<PostureSweep> args, Focus focus, Env env)
    {
        var set = env.Cc.Options.ExtensionFunctions;
        if (set == null || !set.TryGetDescriptor(call.Name, call.Args.Length, out var d) || d.Streamability != Xslt.XPath.Extensions.ExtensionStreamability.Motionless)
            return PostureSweep.Unknown;
        if (d.UsesContext && focus.Posture != Posture.Grounded) return PostureSweep.Unknown;
        var operands = new List<Operand>();
        for (int i = 0; i < call.Args.Length; i++)
            operands.Add(Op(args[i], Usage.Absorption, CallSupport.EstimateType(call.Args[i], focus.ItemType)));
        return call.Args.Length == 0 ? PostureSweep.GroundedMotionless : GeneralRules.Apply(operands);
    }

    // ---- dynamic calls, partial applications, named references

    /// <summary>
    /// A dynamic call (19.8.8.14): the function operand is inspected; the arguments have the usage the function's declared parameter types determine.
    /// Only an inline function operand has a known signature here; for any other target a non-grounded argument makes the call Unknown (the variable's
    /// declared type is not tracked), a grounded argument is accepted.
    /// </summary>
    internal PostureSweep ApplyDynamicCall(DynamicCall call, PostureSweep target, IReadOnlyList<PostureSweep> args, Focus focus)
    {
        var operands = new List<Operand> { Op(target, Usage.Inspection, UType.Function) };
        for (int i = 0; i < call.Args.Length; i++)
        {
            var type = CallSupport.EstimateType(call.Args[i], focus.ItemType);
            var usage = call.Target is InlineFunction f && f.Params.Length == call.Args.Length ? CallSupport.UsageFromType(f.Params[i].Type) : (Usage?)null;
            if (usage == null)
            {
                if (!args[i].IsGrounded && !args[i].IsUnknown) return PostureSweep.Unknown;
                usage = Usage.Absorption;
            }
            operands.Add(Op(args[i], usage.Value, type));
        }
        return GeneralRules.Apply(operands);
    }

    /// <summary>
    /// A partial function application (19.8.8.15): a focus-dependent function with a non-grounded context posture is roaming; otherwise the general
    /// rules over the supplied arguments. Type-determined usages of built-in signatures are not tracked: a non-grounded supplied argument is Unknown
    /// unless the stylesheet-function hook decides.
    /// </summary>
    internal PostureSweep ApplyPartialCall(PartialCall call, IReadOnlyList<PostureSweep> supplied, Focus focus, Env env)
    {
        if (call.Target is NamedFunctionRef nf)
        {
            if (FunctionStreamabilityTable.IsFocusDependent(nf.Name.Namespace, nf.Name.Local, nf.Arity) && focus.Posture != Posture.Grounded)
                return PostureSweep.NotStreamable;
            if (nf.Name.Namespace != FunctionStreamabilityTable.Fn && FindUserOrNull(nf.Name, nf.Arity, env) == null && !IsKnownBuiltIn(nf)) return PostureSweep.Unknown;
        }
        var operands = new List<Operand>();
        int k = 0;
        for (int i = 0; i < call.Args.Length; i++)
        {
            if (call.Args[i] is ArgumentPlaceholder) continue;
            var v = supplied[k++];
            if (!v.IsGrounded && !v.IsUnknown) return PostureSweep.Unknown;
            operands.Add(Op(v, Usage.Absorption, CallSupport.EstimateType(call.Args[i], focus.ItemType)));
        }
        return GeneralRules.Apply(operands);
    }

    private static bool IsKnownBuiltIn(NamedFunctionRef nf) =>
        FunctionStreamabilityTable.Classify(nf.Name.Namespace, nf.Name.Local, nf.Arity) != FunctionClass.NotBuiltIn;

    private UserFunctionInfo? FindUserOrNull(QName name, int arity, Env env) =>
        FindStylesheetFunction?.Invoke(name, arity) ?? (env.Cc.UserFunctions.ContainsKey((name, arity)) ? new UserFunctionInfo([], null) : null);

    /// <summary>A named function reference (19.8.8.13): roaming for a focus-dependent function when the context posture is not grounded; extension functions are Unknown; otherwise grounded and motionless.</summary>
    internal PostureSweep ApplyNamedFunctionRef(NamedFunctionRef r, Focus focus, Env env)
    {
        var ns = r.Name.Namespace;
        if (FunctionStreamabilityTable.Classify(ns, r.Name.Local, r.Arity) == FunctionClass.NotBuiltIn)
            return FindUserOrNull(r.Name, r.Arity, env) != null ? PostureSweep.GroundedMotionless : PostureSweep.Unknown;
        if (FunctionStreamabilityTable.IsFocusDependent(ns, r.Name.Local, r.Arity) && focus.Posture != Posture.Grounded) return PostureSweep.NotStreamable;
        return PostureSweep.GroundedMotionless;
    }
}
