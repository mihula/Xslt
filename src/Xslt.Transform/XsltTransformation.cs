using System.Runtime.ExceptionServices;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Security;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform;

/// <summary>The state of one run of a compiled stylesheet: inputs, handlers and the result. Not thread-safe; create one per run.</summary>
public sealed class XsltTransformation
{
    private readonly XsltExecutable _executable;

    internal XsltTransformation(XsltExecutable executable) { _executable = executable; Security = executable.Security.Clone(); }

    /// <summary>Security policy of this run (default: a copy of the compiler's). Applies to the built-in loaders only; supplied resolvers and handlers are trusted. See docs/security.md.</summary>
    public XsltSecurityOptions Security { get; set; }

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
    /// <summary>Tunnel parameters supplied at the initial boundary; visible to tunnel parameters of the initial template rules (consumed once tunnel parameters exist, WP-B2).</summary>
    public IDictionary<QName, ISequence> TunnelParameters { get; } = new Dictionary<QName, ISequence>();
    /// <summary>Values of global parameters, by name.</summary>
    public IDictionary<QName, ISequence> Parameters { get; } = new Dictionary<QName, ISequence>();
    /// <summary>Resolves absolute URIs for <c>doc()</c>, <c>document()</c> and source documents. Null: files are loaded from the file system.</summary>
    public Func<string, INode?>? DocumentResolver { get; set; }
    public Func<Uri, TextReader>? UnparsedTextResolver { get; set; }
    /// <summary>Resolves <c>collection()</c>: receives the collection URI (null for the default collection), returns null when unknown.</summary>
    public Func<string?, ISequence?>? CollectionResolver { get; set; }
    /// <summary>The base output URI against which relative <c>xsl:result-document/@href</c> values are resolved (WP-B6).</summary>
    public Uri? BaseOutputUri { get; set; }
    /// <summary>Receives secondary results of <c>xsl:result-document</c> (not implemented yet, WP-B6).</summary>
    public Action<Uri, XdmResult>? ResultDocumentHandler { get; set; }
    /// <summary>Receives the text of every <c>xsl:message</c>.</summary>
    public Action<string>? MessageHandler { get; set; }
    /// <summary>Receives the content of every <c>xsl:message</c> as a document node (called before <see cref="MessageHandler"/>), for hosts that inspect structured messages.</summary>
    public Action<INode>? MessageNodeHandler { get; set; }

    /// <summary>Runs the transformation. Dynamic errors raise <see cref="XsltDynamicException"/> with the W3C code.</summary>
    public XdmResult Transform()
    {
        // Templates recurse on the native stack: run on a thread with a large stack so that deep (but legitimate) recursion works.
        XdmResult? result = null;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try { result = Run(); }
            catch (Exception e) { error = ExceptionDispatchInfo.Capture(e); }
        }, 256 * 1024 * 1024);
        thread.Start();
        thread.Join();
        error?.Throw();
        return result!;
    }

    private XdmResult Run()
    {
        try { return RunCore(); }
        catch (XPathException e) { throw XsltDynamicException.FromXPath(e); }
        catch (XPathStaticException e) { throw XsltStaticException.FromXPath(e); }
    }

    private XdmResult RunCore()
    {
        var model = _executable.Model;
        var run = new RunState { Model = model, Transformation = this };
        var security = Security ?? new XsltSecurityOptions();
        run.Access = new AccessScope(security.Clone(), [_executable.BaseUri, (InitialContextItem as XdmNode)?.BaseUri], BaseOutputUri ?? ResultDocumentInstruction.DefaultBase);

        var rules = model.Whitespace;
        IItem? contextNode = InitialContextItem;
        if (rules != null && contextNode is XdmNode xn) contextNode = SourceStripper.Strip(xn, rules);
        // xsl:global-context-item (S1): a required item that is missing is XTDE3086, one of the wrong type XTTE0590; use="absent" drops the supplied item.
        if (model.GlobalContextItem is { } globalContext) contextNode = globalContext.Apply(contextNode, "the stylesheet", "XTDE3086");

        // Document resolution: the user resolver (trusted) with the policy-checked built-in loader as fallback (so the XPath library never
        // reads files on its own); strip-space is applied and results are cached for stability.
        var user = DocumentResolver;
        var access = run.Access;
        var cache = new Dictionary<string, INode?>();
        run.DocumentResolver = uri =>
        {
            if (cache.TryGetValue(uri, out var cached)) return cached;
            var n = user?.Invoke(uri) ?? DefaultDocumentLoader.Load(uri, access);
            if (n is XdmNode dn && rules != null) n = SourceStripper.Strip(dn, rules);
            cache[uri] = n;
            return n;
        };

        var gc = new DynamicContext(contextNode) { DocumentResolver = run.DocumentResolver, CollectionResolver = CollectionResolver };
        _ = gc.CurrentDateTime; // fix "now" once: every cloned context copies it, so current-dateTime() is stable for the run
        gc.SetVariable(CurrentHolder.VariableName, run.Current);
        gc.SetVariable(Text.RegexGroupHolder.VariableName, run.RegexGroups);
        Text.RegexGroupHolder.Active = run.RegexGroups;
        gc.SetVariable(Functions.Defined.RunStateHolder.VariableName, new Functions.Defined.RunStateHolder(run));
        gc.SetVariable(Grouping.DynamicState.VariableName, new Grouping.DynamicState(run));   // WP-B3: current group, key indexes
        gc.SetVariable(RunHolder.VariableName, new RunHolder(run));
        run.GlobalContext = gc;

        foreach (var g in model.Globals)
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

        if (InitialFunction is { } initialFunction && model.ProcessorVersion == XsltProcessorVersion.Xslt30)
            return CallInitialFunction(run, model, initialFunction);

        var output = model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? ParameterDocuments.Apply(model.Output, run) : model.Output;
        var sink = FinalSinks.Create(output, null, model.ProcessorVersion == XsltProcessorVersion.Xslt30);
        QName mode = InitialMode is { } im ? ModeNames.Normalize(im) : ModeNames.Default;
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
            if (!model.NamedTemplates.TryGetValue(name, out var rule))
                throw new XsltDynamicException("XTDE0040", $"The initial named template '{name}' does not exist");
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
            TemplateExecution.Apply(ctx, selection, mode, passed, sink);
        }
        else
        {
            if (contextNode == null)
                throw new XsltDynamicException("XTDE0040", "No initial context item and no initial template: nothing to transform");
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

    /// <summary>The call-function entry point (S1): calls the public stylesheet function and wraps its result like a sequence constructor result.</summary>
    private XdmResult CallInitialFunction(RunState run, StylesheetModel model, QName name)
    {
        var args = InitialFunctionArguments.ToArray();
        if (!model.UserFunctions.TryGetValue((name, args.Length), out var slot) || slot.Winner is not { IsPublic: true } function)
            throw new XsltDynamicException("XTDE0041", $"The initial function {name}#{args.Length} does not exist or is not public");
        var result = function.Call(run, args, "XPTY0004");
        var output = model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? ParameterDocuments.Apply(model.Output, run) : model.Output;
        var sink = FinalSinks.Create(output, null, model.ProcessorVersion == XsltProcessorVersion.Xslt30);
        foreach (var item in result) sink.Item(item);
        var wrapped = sink.Complete(output);
        wrapped.ResultSequence = result;
        return wrapped;
    }

    private static ISequence EvaluateGlobal(RunState run, GlobalVariable g, IItem? contextNode)
    {
        var holder = run.Current;
        var saved = holder.Value;
        var savedTunnel = run.Tunnel;
        holder.Value = contextNode;
        run.Tunnel = null; // a global variable never sees the tunnel parameters of whichever template happens to force it
        try
        {
            var ctx = new ExecContext(run, run.GlobalContext.WithFocus(contextNode, 1, 1), ModeNames.Default, null);
            return g.Evaluate(ctx);
        }
        finally { holder.Value = saved; run.Tunnel = savedTunnel; }
    }
}
