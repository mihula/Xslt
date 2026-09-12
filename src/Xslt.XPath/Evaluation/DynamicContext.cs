using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>Immutable linked variable scope; extending it is a single small allocation.</summary>
internal sealed class VarScope(QName name, ISequence value, VarScope? parent)
{
    public readonly QName Name = name;
    public readonly ISequence Value = value;
    public readonly VarScope? Parent = parent;
}

/// <summary>
/// Dynamic evaluation context. The focus (item/position/size) is mutated and restored by the evaluator
/// to avoid per-item allocations, so one instance must not be used from several threads concurrently.
/// Variable bindings are an immutable linked list.
/// </summary>
public sealed class DynamicContext
{
    public const string CodepointCollation = "http://www.w3.org/2005/xpath-functions/collation/codepoint";

    private DateTimeOffset? _now;

    /// <summary>The context item (focus item); null means the context item is absent (XPDY0002 when an expression needs it).</summary>
    /// <summary>The name of the built-in function being invoked through a function item (<c>f#n</c> or a dynamic call), else null; XSLT uses it to refuse current-group() and current-grouping-key() there.</summary>
    public QName? InvokedThroughItem { get; set; }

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
    public FunctionLibrary Functions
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
    public string DefaultCollation => _static?.DefaultCollation ?? CodepointCollation;
    /// <summary>The in-scope schema components (taken from the static context; the built-in context when none was set). Never null.</summary>
    public Xslt.XPath.Schema.ISchemaContext Schema => _static?.Schema ?? Xslt.XPath.Schema.BuiltInSchemaContext.Instance;
    /// <summary>
    /// Resolves an absolute document URI for fn:doc / fn:doc-available (null = not retrievable -> FODC0002).
    /// Null by default: documents are then loaded from the local file system relative to the static base URI.
    /// </summary>
    public Func<string, INode?>? DocumentResolver { get; set; }
    /// <summary>
    /// Resolves fn:collection: the argument is the absolute collection URI, or null for the default collection
    /// (fn:collection() or an empty-sequence argument). Return null when the collection is not available (-> FODC0002).
    /// Null by default: no collections are available.
    /// </summary>
    public Func<string?, ISequence?>? CollectionResolver { get; set; }
    private ISerializerHook? _serializer;
    private IUnparsedTextResolver? _unparsedText;
    private IEnvironmentProvider? _environment;
    private IXmlParserHook? _xmlParser;
    private IFunctionItemResolver? _functionItems;
    private ITransformHook? _transform;

    /// <summary>Host hook for <c>fn:serialize</c>; the default raises SEPM0016.</summary>
    public ISerializerHook Serializer { get => _serializer ?? DefaultHooks.Serializer; set => _serializer = value; }
    /// <summary>Host hook for <c>fn:unparsed-text</c> and friends; the default raises FOUT1170.</summary>
    public IUnparsedTextResolver UnparsedTextResolver { get => _unparsedText ?? DefaultHooks.UnparsedText; set => _unparsedText = value; }
    /// <summary>Host hook for <c>fn:environment-variable</c>; the default has no variables.</summary>
    public IEnvironmentProvider EnvironmentProvider { get => _environment ?? DefaultHooks.Environment; set => _environment = value; }
    /// <summary>Host hook for <c>fn:parse-xml</c> / <c>fn:parse-xml-fragment</c>; the default raises FODC0006.</summary>
    public IXmlParserHook XmlParser { get => _xmlParser ?? XmlParserHookRegistry.Default ?? DefaultHooks.XmlParser; set => _xmlParser = value; }
    /// <summary>Host hook resolving named function references to user and host functions; the default resolves nothing.</summary>
    public IFunctionItemResolver FunctionItemResolver { get => _functionItems ?? DefaultHooks.FunctionItems; set => _functionItems = value; }

    /// <summary>Host hook for <c>fn:transform</c>; falls back to <see cref="TransformHookRegistry.Default"/>, then raises FOXT0004.</summary>
    public ITransformHook TransformHook { get => _transform ?? TransformHookRegistry.Default ?? DefaultHooks.Transform; set => _transform = value; }

    /// <summary>
    /// Host hook for <c>fn:load-xquery-module</c>: the explicit loader of this context, else <see cref="XQueryHookRegistry.Default"/>, else one that raises FOQM0006.
    /// Held in a side table (not a field), so contexts of hosts without an XQuery engine do not grow.
    /// </summary>
    public IXQueryModuleLoader XQueryLoader
    {
        get => (_hasXQueryLoader && XQueryLoaders.TryGetValue(this, out var l) ? l : null) ?? XQueryHookRegistry.Default ?? DefaultHooks.XQueryLoader;
        set { if (value == null) { XQueryLoaders.Remove(this); _hasXQueryLoader = false; } else { XQueryLoaders.AddOrUpdate(this, value); _hasXQueryLoader = true; } }
    }

    /// <summary>True when a loader was set on this context (or one it was copied from) explicitly.</summary>
    internal bool HasExplicitXQueryLoader => _hasXQueryLoader;

    private bool _hasXQueryLoader;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DynamicContext, IXQueryModuleLoader> XQueryLoaders = new();

    /// <summary>
    /// The security policy of this evaluation, or null when the host set none (no allocation on the default path). A host that evaluates XPath or XQuery sets it to put <c>fn:doc</c>, <c>fn:doc-available</c>,
    /// <c>fn:unparsed-text*</c> and <c>fn:json-doc</c> under the access rules and the evaluation limits of the policy. Copies of the context keep it and share one cache of the
    /// loaded documents and texts, which lasts as long as the policy stays set: assign a policy again (or use a new context) to start a run with an empty cache.
    /// </summary>
    public Xslt.XPath.Security.SecurityPolicy? Security
    {
        get => SecurityState?.Policy;
        set { if (value == null) ClearSecurity(); else AttachSecurity(new Xslt.XPath.Security.SecurityState(value, carry: true)); }
    }

    /// <summary>XSLT runs: the policy is applied by the run itself (its own loaders); copies keep it only when it sets limits, because a copy then costs a side-table entry.</summary>
    internal void SetRunSecurity(Xslt.XPath.Security.SecurityPolicy policy, Xslt.XPath.Security.ExecutionBudget? budget = null) => AttachSecurity(new Xslt.XPath.Security.SecurityState(policy, policy.Limits.HasEvaluationLimits || budget != null, xsltRun: true) { Budget = budget });

    internal Xslt.XPath.Security.SecurityState? SecurityState => _hasSecurity && SecurityTable.TryGetValue(this, out var s) ? s : null;

    /// <summary>The state of this context, created with <paramref name="policy"/> when there is none (the context then carries it to its copies).</summary>
    internal Xslt.XPath.Security.SecurityState EnsureSecurityState(Xslt.XPath.Security.SecurityPolicy policy)
    {
        var s = SecurityState;
        if (s == null) AttachSecurity(s = new Xslt.XPath.Security.SecurityState(policy, carry: true));
        return s;
    }

    /// <summary>Attaches a prepared state (a compilation attaches one state, bound to its roots, to every static evaluation: RT-01).</summary>
    internal void AttachSecurityState(Xslt.XPath.Security.SecurityState state) => AttachSecurity(state);

    /// <summary>
    /// RT-03: binds the readable roots of this context to <paramref name="roots"/> (locations the host supplied) unless they are bound already (a nested module keeps the roots of its
    /// caller). A context without a state gets a new one for <paramref name="fallback"/> (nothing happens when that is null: no policy, no roots); the state a host attached is not
    /// changed, this context gets a derived one that shares its caches.
    /// </summary>
    internal void BindSecurityRoots(Xslt.XPath.Security.SecurityPolicy? fallback, IReadOnlyList<string?> roots)
    {
        var s = SecurityState;
        if (s == null) { if (fallback != null) AttachSecurity(Xslt.XPath.Security.SecurityState.Bound(fallback, roots)); }
        else if (s.Roots == null) AttachSecurity(s.WithRoots(roots));
    }

    /// <summary>
    /// SEC9: counts one evaluation step against the execution budget of the XSLT run this context belongs to (<c>XSEC0003</c>/<c>XSEC0004</c> when exhausted or cancelled).
    /// Costs one flag test when no policy is attached; only a context that carries a run budget does the table lookup.
    /// </summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void TickBudget()
    {
        if (_hasSecurity) TickBudgetSlow();
    }

    private void TickBudgetSlow() => SecurityState?.Budget?.Tick();

    private void AttachSecurity(Xslt.XPath.Security.SecurityState state) { SecurityTable.AddOrUpdate(this, state); _hasSecurity = true; }
    private void ClearSecurity() { if (_hasSecurity) { SecurityTable.Remove(this); _hasSecurity = false; } }

    // Kept out of the instance (a field would add 8 bytes to every context and clone); one flag byte packs into existing padding.
    private bool _hasSecurity;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DynamicContext, Xslt.XPath.Security.SecurityState> SecurityTable = new();

    /// <summary>True while a function item is being invoked dynamically (a dynamic call, function-lookup, higher-order functions): functions that depend on the dynamic call chain, such as current-output-uri, then see no value.</summary>
    public bool InDynamicInvocation { get; set; }

    /// <summary>Receives fn:trace output (label, value). Null = discard.</summary>
    public Action<string, ISequence>? TraceHandler { get; set; }

    /// <summary>Current date/time; fixed on first access so it is stable during one evaluation.</summary>
    public DateTimeOffset CurrentDateTime => _now ??= DateTimeOffset.Now;

    private int? _implicitTimezone;

    /// <summary>Implicit timezone in minutes from UTC (default 0 = Z); applied to timezone-less date/time values.</summary>
    public int ImplicitTimezoneMinutes
    {
        get => _implicitTimezone ?? Atomics.ImplicitTimezoneMinutes;
        set => _implicitTimezone = value;
    }

    internal int? ExplicitImplicitTimezone => _implicitTimezone;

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
        }
        value = Seq.Empty;
        return false;
    }

    private DynamicContext Clone()
    {
        var c = CloneCore();
        if (_hasGlobals) c.GlobalVariables = GlobalVariables;
        if (_hasXQueryLoader && XQueryLoaders.TryGetValue(this, out var xq)) c.XQueryLoader = xq;
        if (_hasSecurity && SecurityTable.TryGetValue(this, out var state) && state.Carry) c.AttachSecurity(state);   // SEC5/SEC8: copies keep the state when a host set it or the policy sets limits (and share its caches); an XSLT run without limits allocates nothing
        return c;
    }

    private DynamicContext CloneCore() => new()
    {
        ContextItem = ContextItem, Position = Position, Size = Size, Scope = Scope,
        _static = _static, _functions = _functions, _namespaces = _namespaces, TraceHandler = TraceHandler, DocumentResolver = DocumentResolver, CollectionResolver = CollectionResolver,
        _serializer = _serializer, _unparsedText = _unparsedText, _environment = _environment, _xmlParser = _xmlParser, _functionItems = _functionItems, _transform = _transform, InDynamicInvocation = InDynamicInvocation, _now = _now, _implicitTimezone = _implicitTimezone,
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
    /// <remarks>Held in a side table (not a field) so that contexts of the XPath and XSLT paths, which never set it, do not grow.</remarks>
    public Func<QName, DynamicContext, ISequence?>? GlobalVariables
    {
        get => _hasGlobals && GlobalHooks.TryGetValue(this, out var f) ? f : null;
        set
        {
            if (value == null) { GlobalHooks.Remove(this); _hasGlobals = false; }
            else { GlobalHooks.AddOrUpdate(this, value); _hasGlobals = true; }
        }
    }

    private bool _hasGlobals;
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<DynamicContext, Func<QName, DynamicContext, ISequence?>> GlobalHooks = new();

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
