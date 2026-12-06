using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Formatting;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Xslt.XQuery;

namespace Xslt;

/// <summary>
/// Compiles XQuery 3.1 main modules: the optional prolog (version, namespaces, defaults, setters, decimal formats, options,
/// variables, functions, context item declaration) and the query body. Library modules and module imports are compiled by the module classes.
/// Static errors surface as <see cref="XPathStaticException"/> (XPST, XQST codes).
/// </summary>
public sealed class XQueryCompiler
{
    /// <summary>
    /// The static context the module is compiled under: host namespace bindings, base URI, collations, and the variables the host binds at
    /// run time (<see cref="StaticContext.VariableNames"/>; in XQuery every variable must be declared, so null means none besides the prolog's).
    /// </summary>
    public StaticContext StaticContext { get; set; } = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();

    /// <summary>
    /// The static base URI (a shortcut for the same property of <see cref="StaticContext"/>); a <c>declare base-uri</c> overrides it for URI resolution.
    /// Under a <see cref="Security"/> policy with base-relative file access its directory is the readable root of the query and of the modules it imports: that root is taken from this
    /// value as the host set it, never from a base URI declared in the query text.
    /// </summary>
    public string? StaticBaseUri
    {
        get => StaticContext.BaseUri;
        set => StaticContext = StaticContext.WithBaseUri(value);
    }

    /// <summary>Declares a variable the host supplies at run time without a prolog declaration (visible to the whole module).</summary>
    /// <param name="name">The expanded name of the variable.</param>
    /// <returns>This compiler, so calls can be chained.</returns>
    public XQueryCompiler DeclareVariable(QName name)
    {
        var names = StaticContext.VariableNames is { } existing ? new HashSet<QName>(existing) : [];
        names.Add(name);
        StaticContext = StaticContext.WithVariables(names);
        return this;
    }

    /// <summary>
    /// The security policy the compiled queries run under, or null for none (today's behaviour: no restriction on <c>fn:doc</c> and friends, see docs/security.md). It governs
    /// <c>fn:doc</c>, <c>fn:doc-available</c>, <c>fn:unparsed-text*</c> and <c>fn:json-doc</c> when no resolver answers, and the evaluation limits. A policy on the
    /// <see cref="XQueryContext"/> or <see cref="DynamicContext"/> given to a run takes precedence. A host <see cref="XQueryContext.DocumentResolver"/> stays trusted.
    /// </summary>
    public SecurityPolicy? Security { get; set; }

    /// <summary>
    /// The host extension functions the compiled queries can call, or null for none (the default: nothing is registered, nothing is allocated). Same semantics as
    /// <c>XsltCompilerOptions.ExtensionFunctions</c> and <c>StaticContext.WithExtensionFunctions</c>: the set is the allow-list (a function that is not registered is XPST0017), and a prolog
    /// <c>declare function ns:f($x) external;</c> binds by name and arity to a function of the set (XPST0017 when there is none). Imported library modules see the same set. A module
    /// loaded by <c>fn:load-xquery-module</c> sees only the functions flagged <c>VisibleInDynamicEvaluation</c>, as <c>xsl:evaluate</c> does.
    /// </summary>
    public ExtensionFunctionSet? ExtensionFunctions { get; set; }

    private StaticContext EffectiveStatic() =>
        ExtensionFunctions is { Functions.Count: > 0 } set && !StaticContext.ExtensionFunctions.Contains(set) ? StaticContext.WithExtensionFunctions(set) : StaticContext;

    private XQueryModuleHost NewHost() =>
        new(_moduleResolver, Security, null, ExtensionFunctions?.DynamicSubset(), HostScope);

    /// <summary>
    /// The access scope of the run this compiler works for (a module loaded by <c>fn:load-xquery-module</c>): what is compiled here reads below the roots of that run. Null for a
    /// compiler of a host, whose roots are the directory of <see cref="StaticBaseUri"/> as the host set it.
    /// </summary>
    internal XPath.Security.AccessScope? HostScope { get; set; }

    /// <summary>
    /// The scope the modules of one compilation are read under: fixed before the prolog is looked at, so a <c>declare base-uri</c> or a location hint resolves against the declared
    /// base URI but never makes another directory readable. <paramref name="location"/> is where the host says a library module came from.
    /// </summary>
    private XPath.Security.AccessScope? CompilationScope(string? location = null) =>
        Security == null ? null : HostScope?.Under(Security) ?? new XPath.Security.AccessScope(Security, [StaticContext.BaseUri, location]);

    private IModuleResolver? _moduleResolver;
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, ParsedModule> _moduleCache = new();

    /// <summary>
    /// Finds the library modules of <c>import module</c> declarations. A host resolver is trusted (it is not checked against <see cref="Security"/>).
    /// Null (the default): with a <see cref="Security"/> policy the location hints are read as files through the policy (<see cref="FileModuleResolver"/>);
    /// without a policy no module can be located and every import is XQST0059. The parsed library modules are cached by location for the lifetime of the compiler
    /// (<see cref="ClearModuleCache"/> drops them); setting the resolver also drops them.
    /// </summary>
    public IModuleResolver? ModuleResolver
    {
        get => _moduleResolver;
        set { _moduleResolver = value; _moduleCache.Clear(); }
    }

    /// <summary>Drops the parsed library modules kept for reuse (use after a module file changed).</summary>
    public void ClearModuleCache() => _moduleCache.Clear();

    /// <summary>Compiles <paramref name="query"/>. Throws <see cref="XPathStaticException"/> for static errors.</summary>
    /// <param name="query">The text of the main module.</param>
    /// <returns>The compiled query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The query has a static error.</exception>
    public XQueryExecutable Compile(string query) => Compile(query, CancellationToken.None);

    /// <summary>Compiles the query text read from <paramref name="query"/>.</summary>
    /// <param name="query">The reader with the query text; it is read to the end.</param>
    /// <param name="token">Cancels the reading and the compilation.</param>
    /// <returns>The compiled query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The query has a static error.</exception>
    /// <exception cref="SecurityPolicyException"><paramref name="token"/> was cancelled (<c>XSEC0004</c>).</exception>
    public XQueryExecutable Compile(TextReader query, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        return Compile(XPath.Security.LimitChecks.ReadToEnd(query, token), token);   // polls the token while reading
    }

    /// <summary>
    /// Compiles the query text in <paramref name="query"/> (UTF-8, a byte order mark is honoured; an <c>encoding</c> declaration of the version declaration is not used to re-decode it) with
    /// <paramref name="baseUri"/> as the static base URI (and, under a base-relative <see cref="Security"/> policy, the readable root of the query and its imports). A null <paramref name="baseUri"/>
    /// keeps the base URI of <see cref="StaticContext"/>. The compiler's own properties are not changed.
    /// </summary>
    /// <param name="query">The stream with the UTF-8 query text; it is read to the end and left open.</param>
    /// <param name="baseUri">The static base URI of the query, or <c>null</c> to keep the base URI of <see cref="StaticContext"/>.</param>
    /// <param name="token">Cancels the reading and the compilation.</param>
    /// <returns>The compiled query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The query has a static error.</exception>
    /// <exception cref="SecurityPolicyException"><paramref name="token"/> was cancelled (<c>XSEC0004</c>).</exception>
    public XQueryExecutable Compile(Stream query, Uri? baseUri, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        string text;
        using (var reader = new StreamReader(query, System.Text.Encoding.UTF8, true, 1024, leaveOpen: true)) text = XPath.Security.LimitChecks.ReadToEnd(reader, token);
        return baseUri == null ? Compile(text, token) : WithBaseUri(baseUri).Compile(text, token);
    }

    /// <summary>
    /// Compiles the query in the file <paramref name="location"/> (an absolute <c>file:</c> URI), which becomes its static base URI. The host named it, so it is not checked against
    /// <see cref="Security"/> (as with a <see cref="Stream"/> the host opened); see <see cref="Compile(Stream, Uri?, CancellationToken)"/> for the encoding.
    /// </summary>
    /// <param name="location">The absolute <c>file:</c> URI of the query file.</param>
    /// <param name="token">Cancels the reading and the compilation.</param>
    /// <returns>The compiled query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="location"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException"><paramref name="location"/> is not an absolute <c>file:</c> URI.</exception>
    /// <exception cref="XPathStaticException">The query has a static error.</exception>
    /// <exception cref="SecurityPolicyException"><paramref name="token"/> was cancelled (<c>XSEC0004</c>).</exception>
    public XQueryExecutable Compile(Uri location, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(location);
        if (!location.IsAbsoluteUri || !location.IsFile) throw new ArgumentException($"The location of the query must be an absolute file: URI, not '{location}'", nameof(location));
        using var stream = File.OpenRead(location.LocalPath);
        return Compile(stream, location, token);
    }

    /// <summary>A copy for one compilation with another base URI: same policy, extension functions, module resolver and run scope; the module cache is not shared.</summary>
    private XQueryCompiler WithBaseUri(Uri baseUri) =>
        new() { StaticContext = StaticContext.WithBaseUri(baseUri), Security = Security, ExtensionFunctions = ExtensionFunctions, _moduleResolver = _moduleResolver, HostScope = HostScope };

    /// <summary>
    /// As <see cref="Compile(string)"/>, with a cancellation token: a cancelled <paramref name="token"/> stops the compilation with <see cref="SecurityPolicyException"/>
    /// (<c>XSEC0004</c>), checked before parsing, every 256 tokens while parsing, after parsing and between the modules of the import chain (the imported modules are parsed with the same token); the analysis of one module is not interrupted in the middle. The compiler's properties
    /// are read when this method is called, and the executable keeps its own copies (the policy is an immutable value, the static context and the extension function set are immutable).
    /// </summary>
    /// <param name="query">The text of the main module.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="query"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The query has a static error, or is a library module (<c>XPST0003</c>).</exception>
    /// <exception cref="SecurityPolicyException"><paramref name="token"/> was cancelled (<c>XSEC0004</c>).</exception>
    public XQueryExecutable Compile(string query, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(query);
        XPath.Security.LimitChecks.ThrowIfCancelled(token);
        query = query.Replace("\r\n", "\n").Replace('\r', '\n'); // XML end-of-line handling
        var ns = StaticContext.Namespaces.Clone();
        var ast = XQueryParser.ParseModule(query, ns, StaticContext.Schema, token);
        XPath.Security.LimitChecks.ThrowIfCancelled(token);
        if (ast.IsLibrary) throw new XPathStaticException("XPST0003", "A library module cannot be evaluated as a query");
        IModuleResolver? resolver = _moduleResolver ?? (Security != null ? new FileModuleResolver(Security, CompilationScope()) : null);
        var main = ModuleProgram.Compile(query, ast, EffectiveStatic(), ns, resolver, _moduleCache, out var program, token: token);
        return new XQueryExecutable(main, program) { Security = Security, ModuleHost = NewHost(), RootBaseUri = StaticContext.BaseUri, HostScope = HostScope };
    }

    /// <summary>
    /// Compiles <paramref name="text"/> as a library module on its own (the compile step of <c>fn:load-xquery-module</c>). The module's imports are resolved as for
    /// <c>Compile</c> (<see cref="ModuleResolver"/>, else <see cref="Security"/>). <paramref name="location"/> is the absolute URI the text came from: the base URI of the
    /// module and the origin of its relative location hints. Throws <see cref="XPathStaticException"/> for static errors, XPST0003 when the text is a main module.
    /// </summary>
    /// <param name="text">The text of the library module.</param>
    /// <param name="location">The absolute URI the text came from, or <c>null</c>.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled library module.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The module has a static error, or is a main module (<c>XPST0003</c>).</exception>
    /// <exception cref="SecurityPolicyException"><paramref name="token"/> was cancelled (<c>XSEC0004</c>).</exception>
    public XQueryLibrary CompileLibrary(string text, string? location = null, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        XPath.Security.LimitChecks.ThrowIfCancelled(token);
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var ns = StaticContext.Namespaces.Clone();
        var ast = XQueryParser.ParseModule(normalized, ns, StaticContext.Schema, token);
        if (!ast.IsLibrary) throw new XPathStaticException("XPST0003", "A main module cannot be loaded as a library module");
        IModuleResolver? resolver = _moduleResolver ?? (Security != null ? new FileModuleResolver(Security, CompilationScope(location)) : null);
        var module = ModuleProgram.Compile(normalized, ast, EffectiveStatic(), ns, resolver, _moduleCache, out var program, location, location ?? "text:" + text, token);
        return new XQueryLibrary(module, program, NewHost());
    }
}

/// <summary>One <c>declare option</c> declaration of a query prolog.</summary>
/// <param name="Name">The expanded name of the option.</param>
/// <param name="Value">The string value of the option.</param>
public sealed record XQueryOption(QName Name, string Value);

/// <summary>A compiled query; immutable, evaluated with one <see cref="DynamicContext"/> per thread.</summary>
public sealed class XQueryExecutable
{
    private readonly QueryModule _module;
    private readonly ModuleProgram _program;

    internal XQueryExecutable(QueryModule module, ModuleProgram program) { _module = module; _program = program; }

    /// <summary>The policy of the compiler that made this query; applied to runs whose context carries none (each run gets its own document cache).</summary>
    public SecurityPolicy? Security { get; internal init; }

    /// <summary>The loader of <c>fn:load-xquery-module</c> for runs of this query: the compiler's module resolver and policy (an explicit loader on the run's context wins).</summary>
    internal XQueryModuleHost? ModuleHost { get; init; }

    /// <summary>The static base URI the host gave the compiler (before the prolog): its directory is the readable root of a run under a policy, whatever <c>declare base-uri</c> says.</summary>
    internal string? RootBaseUri { get; init; }

    /// <summary>The access scope of the run this query was compiled for, or null for a query of a host (see <c>XQueryCompiler.HostScope</c>).</summary>
    internal XPath.Security.AccessScope? HostScope { get; init; }

    /// <summary>
    /// Puts the run under its policy (the context's, else the compiler's) with the roots of the host: the built-in readers of <c>fn:doc</c>, <c>fn:unparsed-text*</c> and
    /// <c>fn:json-doc</c> and the default module loader read below <see cref="RootBaseUri"/> and the directories of the policy, never below a base URI the query declares.
    /// A new state per run, so the document cache is per run.
    /// </summary>
    private void Secure(DynamicContext c, CancellationToken token = default)
    {
        if (c.SecurityState is not XPath.Security.RootedSecurityState)
        {
            if ((c.Security ?? Security) is { } policy) c.SetRootedSecurity(policy, RootBaseUri, HostScope);
            else c.SetRootedSecurity(SecurityPolicy.Legacy, RootBaseUri, HostScope, isDefault: true);   // the default access rules, never an unpoliced read
        }
        c.AttachBudget(token);
    }

    /// <summary>Always false (XQuery Update is out of scope).</summary>
    public bool IsUpdating => false;

    /// <summary>The static context of the module after its prolog (namespaces, base URI, default collation, ...).</summary>
    public StaticContext StaticContext => _module.Static;

    /// <summary>The external variables the prolog declares (name and declared type, null when untyped).</summary>
    internal IReadOnlyList<(QName Name, SequenceType? Type, bool HasDefault)> ExternalVariables =>
        _module.Variables.Values.Where(v => v.External).Select(v => (v.Name, v.Type, v.Value != null)).ToArray();

    /// <summary>The options of the <c>declare option</c> declarations, in order.</summary>
    public IReadOnlyList<XQueryOption> Options => _module.Options.Select(o => new XQueryOption(o.Name, o.Value)).ToArray();

    /// <summary>
    /// Evaluates the query. The context item, its position and size and the variable bindings of <paramref name="context"/> are the dynamic
    /// context supplied by the host (external variables are taken from its bindings). Dynamic errors surface as <see cref="XPathDynamicException"/>.
    /// </summary>
    /// <param name="context">The dynamic context supplied by the host.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(DynamicContext context) => Evaluate(context, CancellationToken.None);

    /// <summary>
    /// As <see cref="Evaluate(DynamicContext)"/>, with an execution budget: <paramref name="token"/> cancels the run (<c>XSEC0004</c>), and a policy (the context's or the compiler's) that sets
    /// <c>MaxSteps</c>, <c>WallClockTimeout</c> or <c>MaxRecursionDepth</c> bounds it (<c>XSEC0003</c>). Each call gets its own budget; a context that already has one (a query run inside an XSLT run) keeps it.
    /// </summary>
    /// <param name="context">The dynamic context supplied by the host.</param>
    /// <param name="token">Cancels the run.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>) or a limit of the policy was exceeded (<c>XSEC0003</c>).</exception>
    public XdmSequence Evaluate(DynamicContext context, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(context);
        var m = _module;
        var run = new QueryRun(_program, context);
        var root = context.CloneWithStatic(m.Static);
        root.GlobalVariables = run.Resolve;
        if (ModuleHost != null && !root.HasExplicitXQueryLoader) root.XQueryLoader = ModuleHost;
        Secure(root, token);

        if (m.ContextItem is { } ci)
        {
            IItem? item = null;
            if (ci.External && context.ContextItem != null) item = context.ContextItem;
            else if (ci.Value != null)
            {
                var v = run.Initialize(ci.Value, m.Static, root);
                if (v.Count != 1) throw new XPathDynamicException("XPTY0004", "The value of the context item declaration is not a single item");
                item = v[0];
            }
            else throw new XPathDynamicException("XPDY0002", "The context item is declared external but no context item was supplied");
            if (ci.Type != null && !QueryModule.Matches(item, ci.Type, m.Static))
                throw new XPathDynamicException("XPTY0004", "The context item does not match the type of the context item declaration");
            root.ContextItem = item;
            if (!ReferenceEquals(item, context.ContextItem)) { root.Position = 1; root.Size = 1; }
        }
        // A context item declaration of a library module constrains the context item of the whole program (its type must match too).
        if (root.ContextItem is { } focusItem)
            foreach (var lib in _program.Modules)
                if (!ReferenceEquals(lib, m) && lib.ContextItem?.Type is { } libType && !QueryModule.Matches(focusItem, libType, lib.Static))
                    throw new XPathDynamicException("XPTY0004", $"The context item does not match the type of the context item declaration of the module '{lib.TargetNamespace}'");
        run.SetFocus(root.ContextItem);
        // A supplied value of a declared external variable replaces the host's raw binding: it is checked against the declared type, and the
        // body and the functions see the same value.
        foreach (var v in m.Variables.Values)
            if (v.External && run.IsSupplied(v.Name)) root.SetVariable(v.Name, run.ResolveVariable(v, root));

        using var formats = m.DecimalFormats.Count > 0 ? DecimalFormatScope.Use(m.DecimalFormats) : null;
        return XPathEvaluator.EvaluateToXdm(m.Ast.Body!, root);
    }

    // ------------------------------------------------------------------ query-output serialization

    /// <summary>
    /// The serialization parameters of this query: Serialization 3.1 defaults (the XML declaration is written unless omitted), then <c>output:parameter-document</c>, then
    /// the <c>declare option output:*</c> declarations, then <paramref name="parameters"/> (a parameter map of a host, which wins). Throws SEPM0016 for an invalid declared
    /// value, XQST0119 when the parameter document cannot be read, and the serializer's SESU/SEPM codes. The parameter document is read as <c>fn:doc</c> does
    /// (host <see cref="XQueryContext.DocumentResolver"/>, then the security policy).
    /// </summary>
    /// <param name="parameters">A serialization parameter map of the host, which wins over the query's own declarations, or <c>null</c>.</param>
    /// <param name="context">The run-time inputs used to read the parameter document, or <c>null</c> for none.</param>
    /// <returns>The resolved serialization parameters.</returns>
    public Xslt.SerializationParameters GetSerializationParameters(XdmMap? parameters = null, XQueryContext? context = null) =>
        XQueryOutput.Resolve(_module.Static, _module.Options, Dynamic(context), parameters);

    /// <summary>Serializes <paramref name="result"/> (the value of <see cref="Evaluate(DynamicContext)"/>) as text with the parameters of <see cref="GetSerializationParameters"/>.</summary>
    /// <param name="result">The sequence to serialize.</param>
    /// <param name="parameters">A serialization parameter map of the host, or <c>null</c>.</param>
    /// <param name="context">The run-time inputs used to resolve the parameters, or <c>null</c> for none.</param>
    /// <returns>The serialized text.</returns>
    public string Serialize(XdmSequence result, XdmMap? parameters = null, XQueryContext? context = null)
    {
        var dyn = Dynamic(context);
        return XQueryOutput.Serialize(result, XQueryOutput.Resolve(_module.Static, _module.Options, dyn, parameters), dyn.Security);
    }

    /// <summary>Serializes <paramref name="result"/> with explicit parameters, ignoring the query's output declarations.</summary>
    /// <param name="result">The sequence to serialize.</param>
    /// <param name="parameters">The serialization parameters to use.</param>
    /// <param name="context">The run-time inputs that carry the security policy, or <c>null</c> for none.</param>
    /// <returns>The serialized text.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <c>null</c>.</exception>
    public string Serialize(XdmSequence result, Xslt.SerializationParameters parameters, XQueryContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        return XQueryOutput.Serialize(result, parameters, Dynamic(context).Security);
    }

    /// <summary>Serializes <paramref name="result"/> to <paramref name="writer"/> (the encoding parameter only decides which characters are written as references).</summary>
    /// <param name="result">The sequence to serialize.</param>
    /// <param name="writer">The writer that receives the text.</param>
    /// <param name="parameters">A serialization parameter map of the host, or <c>null</c>.</param>
    /// <param name="context">The run-time inputs used to resolve the parameters, or <c>null</c> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <c>null</c>.</exception>
    public void Serialize(XdmSequence result, TextWriter writer, XdmMap? parameters = null, XQueryContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.Write(Serialize(result, parameters, context));
    }

    /// <summary>Serializes <paramref name="result"/> to <paramref name="stream"/> in the encoding of the <c>encoding</c> parameter (UTF-8 by default), with a byte order mark when <c>byte-order-mark</c> is yes.</summary>
    /// <param name="result">The sequence to serialize.</param>
    /// <param name="stream">The stream that receives the encoded bytes.</param>
    /// <param name="parameters">A serialization parameter map of the host, or <c>null</c>.</param>
    /// <param name="context">The run-time inputs used to resolve the parameters, or <c>null</c> for none.</param>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    public void Serialize(XdmSequence result, Stream stream, XdmMap? parameters = null, XQueryContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var dyn = Dynamic(context);
        var p = XQueryOutput.Resolve(_module.Static, _module.Options, dyn, parameters);
        var text = XQueryOutput.Serialize(result, p, dyn.Security);
        var enc = XQueryOutput.GetEncoding(p);
        var preamble = enc.GetPreamble();
        if (preamble.Length > 0) stream.Write(preamble);
        stream.Write(enc.GetBytes(text));
    }

    /// <summary>Evaluates the query and serializes the result to <paramref name="writer"/>.</summary>
    /// <param name="context">The run-time inputs of the query.</param>
    /// <param name="writer">The writer that receives the serialized result.</param>
    /// <param name="parameters">A serialization parameter map of the host, or <c>null</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="writer"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public void EvaluateToWriter(XQueryContext context, TextWriter writer, XdmMap? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        Serialize(Evaluate(context), writer, parameters, context);
    }

    /// <summary>Evaluates the query and serializes the result to <paramref name="stream"/>.</summary>
    /// <param name="context">The run-time inputs of the query.</param>
    /// <param name="stream">The stream that receives the encoded result.</param>
    /// <param name="parameters">A serialization parameter map of the host, or <c>null</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public void EvaluateToStream(XQueryContext context, Stream stream, XdmMap? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        Serialize(Evaluate(context), stream, parameters, context);
    }

    private DynamicContext Dynamic(XQueryContext? context)
    {
        var dyn = (context ?? new XQueryContext()).CreateDynamicContext();
        Secure(dyn);
        return dyn;
    }

    /// <summary>Evaluates with <paramref name="contextItem"/> as the context item and <paramref name="externals"/> bound as external variables.</summary>
    /// <param name="contextItem">The context item, or <c>null</c> for none.</param>
    /// <param name="externals">The values of the external variables by expanded name, or <c>null</c>.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(IItem? contextItem, IReadOnlyDictionary<QName, ISequence>? externals = null) =>
        Evaluate(new XQueryContext { ContextItem = contextItem, Variables = externals });

    /// <summary>
    /// As <see cref="Evaluate(IItem?, IReadOnlyDictionary{QName, ISequence}?)"/> under <paramref name="policy"/> (overrides that of the compiler for this run) and a cancellation <paramref name="token"/>.
    /// </summary>
    /// <param name="contextItem">The context item, or <c>null</c> for none.</param>
    /// <param name="policy">The security policy of this run.</param>
    /// <param name="token">Cancels the run.</param>
    /// <param name="externals">The values of the external variables by expanded name, or <c>null</c>.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(IItem? contextItem, SecurityPolicy policy, CancellationToken token = default, IReadOnlyDictionary<QName, ISequence>? externals = null)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return Evaluate(new XQueryContext { ContextItem = contextItem, Variables = externals, Security = policy }, token);
    }

    /// <summary>Evaluates against an <see cref="XQueryContext"/>.</summary>
    /// <param name="context">The run-time inputs of the query.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(XQueryContext context) => Evaluate(context.CreateDynamicContext());

    /// <summary>Evaluates against an <see cref="XQueryContext"/> with a cancellation token (see <see cref="Evaluate(DynamicContext, CancellationToken)"/>).</summary>
    /// <param name="context">The run-time inputs of the query.</param>
    /// <param name="token">Cancels the run.</param>
    /// <returns>The value of the query.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(XQueryContext context, CancellationToken token) => Evaluate(context.CreateDynamicContext(), token);
}

/// <summary>The run-time inputs of a query: the context item, external variable values and the document and collection resolvers.</summary>
public sealed class XQueryContext
{
    /// <summary>The initial context item; null when the query has none.</summary>
    public IItem? ContextItem { get; set; }

    /// <summary>Values of external variables by expanded name.</summary>
    public IReadOnlyDictionary<QName, ISequence>? Variables { get; set; }

    /// <summary>Resolver of <c>fn:doc</c> (see <see cref="DynamicContext.DocumentResolver"/>).</summary>
    public Func<string, INode?>? DocumentResolver { get; set; }

    /// <summary>Resolver of <c>fn:collection</c> (see <see cref="DynamicContext.CollectionResolver"/>).</summary>
    public Func<string?, ISequence?>? CollectionResolver { get; set; }

    /// <summary>The security policy of this run (overrides that of the compiler); null: the compiler's, if any. See <see cref="XQueryCompiler.Security"/>.</summary>
    public SecurityPolicy? Security { get; set; }

    /// <summary>The dynamic context this wrapper stands for.</summary>
    public DynamicContext CreateDynamicContext()
    {
        var dc = new DynamicContext(ContextItem) { DocumentResolver = DocumentResolver, CollectionResolver = CollectionResolver };
        if (Security != null) dc.Security = Security;
        if (Variables != null)
            foreach (var kv in Variables) dc.SetVariable(kv.Key, kv.Value);
        return dc;
    }
}
