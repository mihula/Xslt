using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>Immutable linked variable scope; extending it is a single small allocation.</summary>
internal class VarScope(QName name, ISequence value, VarScope? parent)
{
    public readonly QName Name = name;
    public readonly ISequence Value = value;
    public readonly VarScope? Parent = parent;
}
/// <summary>
/// The bottom of a variable chain whose bindings were copied into a dictionary (<see cref="DynamicContext.IndexVariables"/>): a lookup that reaches it asks the
/// dictionary instead of walking on. Used for the global variables of a stylesheet with many of them; a chain without it behaves exactly as before.
/// </summary>
internal sealed class IndexedVarScope(Dictionary<QName, ISequence> index) : VarScope(Marker, Seq.Empty, null)
{
    private static readonly QName Marker = new("urn:xslt:internal", "indexed-variable-scope");
    public readonly Dictionary<QName, ISequence> Index = index;
}

/// <summary>
/// Dynamic evaluation context. The focus (item/position/size) is mutated and restored by the evaluator
/// to avoid per-item allocations, so one instance must not be used from several threads concurrently.
/// Variable bindings are an immutable linked list.
/// </summary>
public sealed class DynamicContext
{
    /// <summary>The URI of the Unicode codepoint collation.</summary>
    public const string CodepointCollation = "http://www.w3.org/2005/xpath-functions/collation/codepoint";

    // PERF2: a context is copied for every template application, so its fields are kept small: "now" as ticks plus offset in minutes (0 ticks: not fixed yet) instead of a
    // DateTimeOffset?, the implicit timezone as an int with a sentinel instead of an int?, and the invoking function's name as a reference (set only while a function item runs).
    private long _nowTicks;
    private short _nowOffsetMinutes;

    private object? _invokedThrough;

    /// <summary>The name of the built-in function being invoked through a function item (<c>f#n</c> or a dynamic call), else null; XSLT uses it to refuse current-group() and current-grouping-key() there.</summary>
    public QName? InvokedThroughItem
    {
        get => _invokedThrough is QName q ? q : null;
        set => _invokedThrough = value.HasValue ? value.Value : null;
    }

    /// <summary>The same as <see cref="InvokedThroughItem"/>, as the boxed name, so that a caller that sets it for every call boxes the name once.</summary>
    internal object? InvokedThroughBox { get => _invokedThrough; set => _invokedThrough = value; }

    /// <summary>The context item (focus item); null means the context item is absent (XPDY0002 when an expression needs it).</summary>
    public IItem? ContextItem { get; set; }
    /// <summary>1-based context position, as returned by fn:position().</summary>
    public int Position { get; set; } = 1;
    /// <summary>Context size, as returned by fn:last().</summary>
    public int Size { get; set; } = 1;
    internal VarScope? Scope { get; set; }

    private StaticContext? _static;
    private FunctionLibrary? _functions;
    private StaticNamespaces? _namespaces;

    /// <summary>The static context this evaluation runs under (<see cref="StaticContext.Default"/> unless set).</summary>
    public StaticContext Static
    {
        get => _static ?? StaticContext.Default;
        set { _static = value ?? throw new ArgumentNullException(nameof(value)); _functions = null; _namespaces = null; }
    }

    /// <summary>
    /// True when no static context was set explicitly. Explicit <see cref="Functions"/> / <see cref="Namespaces"/> overrides
    /// do not count: they win for their own facet, while every other facet still comes from the expression's static context.
    /// </summary>
    internal bool UsesImplicitStatic => _static == null;

    /// <summary>Function library; delegates to <see cref="Static"/> unless explicitly overridden.</summary>
    internal FunctionLibrary Functions
    {
        get => _functions ?? Static.Functions;
        set => _functions = value;
    }
    /// <summary>Static namespaces, used e.g. to resolve prefixes in casts to xs:QName. Null unless set here or via a static context.</summary>
    public StaticNamespaces? Namespaces
    {
        get => _namespaces ?? _static?.Namespaces;
        set => _namespaces = value;
    }
    /// <summary>True when the static context in force enables XPath 1.0 compatibility mode.</summary>
    internal bool XPath10Compatibility => _static?.XPath10Compatibility ?? false;
    /// <summary>The default collation URI of the static context in force (the codepoint collation when there is none).</summary>
    public string DefaultCollation => _static?.DefaultCollation ?? CodepointCollation;
    /// <summary>The in-scope schema components (taken from the static context; the built-in context when none was set). Never null.</summary>
    internal Xslt.XPath.Schema.ISchemaContext Schema => _static?.Schema ?? Xslt.XPath.Schema.BuiltInSchemaContext.Instance;
    /// <summary>
    /// Resolves an absolute document URI for fn:doc / fn:doc-available (null = not retrievable -> FODC0002).
    /// Null by default: documents are then loaded from the local file system relative to the static base URI.
    /// </summary>
    public Func<string, INode?>? DocumentResolver
    {
        get => _host?.DocumentResolver;
        set { if (!ReferenceEquals(value, _host?.DocumentResolver)) Host = (_host ?? HostServices.Empty) with { DocumentResolver = value }; }
    }
    /// <summary>
    /// Resolves fn:collection: the argument is the absolute collection URI, or null for the default collection
    /// (fn:collection() or an empty-sequence argument). Return null when the collection is not available (-> FODC0002).
    /// Null by default: no collections are available.
    /// </summary>
    public Func<string?, ISequence?>? CollectionResolver
    {
        get => _host?.CollectionResolver;
        set { if (!ReferenceEquals(value, _host?.CollectionResolver)) Host = (_host ?? HostServices.Empty) with { CollectionResolver = value }; }
    }

    /// <summary>
    /// The host services this context and its copies share (LIM4a to LIM4c): the hooks and resolvers, the security state and the limits. One immutable object per lineage, replaced (never written) by a setter;
    /// null means nothing is set. <see cref="_limited"/> mirrors <c>Limits != null</c> so that the tick and limit sites on the default path are one byte test.
    /// </summary>
    private HostServices? _host;

    /// <summary>The holder; the single writer besides <see cref="Clone"/>, so that <see cref="_limited"/> cannot drift from it.</summary>
    internal HostServices? Host { get => _host; set { _host = value; _limited = value?.Limits != null; } }

    /// <summary>Host hook for <c>fn:serialize</c>; the default raises SEPM0016.</summary>
    internal ISerializerHook Serializer
    {
        get => _host?.Serializer ?? DefaultHooks.Serializer;
        set { if (!ReferenceEquals(value, _host?.Serializer)) Host = (_host ?? HostServices.Empty) with { Serializer = value }; }
    }
    /// <summary>Host hook for <c>fn:unparsed-text</c> and friends; the default raises FOUT1170.</summary>
    public IUnparsedTextResolver UnparsedTextResolver
    {
        get => _host?.UnparsedText ?? DefaultHooks.UnparsedText;
        set { if (!ReferenceEquals(value, _host?.UnparsedText)) Host = (_host ?? HostServices.Empty) with { UnparsedText = value }; }
    }
    /// <summary>Host hook for <c>fn:environment-variable</c>; the default has no variables.</summary>
    public IEnvironmentProvider EnvironmentProvider
    {
        get => _host?.Environment ?? DefaultHooks.Environment;
        set { if (!ReferenceEquals(value, _host?.Environment)) Host = (_host ?? HostServices.Empty) with { Environment = value }; }
    }
    /// <summary>Host hook for <c>fn:parse-xml</c> / <c>fn:parse-xml-fragment</c>; the default raises FODC0006.</summary>
    internal IXmlParserHook XmlParser
    {
        get => _host?.XmlParser ?? XmlParserHookRegistry.Default ?? DefaultHooks.XmlParser;
        set { if (!ReferenceEquals(value, _host?.XmlParser)) Host = (_host ?? HostServices.Empty) with { XmlParser = value }; }
    }
    /// <summary>Host hook resolving named function references to user and host functions; the default resolves nothing.</summary>
    internal IFunctionItemResolver FunctionItemResolver
    {
        get => _host?.FunctionItems ?? DefaultHooks.FunctionItems;
        set { if (!ReferenceEquals(value, _host?.FunctionItems)) Host = (_host ?? HostServices.Empty) with { FunctionItems = value }; }
    }

    /// <summary>Host hook for <c>fn:transform</c>; falls back to <see cref="TransformHookRegistry.Default"/>, then raises FOXT0004.</summary>
    internal ITransformHook TransformHook
    {
        get => _host?.Transform ?? TransformHookRegistry.Default ?? DefaultHooks.Transform;
        set { if (!ReferenceEquals(value, _host?.Transform)) Host = (_host ?? HostServices.Empty) with { Transform = value }; }
    }

    /// <summary>
    /// Host hook for <c>fn:load-xquery-module</c>: the explicit loader of this context, else <see cref="XQueryHookRegistry.Default"/>, else one that raises FOQM0006.
    /// Held in the host-services holder (LIM4b), so contexts of hosts without an XQuery engine do not grow and a copy writes nothing.
    /// </summary>
    internal IXQueryModuleLoader XQueryLoader
    {
        get => _host?.XQueryLoader ?? XQueryHookRegistry.Default ?? DefaultHooks.XQueryLoader;
        set { if (!ReferenceEquals(value, _host?.XQueryLoader)) Host = (_host ?? HostServices.Empty) with { XQueryLoader = value }; }
    }

    /// <summary>True when a loader was set on this context (or one it was copied from) explicitly.</summary>
    internal bool HasExplicitXQueryLoader => _host?.XQueryLoader != null;

    /// <summary>
    /// The security policy of this evaluation, or null when the host set none (no allocation on the default path). A host that evaluates XPath or XQuery sets it to put <c>fn:doc</c>, <c>fn:doc-available</c>,
    /// <c>fn:unparsed-text*</c> and <c>fn:json-doc</c> under the access rules and the evaluation limits of the policy. Copies of the context keep it and share one cache of the
    /// loaded documents and texts, which lasts as long as the policy stays set: assign a policy again (or use a new context) to start a run with an empty cache.
    /// </summary>
    public Xslt.XPath.Security.SecurityPolicy? Security
    {
        get => _host?.Security is { Implicit: false } state ? state.Policy : null;   // the default state of an entry point (SEC10b) is not a host policy
        set
        {
            if (value == null) { if (_host?.Security != null) Host = _host.WithSecurity(null, null); }
            else Host = (_host ?? HostServices.Empty).WithSecurity(new Xslt.XPath.Security.SecurityState(value), Xslt.XPath.Security.RunLimits.For(value.Limits, null));   // always a new state: the documented way to start with an empty cache
        }
    }

    /// <summary>
    /// The policy of an evaluation whose readable roots are fixed by its host: the directory of <paramref name="rootBaseUri"/>, or the roots of <paramref name="inherited"/> (the scope of
    /// the run or compilation this evaluation is part of). The static base URI of the expressions, which their author controls, plays no part (see <c>RootedSecurityState</c>).
    /// The budget this context already ticks stays: a run that loads a module is still one run.
    /// </summary>
    internal void SetRootedSecurity(Xslt.XPath.Security.SecurityPolicy policy, string? rootBaseUri, Xslt.XPath.Security.AccessScope? inherited = null, bool isDefault = false) =>
        AttachSecurity(new Xslt.XPath.Security.RootedSecurityState(policy, rootBaseUri, inherited, isDefault));

    /// <summary>
    /// SEC10b, for a context an entry point owns (a copy it made): gives it a fresh execution budget when it has none and either <paramref name="token"/> can be cancelled or its policy sets a step, time or
    /// depth limit. A context that already has a budget (it belongs to a run) keeps it.
    /// </summary>
    internal void AttachBudget(CancellationToken token)
    {
        if (_host?.Limits?.Budget != null) return;
        var limits = _host?.Security?.Policy.Limits;
        var budget = limits != null ? Xslt.XPath.Security.ExecutionBudget.Create(limits, token) : Xslt.XPath.Security.ExecutionBudget.Create(null, null, token);
        if (budget == null) return;
        Host = (_host ?? HostServices.Empty).WithSecurity(_host?.Security, Xslt.XPath.Security.RunLimits.For(limits ?? new Xslt.XPath.Security.SecurityLimits(), budget));
    }

    /// <summary>Gives this context the security state of <paramref name="other"/> (the same policy, roots, caches and budget) when it has one; for a copy that was made without it.</summary>
    internal void ShareSecurityOf(DynamicContext other)
    {
        if (other._host is { Security: { } state } host) Host = (_host ?? HostServices.Empty).WithSecurity(state, host.Limits);
    }

    internal Xslt.XPath.Security.SecurityState? SecurityState => _host?.Security;

    /// <summary>The limits the evaluator reads (sequence and string length, regular-expression time) and the budget it ticks; null without any. One flag test on the default path.</summary>
    internal Xslt.XPath.Security.RunLimits? Limits => _limited ? _host!.Limits : null;

    /// <summary>The state of this context, created with <paramref name="policy"/> when there is none (it is then local to this context and the copies made from it afterwards).</summary>
    internal Xslt.XPath.Security.SecurityState EnsureSecurityState(Xslt.XPath.Security.SecurityPolicy policy, bool isDefault = false)
    {
        var s = SecurityState;
        if (s == null) AttachSecurity(s = new Xslt.XPath.Security.SecurityState(policy, isDefault: isDefault));
        return s;
    }

    /// <summary>
    /// SEC10b, for the entry points (<c>XPathExpression.Evaluate</c>, <c>XPathEvaluator.Evaluate</c>, <c>XQueryExecutable.Evaluate</c>): this context itself when it already has a security state and, when
    /// <paramref name="token"/> can be cancelled or the policy sets a step, time or depth limit, a budget; otherwise a copy that has them. The copy carries the default state (the access rules of
    /// <see cref="Xslt.XPath.Security.SecurityPolicy.Legacy"/>, one document cache for the whole evaluation, no host policy visible) when there was none, and a fresh budget of the policy's limits
    /// (with <paramref name="token"/>) when there was none. Nothing is allocated for a context that needs neither (the caller checks <paramref name="needsState"/> first).
    /// </summary>
    internal DynamicContext ForEntryPoint(bool needsState, CancellationToken token)
    {
        bool addState = needsState && _host?.Security == null;
        Xslt.XPath.Security.ExecutionBudget? budget = null;
        if (_host?.Limits?.Budget == null)
        {
            var limits = _host?.Security?.Policy.Limits;
            budget = limits != null ? Xslt.XPath.Security.ExecutionBudget.Create(limits, token) : Xslt.XPath.Security.ExecutionBudget.Create(null, null, token);
        }
        if (!addState && budget == null) return this;
        var c = Clone();
        var state = _host?.Security ?? (addState ? new Xslt.XPath.Security.SecurityState(Xslt.XPath.Security.SecurityPolicy.Legacy, isDefault: true) : null);
        if (budget != null)
        {
            var policyLimits = state?.Policy.Limits ?? new Xslt.XPath.Security.SecurityLimits();
            c.Host = (c._host ?? HostServices.Empty).WithSecurity(state, Xslt.XPath.Security.RunLimits.For(policyLimits, budget));
        }
        else c.Host = (c._host ?? HostServices.Empty).WithSecurity(state, _host?.Limits);
        return c;
    }

    /// <summary>
    /// SEC9: counts one evaluation step against the execution budget of the XSLT run this context belongs to (<c>XSEC0003</c>/<c>XSEC0004</c> when exhausted or cancelled).
    /// Costs one flag test when no limit is set.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void TickBudget()
    {
        if (_limited) TickBudgetSlow();
    }

    /// <summary>As <see cref="TickBudget"/>, and also polls the clock and the token at once (RT-08): for function calls, where one step can take seconds.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void TickBudgetPoll()
    {
        if (_limited) TickBudgetPollSlow();
    }

    private void TickBudgetPollSlow()
    {
        System.Diagnostics.Debug.Assert(_host?.Limits != null, "_limited must mirror _host.Limits");
        _host!.Limits!.Budget?.TickAndPoll();
    }

    private void TickBudgetSlow()
    {
        System.Diagnostics.Debug.Assert(_host?.Limits != null, "_limited must mirror _host.Limits");
        _host!.Limits!.Budget?.Tick();
    }

    /// <summary>Puts <paramref name="state"/> in this context's holder; the limits are those of its policy, the budget the one this context already ticks.</summary>
    private void AttachSecurity(Xslt.XPath.Security.SecurityState state) =>
        Host = (_host ?? HostServices.Empty).WithSecurity(state, Xslt.XPath.Security.RunLimits.For(state.Policy.Limits, _host?.Limits?.Budget));

    // One flag byte, packed into existing padding: true exactly when the holder has limits (invariant I3), so the default path of the tick and limit sites is one byte test.
    private bool _limited;

    /// <summary>True while a function item is being invoked dynamically (a dynamic call, function-lookup, higher-order functions): functions that depend on the dynamic call chain, such as current-output-uri, then see no value.</summary>
    public bool InDynamicInvocation { get; set; }

    /// <summary>Receives fn:trace output (label, value). Null = discard.</summary>
    public Action<string, ISequence>? TraceHandler
    {
        get => _host?.TraceHandler;
        set { if (!ReferenceEquals(value, _host?.TraceHandler)) Host = (_host ?? HostServices.Empty) with { TraceHandler = value }; }
    }

    /// <summary>Current date/time; fixed on first access so it is stable during one evaluation.</summary>
    public DateTimeOffset CurrentDateTime
    {
        get
        {
            if (_nowTicks == 0)
            {
                var now = DateTimeOffset.Now;
                _nowOffsetMinutes = (short)(now.Offset.Ticks / TimeSpan.TicksPerMinute);
                _nowTicks = now.Ticks;
                return now;
            }
            return new DateTimeOffset(_nowTicks, TimeSpan.FromMinutes(_nowOffsetMinutes));
        }
    }

    private const int NoTimezone = int.MinValue;
    private int _implicitTimezone = NoTimezone;

    /// <summary>Implicit timezone in minutes from UTC (default 0 = Z); applied to timezone-less date/time values.</summary>
    public int ImplicitTimezoneMinutes
    {
        get => _implicitTimezone == NoTimezone ? Atomics.ImplicitTimezoneMinutes : _implicitTimezone;
        set => _implicitTimezone = value;
    }

    internal int? ExplicitImplicitTimezone => _implicitTimezone == NoTimezone ? null : _implicitTimezone;

    /// <summary>A context with an absent context item, position 1 and size 1.</summary>
    public DynamicContext() { }

    /// <summary>A context with the given focus (default position 1, size 1).</summary>
    public DynamicContext(IItem? contextItem, int position = 1, int size = 1)
    {
        ContextItem = contextItem; Position = position; Size = size;
    }

    /// <summary>Binds a variable in this context (shadows earlier bindings of the same name).</summary>
    public DynamicContext SetVariable(QName name, ISequence value)
    {
        Scope = new VarScope(name, value, Scope);
        return this;
    }

    /// <summary>Returns a copy of this context with one more variable binding (this instance is unchanged).</summary>
    public DynamicContext WithVariable(QName name, ISequence value)
    {
        var c = Clone();
        c.Scope = new VarScope(name, value, Scope);
        return c;
    }

    /// <summary>Returns a copy with another focus (this instance is unchanged).</summary>
    public DynamicContext WithFocus(IItem? item, int position, int size)
    {
        var c = Clone();
        c.ContextItem = item; c.Position = position; c.Size = size;
        return c;
    }

    /// <summary>Looks up a variable binding (most recent first).</summary>
    public bool TryGetVariable(QName name, out ISequence value)
    {
        for (var s = Scope; s != null; s = s.Parent)
        {
            if (s.Name == name) { value = s.Value; return true; }
            if (s is IndexedVarScope ix) return ix.Index.TryGetValue(name, out value!);
        }
        value = Seq.Empty;
        return false;
    }

    /// <summary>Chains shorter than this are walked; hashing a name costs about as much as walking three to five bindings.</summary>
    private const int IndexThreshold = 24;

    /// <summary>
    /// Replaces the current variable chain by a dictionary over the same bindings (the nearest binding of a name wins, as in a walk) when the chain is long, so that
    /// lookups of the global variables of a large stylesheet cost one hash lookup instead of a walk over every global (docs/solution-review.md, B2). Contexts copied
    /// from this one afterwards share the index; bindings added later sit above it. Call it once, when the bindings are complete.
    /// </summary>
    internal void IndexVariables()
    {
        int n = 0;
        for (var s = Scope; s != null && n < IndexThreshold; s = s.Parent) n++;
        if (n < IndexThreshold) return;
        var index = new Dictionary<QName, ISequence>();
        for (var s = Scope; s != null; s = s.Parent)
        {
            if (s is IndexedVarScope inner) { foreach (var (k, v) in inner.Index) index.TryAdd(k, v); break; }
            index.TryAdd(s.Name, s.Value);
        }
        Scope = new IndexedVarScope(index);
    }

    /// <summary>
    /// PERF2: makes this context, a copy of <paramref name="origin"/> that the caller is finished with, ready to be handed out again: the variable chain and the focus are reset
    /// and true is returned when everything else is still as in the origin (static context, function library, namespaces, host services, date and time, no dynamic invocation
    /// running). False means somebody changed the context and it must not be reused.
    /// </summary>
    internal bool TryRecycle(DynamicContext origin)
    {
        if (!ReferenceEquals(_static, origin._static) || !ReferenceEquals(_functions, origin._functions) || !ReferenceEquals(_namespaces, origin._namespaces) || !ReferenceEquals(_host, origin._host)
            || InDynamicInvocation || _invokedThrough != null || _nowTicks != origin._nowTicks || _implicitTimezone != origin._implicitTimezone) return false;
        Scope = origin.Scope; ContextItem = null; Position = 1; Size = 1;
        return true;
    }

    /// <summary>The state a recycled copy starts with: the variable chain of <paramref name="origin"/> and the given focus.</summary>
    internal void Reuse(DynamicContext origin, IItem? item, int position, int size)
    {
        Scope = origin.Scope; ContextItem = item; Position = position; Size = size;
    }

    private DynamicContext Clone() => new()
    {
        ContextItem = ContextItem, Position = Position, Size = Size, Scope = Scope,
        _static = _static, _functions = _functions, _namespaces = _namespaces, _host = _host, _limited = _limited, InDynamicInvocation = InDynamicInvocation, _nowTicks = _nowTicks, _nowOffsetMinutes = _nowOffsetMinutes, _implicitTimezone = _implicitTimezone,
    };

    /// <summary>Copy that runs under <paramref name="sc"/> while keeping explicit Functions/Namespaces overrides.</summary>
    public DynamicContext CloneWithStatic(StaticContext sc)
    {
        var c = Clone();
        c._static = sc;
        return c;
    }

    /// <summary>
    /// Variable resolution fallback of XQuery: consulted when a variable is not in the local scope (global and external variables of a query
    /// module, which function bodies see although they run in a fresh local scope). Returns null when the name is not a global variable.
    /// </summary>
    /// <remarks>Held in the host-services holder (LIM4b), so that contexts of the XPath and XSLT paths, which never set it, do not grow and a copy writes nothing.</remarks>
    public Func<QName, DynamicContext, ISequence?>? GlobalVariables
    {
        get => _host?.GlobalVariables;
        set { if (!ReferenceEquals(value, _host?.GlobalVariables)) Host = (_host ?? HostServices.Empty) with { GlobalVariables = value }; }
    }

    /// <summary>
    /// Copy for running a function body or a global variable initializer: static context <paramref name="sc"/>, no focus, a local scope that
    /// holds only the given bindings (the caller's local variables are not visible); everything else, including <see cref="GlobalVariables"/>, is kept.
    /// </summary>
    public DynamicContext ForBody(StaticContext sc, IReadOnlyList<QName> names, IReadOnlyList<ISequence> values)
    {
        var c = Clone();
        c._static = sc;
        c._namespaces = null;   // the xmlns of the caller's direct constructor (see XPathEvaluator.BuildDirElem) is not visible in a function body
        c.Scope = null;
        c.ContextItem = null; c.Position = 1; c.Size = 1;
        for (int i = 0; i < names.Count; i++) c.Scope = new VarScope(names[i], values[i], c.Scope);
        return c;
    }
}
