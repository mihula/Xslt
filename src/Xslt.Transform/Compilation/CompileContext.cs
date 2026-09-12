using System.Xml.Linq;
using Xslt.Transform.Functions;
using Xslt.Transform.Instructions;
using Xslt.Transform.Runtime;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

/// <summary>A top-level declaration with its import precedence, its position in the flattened stylesheet and the lowest import precedence of the modules imported by its stylesheet level (<c>xsl:apply-imports</c> range).</summary>
internal sealed record Declaration(XElement Element, int Precedence, int Order, int ImportFloor = 0);

/// <summary>
/// State of one stylesheet compilation: the shared XPath function library, the names of the global variables and the builders
/// that declaration handlers (templates, variables, attribute sets, ...) register their results with.
/// </summary>
internal sealed class CompileContext
{
    public XsltCompilerOptions Options { get; }
    public FunctionLibrary Functions { get; }
    /// <summary>The function library for <c>use-when</c> (static evaluation): no document(), generate-id(), unparsed-text(), ...</summary>
    public FunctionLibrary StaticFunctions { get; }
    public HashSet<QName> GlobalVariableNames { get; } = [];
    /// <summary>XSLT 3.0: the global variable whose declaration is being compiled; it is out of scope within its own declaration (XPST0008).</summary>
    public QName? GlobalUnderDeclaration { get; set; }

    private HashSet<QName>? _staticVariableBase;
    private int _staticVariableBaseCount = -1;
    private QName? _staticVariableBaseOwn;

    /// <summary>
    /// The names every expression sees as declared: the reserved holder variables and the global variables (except the one under declaration). One set is shared by
    /// all scopes until a global is added or the declaration changes (SEC13: a copy per scope was part of the quadratic cost of a long variable chain).
    /// </summary>
    public IReadOnlySet<QName> StaticVariableBase()
    {
        if (_staticVariableBase != null && _staticVariableBaseCount == GlobalVariableNames.Count && _staticVariableBaseOwn == GlobalUnderDeclaration) return _staticVariableBase;
        var set = new HashSet<QName> { Runtime.CurrentHolder.VariableName, Text.RegexGroupHolder.VariableName, Xslt.Transform.Functions.Defined.RunStateHolder.VariableName };
        foreach (var g in GlobalVariableNames) if (GlobalUnderDeclaration is not { } own || g != own) set.Add(g);
        _staticVariableBaseCount = GlobalVariableNames.Count;
        _staticVariableBaseOwn = GlobalUnderDeclaration;
        return _staticVariableBase = set;
    }
    /// <summary>XSLT 3.0 static parameters and variables declared so far (S1): evaluated while the modules load.</summary>
    public Static.StaticDeclarations StaticDecls { get; } = new();

    // Builders filled by declaration handlers.
    public Dictionary<QName, List<RuleEntry>> ModeRules { get; } = [];
    public List<RuleEntry> AllModeRules { get; } = [];
    public Dictionary<QName, (TemplateRule Rule, int Precedence)> NamedTemplates { get; } = [];
    public List<GlobalVariable> Globals { get; } = [];
    public Dictionary<QName, List<AttributeSetPart>> AttributeSets { get; } = [];
    public List<SpaceRule> SpaceRules { get; } = [];
    /// <summary>xsl:output and xsl:character-map declarations (WP-B6), merged into output definitions when the model is built.</summary>
    public OutputCollector Outputs { get; } = new();
    /// <summary>Every attribute set referenced by use-attribute-sets, checked against the declarations when the model is built (XTSE0710).</summary>
    public List<QName> AttributeSetUses { get; } = [];
    /// <summary>Every xsl:call-template, checked against the named templates when the model is built.</summary>
    public List<CallSite> CallSites { get; } = [];
    /// <summary>The xsl:namespace-alias declarations, resolved before any template is compiled.</summary>
    public Static.NamespaceAliasTable Aliases { get; } = new();
    /// <summary>The xsl:decimal-format declarations (resolved when the model is built).</summary>
    public Formatting.DecimalFormats DecimalFormats { get; } = new();
    /// <summary>Every xsl:key declaration (WP-B3); grouped into key sets when the model is built.</summary>
    public List<Keys.KeyDefinition> Keys { get; } = [];
    /// <summary>The stylesheet functions by name and arity (registered in pass 1 so that every expression can call them).</summary>
    public Dictionary<(QName Name, int Arity), Functions.User.FunctionSlot> UserFunctions { get; } = [];

    public void NoteAttributeSetUse(IEnumerable<QName> names) => AttributeSetUses.AddRange(names);

    /// <summary>False when <c>xsl:evaluate</c> is off, by <see cref="XsltCompilerOptions.AllowDynamicEvaluation"/> or by the security policy.</summary>
    public bool DynamicEvaluationAllowed { get; }

    /// <summary>The nesting limit of expressions and stylesheet elements: <see cref="XsltCompilerOptions.MaxExpressionDepth"/>, narrowed by the policy limit (SEC9; a nested stylesheet cannot lift its caller's limit).</summary>
    public int MaxExpressionDepth { get; }

    /// <summary>SC8: the schema components in scope for every expression (the host's <see cref="XsltCompilerOptions.SchemaSet"/> plus the <c>xsl:import-schema</c> declarations); null unless schema awareness is on.</summary>
    public global::Xslt.XPath.Schema.ISchemaContext? SchemaSet { get; set; }   // an Xslt.Schema.XsdSchemaSet; typed as the XPath interface so that reading it does not load Xslt.Schema (SC9)

    /// <summary>SC8: a module of a schema-aware compilation says <c>input-type-annotations="strip"</c>.</summary>
    public bool StripInputAnnotations { get; set; }

    /// <summary>SC8: the instructions that carry a <c>type</c> attribute, checked against the schema components once they are known.</summary>
    public List<XElement>? TypeAttributeUses { get; set; }

    /// <summary>RT-01: the security state of the static expressions of this compilation (policy, readable roots, document cache); set when the principal module is loaded.</summary>
    public global::Xslt.XPath.Security.SecurityState? StaticSecurity { get; set; }

    public CompileContext(XsltCompilerOptions options, global::Xslt.XPath.Security.SecurityPolicy? policy = null)
    {
        Options = options;
        MaxExpressionDepth = policy?.Limits.MaxExpressionDepth is { } policyDepth ? Math.Min(options.MaxExpressionDepth, policyDepth) : options.MaxExpressionDepth;
        DynamicEvaluationAllowed = options.AllowDynamicEvaluation && (policy == null || policy.Features.HasFlag(global::Xslt.XPath.Security.SecurityFeatures.DynamicEvaluation));
        StaticFunctions = XsltFunctions.CreateStaticLibrary(options.ProcessorVersion);
        Functions = XsltFunctions.CreateLibrary(options.ProcessorVersion);
        Formatting.FormattingFunctions.Register(Functions, DecimalFormats);
        if (options.ProcessorVersion == XsltProcessorVersion.Xslt30) Formatting.FormattingAdapter.Register30(Functions, DecimalFormats);   // S4a
        if (options.ActiveExtensionFunctions is { } ext) global::Xslt.Transform.Functions.User.ExtensionFunctionBinding.Bind(ext, Functions, StaticFunctions);   // EX3: host extension functions
    }

    public Scope RootScopeFor(XElement el)
    {
        var s = Scope.Initial(this);
        var ancestors = el.Ancestors().Reverse().ToList();
        // The outermost stylesheet module element: what encloses it (an embedding document) only contributes namespace declarations.
        int module = ancestors.FindIndex(a => a.Name == XsltNs.Xsl + "stylesheet" || a.Name == XsltNs.Xsl + "transform" || a.Name == XsltNs.Xsl + "package");
        if (module < 0 && (el.Name == XsltNs.Xsl + "stylesheet" || el.Name == XsltNs.Xsl + "transform" || el.Name == XsltNs.Xsl + "package")) module = ancestors.Count;
        for (int i = 0; i < ancestors.Count; i++) s = s.Enter(ancestors[i], outsideModule: i < module);
        return s.Enter(el);
    }

    // ---------------------------------------------------------------- XPath

    public XPathExpression XPath(string text, Scope scope, XElement el)
    {
        var sc = scope.Static;
        try
        {
            // Backwards-compatible behavior (XSLT 2.0 section 3.8): every call of a function that is not available (outside the
            // standard function namespace) binds to a fallback that raises XTDE1425 only when it is evaluated. The XPath library
            // has no wildcard seam, so each unknown name found by the static check is registered and the expression is compiled again.
            for (int attempt = 0; ; attempt++)
            {
                try { return XPathExpression.Compile(text, sc); }
                catch (XPathStaticException e) when (scope.Backwards && attempt < 64 && Static.FallbackFunctions.TryRegister(e, scope, ref sc)) { }
            }
        }
        catch (XPathStaticException e) { throw XsltStaticException.FromXPath(e); }
    }

    public XPathExpression? OptionalXPath(XElement el, string attribute, Scope scope)
    {
        var a = el.Attribute(attribute);
        return a == null ? null : XPath(a.Value, scope, el);
    }

    public Avt? OptionalAvt(XElement el, XName attribute, Scope scope)
    {
        var a = el.Attribute(attribute);
        return a == null ? null : Avt.Compile(this, a.Value, scope, el);
    }

    // ---------------------------------------------------------------- attributes

    public static string? Attr(XElement el, XName name) => el.Attribute(name)?.Value;

    public static string RequiredAttr(XElement el, string name) =>
        el.Attribute(name)?.Value ?? throw new XsltStaticException("XTSE0010", $"xsl:{el.Name.LocalName} requires the attribute '{name}'");

    public static bool YesNo(XElement el, XName name, bool defaultValue)
    {
        var a = el.Attribute(name);
        if (a == null) return defaultValue;
        return a.Value.Trim() switch
        {
            "yes" or "true" or "1" => true,
            "no" or "false" or "0" => false,
            _ => throw new XsltStaticException("XTSE0020", $"Attribute {name.LocalName} must be yes or no, found '{a.Value}'"),
        };
    }

    public static XsltStaticException Error(string code, string message) => new(code, message);

    // ---------------------------------------------------------------- sequence constructors

    /// <summary>Compiles the given child nodes as a sequence constructor. Variables bind for their following siblings.</summary>
    public SequenceConstructor Body(IEnumerable<XNode> nodes, Scope scope)
    {
        var list = new List<Instruction>();
        string initialBaseUri = scope.Ns.BaseUri; // the static base URI of the constructor: the base URI of trees it builds
        bool declaresVariables = false;
        foreach (var node in nodes)
        {
            switch (node)
            {
                case XText t:
                    list.Add(scope.Ns.ExpandText ? TextValueTemplate.Compile(this, t.Value, scope, t.Parent!, false) : new Instructions.TextInstruction(t.Value));
                    break;
                case XElement e:
                {
                    var inner = scope.Enter(e);
                    Instruction ins;
                    if (e.Name.Namespace == XsltNs.Xsl)
                    {
                        string local = e.Name.LocalName;
                        if (local == "fallback") ins = Static.FallbackInstructions.Ignored;
                        else if (!Static.XsltSchema.IsInstruction(local, Options.ProcessorVersion)) ins = Static.FallbackInstructions.Compile(this, e, inner, false);
                        else ins = InstructionRegistry.CompileInstruction(this, e, inner);
                    }
                    else if (inner.Ns.ExtensionUris.Contains(e.Name.NamespaceName)) ins = Static.FallbackInstructions.Compile(this, e, inner, true);
                    else ins = Instructions.LiteralResultElement.Compile(this, e, inner);
                    if (ins.Location.Line == 0) ins.Location = SourceLocation.Of(e);
                    list.Add(ins);
                    if (ins is IVariableBinding vb)
                    {
                        scope = scope.WithVariable(vb.VariableName);
                        declaresVariables = true;
                    }
                    break;
                }
            }
        }
        list = Populated.ConditionalContent.Group(list); // S3: xsl:on-empty / xsl:on-non-empty need the whole constructor
        string baseUri = initialBaseUri;
        return list.Count == 0 && baseUri.Length == 0 ? SequenceConstructor.Empty : new SequenceConstructor(list.ToArray(), declaresVariables) { BaseUri = baseUri.Length == 0 ? null : baseUri };
    }

    public SequenceConstructor Body(XElement parent, Scope scope) => Body(parent.Nodes(), scope);
}
