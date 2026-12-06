using System.Diagnostics.CodeAnalysis;
using System.Xml;
using Xslt.XPath.Extensions.Invoker;
using Xslt.XPath.Extensions.Mapping;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt;

/// <summary>
/// Collects host functions and produces an immutable <see cref="ExtensionFunctionSet"/>. A builder is not thread-safe; the set it builds is.
/// Rules checked at registration (an <see cref="ExtensionRegistrationException"/> with an <see cref="ExtensionErrorCodes"/> code): the
/// namespace must be non-empty and not reserved, and inside the allow-list when <see cref="AllowNamespaces"/> was called; a (namespace, name,
/// arity) is registered once; every .NET type in a signature must be mapped; <c>Task</c> and <c>ValueTask</c> methods are rejected. The engine never creates
/// objects of its own accord: the host passes delegates (bound to host instances) or static methods.
/// </summary>
public sealed partial class ExtensionFunctionSetBuilder
{
    /// <summary>Namespaces a host can never register functions in: the standard ones and the engine's own (the same reserved set as XTSE0080, plus <c>err</c>, <c>map</c>, <c>array</c>, <c>local</c> and EXSLT common).</summary>
    public static IReadOnlySet<string> ReservedNamespaces { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        StaticNamespaces.XPathFunctionsNamespace,
        "http://www.w3.org/2001/XMLSchema",
        "http://www.w3.org/2001/XMLSchema-instance",
        "http://www.w3.org/2005/xpath-functions/math",
        "http://www.w3.org/2005/xpath-functions/map",
        "http://www.w3.org/2005/xpath-functions/array",
        "http://www.w3.org/1999/XSL/Transform",
        "http://www.w3.org/2005/xqt-errors",
        "http://www.w3.org/XML/1998/namespace",
        "http://www.w3.org/2005/xquery-local-functions",
        "http://exslt.org/common",
    };

    private sealed record Pending(string Namespace, string Local, int Min, int Max, DelegatePlan? Plan, Func<ExtensionContext, ISequence[], ISequence>? Raw,
        FunctionSignature? Signature, ExtensionFunctionOptions Options, XPath.Ast.SequenceType? ResultCheck);

    private readonly List<Pending> _pending = [];
    // The duplicate check looks only at the registrations of the same (namespace, name): registering N functions stays linear.
    private readonly Dictionary<(string Namespace, string Local), List<Pending>> _byName = [];
    private readonly HashSet<string> _namespaces = new(StringComparer.Ordinal);
    private HashSet<string>? _allowed;
    private IServiceProvider? _services;
    private ExtensionExceptionDetail _detail = ExtensionExceptionDetail.Type;
    private ExtensionInvokerMode _mode = ExtensionInvokerMode.Compiled;
    private MapperRegistry? _mappers;
    private int _maxVariadicArity = 16;

    /// <summary>
    /// Registers a mapper for a .NET type of the host so functions registered <b>afterwards</b> can use it as parameter and result type (analysis happens
    /// at registration, so register mappers first). The mapper instance is the host's; the engine never creates one.
    /// </summary>
    /// <typeparam name="T">The .NET type the mapper converts.</typeparam>
    /// <param name="mapper">The mapper for <typeparamref name="T"/>.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="mapper"/> is <c>null</c>.</exception>
    public ExtensionFunctionSetBuilder AddTypeMapper<T>(ExtensionTypeMapper<T> mapper)
    {
        ArgumentNullException.ThrowIfNull(mapper);
        (_mappers ??= new MapperRegistry()).Add(mapper);
        return this;
    }

    /// <summary>
    /// The number of arities a <c>params</c> function gets typed signatures for (function items, <c>function-lookup</c>): arities from the fixed parameter
    /// count up to that many more. Calls with more arguments still work, but there is no function item for them. Default 16.
    /// </summary>
    /// <param name="value">The number of extra arities, from 0 to 255.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is less than 0 or greater than 255.</exception>
    public ExtensionFunctionSetBuilder MaxVariadicArity(int value)
    {
        if (value < 0 || value > 255) throw new ArgumentOutOfRangeException(nameof(value));
        _maxVariadicArity = value;
        return this;
    }

    /// <summary>
    /// Restricts the namespaces functions may be registered in to exactly these (a host policy on top of the reserved set; a registration outside it is
    /// <see cref="ExtensionErrorCodes.NamespaceNotAllowed"/>). Without a call every non-reserved namespace is allowed. Calling it again replaces the list.
    /// </summary>
    /// <param name="namespaceUris">The namespace URIs that are allowed.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUris"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">A namespace that already holds registered functions is not in the list.</exception>
    public ExtensionFunctionSetBuilder AllowNamespaces(params string[] namespaceUris)
    {
        ArgumentNullException.ThrowIfNull(namespaceUris);
        _allowed = new HashSet<string>(namespaceUris, StringComparer.Ordinal);
        foreach (var ns in _namespaces) CheckAllowed(ns);
        return this;
    }

    /// <summary>Registers functions in one namespace (the allow-list unit).</summary>
    /// <param name="namespaceUri">The namespace URI.</param>
    /// <param name="configure">Registers the functions of the namespace on the <see cref="ExtensionNamespaceBuilder"/> it receives.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="configure"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, or a registration inside <paramref name="configure"/> fails.</exception>
    public ExtensionFunctionSetBuilder Namespace(string namespaceUri, Action<ExtensionNamespaceBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        CheckNamespace(namespaceUri);
        _namespaces.Add(namespaceUri);
        configure(new ExtensionNamespaceBuilder(this, namespaceUri));
        return this;
    }

    /// <summary>The service provider reachable through <see cref="ExtensionContext.Services"/> (the host's own services; a per-transformation scope is supplied by the XSLT integration).</summary>
    /// <param name="services">The service provider, or <c>null</c> for none.</param>
    /// <returns>This builder.</returns>
    public ExtensionFunctionSetBuilder Services(IServiceProvider? services) { _services = services; return this; }

    /// <summary>How much of a host exception reaches the XPath error (default: function name and exception type, no message and no stack trace).</summary>
    /// <param name="detail">The level of detail.</param>
    /// <returns>This builder.</returns>
    public ExtensionFunctionSetBuilder ExceptionDetail(ExtensionExceptionDetail detail) { _detail = detail; return this; }

    /// <summary>Selects compiled expression trees (default; falls back to reflection where dynamic code is not available) or the reflection invoker.</summary>
    /// <param name="mode">The invoker mode.</param>
    /// <returns>This builder.</returns>
    public ExtensionFunctionSetBuilder InvokerMode(ExtensionInvokerMode mode) { _mode = mode; return this; }

    /// <summary>
    /// Registers a typed function: the .NET signature of <paramref name="function"/> is the XPath signature. Supported types: <see cref="string"/>,
    /// <see cref="double"/>, <see cref="long"/>, <see cref="int"/>, <see cref="decimal"/>, <see cref="bool"/>, <see cref="IItem"/>, <see cref="ISequence"/>,
    /// <see cref="XdmSequence"/>, <c>Nullable&lt;T&gt;</c> and nullable-annotated <c>string?</c> (occurrence <c>?</c>), and arrays or sequences
    /// (<c>IEnumerable&lt;T&gt;</c>, <c>IReadOnlyList&lt;T&gt;</c>, <c>List&lt;T&gt;</c> ...) of the scalar ones (occurrence <c>*</c>). A first parameter of
    /// type <see cref="ExtensionContext"/> is injected and is not an XPath parameter.
    /// </summary>
    /// <param name="namespaceUri">The namespace URI of the function.</param>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function; it is called with the converted arguments.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The namespace is empty, reserved or outside the allow-list, the name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionFunctionSetBuilder Function(string namespaceUri, string name, Delegate function, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        string display = Validate(namespaceUri, name);
        var options = Configure(configure);
        var plan = DelegatePlan.Analyze(function, display, _mappers, options.ReturnTypeText);
        Add(new Pending(namespaceUri, name, plan.MinArity, plan.MaxArity, plan, null, null, options, plan.ResultCheck));
        return this;
    }

    /// <summary>
    /// Registers a function with full control: it receives the unconverted arguments (<paramref name="min"/>..<paramref name="max"/> of them, a negative
    /// maximum means variadic) and returns the result. A <paramref name="signature"/> (only for one arity) makes function items typed; without one the
    /// function item is untyped (<c>item()*</c>).
    /// </summary>
    internal ExtensionFunctionSetBuilder RawFunction(string namespaceUri, string name, int min, int max, Func<ExtensionContext, ISequence[], ISequence> function,
        FunctionSignature? signature = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(function);
        string display = Validate(namespaceUri, name);
        if (min < 0 || (max >= 0 && max < min)) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"Extension function {display}: invalid arity range {min}..{max}");
        if (signature != null && (min != max || signature.ParamTypes.Length != min))
            throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"Extension function {display}: a signature requires a single arity equal to its number of parameters");
        var options = Configure(configure);
        var check = options.ReturnTypeText != null ? ParseType(display, options.ReturnTypeText) : null;
        Add(new Pending(namespaceUri, name, min, max, null, function, signature, options, check));
        return this;
    }

    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    internal void AddDelegate(string ns, string name, Delegate function, Action<ExtensionFunctionOptions>? configure) => Function(ns, name, function, configure);

    internal void AddRaw(string ns, string name, int min, int max, Func<ExtensionContext, ISequence[], ISequence> function, FunctionSignature? signature, Action<ExtensionFunctionOptions>? configure) =>
        RawFunction(ns, name, min, max, function, signature, configure);

    private static ExtensionFunctionOptions Configure(Action<ExtensionFunctionOptions>? configure)
    {
        var o = new ExtensionFunctionOptions();
        configure?.Invoke(o);
        return o;
    }

    private static XPath.Ast.SequenceType ParseType(string display, string text) => TypeMapper.ParseValidated(display, text);

    private void CheckNamespace(string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        if (namespaceUri.Length == 0) throw new ExtensionRegistrationException(ExtensionErrorCodes.ReservedNamespace, "Extension functions must be in a non-empty namespace");
        if (ReservedNamespaces.Contains(namespaceUri)) throw new ExtensionRegistrationException(ExtensionErrorCodes.ReservedNamespace, $"The namespace '{namespaceUri}' is reserved and cannot hold extension functions");
        CheckAllowed(namespaceUri);
    }

    private void CheckAllowed(string namespaceUri)
    {
        if (_allowed != null && !_allowed.Contains(namespaceUri))
            throw new ExtensionRegistrationException(ExtensionErrorCodes.NamespaceNotAllowed, $"The namespace '{namespaceUri}' is not in the allow-list of this builder");
    }

    private string Validate(string namespaceUri, string name)
    {
        CheckNamespace(namespaceUri);
        ArgumentNullException.ThrowIfNull(name);
        try { XmlConvert.VerifyNCName(name); }
        catch (XmlException) { throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"'{name}' is not a valid function name (an NCName is required)"); }
        return $"Q{{{namespaceUri}}}{name}";
    }

    private void Add(Pending p)
    {
        if (!_byName.TryGetValue((p.Namespace, p.Local), out var sameName)) _byName[(p.Namespace, p.Local)] = sameName = [];
        foreach (var other in sameName)
        {
            if (p.Min <= (other.Max < 0 ? int.MaxValue : other.Max) && other.Min <= (p.Max < 0 ? int.MaxValue : p.Max))
                throw new ExtensionRegistrationException(ExtensionErrorCodes.Duplicate, $"Extension function Q{{{p.Namespace}}}{p.Local} is already registered for an overlapping arity");
        }
        _namespaces.Add(p.Namespace);
        sameName.Add(p);
        _pending.Add(p);
    }

    /// <summary>Produces the immutable set; the builder can be reused (later registrations do not affect sets built earlier).</summary>
    /// <returns>The immutable set of the registered functions.</returns>
    /// <exception cref="ExtensionRegistrationException">A function declared <see cref="ExtensionStreamability.Motionless"/> has a signature that cannot be motionless.</exception>
    public ExtensionFunctionSet Build()
    {
        var runtime = new ExtensionRuntime(_services, _detail);
        bool reflection = _mode == ExtensionInvokerMode.Reflection || !System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeCompiled;
        var ordered = _pending.OrderBy(p => p.Namespace, StringComparer.Ordinal).ThenBy(p => p.Local, StringComparer.Ordinal).ThenBy(p => p.Min).ToArray();
        var descriptors = new ExtensionFunctionDescriptor[ordered.Length];
        var adapters = new ExtensionFunctionAdapter[ordered.Length];
        for (int i = 0; i < ordered.Length; i++)
        {
            var p = ordered[i];
            var name = new QName(p.Namespace, p.Local);
            string display = $"Q{{{p.Namespace}}}{p.Local}#{p.Min}" + (p.Max == p.Min ? "" : p.Max < 0 ? "..*" : ".." + p.Max);
            var resultCheck = p.ResultCheck;
            ExtensionFunctionAdapter adapter;
            var signatures = new List<(int, FunctionSignature)>();
            IReadOnlyList<string>? paramTypes = null;
            string? returnType = p.Options.ReturnTypeText;
            bool usesContext;
            if (p.Plan is { } plan)
            {
                usesContext = plan.NeedsContext;
                paramTypes = plan.Parameters.Select(c => c.Shape == Shape.Params ? c.XdmType + "..." : c.XdmType).ToArray();
                returnType = plan.Result.XdmType;
                int last = p.Max < 0 ? p.Min + _maxVariadicArity : p.Max;
                for (int a = p.Min; a <= last; a++) signatures.Add((a, plan.SignatureFor(a, resultCheck)));
                adapter = new ExtensionFunctionAdapter(name, display, usesContext, () => reflection ? plan.CreateReflectionInvoker(display) : plan.CompileExpressionTree(display), resultCheck, runtime);
            }
            else
            {
                usesContext = true;
                var raw = p.Raw!;
                if (p.Signature is { } sig) signatures.Add((p.Min, resultCheck != null ? new FunctionSignature(sig.ParamTypes, resultCheck) : sig));
                adapter = new ExtensionFunctionAdapter(name, display, true, () => (_, ec, args) => raw(ec!, args), resultCheck, runtime);
            }
            if (p.Options.StreamabilityValue == ExtensionStreamability.Motionless)
            {
                string? bad = signatures.Count == 0 ? ExtensionStreamabilityRules.CheckMotionless(null) : null;
                foreach (var (_, sg) in signatures) { bad ??= ExtensionStreamabilityRules.CheckMotionless(sg); }
                if (bad != null) throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"Extension function {display}: {bad}");
            }
            adapters[i] = adapter;
            descriptors[i] = new ExtensionFunctionDescriptor(name, p.Min, p.Max, paramTypes, p.Plan != null ? returnType : null, signatures, p.Plan?.UsesContext ?? false, p.Plan == null, p.Options, adapter.Invoke);
        }
        return new ExtensionFunctionSet(descriptors, adapters, _services, _detail, _namespaces);
    }
}

/// <summary>Registers functions inside one namespace block of <see cref="ExtensionFunctionSetBuilder.Namespace"/>.</summary>
public sealed partial class ExtensionNamespaceBuilder
{
    private readonly ExtensionFunctionSetBuilder _owner;
    private readonly string _namespace;

    internal ExtensionNamespaceBuilder(ExtensionFunctionSetBuilder owner, string ns) { _owner = owner; _namespace = ns; }

    /// <summary>The namespace URI of this block.</summary>
    public string NamespaceUri => _namespace;

    /// <summary>See <c>ExtensionFunctionSetBuilder.Function</c>.</summary>
    /// <param name="name">The local name of the function (an NCName).</param>
    /// <param name="function">The delegate that implements the function.</param>
    /// <param name="configure">Sets the options of the function, or <c>null</c> for the defaults.</param>
    /// <returns>This namespace builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="function"/> is <c>null</c>.</exception>
    /// <exception cref="ExtensionRegistrationException">The name is not an NCName, the function overlaps an earlier registration of the same name and arity, or its signature is not supported.</exception>
    [RequiresDynamicCode("Extension functions are bound with expression trees compiled at run time; not available under native AOT (see docs/extension-functions.md, Trimming and AOT).")]
    [RequiresUnreferencedCode("Extension functions are discovered and mapped by reflection over host types and members; trimming can remove what is needed: keep them (see docs/extension-functions.md, Trimming and AOT).")]
    public ExtensionNamespaceBuilder Function(string name, Delegate function, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddDelegate(_namespace, name, function, configure);
        return this;
    }

    /// <summary>See <see cref="ExtensionFunctionSetBuilder.RawFunction"/>.</summary>
    internal ExtensionNamespaceBuilder RawFunction(string name, int min, int max, Func<ExtensionContext, ISequence[], ISequence> function,
        FunctionSignature? signature = null, Action<ExtensionFunctionOptions>? configure = null)
    {
        _owner.AddRaw(_namespace, name, min, max, function, signature, configure);
        return this;
    }
}
