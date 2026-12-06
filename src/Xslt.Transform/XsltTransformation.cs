using Xslt.XPath.Security;
using System.Runtime.ExceptionServices;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Xslt.Transform;

namespace Xslt;

/// <summary>The state of one run of a compiled stylesheet: inputs, handlers and the result. Not thread-safe; create one per run.</summary>
public sealed partial class XsltTransformation
{
    private readonly XsltExecutable _executable;

    private SecurityPolicyBuilder? _security;
    private SecurityPolicy _policy;

    internal XsltTransformation(XsltExecutable executable) { _executable = executable; _policy = executable.Policy; }

    /// <summary>The frozen policy of this run: the builder in <see cref="Security"/> when it was touched, else the compiler's policy (no allocation).</summary>
    internal SecurityPolicy Policy => _security?.Build() ?? _policy;

    internal void SetPolicy(SecurityPolicy policy) { _policy = policy; _security = null; }

    /// <summary>Security policy of this run (default: a copy of the compiler's). Applies to the built-in loaders only; supplied resolvers and handlers are trusted. See docs/security.md.</summary>
    public SecurityPolicyBuilder Security
    {
        get => _security ??= SecurityPolicyBuilder.From(_policy);
        set { _security = value; if (value == null) _policy = SecurityPolicy.Restricted; }
    }

    /// <summary>The initial context item (usually a document node, but any item); may be null when <see cref="InitialTemplate"/> is used.</summary>
    public IItem? InitialContextItem { get; set; }
    /// <summary>The initial mode; null selects the default mode.</summary>
    public QName? InitialMode { get; set; }
    /// <summary>When set, the run starts by calling this named template instead of applying templates to the context item.</summary>
    public QName? InitialTemplate { get; set; }
    /// <summary>
    /// Initial match selection: the items to which templates are applied in <see cref="InitialMode"/> instead of the context item
    /// (XSLT 3.0 "initial match selection"). The global context item is unaffected.
    /// </summary>
    public ISequence? InitialMatchSelection { get; set; }
    /// <summary>
    /// XSLT 3.0 "call function" entry point: the stylesheet function (public, with this name and as many parameters as
    /// <see cref="InitialFunctionArguments"/> has items) that is called instead of applying templates. A missing, private or wrong-arity
    /// function is XTDE0041. The result is <see cref="XdmResult.ResultSequence"/>, and wrapped as a document in the usual way. Only in XSLT 3.0 mode.
    /// </summary>
    public QName? InitialFunction { get; set; }
    /// <summary>The arguments of <see cref="InitialFunction"/>, in order; each is converted to the declared parameter type (XPTY0004 when that fails).</summary>
    public IList<ISequence> InitialFunctionArguments { get; } = new List<ISequence>();
    /// <summary>Non-tunnel parameters passed to the initial template or to the initial apply-templates.</summary>
    public IDictionary<QName, ISequence> TemplateParameters { get; } = new Dictionary<QName, ISequence>();
    /// <summary>Tunnel parameters supplied at the initial boundary; visible to tunnel parameters of the initial template rules (consumed once tunnel parameters exist).</summary>
    public IDictionary<QName, ISequence> TunnelParameters { get; } = new Dictionary<QName, ISequence>();
    /// <summary>Values of global parameters, by name.</summary>
    public IDictionary<QName, ISequence> Parameters { get; } = new Dictionary<QName, ISequence>();
    /// <summary>Sets the global parameter <paramref name="name"/> (a name in no namespace; use <see cref="Parameters"/> with a <see cref="QName"/> for a namespaced one). Any <see cref="XdmSequence"/> or item is an <see cref="ISequence"/>. Returns this transformation.</summary>
    /// <param name="name">The parameter name, in no namespace.</param>
    /// <param name="value">The parameter value.</param>
    /// <returns>This transformation, so calls can be chained.</returns>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>null</c> or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <c>null</c>.</exception>
    public XsltTransformation SetParameter(string name, ISequence value)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(value);
        Parameters[new QName("", name)] = value;
        return this;
    }
    /// <summary>Resolves absolute URIs for <c>doc()</c>, <c>document()</c> and source documents. Null: files are loaded from the file system.</summary>
    public Func<string, INode?>? DocumentResolver { get; set; }
    /// <summary>
    /// Opens the text for <c>unparsed-text()</c> and related functions for an absolute URI. Null: files are read from the file system under the security policy.
    /// </summary>
    public Func<Uri, TextReader>? UnparsedTextResolver { get; set; }
    /// <summary>Resolves <c>collection()</c>: receives the collection URI (null for the default collection), returns null when unknown.</summary>
    public Func<string?, ISequence?>? CollectionResolver { get; set; }
    /// <summary>The base output URI against which relative <c>xsl:result-document/@href</c> values are resolved.</summary>
    public Uri? BaseOutputUri { get; set; }
    /// <summary>Receives secondary results of <c>xsl:result-document</c> (not implemented yet).</summary>
    public Action<Uri, XdmResult>? ResultDocumentHandler { get; set; }
    /// <summary>Receives the text of every <c>xsl:message</c>.</summary>
    public Action<string>? MessageHandler { get; set; }
    /// <summary>Receives the content of every <c>xsl:message</c> as a document node (called before <see cref="MessageHandler"/>), for hosts that inspect structured messages.</summary>
    public Action<INode>? MessageNodeHandler { get; set; }
    /// <summary>
    /// Receives the warnings of the run: no template rule matches in a mode with <c>warning-on-no-match="yes"</c>, and several rules of equal
    /// rank match in a mode with <c>warning-on-multiple-match</c> (the default). Null: warnings are not reported.
    /// </summary>
    public Action<string>? WarningHandler { get; set; }

    /// <summary>Runs the transformation. Dynamic errors raise <see cref="XsltDynamicException"/> with the W3C code.</summary>
    public XdmResult Transform() => OnLargeStack(Run);

    /// <summary>Runs the transformation; cancelling <paramref name="cancellationToken"/> aborts it with XSEC0004 (see <see cref="CancellationToken"/>).</summary>
    /// <param name="cancellationToken">Cancels the run; it is stored in <see cref="CancellationToken"/>.</param>
    /// <returns>The result of the transformation.</returns>
    /// <exception cref="XsltDynamicException">A dynamic error occurred, or the run was cancelled (<c>XSEC0004</c>).</exception>
    public XdmResult Transform(CancellationToken cancellationToken)
    {
        CancellationToken = cancellationToken;
        return OnLargeStack(Run);
    }

    /// <summary>
    /// Cooperative cancellation of this run (also honoured by <c>TransformTo</c>): polled every 1024 execution steps, so it works only together with a
    /// token that can be cancelled; the run then fails with XSEC0004, which <c>xsl:try</c> does not catch. Default: none, and no cost.
    /// Together with <c>SecurityLimits.MaxSteps</c> and <c>WallClockTimeout</c> it forms the <see cref="XPath.Security.ExecutionBudget"/> of the run.
    /// </summary>
    public CancellationToken CancellationToken { get; set; }

    /// <summary>The budget shared with an enclosing run (for nested runs); null: the run creates its own from the policy limits and <see cref="CancellationToken"/>.</summary>
    internal XPath.Security.ExecutionBudget? SharedBudget { get; set; }

    // Templates recurse on the native stack: run on a pooled thread with a large stack so that deep (but legitimate) recursion works.
    private static T OnLargeStack<T>(Func<T> body) => LargeStackWorkers.Run(body);

    private XdmResult Run()
    {
        try { return RunCore(); }
        catch (OperationCanceledException) { throw XsltDynamicException.FromXPath(SecurityPolicyException.Cancelled("The transformation was cancelled")); }
        catch (XPathDynamicException e) { throw RedactedDynamic(e); }
        catch (XPathStaticException e) { throw RedactedStatic(e); }
        catch (XPathErrorException e) when (Policy.Redaction.RedactPaths && !ReferenceEquals(Redacted(e), e)) { throw e is XsltStaticException ? RedactedStatic(e) : RedactedDynamic(e); }
    }

    /// <summary>
    /// The access scope of the running or last run (used to hide its directories in error texts). Before a nested run (<see cref="NestingDepth"/> above 0) starts it holds
    /// the scope of the caller, set by <see cref="InheritAccess"/>: the run then gets the roots of that scope and adds none of its own.
    /// </summary>
    private AccessScope? _access;

    /// <summary>
    /// Nested runs (<c>fn:transform</c>): the readable and writable roots are those of <paramref name="caller"/>. Neither the base URI of the nested stylesheet nor the base URI of its
    /// source node or global context item, all of which the calling stylesheet chooses, becomes a root (docs/security.md, "Nested runs").
    /// </summary>
    internal void InheritAccess(AccessScope caller) => _access = caller;

    /// <summary>Nesting depth of this run inside <c>fn:transform</c> runs (0 for a top-level run; <c>SecurityLimits.MaxNestedTransforms</c>).</summary>
    internal int NestingDepth { get; set; }

    private XsltDynamicException RedactedDynamic(XPathErrorException e) => XsltDynamicException.FromXPath(Redacted(e));

    private XsltStaticException RedactedStatic(XPathErrorException e) => XsltStaticException.FromXPath(Redacted(e));

    /// <summary>With <c>RedactPaths</c> an error that leaves the run carries no absolute host path (the error itself is returned when the policy does not ask).</summary>
    private XPathErrorException Redacted(XPathErrorException e)
    {
        if (!Policy.Redaction.RedactPaths) return e;
        string text = _access?.Redact(e.Message) ?? PathRedactor.Redact(e.Message);
        if (text == e.Message) return e;
        var redacted = new XPathDynamicException(e.ErrorCode, text.StartsWith(e.ErrorCode + ": ", StringComparison.Ordinal) ? text[(e.ErrorCode.Length + 2)..] : text) { Value = e.Value };
        if (e.ExplicitErrorName is { } en) redacted.ErrorName = en;
        return redacted;
    }

    private XdmResult RunCore()
    {
        var model = _executable.Model;
        var run = new RunState { Model = model, Transformation = this };
        var policy = Policy;
        run.Budget = SharedBudget ?? ExecutionBudget.Create(policy.Limits, CancellationToken);   // null without a limit: no tick anywhere
        run.Policy = policy;
        // A top-level run reads below the directories of its stylesheet and of the initial context document (both named by the host). A nested run has the roots of its caller,
        // and none at all if no caller scope was handed over: it never derives a root from its own URIs, which the calling stylesheet supplied.
        run.Access = NestingDepth > 0
            ? (_access != null ? new AccessScope(_access, policy) : new AccessScope(policy, []))
            : new AccessScope(policy, [_executable.BaseUri, (InitialContextItem as XdmNode)?.BaseUri], BaseOutputUri ?? ResultDocumentInstruction.DefaultBase);
        run.Access.Budget = run.Budget;
        _access = run.Access;

        var extensionHost = CreateExtensionHost(run);   // Null without an active extension function set
        var rules = model.Whitespace;
        IItem? contextNode = InitialContextItem;
        if (model.StripInputAnnotations && contextNode is XdmNode { Document.HasTypeAnnotations: true } annotated)   // Input-type-annotations="strip"
            contextNode = annotated.Document.WithoutAnnotations().GetNode(annotated.Index);
        if (rules != null && contextNode is XdmNode xn) contextNode = SourceStripper.Strip(xn, rules);
        // xsl:global-context-item: a required item that is missing is XTDE3086, one of the wrong type XTTE0590; use="absent" drops the supplied item.
        if (model.GlobalContextItem is { } globalContext) contextNode = globalContext.Apply(contextNode, "the stylesheet", "XTDE3086");

        // Document resolution: the user resolver (trusted) with the policy-checked built-in loader as fallback (so the XPath library never
        // reads files on its own); strip-space is applied and results are cached for stability.
        var user = DocumentResolver;
        var access = run.Access;
        var cache = new Dictionary<(string, object?), INode?>();
        run.DocumentResolver = uri =>
        {
            // The xsl:strip-space declarations are those of the package whose code calls doc() or document().
            var active = run.Model.Whitespace;
            if (cache.TryGetValue((uri, active), out var cached)) return cached;
            var n = user?.Invoke(uri) ?? global::Xslt.XPath.Security.DefaultDocumentLoader.Load(uri, access);
            if (n != null && run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 && Uri.TryCreate(uri, UriKind.Absolute, out var readUri))
            {
                if (run.Results.Uris.Contains(readUri.AbsoluteUri)) throw new XsltDynamicException("XTDE1500", $"The URI {readUri} is both read and written by the transformation");
                run.Results.ReadUris.Add(readUri.AbsoluteUri);
            }
            if (n is XdmNode dn && active != null) n = SourceStripper.Strip(dn, active);
            cache[(uri, active)] = n;
            return n;
        };
        // The documents of a collection are stripped by the declarations of the package that calls collection().
        var strippedCollections = new Dictionary<(object, object), INode>();
        Func<string?, ISequence?>? CollectionFor(global::Xslt.Transform.Whitespace.SourceWhitespaceRules? packageRules)
        {
            var source = CollectionResolver;
            if (source == null || packageRules == null) return source;
            return uri =>
            {
                var found = source(uri);
                if (found == null) return null;
                var items = new List<IItem>();
                foreach (var item in found)
                {
                    if (item is XdmNode { Kind: NodeKind.Document } doc)
                    {
                        if (!strippedCollections.TryGetValue((doc.Document, packageRules), out var stripped)) strippedCollections[(doc.Document, packageRules)] = stripped = SourceStripper.Strip(doc, packageRules)!;   // never null for a document node
                        items.Add(stripped);
                    }
                    else items.Add(item);
                }
                return Seq.Of(items);
            };
        }

        var dynamicState = new global::Xslt.Transform.Grouping.DynamicState(run);
        DynamicContext NewGlobalContext(IItem? item, global::Xslt.Transform.Whitespace.SourceWhitespaceRules? packageRules)
        {
            var c = new DynamicContext(item);
            // One holder for the run; every copy shares it. With the loader of the XQuery engine (null, one static read, unless the host installed the engine). And the resolvers; still one allocation.
            c.Host = HostServices.ForRun(new global::Xslt.Transform.Functions.FnTransformHook(_executable, policy, run, NestingDepth), new SecurityState(policy, xsltRun: true), RunLimits.For(policy.Limits, run.Budget), XQueryHookRegistry.ForRun(policy, run.Budget, run.Access),
                run.DocumentResolver, CollectionFor(packageRules), global::Xslt.Transform.Functions.PolicyTextResolver.Instance);
            _ = c.CurrentDateTime; // fix "now" once: every cloned context copies it, so current-dateTime() is stable for the run
            c.SetVariable(CurrentHolder.VariableName, run.Current);
            c.SetVariable(global::Xslt.Transform.Text.RegexGroupHolder.VariableName, run.RegexGroups);
            c.SetVariable(global::Xslt.Transform.Functions.Defined.RunStateHolder.VariableName, new global::Xslt.Transform.Functions.Defined.RunStateHolder(run));
            c.SetVariable(global::Xslt.Transform.Grouping.DynamicState.VariableName, dynamicState);   // current group, key indexes
            c.SetVariable(RunHolder.VariableName, new RunHolder(run));
            if (extensionHost != null) c.SetVariable(XPath.Extensions.ExtensionRunHost.VariableName, extensionHost);
            return c;
        }
        var gc = NewGlobalContext(contextNode, null);
        global::Xslt.Transform.Text.RegexGroupHolder.Active = run.RegexGroups;
        run.GlobalContext = gc;
        RunGlobalContext = gc;

        // XSLT 3.0 packages: the used packages have their own models and global variables (and no global context item); the top-level package is the last.
        var packageModels = model.UsedPackages;
        if (packageModels.Count > 0)
        {
            // A used package has no global context item: if it requires one (use="required"), that is an error (XTTE0590).
            foreach (var used in packageModels)
                if (used.GlobalContextItem is { Use: global::Xslt.Transform.Static.ContextItemUse.Required })
                    throw new XsltDynamicException("XTTE0590", "A used package declares a required global context item, but a used package has none");
            var all = packageModels.Append(model).ToList();
            run.PackageRuntimes = new global::Xslt.Transform.Packages.PackageRuntime[all.Count];
            foreach (var m in all) run.PackageRuntimes[m.Handle!.Index] = new global::Xslt.Transform.Packages.PackageRuntime(m, ReferenceEquals(m, model) ? gc : NewGlobalContext(null, m.Whitespace));
            foreach (var m in all)
            {
                var mgc = run.PackageRuntimes[m.Handle!.Index].GlobalContext;
                foreach (var (variable, from) in m.ImportedVariables)
                    if (run.PackageRuntimes[from.Index].GlobalContext.TryGetVariable(variable, out var shared)) mgc.SetVariable(variable, shared);
                InitializeGlobals(run, m, mgc, ReferenceEquals(m, model) ? contextNode : null);
            }
        }
        else InitializeGlobals(run, model, gc, contextNode);
        // the bindings of the global contexts are complete; with many globals a lookup is one hash probe instead of a walk (no effect below 24 bindings).
        if (run.PackageRuntimes != null) foreach (var pr in run.PackageRuntimes) pr.GlobalContext.IndexVariables();
        else gc.IndexVariables();

        if (InitialFunction is { } initialFunction && model.ProcessorVersion == XsltProcessorVersion.Xslt30)
            return CallInitialFunction(run, model, initialFunction);

        var output = model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? ParameterDocuments.Apply(model.Output, run) : model.Output;
        if (RawResult) output = output with { BuildTreeRaw = false };
        var sink = FinalSinks.Limit(CreatePrincipalSink(model, output), run.OutputLimit, output.CharacterMap);
        // The initial mode: #unnamed is the unnamed mode, #default (and no initial mode at all) the default-mode of the package (the unnamed mode when it declares none).
        QName mode = InitialMode is { } im && !(im.Namespace.Length == 0 && im.Local == "#default") ? ModeNames.Normalize(im) : model.Package?.TopDefaultMode ?? ModeNames.Default;
        // No initial template, no initial match selection and no context item: run the default initial template xsl:initial-template (XSLT 3.0 2.3).
        QName? initialTemplate = InitialTemplate;
        bool xslt20 = model.ProcessorVersion == XsltProcessorVersion.Xslt20;
        // XSLT 2.0 (2.3): an initial mode together with an initial named template is an error; XSLT 3.0 allows both.
        if (xslt20 && initialTemplate != null && InitialMode != null)
            throw new XsltDynamicException("XTDE0047", "The invocation specifies both an initial mode and an initial template");
        if (initialTemplate == null && InitialMatchSelection == null && contextNode == null)
        {
            var defaultName = new QName(XsltNs.Uri, "initial-template", "xsl");
            if (model.NamedTemplates.ContainsKey(defaultName)) initialTemplate = defaultName;
        }
        if (initialTemplate == null && !model.HasMode(mode))
            throw new XsltDynamicException("XTDE0045", $"The initial mode '{mode}' is not named by any template");
        run.InitialTunnelParameters = TunnelParameters.Count == 0 ? null : new Dictionary<QName, ISequence>(TunnelParameters);
        run.Tunnel = run.InitialTunnelParameters;
        var passed = TemplateParameters.Count == 0 ? null : new Dictionary<QName, ISequence>(TemplateParameters);
        if (initialTemplate is { } name)
        {
            if (!model.NamedTemplates.TryGetValue(name, out var rule) || !rule.IsPublic)
                throw new XsltDynamicException("XTDE0040", $"The initial named template '{name}' does not exist or is not public");
            // XSLT 2.0: the initial template must not have required parameters (the host cannot supply any); 3.0 accepts supplied ones.
            foreach (var rp in rule.Params)
                if (rp.Required && (xslt20 || passed == null || !passed.ContainsKey(rp.Name)))
                    throw new XsltDynamicException(xslt20 ? "XTDE0060" : "XTDE0700", $"The initial template '{name}' has the required parameter ${rp.Name}, for which no value was supplied");
            run.Current.Value = contextNode;
            rule.Invoke(run, contextNode, 1, 1, mode, passed, sink);
        }
        else if (InitialMatchSelection is { } selection)
        {
            var ctx = new ExecContext(run, gc.WithFocus(contextNode, 1, 1), mode, null);
            selection = StripInitialSelection(selection, model.Whitespace);
            TemplateExecution.Apply(ctx, selection, mode, passed, sink);
        }
        else
        {
            if (contextNode == null && xslt30Mode(model))
            {
                // A processor that evaluates the global variables up front reports their errors first (glob-cxt-item-003: use="absent" and a variable that uses the context item).
                foreach (var g in model.Globals)
                    if (gc.TryGetVariable(g.Name, out var forced)) _ = forced.Count;
            }
            if (contextNode == null)
                throw InitialMode != null && xslt30Mode(model) ? new XsltDynamicException("XTDE0044", "An initial mode is given but there is neither an initial match selection nor a global context item")
                    : new XsltDynamicException("XTDE0040", "No initial context item and no initial template: nothing to transform");
            var ctx = new ExecContext(run, gc.WithFocus(contextNode, 1, 1), mode, null);
            TemplateExecution.Apply(ctx, XdmSequence.Of(contextNode), mode, passed, sink);
        }
        if (run.Results.Principal is { } principal)
        {
            if (sink.HasContent) throw new XsltDynamicException("XTDE1490", "A final result tree is written to the principal result URI both implicitly and by xsl:result-document");
            return principal;
        }
        return sink.Complete(output);
    }

    /// <summary>The call-function entry point: calls the public stylesheet function and wraps its result like a sequence constructor result.</summary>
    private XdmResult CallInitialFunction(RunState run, StylesheetModel model, QName name)
    {
        var args = InitialFunctionArguments.ToArray();
        if (!model.UserFunctions.TryGetValue((name, args.Length), out var slot) || slot.Winner is not { IsPublic: true } function)
            throw new XsltDynamicException("XTDE0041", $"The initial function {name}#{args.Length} does not exist or is not public");
        _principalFallback = "initial-function";
        var result = function.Call(run, args, "XPTY0004");
        var output = model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? ParameterDocuments.Apply(model.Output, run) : model.Output;
        var sink = FinalSinks.Limit(FinalSinks.Create(output, null, model.ProcessorVersion == XsltProcessorVersion.Xslt30, model.SchemaAware), run.OutputLimit, output.CharacterMap);
        foreach (var item in result) sink.Item(item);
        var wrapped = sink.Complete(output);
        wrapped.ResultSequence = result;
        return wrapped;
    }

    /// <summary>Binds the global variables and parameters of a package: a supplied parameter value, else a value that is computed when it is first used.</summary>
    private void InitializeGlobals(RunState run, StylesheetModel m, DynamicContext gc, IItem? contextNode)
    {
        foreach (var g in m.Globals)
        {
            ISequence value;
            if (g.IsParam && Parameters.TryGetValue(g.Name, out var supplied)) value = g.Supplied(supplied);
            else if (g.IsParam && g.Required) throw new XsltDynamicException("XTDE0050", $"No value supplied for the required stylesheet parameter ${g.Name}");
            else
            {
                var captured = g;
                value = new LazyValue(() => EvaluateGlobal(run, captured, contextNode), g.Name.ToString());
            }
            gc.SetVariable(g.Name, value);
        }
    }

    private static bool xslt30Mode(StylesheetModel model) => model.ProcessorVersion == XsltProcessorVersion.Xslt30;

    private static ISequence EvaluateGlobal(RunState run, GlobalVariable g, IItem? contextNode)
    {
        using var inPackage = run.EnterPackage(g.Owner);
        // Only the top-level package has a global context item.
        if (run.PackageRuntimes != null && g.Owner != null && g.Owner.Index != run.PackageRuntimes.Length - 1) contextNode = null;
        var holder = run.Current;
        var saved = holder.Value;
        var savedTunnel = run.Tunnel;
        holder.Value = contextNode;
        run.Tunnel = null; // a global variable never sees the tunnel parameters of whichever template happens to force it
        try
        {
            var ctx = new ExecContext(run, run.GlobalContext.WithFocus(contextNode, 1, 1), ModeNames.Default, null);
            if (g.Original is { } original)   // an overriding variable: $xsl:original is the value of the declaration it overrides
                ctx.Bind(global::Xslt.Transform.Packages.PackageLinker.OriginalName, new LazyValue(() => EvaluateGlobal(run, original, contextNode), "xsl:original"));
            return g.Evaluate(ctx);
        }
        finally { holder.Value = saved; run.Tunnel = savedTunnel; }
    }
}
