using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>
/// The XQuery engine's implementation of <c>fn:load-xquery-module</c> (F&amp;O 3.1 section 14.7.2, package XQ8): reads the options, finds the library module through an
/// <see cref="IModuleResolver"/>, compiles it with <see cref="XQueryCompiler.CompileLibrary"/> and instantiates it with <see cref="XQueryLibrary.Load(DynamicContext, IItem, IReadOnlyDictionary{QName, ISequence})"/>.
/// <para>Security: the function is dynamic code and is governed by <see cref="SecurityFeatures.LoadXQueryModule"/> (off in <see cref="SecurityPolicy.Restricted"/>; XSEC0005, not catchable).
/// The policy in force is the policy of the calling context narrowed by the policy of this host (the XSLT run's policy); a module found without a host resolver is read only through that
/// policy (<see cref="FileModuleResolver"/>), a host <see cref="IModuleResolver"/> is trusted. The loaded module runs in a copy of the caller's context, so it shares the caller's execution budget.</para>
/// <para>Errors: FOQM0001 (empty module URI), FOQM0002 (no module found, or its target namespace differs), FOQM0003 (static error in the module, also for a main module), FOQM0006 (an
/// <c>xquery-version</c> other than 1.0, 3.0 and 3.1: the QT3 suite expects "no suitable processor"; FOQM0004 is not raised), FOQM0005 (type mismatch of the context item or a variable value), XPTY0004 (an option of the wrong type); dynamic errors of variable initializers are returned as they are.</para>
/// </summary>
internal sealed class XQueryModuleHost : IXQueryModuleLoader
{
    private const string Fn = "fn:load-xquery-module";
    private const int MaxNesting = 64;

    [ThreadStatic] private static int _depth;

    private readonly IModuleResolver? _resolver;
    private readonly SecurityPolicy? _policy;
    private readonly ExecutionBudget? _budget;
    private readonly XPath.Extensions.ExtensionFunctionSet? _hostFunctions;
    private readonly AccessScope? _scope;

    /// <param name="resolver">Finds the modules (trusted, outside the policy); null: location hints are read as files through the policy, and without a policy no module is found.</param>
    /// <param name="security">The policy of the host's run (narrowed with the policy of the calling context), or null.</param>
    /// <param name="budget">The execution budget of the host's run; each load is one step.</param>
    public XQueryModuleHost(IModuleResolver? resolver = null, SecurityPolicy? security = null, ExecutionBudget? budget = null)
        : this(resolver, security, budget, null) { }

    /// <param name="resolver">Finds the modules (trusted, outside the policy).</param>
    /// <param name="security">The policy of the host's run, or null.</param>
    /// <param name="budget">The execution budget of the host's run, or null.</param>
    /// <param name="hostFunctions">EX6: the host extension functions a loaded module inherits (already restricted to those visible to dynamic code); null: none.</param>
    /// <param name="scope">The access scope of the host's run (an XSLT run, or the run a module was loaded in); null: the roots of the calling context.</param>
    internal XQueryModuleHost(IModuleResolver? resolver, SecurityPolicy? security, ExecutionBudget? budget, XPath.Extensions.ExtensionFunctionSet? hostFunctions, AccessScope? scope = null)
    {
        _scope = scope;
        _hostFunctions = hostFunctions;
        _resolver = resolver;
        _policy = security;
        _budget = budget;
    }

    /// <inheritdoc />
    public XdmMap LoadModule(string moduleUri, XdmMap? options, DynamicContext context)
    {
        var contextPolicy = context.Security;
        var policy = contextPolicy != null && _policy != null ? contextPolicy.NarrowedBy(_policy) : contextPolicy ?? _policy;
        // The switch and the budget come before anything of the arguments is looked at (XSEC* errors are never recoverable).
        if (policy != null && !policy.Features.HasFlag(SecurityFeatures.LoadXQueryModule))
            throw SecurityPolicyException.FeatureDisabled($"{Fn} is disabled by the security policy");
        _budget?.Tick();

        var o = Options.Read(options);
        if (moduleUri.Length == 0) throw new XPathDynamicException("FOQM0001", $"{Fn}: the module URI is a zero-length string");
        if (o.Version is { } v && v != 1.0m && v != 3.0m && v != 3.1m)
            throw new XPathDynamicException("FOQM0006", $"{Fn}: no XQuery {v} processor is available (1.0, 3.0 and 3.1 are supported)");

        // The module, the modules it imports and whatever it reads are below the roots of the caller: the scope of the run, else that of the calling context. The location hints
        // and the static base URI of the call (xml:base, the base-uri of xsl:evaluate, declare base-uri) only say where to look, they never make a directory readable.
        var scope = policy == null ? null : _scope?.Under(policy) ?? PolicyAccess.ScopeFor(context, policy);
        var resolver = _resolver ?? (policy != null ? new FileModuleResolver(policy, scope) : null);
        IReadOnlyList<XQueryModuleSource>? sources = null;
        if (resolver != null)
        {
            try { sources = resolver.Resolve(moduleUri, o.LocationHints, context.Static.BaseUri); }
            catch (XPathStaticException e) when (SecurityErrorCodes.IsSecurityCode(e.ErrorCode)) { throw new SecurityPolicyException(e.ErrorCode, e.Message); }
        }
        if (sources == null || sources.Count == 0)
            throw new XPathDynamicException("FOQM0002", $"{Fn}: no module can be found for the namespace '{moduleUri}'");
        var source = sources[0];

        var compiler = new XQueryCompiler { ModuleResolver = _resolver, Security = policy, ExtensionFunctions = _hostFunctions, HostScope = scope };
        if (context.Static.Schema.IsSchemaAware) compiler.StaticContext = compiler.StaticContext.WithSchema(context.Static.Schema);   // the loaded module sees the schema of the caller (SC11c)
        XQueryLibrary library;
        try { library = compiler.CompileLibrary(source.Text, source.Location); }
        catch (XPathStaticException e) when (SecurityErrorCodes.IsSecurityCode(e.ErrorCode)) { throw new SecurityPolicyException(e.ErrorCode, e.Message); }
        catch (XPathStaticException e) { throw new XPathDynamicException("FOQM0003", $"{Fn}: static error in the module '{moduleUri}': {e.ErrorCode}: {e.Message}"); }
        if (library.TargetNamespace != moduleUri)
            throw new XPathDynamicException("FOQM0002", $"{Fn}: the module found for '{moduleUri}' has the target namespace '{library.TargetNamespace}'");

        // A module that loads itself without end must not exhaust the stack.
        if (_depth >= MaxNesting || !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XPathDynamicException("XQDY9001", $"{Fn}: modules are loaded too deeply nested (probable infinite recursion)");
        _depth++;
        try { return library.Load(context, o.ContextItem, o.Variables, policy, scope); }
        finally { _depth--; }
    }

    /// <summary>The options map of F&amp;O 3.1 section 14.7.2; unknown keys (and <c>vendor-options</c> entries) are ignored.</summary>
    private sealed class Options
    {
        public decimal? Version;
        public IReadOnlyList<string> LocationHints = [];
        public IItem? ContextItem;
        public Dictionary<QName, ISequence>? Variables;

        private static XPathDynamicException TypeError(string option, string expected) => new("XPTY0004", $"{Fn}: the option '{option}' must be {expected}");

        public static Options Read(XdmMap? map)
        {
            var o = new Options();
            if (map == null) return o;
            if (Get(map, "xquery-version") is { } ver)
            {
                if (ver.Count == 1 && ver[0] is XsDecimal { IsBig: false } d) o.Version = d.Value;
                else if (ver.Count == 1 && ver[0] is XsInteger i) o.Version = i.Value;
                else throw TypeError("xquery-version", "a single xs:decimal");
            }
            if (Get(map, "location-hints") is { } hints)
            {
                var list = new List<string>(hints.Count);
                for (int k = 0; k < hints.Count; k++)
                {
                    if (hints[k] is not (XsString or XsAnyUri or XsUntypedAtomic)) throw TypeError("location-hints", "a sequence of xs:string");
                    list.Add(hints[k].StringValue);
                }
                o.LocationHints = list;
            }
            if (Get(map, "context-item") is { } ci)
            {
                if (ci.Count > 1) throw TypeError("context-item", "zero or one item");
                if (ci.Count == 1) o.ContextItem = ci[0];
            }
            if (Get(map, "variables") is { } vars) o.Variables = QNameMap(vars, "variables");
            if (Get(map, "vendor-options") is { } vendor) QNameMap(vendor, "vendor-options");   // validated, then ignored: this engine defines no vendor options
            if (Get(map, "content-type") is { } ct && (ct.Count != 1 || ct[0] is not (XsString or XsUntypedAtomic or XsAnyUri)))
                throw TypeError("content-type", "a single xs:string");
            return o;
        }

        private static ISequence? Get(XdmMap map, string key) => map.TryGet(XsString.Of(key), out var v) ? v : null;

        private static Dictionary<QName, ISequence> QNameMap(ISequence value, string option)
        {
            if (value.Count != 1 || value[0] is not XdmMap m) throw TypeError(option, "a single map(xs:QName, item()*)");
            var result = new Dictionary<QName, ISequence>();
            foreach (var e in m.Entries)
            {
                if (e.Key is not XsQName q) throw TypeError(option, "a map whose keys are xs:QName");
                result[q.Value] = e.Value;
            }
            return result;
        }
    }
}
