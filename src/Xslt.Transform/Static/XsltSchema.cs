namespace Xslt.Transform.Static;

/// <summary>What a stylesheet element may contain.</summary>
internal enum ContentModel
{
    /// <summary>A sequence constructor: text, literal result elements, extension elements and XSLT instructions.</summary>
    SequenceConstructor,
    /// <summary>Nothing but comments and processing instructions (those are already stripped).</summary>
    Empty,
    /// <summary>Text only (xsl:text).</summary>
    TextOnly,
    /// <summary>(xsl:param*, sequence-constructor): xsl:template and xsl:function.</summary>
    ParamsThenSequence,
    /// <summary>(xsl:sort*, sequence-constructor): xsl:for-each and xsl:for-each-group.</summary>
    SortsThenSequence,
    /// <summary>(xsl:sort+, sequence-constructor) or just xsl:sort and xsl:fallback when select is given: xsl:perform-sort.</summary>
    SortsPlusSequence,
    /// <summary>(xsl:sort | xsl:with-param)*: xsl:apply-templates.</summary>
    SortsAndWithParams,
    /// <summary>xsl:with-param*: xsl:call-template and xsl:apply-imports.</summary>
    WithParams,
    /// <summary>(xsl:with-param | xsl:fallback)*: xsl:next-match.</summary>
    WithParamsAndFallback,
    /// <summary>(xsl:when+, xsl:otherwise?).</summary>
    Choose,
    /// <summary>(xsl:matching-substring?, xsl:non-matching-substring?, xsl:fallback*).</summary>
    AnalyzeString,
    /// <summary>xsl:attribute*.</summary>
    Attributes,
    /// <summary>xsl:output-character*.</summary>
    OutputCharacters,
    /// <summary>xsl:fallback* (xsl:sequence).</summary>
    FallbackOnly,
    /// <summary>The declarations of xsl:stylesheet.</summary>
    TopLevel,
    /// <summary>Not checked (xsl:import-schema may contain xs:schema).</summary>
    Any,
}

/// <summary>Type of an attribute value, for the checks that raise XTSE0020.</summary>
internal enum AttrKind { Any, YesNo, Enum, QName, Char }

/// <summary>An attribute of an <see cref="ElementSpec"/>; <see cref="Since"/> is the first processor version that knows it.</summary>
internal readonly record struct AttrInfo(AttrKind Kind, string[]? Values, bool Avt, XsltProcessorVersion Since = XsltProcessorVersion.Xslt20);

internal sealed class ElementSpec
{
    public required string Name { get; init; }
    public required Dictionary<string, AttrInfo> Attributes { get; init; }
    public required string[] Required { get; init; }
    public ContentModel Content { get; init; }
    public bool IsInstruction { get; init; }
    public bool IsDeclaration { get; init; }
    /// <summary>The first processor version that knows the element: <c>Xslt30</c> elements are unknown (XTSE0010) in XSLT 2.0 mode.</summary>
    public XsltProcessorVersion Since { get; init; } = XsltProcessorVersion.Xslt20;
}

/// <summary>
/// The version-tagged element and attribute tables (element syntax summaries of the specification), used by the stylesheet validator for
/// XTSE0010, XTSE0020, XTSE0090 and the content model checks, and by <c>element-available</c>.
/// </summary>
internal static partial class XsltSchema
{
    /// <summary>The standard attributes allowed on every XSLT element (3.5).</summary>
    public static readonly string[] StandardAttributes =
        ["default-collation", "exclude-result-prefixes", "extension-element-prefixes", "use-when", "xpath-default-namespace", "version"];

    /// <summary>The spec of an element of any version (see <see cref="ElementSpec.Since"/>); use <see cref="TryGet(string, XsltProcessorVersion, out ElementSpec)"/> to apply the processor mode.</summary>
    public static bool TryGet(string local, out ElementSpec spec) => Elements.TryGetValue(local, out spec!);

    /// <summary>The spec of an element as the given processor mode sees it: an element that is newer than the mode does not exist.</summary>
    public static bool TryGet(string local, XsltProcessorVersion mode, out ElementSpec spec) =>
        Elements.TryGetValue(local, out spec!) && Known(spec.Since, mode);

    /// <summary>True if something introduced in <paramref name="since"/> exists in processor mode <paramref name="mode"/>.</summary>
    public static bool Known(XsltProcessorVersion since, XsltProcessorVersion mode) => since == XsltProcessorVersion.Xslt20 || mode == XsltProcessorVersion.Xslt30;

    /// <summary>True for elements allowed in a sequence constructor.</summary>
    public static bool IsInstruction(string local, XsltProcessorVersion mode) => TryGet(local, mode, out var s) && s.IsInstruction;

    private static readonly string[] YesNoValues = ["yes", "no"];
    private static readonly string[] Validation = ["strict", "lax", "preserve", "strip"];


    private static readonly Dictionary<string, ElementSpec> Elements = Build();

    private static Dictionary<string, ElementSpec> Build()
    {
        var d = new Dictionary<string, ElementSpec>();
        var b = new Builder(d);
        RegisterCore(b);
        // One call per feature area, each in its own partial file (XsltSchema.Core30.cs ...): feature areas add rows there, never here.
        RegisterCore30(b); RegisterModes(b); RegisterControlFlow(b); RegisterMapsAndArrays(b); RegisterAccumulators(b); RegisterMergeAndEvaluate(b); RegisterPackages(b); RegisterSerialization(b);
        return d;
    }

    /// <summary>Adds rows to the table.</summary>
    internal sealed class Builder(Dictionary<string, ElementSpec> d)
    {
        // Attribute list syntax: "name" (optional), "name!" (required), "name:yn" (yes or no), "name:a|b|c" (enumeration);
        // a trailing "~" after the kind marks an attribute value template (checked only when no curly brackets occur);
        // a leading "^" marks an attribute that exists only in XSLT 3.0 (XTSE0090 in 2.0 mode). since30: the element itself is 3.0 only.
        /// <summary>Adds XSLT 3.0 attributes (names without a kind, optionally with a leading '^') to a row that an earlier registration made, without replacing the row.</summary>
        public void AddAttributes(string name, string attrs)
        {
            var spec = d[name];
            foreach (var tok in attrs.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                bool v30 = tok[0] == '^';
                spec.Attributes[v30 ? tok[1..] : tok] = new(AttrKind.Any, null, false, v30 ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20);
            }
        }

        /// <summary>Adds optional attributes (same syntax as <see cref="E"/>) to an element that an earlier row defined, without redefining the row.</summary>
        public void A(string element, string attrs)
        {
            var scratch = new Dictionary<string, ElementSpec>();
            new Builder(scratch).E(element, attrs, ContentModel.Any);
            foreach (var kv in scratch[element].Attributes) d[element].Attributes[kv.Key] = kv.Value;
        }

        public void E(string name, string attrs, ContentModel content, bool instruction = false, bool declaration = false, bool since30 = false)
        {
            var map = new Dictionary<string, AttrInfo>();
            var required = new List<string>();
            foreach (var tok in attrs.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string t = tok;
                var since = XsltProcessorVersion.Xslt20;
                if (t[0] == '^') { since = XsltProcessorVersion.Xslt30; t = t[1..]; }
                string? kind = null;
                int colon = t.IndexOf(':');
                if (colon >= 0) { kind = t[(colon + 1)..]; t = t[..colon]; }
                bool avt = false;
                if (kind != null && kind.EndsWith('~')) { avt = true; kind = kind[..^1]; }
                bool req = t.EndsWith('!');
                if (req) t = t[..^1];
                if (req) required.Add(t);
                if (string.IsNullOrEmpty(kind)) map[t] = new(AttrKind.Any, null, avt, since);
                else if (kind == "yn") map[t] = new(AttrKind.YesNo, YesNoValues, avt, since);
                else if (kind == "qname") map[t] = new(AttrKind.QName, null, avt, since);
                else if (kind == "char") map[t] = new(AttrKind.Char, null, avt, since);
                else if (kind == "validation") map[t] = new(AttrKind.Enum, Validation, avt, since);
                else map[t] = new(AttrKind.Enum, kind.Split('|'), avt, since);
            }
            d[name] = new ElementSpec
            {
                Name = name, Attributes = map, Required = required.ToArray(), Content = content,
                IsInstruction = instruction, IsDeclaration = declaration,
                Since = since30 ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20,
            };
        }
    }

    private static void RegisterCore(Builder b)
    {
        // ---- declarations
        b.E("stylesheet", "id extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation input-type-annotations:preserve|strip|unspecified", ContentModel.TopLevel);
        b.E("transform", "id extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation input-type-annotations:preserve|strip|unspecified", ContentModel.TopLevel);
        b.E("import", "href!", ContentModel.Empty, declaration: true);
        b.E("include", "href!", ContentModel.Empty, declaration: true);
        b.E("import-schema", "namespace schema-location", ContentModel.Any, declaration: true);
        b.E("strip-space", "elements!", ContentModel.Empty, declaration: true);
        b.E("preserve-space", "elements!", ContentModel.Empty, declaration: true);
        b.E("template", "match name:qname priority mode as", ContentModel.ParamsThenSequence, declaration: true);
        b.E("attribute-set", "name!:qname use-attribute-sets", ContentModel.Attributes, declaration: true);
        b.E("function", "name!:qname as override:yn", ContentModel.ParamsThenSequence, declaration: true);
        b.E("namespace-alias", "stylesheet-prefix! result-prefix!", ContentModel.Empty, declaration: true);
        b.E("key", "name!:qname match! use collation ^composite:yn", ContentModel.SequenceConstructor, declaration: true);
        b.E("decimal-format", "name:qname decimal-separator:char grouping-separator:char infinity minus-sign:char NaN percent:char per-mille:char zero-digit:char digit:char pattern-separator:char", ContentModel.Empty, declaration: true);
        // html-version is an XSLT 3.0 attribute but stays untagged: the W3C tests output-0724 to output-0726 carry spec XSLT20+ and use it (and suppress-indentation), and the
        // The 3.0-only attributes build-tree and item-separator are tagged here; xsl:output 3.0 handling decides the rest.
        b.E("output", "name:qname method byte-order-mark:yn cdata-section-elements doctype-public doctype-system encoding escape-uri-attributes:yn include-content-type:yn indent:yn media-type normalization-form omit-xml-declaration:yn standalone:yes|no|omit undeclare-prefixes:yn use-character-maps version html-version suppress-indentation ^build-tree:yn ^item-separator", ContentModel.Empty, declaration: true);
        b.E("character-map", "name!:qname use-character-maps", ContentModel.OutputCharacters, declaration: true);
        b.E("output-character", "character! string!", ContentModel.Empty);

        // ---- instructions (xsl:param and xsl:variable double as declarations)
        b.E("variable", "name!:qname select as", ContentModel.SequenceConstructor, instruction: true, declaration: true);
        b.E("param", "name!:qname select as required:yn tunnel:yn", ContentModel.SequenceConstructor, declaration: true);
        b.E("with-param", "name!:qname select as tunnel:yn", ContentModel.SequenceConstructor);
        b.E("apply-templates", "select mode", ContentModel.SortsAndWithParams, instruction: true);
        b.E("apply-imports", "", ContentModel.WithParams, instruction: true);
        b.E("next-match", "", ContentModel.WithParamsAndFallback, instruction: true);
        b.E("for-each", "select!", ContentModel.SortsThenSequence, instruction: true);
        b.E("if", "test!", ContentModel.SequenceConstructor, instruction: true);
        b.E("choose", "", ContentModel.Choose, instruction: true);
        b.E("when", "test!", ContentModel.SequenceConstructor);
        b.E("otherwise", "", ContentModel.SequenceConstructor);
        b.E("call-template", "name!:qname", ContentModel.WithParams, instruction: true);
        b.E("element", "name!:~ namespace:~ inherit-namespaces:yn use-attribute-sets type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        b.E("attribute", "name!:~ namespace:~ select separator:~ type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        b.E("value-of", "select separator:~ disable-output-escaping:yn", ContentModel.SequenceConstructor, instruction: true);
        b.E("text", "disable-output-escaping:yn", ContentModel.TextOnly, instruction: true);
        b.E("document", "validation:validation type", ContentModel.SequenceConstructor, instruction: true);
        b.E("processing-instruction", "name!:~ select", ContentModel.SequenceConstructor, instruction: true);
        b.E("namespace", "name!:~ select", ContentModel.SequenceConstructor, instruction: true);
        b.E("comment", "select", ContentModel.SequenceConstructor, instruction: true);
        b.E("copy", "copy-namespaces:yn inherit-namespaces:yn use-attribute-sets type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        b.E("copy-of", "select! copy-namespaces:yn type validation:validation", ContentModel.Empty, instruction: true);
        b.E("sequence", "select", ContentModel.FallbackOnly, instruction: true);
        b.E("number", "value select level:single|multiple|any count from format:~ lang:~ letter-value:~ ordinal:~ grouping-separator:~ grouping-size:~", ContentModel.Empty, instruction: true);
        b.E("sort", "select lang:~ order:ascending|descending~ collation:~ stable:yn~ case-order:upper-first|lower-first~ data-type:~", ContentModel.SequenceConstructor);
        b.E("perform-sort", "select", ContentModel.SortsPlusSequence, instruction: true);
        b.E("for-each-group", "select! group-by group-adjacent group-starting-with group-ending-with collation:~ ^composite:yn", ContentModel.SortsThenSequence, instruction: true);
        b.E("analyze-string", "select! regex!:~ flags:~", ContentModel.AnalyzeString, instruction: true);
        b.E("matching-substring", "", ContentModel.SequenceConstructor);
        b.E("non-matching-substring", "", ContentModel.SequenceConstructor);
        b.E("message", "select terminate:yn~", ContentModel.SequenceConstructor, instruction: true);
        b.E("fallback", "", ContentModel.SequenceConstructor, instruction: true);
        b.E("result-document", "format:~ href:~ validation:validation type method:~ byte-order-mark:yn~ cdata-section-elements:~ doctype-public:~ doctype-system:~ encoding:~ escape-uri-attributes:yn~ include-content-type:yn~ indent:yn~ media-type:~ normalization-form:~ omit-xml-declaration:yn~ standalone:yes|no|omit~ undeclare-prefixes:yn~ use-character-maps output-version:~", ContentModel.SequenceConstructor, instruction: true);

    }
}
