using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.Defined;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Evaluate;

/// <summary>
/// <c>xsl:evaluate</c> (XSLT 3.0 section 10.4): compiles an XPath 3.1 expression from a string at run time and evaluates it.
/// The static context is that of the instruction, except that no variable of the stylesheet is visible (only the parameters passed with
/// <c>with-params</c> and <c>xsl:with-param</c>), the focus is the <c>context-item</c> (absent if there is none), and the functions are the core
/// library, the XSLT functions that make sense for dynamic code (not <c>current()</c>, <c>document()</c> and the like) and the public stylesheet
/// functions. A static error in the string is XTDE3160 (an undeclared variable keeps XPST0008). Compiled expressions are cached.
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
    private readonly Avt? _schemaAware;   // schema-aware written as an attribute value template: decided per evaluation
    private readonly StaticContext? _staticWithoutSchema;
    private readonly XPathExpression? _withParams, _contextItem, _namespaceContext;
    private readonly WithParam[] _params;
    private readonly SeqType? _type;
    private readonly StaticContext _static;
    private readonly string _staticBaseUri;
    private readonly Lazy<FunctionLibrary> _library;
    private readonly Dictionary<string, XPathExpression> _cache = [];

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
        if (el.Attribute("schema-aware") is { } sa && sa.Value.Contains('{'))
        {
            if (cc.SchemaSet != null) { _schemaAware = Avt.Compile(cc, sa.Value, scope, el); _staticWithoutSchema = _static.WithSchema(null); }
        }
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
        XPath.Extensions.ExtensionFunctionSet? hostFunctions)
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
                    catch (XsltDynamicException e) when (e.ErrorCode == "XTTE0790") { throw new XPathException("XPTY0004", e.Message.Replace("XTTE0790: ", "")); }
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
            ?? throw new XPathException("XPTY0004", "xsl:evaluate: the xpath attribute is the empty sequence");

        // The parameters of the expression: the xsl:with-param children, overridden by the with-params map (a map keyed by xs:QName).
        var values = new Dictionary<QName, ISequence>();
        foreach (var p in _params) values[p.Name] = p.Evaluate(ctx);
        if (_withParams != null)
        {
            var map = _withParams.Evaluate(ctx.Dc);
            if (map.Count != 1 || map[0] is not XdmMap m) throw new XPathException("XPTY0004", "xsl:evaluate: with-params must be a single map");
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

        bool aware = _schemaAware == null || _schemaAware.EvaluateYesNo(ctx);
        string key = string.Join("\u0001", text, baseUri, _schemaAware == null ? nsKey : nsKey + (aware ? "\u0002" : ""), string.Join(",", values.Keys.Select(k => k.ToString()).Order(StringComparer.Ordinal)));
        XPathExpression expression;
        lock (_cache)
        {
            if (!_cache.TryGetValue(key, out expression!))
            {
                expression = Compile(text, baseUri, namespaces, values.Keys, aware);
                _cache[key] = expression;
            }
        }

        var dc = ctx.Run.GlobalContext.WithFocus(item, item == null ? 0 : 1, item == null ? 0 : 1);
        foreach (var (name, value) in values) dc.SetVariable(name, value);
        ISequence result = expression.Evaluate(dc);
        if (_type != null) result = _type.Convert(result, "XPTY0004", "The result of xsl:evaluate");
        foreach (var r in result) output.Item(r);
    }

    private XPathExpression Compile(string text, string? baseUri, StaticNamespaces? namespaces, IEnumerable<QName> parameterNames, bool aware)
    {
        var sc = (aware ? _static : _staticWithoutSchema!).WithFunctions(_library.Value).WithBaseUri(baseUri);
        if (namespaces != null) sc = sc.WithNamespaces(namespaces);
        // The reserved variables stay declared so that the functions that use them keep working; of the stylesheet's own variables only the parameters are visible.
        sc = sc.WithVariables([Runtime.CurrentHolder.VariableName, Text.RegexGroupHolder.VariableName, RunStateHolder.VariableName, .. parameterNames]);
        try { return XPathExpression.Compile(text, sc); }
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
