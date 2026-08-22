using Xslt.Transform.Instructions;
using Xslt.Transform.Serialization;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.Transform.Whitespace;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

/// <summary>The immutable result of compiling a stylesheet. Shared by all runs; never modified after construction.</summary>
internal sealed class StylesheetModel
{
    private readonly Dictionary<QName, RuleSet> _modes;
    private readonly RuleSet _allModeRules;

    public IReadOnlyDictionary<QName, TemplateRule> NamedTemplates { get; }
    public GlobalVariable[] Globals { get; }
    public IReadOnlyDictionary<QName, AttributeSet> AttributeSets { get; }
    public SourceWhitespaceRules? Whitespace { get; }
    public SerializationParameters Output { get; }
    /// <summary>The merged output definitions (unnamed, named, character maps) for xsl:result-document.</summary>
    public OutputDefinitions Outputs { get; init; } = OutputDefinitions.Empty;
    /// <summary>The declared keys by name (WP-B3).</summary>
    public IReadOnlyDictionary<QName, Keys.KeySet> Keys { get; init; } = new Dictionary<QName, Keys.KeySet>();
    /// <summary>Two matching rules of equal precedence and priority are XTRE0540 (otherwise the later one wins).</summary>
    public bool FailOnMultipleMatch { get; init; }
    /// <summary>S9b: xsl:evaluate is switched off (<see cref="XsltCompilerOptions.AllowDynamicEvaluation"/>): evaluating it is XTDE3175 and the system property says "no".</summary>
    public bool DynamicEvaluationDisabled { get; init; }
    /// <summary>SC8: the schema components of a schema-aware compilation (the host's set plus the imported schemas); null for a basic compilation. <c>system-property('xsl:is-schema-aware')</c> is "yes" exactly when it is not null.</summary>
    public global::Xslt.XPath.Schema.ISchemaContext? SchemaSet { get; init; }   // an Xslt.Schema.XsdSchemaSet, typed as the XPath interface so that reading it does not load Xslt.Schema (SC9)
    /// <summary>SC8: <c>input-type-annotations="strip"</c> was specified by a module of a schema-aware compilation: the type annotations of source documents are removed.</summary>
    public bool StripInputAnnotations { get => (_flags & 1) != 0; init => _flags = (byte)(value ? _flags | 1 : _flags & ~1); }
    // StripInputAnnotations and SchemaAware share one byte: a second bool field would grow every compiled model (the default path allocates exactly as before SC9).
    private byte _flags;
    /// <summary>SC9: the compilation was schema-aware (<see cref="XsltCompilerOptions.SchemaAware"/>): constructed trees keep type annotations and the validation attributes are honoured, even when no schema was imported (built-in types only).</summary>
    public bool SchemaAware { get => (_flags & 2) != 0; init => _flags = (byte)(value ? _flags | 2 : _flags & ~2); }
    /// <summary>The version whose rules apply where XSLT 2.0 and 3.0 differ at run time (initial template invocation).</summary>
    public XsltProcessorVersion ProcessorVersion { get; init; }
    /// <summary>The effective <c>xsl:mode</c> declarations (XSLT 3.0): on-no-match, on-multiple-match, typed, ... per mode.</summary>
    public Modes.ModeTable ModeTable { get; init; } = Modes.ModeTable.Empty;
    /// <summary>E2: per-construct streamability acceptance of this package (empty unless <see cref="XsltCompilerOptions.StreamabilityAnalysis"/> or <see cref="XsltCompilerOptions.StreamingExecution"/> is set at XSLT 3.0).</summary>
    public Streaming.Analysis.StreamabilityMap Streamability { get; init; } = Streaming.Analysis.StreamabilityMap.Empty;
    /// <summary>T3: <see cref="XsltCompilerOptions.StreamingExecution"/> was on when this package was compiled at XSLT 3.0.</summary>
    public bool StreamingExecution { get; init; }
    /// <summary>XSLT 3.0 <c>xsl:global-context-item</c> (S1): the required type of the initial context item and whether one is required; null when not declared.</summary>
    public Static.ContextItemDeclaration? GlobalContextItem { get; init; }
    /// <summary>The XSLT 3.0 accumulators by name (S5a).</summary>
    public Xslt.Transform.Accumulators.AccumulatorSet Accumulators { get; init; } = Xslt.Transform.Accumulators.AccumulatorSet.Empty;
    /// <summary>The stylesheet functions by name and arity (S1: the initial function is looked up here).</summary>
    public IReadOnlyDictionary<(QName Name, int Arity), Functions.User.FunctionSlot> UserFunctions { get; init; } = new Dictionary<(QName, int), Functions.User.FunctionSlot>();

    /// <summary>S6: the (implicit or explicit) package that the stylesheet is: its visibilities decide which components can be entered from outside; null in XSLT 2.0 mode.</summary>
    public Packages.PackageInfo? Package { get; init; }
    /// <summary>S6: identifies this package at run time (null when the stylesheet has a single package).</summary>
    public Packages.PackageHandle? Handle { get; init; }
    /// <summary>S6: the packages used directly or indirectly, every package after the packages it uses; empty when the stylesheet has a single package.</summary>
    public IReadOnlyList<StylesheetModel> UsedPackages { get; init; } = [];
    /// <summary>S6: the global variables that this package acquired from a used package: their values are those of the declaring package.</summary>
    public IReadOnlyList<(QName Name, Packages.PackageHandle From)> ImportedVariables { get; init; } = [];

    public StylesheetModel(
        Dictionary<QName, RuleEntry[]> modes, RuleEntry[] allModeRules, Dictionary<QName, TemplateRule> named, GlobalVariable[] globals,
        Dictionary<QName, AttributeSet> attributeSets, SourceWhitespaceRules? whitespace, SerializationParameters output)
    {
        _modes = modes.ToDictionary(kv => kv.Key, kv => new RuleSet(kv.Value)); _allModeRules = new RuleSet(allModeRules); NamedTemplates = named; Globals = globals;
        AttributeSets = attributeSets; Whitespace = whitespace; Output = output;
    }

    /// <summary>True when at least one template names <paramref name="mode"/> explicitly (or it is the default mode); rules for <c>#all</c> alone do not declare a mode.</summary>
    public bool HasMode(QName mode) => (_modes.ContainsKey(mode) || ModeTable.Declares(mode) || (Package != null && mode == Package.TopDefaultMode))
        && (Package != null ? Package.IsEligibleMode(mode) : !(mode != Templates.ModeNames.Default && ModeTable.Get(mode).Visibility == "private"));

    /// <summary>The template rules of a mode, best match first. A mode without declared rules only has the rules declared for #all.</summary>
    public RuleSet RulesFor(QName mode) => _modes.TryGetValue(mode, out var r) ? r : _allModeRules;
}
