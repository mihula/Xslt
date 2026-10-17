using Xslt.XPath.Security;
using System.Text;
using Xslt.Transform.Compilation;
using Xslt.Transform.Packages;
using Xslt.Transform.Serialization;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Functions;

/// <summary>
/// <c>fn:transform</c> (F&amp;O 3.1 section 14.7.1) for the XPath library, which cannot depend on this assembly: the hook compiles and runs a nested
/// stylesheet and delivers the result map. Installed on the global context of every run and, for contexts the engine does not create (static
/// evaluation), through <see cref="TransformHookRegistry.Default"/>.
/// </summary>
/// <remarks>
/// Containment (docs/security.md, "Nested runs"): the nested stylesheet is compiled and run below the readable roots of its caller, which is the run that calls the function
/// (<paramref name="run"/>) or, for an expression evaluated outside a run, the scope of the calling context. The options that carry a URI (<c>stylesheet-base-uri</c>,
/// <c>stylesheet-location</c>, <c>base-output-uri</c>, the base URIs of <c>stylesheet-node</c>, <c>source-node</c> and <c>global-context-item</c>) and the static base URI of the call
/// resolve relative references and name things; none of them creates or widens a root.
/// </remarks>
internal sealed class FnTransformHook(XsltExecutable? parent, XPath.Security.SecurityPolicy? runSecurity = null, Runtime.RunState? run = null, int depth = 0, XPath.Security.SecurityPolicy? fallback = null) : ITransformHook
{
    private const string Fn = "fn:transform";

    /// <summary>Makes the hook available to every <see cref="DynamicContext"/> without an explicit one (idempotent).</summary>
    public static void RegisterDefault() => TransformHookRegistry.Default ??= new FnTransformHook(null);

    /// <summary>Installs the process-wide hook with <paramref name="fallback"/> as the policy of an evaluation that carries none (replaces an earlier installation).</summary>
    public static void Register(XPath.Security.SecurityPolicy fallback) => TransformHookRegistry.Default = new FnTransformHook(null, fallback: fallback);

    public ISequence Transform(XdmMap options, DynamicContext c)
    {
        // SEC10b (RS-03): an evaluation that carries no policy (a host-evaluated XPath or XQuery context) gets the policy the host registered, else Restricted, which switches fn:transform off. There is no silent Legacy.
        var policy = runSecurity ?? c.Security ?? parent?.Policy ?? fallback ?? XPath.Security.SecurityPolicy.Restricted;
        // SEC9: the switch, the nesting bound and the shared budget come before anything of the options is looked at. XSEC* errors are never recoverable.
        if (!policy.Features.HasFlag(SecurityFeatures.FnTransform)) throw SecurityPolicyException.FeatureDisabled("fn:transform is disabled by the security policy");
        if (policy.Limits.MaxNestedTransforms is { } maxNested && depth >= maxNested) throw SecurityPolicyException.LimitExceeded($"fn:transform is nested deeper than {maxNested} levels (MaxNestedTransforms)");
        var budget = run?.Budget;
        budget?.Tick();
        // The roots of the caller: those of the calling run, else those of the calling context (the roots its host fixed, or the directory of the host's static base URI).
        var access = run != null ? run.Access.Under(policy) : PolicyAccess.ScopeFor(c, policy);
        try { return Run(options, c, policy, budget, access); }
        catch (XPathErrorException e) when (e is not XPathDynamicException) { throw new XPathDynamicException(e.ErrorCode, e.Message); }
    }

    // ------------------------------------------------------------------ option access

    private static XPathDynamicException TypeError(string option, string expected) => new("XPTY0004", $"{Fn}: the option '{option}' must be {expected}");
    private static XPathDynamicException Invalid(string message, string code = "FOXT0002") => new(code, $"{Fn}: {message}");

    private static ISequence? Opt(XdmMap o, string name) => o.TryGet(XsString.Of(name), out var v) ? v : null;

    private static string? StringOpt(XdmMap o, string name)
    {
        var v = Opt(o, name);
        if (v == null) return null;
        // function conversion rules: nodes are atomized and untyped values become strings
        if (v.Count == 1 && v[0] is INode) v = Atomics.AtomizeToSequence(v);
        if (v.Count != 1 || v[0] is not (XsString or XsUntypedAtomic or XsAnyUri)) throw TypeError(name, "a single xs:string");
        return v[0].StringValue;
    }

    private static bool? BoolOpt(XdmMap o, string name)
    {
        var v = Opt(o, name);
        if (v == null) return null;
        if (v.Count != 1 || v[0] is not XsBoolean b) throw TypeError(name, "a single xs:boolean");
        return b.Value;
    }

    private static QName? QNameOpt(XdmMap o, string name)
    {
        var v = Opt(o, name);
        if (v == null) return null;
        if (v.Count != 1 || v[0] is not XsQName q) throw TypeError(name, "a single xs:QName");
        return q.Value;
    }

    private static XdmMap? MapOpt(XdmMap o, string name)
    {
        var v = Opt(o, name);
        if (v == null) return null;
        if (v.Count != 1 || v[0] is not XdmMap m) throw TypeError(name, "a map");
        return m;
    }

    /// <summary>A map from xs:QName to values; a key of another type is the error FOXT0002.</summary>
    private static List<(QName Name, ISequence Value)>? QNameMapOpt(XdmMap o, string name)
    {
        var m = MapOpt(o, name);
        if (m == null) return null;
        var list = new List<(QName, ISequence)>();
        foreach (var e in m.Entries)
        {
            if (e.Key is not XsQName q) throw Invalid($"the keys of the option '{name}' must be xs:QName values");
            list.Add((q.Value, e.Value));
        }
        return list;
    }

    // ------------------------------------------------------------------ the function

    private ISequence Run(XdmMap o, DynamicContext c, XPath.Security.SecurityPolicy policy, ExecutionBudget? budget, AccessScope access)
    {
        // ---- option validation
        decimal version = 3.0m;
        if (Opt(o, "xslt-version") is { } vs)
        {
            if (vs.Count != 1 || vs[0] is not (XsDecimal or XsInteger)) throw TypeError("xslt-version", "a single xs:decimal");
            version = decimal.Parse(vs[0].StringValue, System.Globalization.CultureInfo.InvariantCulture);
            if (version < 2.0m || version >= 4.0m) throw Invalid($"no XSLT {vs[0].StringValue} processor is available", "FOXT0001");
        }
        string delivery = StringOpt(o, "delivery-format") ?? "document";
        if (delivery is not ("document" or "serialized" or "raw")) throw Invalid($"unknown delivery-format '{delivery}'");
        if (delivery == "raw" && version < 3.0m) throw Invalid("delivery-format 'raw' needs an XSLT 3.0 processor");
        _ = BoolOpt(o, "cache");
        if (Opt(o, "vendor-options") is { } vo && !(vo.Count == 1 && vo[0] is XdmMap)) throw TypeError("vendor-options", "a map");

        string? staticBase = c.Static.BaseUri;
        string? stylesheetBase = StringOpt(o, "stylesheet-base-uri");
        string? baseOutput = StringOpt(o, "base-output-uri");
        if (baseOutput != null) baseOutput = ResolveAgainst(staticBase, baseOutput, "base-output-uri");
        if (stylesheetBase != null) stylesheetBase = ResolveAgainst(staticBase, stylesheetBase, "stylesheet-base-uri");

        var staticParams = QNameMapOpt(o, "static-params");
        var stylesheetParams = QNameMapOpt(o, "stylesheet-params");
        var templateParams = QNameMapOpt(o, "template-params");
        var tunnelParams = QNameMapOpt(o, "tunnel-params");
        var initialTemplate = QNameOpt(o, "initial-template");
        var initialMode = QNameOpt(o, "initial-mode");
        var initialFunction = QNameOpt(o, "initial-function");
        var requested = MapOpt(o, "requested-properties");
        XdmFunctionItem? postProcess = null;
        if (Opt(o, "post-process") is { } pp)
        {
            if (pp.Count != 1 || pp[0] is not XdmFunctionItem { Arity: 2 } f) throw TypeError("post-process", "a function with two parameters");
            postProcess = f;
        }
        ISequence? sourceNode = Opt(o, "source-node");
        if (sourceNode != null && !(sourceNode.Count == 1 && sourceNode[0] is INode)) throw TypeError("source-node", "a single node");
        ISequence? matchSelection = Opt(o, "initial-match-selection");
        ISequence? globalContext = Opt(o, "global-context-item");
        if (globalContext != null && globalContext.Count != 1) throw TypeError("global-context-item", "a single item");
        XdmArray? functionParams = null;
        if (Opt(o, "function-params") is { } fp)
        {
            if (fp.Count != 1 || fp[0] is not XdmArray arr) throw TypeError("function-params", "an array");
            functionParams = arr;
        }
        var serializationParams = Opt(o, "serialization-params");
        if (serializationParams != null && !(serializationParams.Count == 1 && serializationParams[0] is XdmMap or INode)) throw TypeError("serialization-params", "a map or an output:serialization-parameters element");

        // ---- consistency of the options
        if (sourceNode != null && matchSelection != null) throw Invalid("source-node and initial-match-selection are mutually exclusive");
        if (initialMode != null && initialTemplate != null) throw Invalid("initial-mode and initial-template are mutually exclusive");
        if (initialFunction != null && (initialTemplate != null || initialMode != null || matchSelection != null)) throw Invalid("initial-function excludes the other initial options");
        if (initialFunction != null && functionParams == null) throw Invalid("initial-function needs function-params");
        if (requested != null && !RequestedPropertiesAvailable(requested)) throw Invalid("the requested processor properties are not available", "FOXT0001");

        // ---- the stylesheet
        var (executable, source) = Compile(o, c, staticBase, stylesheetBase, staticParams, policy, access);

        // ---- the run
        var t = executable.CreateTransformation();
        // SEC9: the nested run has the policy of its caller (narrowed by the executable's own, which is the same object today, so it can never widen), the SAME budget (fuel, deadline, token), and counts one level deeper.
        t.SetPolicy(policy.NarrowedBy(executable.Policy));
        t.InheritAccess(access);   // the roots of the caller; the base URIs of the nested stylesheet and of its source are not roots
        t.SharedBudget = budget;
        t.NestingDepth = depth + 1;
        t.RawResult = delivery == "raw";
        t.DocumentResolver = c.DocumentResolver;
        t.CollectionResolver = c.CollectionResolver;
        if (baseOutput != null && Uri.TryCreate(baseOutput, UriKind.Absolute, out var bo)) t.BaseOutputUri = bo;
        if (staticParams != null) foreach (var (n, v) in staticParams) t.Parameters[n] = v;
        if (stylesheetParams != null) foreach (var (n, v) in stylesheetParams) t.Parameters[n] = v;
        if (templateParams != null) foreach (var (n, v) in templateParams) t.TemplateParameters[n] = v;
        if (tunnelParams != null) foreach (var (n, v) in tunnelParams) t.TunnelParameters[n] = v;
        if (initialMode != null) t.InitialMode = initialMode;

        // The global context item is the global-context-item option, else the root of the tree containing source-node.
        IItem? contextItem = globalContext?[0] ?? (sourceNode != null ? (sourceNode[0] is XdmNode sn ? sn.Root : sourceNode[0]) : null);
        t.InitialContextItem = contextItem;
        if (initialFunction != null)
        {
            t.InitialFunction = initialFunction;
            foreach (var member in functionParams!.Members) t.InitialFunctionArguments.Add(member);
        }
        else if (initialTemplate != null) t.InitialTemplate = initialTemplate;
        else
        {
            var selection = matchSelection ?? sourceNode;
            if (selection != null) t.InitialMatchSelection = selection;
            else if (contextItem == null && initialMode == null && !executable.HasDefaultInitialTemplate)
                throw Invalid("no source-node, initial-match-selection, initial-template or initial-function was supplied");
        }

        var secondary = new List<(string Uri, XdmResult Result)>();
        t.ResultDocumentHandler = (uri, result) => secondary.Add((uri.AbsoluteUri, result));
        XdmResult main;
        main = t.Transform();

        // ---- the delivered map
        SerializationParameters? overrides = serializationParams == null ? null : ToSerializationParameters(serializationParams[0]);
        var builder = new XdmMap.Builder();
        if (Delivers(main, delivery)) Deliver(builder, baseOutput ?? "output", main, isPrincipal: true);
        foreach (var (uri, result) in secondary) Deliver(builder, uri, result, isPrincipal: false);
        return builder.ToMap();

        void Deliver(XdmMap.Builder b, string key, XdmResult result, bool isPrincipal)
        {
            ISequence value = delivery switch
            {
                "serialized" => XsString.Of(overrides == null ? result.Serialize() : result.Serialize(result.Serialization.Overlay(overrides))),
                "raw" when isPrincipal && result.ResultSequence != null => ClosedOver(result.ResultSequence, t.RunGlobalContext),
                _ => result.Root,
            };
            if (postProcess != null) value = postProcess.Call([XsString.Of(key), value], c);
            b.Set(XsString.Of(key), value);
        }
    }

    /// <summary>Function items among the raw items of a finished run are called in that run's context (they may be stylesheet functions), whoever calls them.</summary>
    private static ISequence ClosedOver(ISequence items, DynamicContext? runContext)
    {
        if (runContext == null || !items.Any(i => i is XdmFunctionItem and not (XdmMap or XdmArray))) return items;
        var b = new Seq.Builder();
        foreach (var item in items)
        {
            if (item is XdmFunctionItem and not (XdmMap or XdmArray))
            {
                var f = (XdmFunctionItem)item;
                b.Add(new UserFunctionItem(f.Name ?? new QName("", "closure"), f.Signature, (args, _) => f.Call(args, runContext)));
            }
            else b.Add(item);
        }
        return b.ToSequence();
    }

    /// <summary>True when the principal result holds anything: a tree with content, or raw items.</summary>
    private static bool Delivers(XdmResult main, string delivery)
    {
        if (delivery == "raw" && main.ResultSequence is { } items) return items.Count > 0;
        foreach (var child in main.Root.Children)
            if (!(child is INode { Kind: NodeKind.Text } t && t.StringValue.Length == 0)) return true;
        return false;
    }

    private static string ResolveAgainst(string? baseUri, string value, string option)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out _)) return value;
        if (baseUri != null && Functions.Defined.BaseUris.TryResolve(baseUri, value) is { } resolved) return resolved;
        throw Invalid($"the value of '{option}' is relative and there is no static base URI to resolve it against");
    }

    // ------------------------------------------------------------------ processor properties

    private static bool RequestedPropertiesAvailable(XdmMap requested)
    {
        foreach (var e in requested.Entries)
        {
            if (e.Key is not XsQName { Value: var name }) throw Invalid("the keys of requested-properties must be xs:QName values");
            if (name.Namespace != XsltNs.Uri) return false;
            string actual = Defined.XsltFunctionSet.XsltProperty(name.Local, XsltProcessorVersion.Xslt30);
            if (actual.Length == 0 || e.Value.Count != 1) return false;
            string wanted = e.Value[0] is XsBoolean b ? (b.Value ? "yes" : "no") : e.Value[0].StringValue;
            if (wanted != actual) return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ compiling the stylesheet

    private (XsltExecutable Executable, string? Base) Compile(XdmMap o, DynamicContext c, string? staticBase, string? stylesheetBase, List<(QName Name, ISequence Value)>? staticParams, XPath.Security.SecurityPolicy security, AccessScope access)
    {
        string? location = StringOpt(o, "stylesheet-location") ?? StringOpt(o, "package-location");
        var node = Opt(o, "stylesheet-node") ?? Opt(o, "package-node");
        string? text = StringOpt(o, "stylesheet-text") ?? StringOpt(o, "package-text");
        string? packageName = StringOpt(o, "package-name");
        string? packageVersion = StringOpt(o, "package-version");
        int given = (location != null ? 1 : 0) + (node != null ? 1 : 0) + (text != null ? 1 : 0) + (packageName != null ? 1 : 0);
        if (given != 1) throw Invalid("exactly one of stylesheet-location, stylesheet-node, stylesheet-text and package-name must be supplied");
        if (node != null && !(node.Count == 1 && node[0] is INode)) throw TypeError("stylesheet-node", "a single node");

        // The nested stylesheet, its modules, its external entities, its schema documents and its static expressions are read under the policy and below the roots of the caller
        // (access). The compiler finds that scope through the resolver below (NestedCompilation.Of): the options object has no field for it, so that an ordinary compilation costs nothing.
        var nested = new NestedCompilation(c, access);
        var options = new XsltCompilerOptions
        {
            Security = SecurityPolicyBuilder.From(security),
            ProcessorVersion = XsltProcessorVersion.Xslt30,
            EnableAssertions = true,
            AllowDynamicEvaluation = parent?.Options?.AllowDynamicEvaluation ?? true,   // the nested stylesheet cannot do what the caller may not (SEC2, F6)
            MaxExpressionDepth = parent?.Options?.MaxExpressionDepth ?? 500,   // SEC9: the depth limit of the caller (the policy limit narrows it further in the compiler)
            PackageResolver = parent?.Options?.PackageResolver,
            StylesheetResolver = nested.Open,
        };
        if (staticParams != null) foreach (var (n, v) in staticParams) options.StaticParameters[n] = v;
        var compiler = new XsltCompiler(options);

        Uri baseUri;
        Stream stream;
        if (packageName != null)
        {
            var range = PackageVersion.Range.Parse(packageVersion ?? "*");
            var best = options.PackageResolver?.Invoke(packageName)?
                .Select(p => (Source: p, Version: PackageVersion.Parse(p.Version ?? "1")))
                .Where(p => p.Version != null && (range == null || range.Matches(p.Version)))
                .OrderByDescending(p => p.Version!, Comparer<PackageVersion>.Create((a, b) => a.CompareTo(b)))
                .Select(p => p.Source)
                .FirstOrDefault();
            if (best == null) throw Invalid($"the package '{packageName}' is not available");
            baseUri = best.BaseUri;
            stream = best.Open();
        }
        else if (location != null)
        {
            string abs = ResolveAgainst(staticBase, location, "stylesheet-location");
            baseUri = new Uri(abs);
            stream = nested.Open(baseUri) ?? throw Invalid($"the stylesheet '{abs}' cannot be loaded");
        }
        else if (node != null)
        {
            var n = (INode)node[0];
            string? nodeBase = stylesheetBase ?? (n as XdmNode)?.BaseUri;
            baseUri = nodeBase != null && Uri.TryCreate(nodeBase, UriKind.Absolute, out var nb) ? nb : new Uri("", UriKind.Relative);
            stream = new MemoryStream(Encoding.UTF8.GetBytes(NodeSerialization.ToXmlFragment(n)));
        }
        else
        {
            baseUri = stylesheetBase != null && Uri.TryCreate(stylesheetBase, UriKind.Absolute, out var sb) ? sb : new Uri("", UriKind.Relative);
            stream = new MemoryStream(Encoding.UTF8.GetBytes(text!));
        }
        using (stream)
        {
            try { return (compiler.Compile(baseUri, stream), baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : null); }
            catch (XPathErrorException) { throw; }
            catch (System.Xml.XmlException e) { throw Invalid($"the stylesheet is not well-formed: {e.Message}"); }
        }
    }


    // ------------------------------------------------------------------ serialization parameters

    private static SerializationParameters ToSerializationParameters(IItem item)
    {
        if (item is INode node) return ParameterDocuments.FromDocument(node);
        var map = (XdmMap)item;
        var a = new Dictionary<string, string>();
        var cdata = new List<QName>();
        var suppress = new List<QName>();
        Dictionary<int, string>? characterMap = null;
        foreach (var e in map.Entries)
        {
            string key = e.Key is XsQName qk ? qk.Value.Local : e.Key.StringValue;
            if (e.Key is XsQName { Value.Namespace.Length: > 0 }) continue;   // a vendor-defined parameter
            var v = e.Value;
            switch (key)
            {
                case "cdata-section-elements": foreach (var q in v) if (q is XsQName x) cdata.Add(x.Value); break;
                case "suppress-indentation": foreach (var q in v) if (q is XsQName x) suppress.Add(x.Value); break;
                case "use-character-maps":
                    if (v.Count == 1 && v[0] is XdmMap chars)
                    {
                        characterMap = [];
                        foreach (var ce in chars.Entries)
                            if (ce.Key is XsString { Value.Length: > 0 } ck && ce.Value.Count == 1) characterMap[char.ConvertToUtf32(ck.Value, 0)] = ce.Value[0].StringValue;
                    }
                    break;
                default:
                    if (v.Count == 1 && v[0] is XsBoolean b) a[key] = b.Value ? "yes" : "no";
                    else if (v.Count == 1 && v[0] is XsQName q) a[key] = q.Value.Namespace.Length == 0 ? q.Value.Local : "Q{" + q.Value.Namespace + "}" + q.Value.Local;
                    else if (v.Count == 1) a[key] = v[0].StringValue;
                    break;
            }
        }
        var p = OutputAttributes.Parse(a, "SEPM0017", true);
        return p with { CdataSectionElements = cdata, SuppressIndentation = suppress, CharacterMap = characterMap };
    }
}

/// <summary>
/// The compilation of a stylesheet for <c>fn:transform</c>: the resolver of its modules, and the access scope of the caller, which everything the compiler reads on its own is
/// bound to (modules, external entities, schema documents, static expressions). The compiler reaches it with <see cref="Of"/> from the <c>StylesheetResolver</c> of its options.
/// </summary>
internal sealed class NestedCompilation(DynamicContext caller, AccessScope access)
{
    /// <summary>The scope of the caller: its policy and its roots.</summary>
    public AccessScope Access { get; } = access;

    /// <summary>The nested compilation these options belong to, or null for a compilation a host started.</summary>
    public static NestedCompilation? Of(XsltCompilerOptions options) => options.StylesheetResolver?.Target as NestedCompilation;

    /// <summary>The roots of the caller under <paramref name="policy"/> for a nested compilation, else null (the compilation has roots of its own).</summary>
    public static AccessScope? ScopeOf(XsltCompilerOptions options, XPath.Security.SecurityPolicy policy) => Of(options)?.Access.Under(policy);

    /// <summary>Opens a stylesheet module: a local file first, then whatever the calling context's document resolver knows. Null when it cannot be read or may not be read.</summary>
    public Stream? Open(Uri uri)
    {
        if (!uri.IsAbsoluteUri) return null;
        try
        {
            if (uri.IsFile && Access.Open(uri) is { } file) return file;
            if (caller.DocumentResolver?.Invoke(uri.AbsoluteUri) is { } doc) return new MemoryStream(Encoding.UTF8.GetBytes(NodeSerialization.ToXmlFragment(doc)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XPathErrorException or AccessDeniedException) { }
        return null;
    }
}
