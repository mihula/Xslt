using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.Defined;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Evaluate;

/// <summary>
/// <c>xsl:evaluate</c> (XSLT 3.0 section 10.4): compiles an XPath 3.1 expression from a string at run time and evaluates it.
/// The static context is that of the instruction, except that no variable of the stylesheet is visible (only the parameters passed with
/// <c>with-params</c> and <c>xsl:with-param</c>), the focus is the <c>context-item</c> (absent if there is none), and the functions are the core
/// library, the XSLT functions that make sense for dynamic code (not <c>current()</c>, <c>document()</c> and the like) and the public stylesheet
/// functions. A static error in the string is XTDE3160 (an undeclared variable keeps XPST0008). Compiled expressions are cached, at most
/// <see cref="MaxCachedExpressions"/> per instruction.
/// </summary>
internal sealed class EvaluateInstruction : Instruction
{
    // The XSLT 3.0 functions that a dynamically evaluated expression may call (the stylesheet's own implementations are reused).
    private static readonly string[] AllowedFunctions =
    [
        "format-number", "format-date", "format-dateTime", "format-time", "base-uri", "document-uri", "generate-id",
        "available-system-properties", "element-available", "function-available", "type-available", "unparsed-text", "unparsed-text-available",
        "unparsed-text-lines", "unparsed-entity-uri", "unparsed-entity-public-id", "key", "copy-of", "snapshot",
        "accumulator-before", "accumulator-after",
    ];

    private readonly XPathExpression _xpath;
    private readonly Avt? _baseUri;
    private readonly XPathExpression? _withParams, _contextItem, _namespaceContext;
    private readonly WithParam[] _params;
    private readonly SeqType? _type;
    private readonly StaticContext _static;
    private readonly Avt? _schemaAware;   // SC11b: schema-aware given as an attribute value template (null: a constant, folded into _static)
    private readonly string _staticBaseUri;
    private readonly Lazy<FunctionLibrary> _library;
    /// <summary>
    /// The compiled expressions of this instruction by text, base URI, namespace context and parameter names. The instruction lives as long as its <c>XsltExecutable</c> and the
    /// keys come from the input (the expression text, the <c>base-uri</c>), so the cache is bounded: when it holds <see cref="MaxCachedExpressions"/> entries it is emptied before
    /// the next one is added (no recency bookkeeping on the path of a hit; a stylesheet that evaluates a handful of expressions never reaches the bound, one that evaluates
    /// expressions taken from documents recompiles at worst what it would compile without a cache). All access is under the lock of the dictionary; nothing is compiled under it.
    /// </summary>
    private readonly Dictionary<string, XPathExpression> _cache = [];

    /// <summary>The bound of the expression cache of one <c>xsl:evaluate</c> instruction.</summary>
    internal const int MaxCachedExpressions = 512;

    /// <summary>The number of compiled expressions this instruction holds (never above <see cref="MaxCachedExpressions"/>).</summary>
    internal int CachedExpressions { get { lock (_cache) return _cache.Count; } }

    private EvaluateInstruction(CompileContext cc, XElement el, Scope scope)
    {
        _xpath = cc.XPath(CompileContext.RequiredAttr(el, "xpath"), scope, el);
        _baseUri = cc.OptionalAvt(el, "base-uri", scope);
        _withParams = cc.OptionalXPath(el, "with-params", scope);
        _contextItem = cc.OptionalXPath(el, "context-item", scope);
        _namespaceContext = cc.OptionalXPath(el, "namespace-context", scope);
        _type = VariableValue.CompileType(cc, el, scope);
        _static = scope.Static;
        // SC8: the dynamic expression sees the in-scope schema components only with schema-aware="yes" (default no); otherwise it has the built-in types.
        if (el.Attribute("schema-aware") is { } sa && sa.Value.Contains('{')) _schemaAware = cc.OptionalAvt(el, "schema-aware", scope);
        else if (cc.SchemaSet != null && !CompileContext.YesNo(el, "schema-aware", false)) _static = _static.WithSchema(null);
        _staticBaseUri = scope.Ns.BaseUri;
        var ps = new List<WithParam>();
        foreach (var child in el.Elements(XsltNs.Xsl + "with-param")) ps.Add(WithParam.Compile(cc, child, scope.Enter(child)));
        _params = ps.ToArray();
        var full = cc.Functions;
        var userFunctions = cc.UserFunctions;
        var hostFunctions = cc.Options.ActiveExtensionFunctions;
        _library = new Lazy<FunctionLibrary>(() => BuildLibrary(full, userFunctions, hostFunctions));
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) => new EvaluateInstruction(cc, el, scope);

    private static FunctionLibrary BuildLibrary(FunctionLibrary full, Dictionary<(QName Name, int Arity), Functions.User.FunctionSlot> userFunctions,
        XPath.ExtensionFunctionSet? hostFunctions)
    {
        var lib = FunctionLibrary.Default31.Clone();
        foreach (string local in AllowedFunctions)
            for (int arity = 0; arity <= 4; arity++)
            {
                var name = new QName(FunctionLibrary.FnNamespace, local);
                if (full.TryGet(name, arity, out var fn)) lib.Register(name, arity, fn);
            }
        if (hostFunctions != null) Functions.User.ExtensionFunctionBinding.RegisterVisible(hostFunctions, lib, userFunctions);   // EX4: only functions flagged visible
        foreach (var ((name, arity), slot) in userFunctions)
        {
            if (slot.Winner is not { IsPublic: true } || slot.HostWins) continue;   // a private function is not visible to dynamic code; a slot that defers to a host function is not the function in the library
            if (full.TryGet(name, arity, out var fn))
            {
                // Called from an XPath expression, an argument that does not match the declared type is an ordinary XPath type error.
                lib.Register(name, arity, (dc, args) =>
                {
                    try { return fn(dc, args); }
                    catch (XsltDynamicException e) when (e.ErrorCode == "XTTE0790") { throw new XPathDynamicException("XPTY0004", e.Message.Replace("XTTE0790: ", "")); }
                });
            }
            if (full.TryGetSignature(name, arity, out var signature)) lib.RegisterSignature(name, arity, signature);
        }
        return lib;
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        if (ctx.Run.DynamicEvaluationDisabled) throw new XsltDynamicException("XTDE3175", "xsl:evaluate is disabled");
        string text = XsltFunctionSet.StringArg(_xpath.Evaluate(ctx.Dc), "xsl:evaluate")
            ?? throw new XPathDynamicException("XPTY0004", "xsl:evaluate: the xpath attribute is the empty sequence");

        // The parameters of the expression: the xsl:with-param children, overridden by the with-params map (a map keyed by xs:QName).
        var values = new Dictionary<QName, ISequence>();
        foreach (var p in _params) values[p.Name] = p.Evaluate(ctx);
        if (_withParams != null)
        {
            var map = _withParams.Evaluate(ctx.Dc);
            if (map.Count != 1 || map[0] is not XdmMap m) throw new XPathDynamicException("XPTY0004", "xsl:evaluate: with-params must be a single map");
            foreach (var entry in m.Entries)
            {
                if (entry.Key is not XsQName q) throw new XsltDynamicException("XTTE3165", $"xsl:evaluate: a key of the with-params map is not an xs:QName but {entry.Key.Type}");
                values[q.Value] = entry.Value;
            }
        }

        // The focus.
        IItem? item = null;
        if (_contextItem != null)
        {
            var c = _contextItem.Evaluate(ctx.Dc);
            if (c.Count > 1) throw new XsltDynamicException("XTTE3210", "xsl:evaluate: context-item is a sequence of more than one item");
            if (c.Count == 1) item = c[0];
        }

        string? baseUri = _staticBaseUri.Length > 0 ? _staticBaseUri : null;
        if (_baseUri != null)
        {
            string b = _baseUri.Evaluate(ctx).Trim();
            baseUri = baseUri != null ? BaseUris.TryResolve(baseUri, b) ?? b : b;
        }

        StaticNamespaces? namespaces = null;
        string nsKey = "";
        if (_namespaceContext != null)
        {
            var n = _namespaceContext.Evaluate(ctx.Dc);
            if (n.Count != 1 || n[0] is not INode node) throw new XsltDynamicException("XTTE3170", "xsl:evaluate: namespace-context must be a single node");
            namespaces = NamespacesOf(node);
            nsKey = string.Join(";", namespaces.DefaultElementNamespace, string.Join(",", NamespaceBindings(node).OrderBy(x => x.prefix, StringComparer.Ordinal).Select(x => x.prefix + "=" + x.uri)));
        }

        bool dropSchema = false;
        if (_schemaAware != null)
        {
            string yn = _schemaAware.Evaluate(ctx).Trim();
            if (yn is not ("yes" or "true" or "1" or "no" or "false" or "0")) throw new XsltDynamicException("XTDE0030", $"xsl:evaluate: schema-aware must be yes or no, found '{yn}'");
            dropSchema = ctx.Run.Model.SchemaSet != null && yn is "no" or "false" or "0";
        }

        string key = string.Join("\u0001", text, baseUri, nsKey, string.Join(",", values.Keys.Select(k => k.ToString()).Order(StringComparer.Ordinal)));
        XPathExpression? expression;
        bool cached;
        lock (_cache) cached = _cache.TryGetValue(key, out expression);
        if (!cached)
        {
            // Compiled outside the lock: a long or deep expression of one run does not stall the other runs of the same executable. Two runs that miss on the same key both
            // compile; the results are interchangeable (an XPathExpression is immutable) and the later one stays.
            expression = Compile(text, baseUri, namespaces, values.Keys, ctx.Run.Budget, dropSchema);
            lock (_cache)
            {
                if (_cache.Count >= MaxCachedExpressions) _cache.Clear();
                _cache[key] = expression;
            }
        }

        var dc = ctx.Run.GlobalContext.WithFocus(item, item == null ? 0 : 1, item == null ? 0 : 1);
        foreach (var (name, value) in values) dc.SetVariable(name, value);
        ISequence result = expression!.Evaluate(dc);
        if (_type != null) result = _type.Convert(result, "XPTY0004", "The result of xsl:evaluate");
        foreach (var r in result) output.Item(r);
    }

    private XPathExpression Compile(string text, string? baseUri, StaticNamespaces? namespaces, IEnumerable<QName> parameterNames, global::Xslt.XPath.Security.ExecutionBudget? budget, bool dropSchema = false)
    {
        var sc = _static.WithFunctions(_library.Value).WithBaseUri(baseUri);
        if (dropSchema) sc = sc.WithSchema(null);
        if (namespaces != null) sc = sc.WithNamespaces(namespaces);
        // The reserved variables stay declared so that the functions that use them keep working; of the stylesheet's own variables only the parameters are visible.
        sc = sc.WithVariables([Runtime.CurrentHolder.VariableName, Text.RegexGroupHolder.VariableName, RunStateHolder.VariableName, .. parameterNames]);
        try { return XPathExpression.Compile(text, sc, budget); }   // RT-05: the budget of the run (token and deadline) stops the parse of a hostile expression
        catch (XPathStaticException e) when (e.ErrorCode is "XPST0008" or "XSEC0002") { throw new XsltDynamicException(e.ErrorCode, e.Message); }
        catch (XPathStaticException e) { throw new XsltDynamicException("XTDE3160", $"xsl:evaluate: the expression '{text}' is not valid: {e.Message}"); }
    }

    private static IEnumerable<(string prefix, string uri)> NamespaceBindings(INode node) => node switch
    {
        XdmNode x => (x.Kind == NodeKind.Element ? x : x.Parent as XdmNode)?.InScopeNamespaces() ?? [],
        NamespaceNode ns => ns.Element.InScopeNamespaces(),
        _ => [],
    };

    /// <summary>The statically known namespaces of the expression when namespace-context is given: the in-scope namespaces of the node (an unprefixed element name uses the default namespace).</summary>
    private static StaticNamespaces NamespacesOf(INode node)
    {
        var ns = new StaticNamespaces();
        foreach (var (prefix, uri) in NamespaceBindings(node))
            if (prefix.Length == 0) ns.DefaultElementNamespace = uri;
            else ns.Add(prefix, uri);
        return ns;
    }
}
