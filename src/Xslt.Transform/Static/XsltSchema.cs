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

internal sealed class ElementSpec
{
    public required string Name { get; init; }
    public required Dictionary<string, (AttrKind Kind, string[]? Values, bool Avt)> Attributes { get; init; }
    public required string[] Required { get; init; }
    public ContentModel Content { get; init; }
    public bool IsInstruction { get; init; }
    public bool IsDeclaration { get; init; }
}

/// <summary>
/// The XSLT 2.0 element and attribute tables (element syntax summaries of the specification), used by the stylesheet validator for
/// XTSE0010, XTSE0020, XTSE0090 and the content model checks, and by <c>element-available</c>.
/// </summary>
internal static class XsltSchema
{
    /// <summary>The standard attributes allowed on every XSLT element (3.5).</summary>
    public static readonly string[] StandardAttributes =
        ["default-collation", "exclude-result-prefixes", "extension-element-prefixes", "use-when", "xpath-default-namespace", "version"];

    public static bool TryGet(string local, out ElementSpec spec) => Elements.TryGetValue(local, out spec!);

    /// <summary>True for elements allowed in a sequence constructor.</summary>
    public static bool IsInstruction(string local) => Elements.TryGetValue(local, out var s) && s.IsInstruction;

    private static readonly string[] YesNoValues = ["yes", "no"];
    private static readonly string[] Validation = ["strict", "lax", "preserve", "strip"];

    private static readonly Dictionary<string, ElementSpec> Elements = Build();

    private static Dictionary<string, ElementSpec> Build()
    {
        var d = new Dictionary<string, ElementSpec>();

        // Attribute list syntax: "name" (optional), "name!" (required), "name:yn" (yes or no), "name:a|b|c" (enumeration);
        // a trailing "~" after the kind marks an attribute value template (checked only when no curly brackets occur).
        void E(string name, string attrs, ContentModel content, bool instruction = false, bool declaration = false)
        {
            var map = new Dictionary<string, (AttrKind, string[]?, bool)>();
            var required = new List<string>();
            foreach (var tok in attrs.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                string t = tok;
                string? kind = null;
                int colon = t.IndexOf(':');
                if (colon >= 0) { kind = t[(colon + 1)..]; t = t[..colon]; }
                bool avt = false;
                if (kind != null && kind.EndsWith('~')) { avt = true; kind = kind[..^1]; }
                bool req = t.EndsWith('!');
                if (req) t = t[..^1];
                if (req) required.Add(t);
                if (string.IsNullOrEmpty(kind)) map[t] = (AttrKind.Any, null, avt);
                else if (kind == "yn") map[t] = (AttrKind.YesNo, YesNoValues, avt);
                else if (kind == "qname") map[t] = (AttrKind.QName, null, avt);
                else if (kind == "char") map[t] = (AttrKind.Char, null, avt);
                else if (kind == "validation") map[t] = (AttrKind.Enum, Validation, avt);
                else map[t] = (AttrKind.Enum, kind.Split('|'), avt);
            }
            d[name] = new ElementSpec
            {
                Name = name, Attributes = map, Required = required.ToArray(), Content = content,
                IsInstruction = instruction, IsDeclaration = declaration,
            };
        }


        // ---- declarations
        E("stylesheet", "id extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation input-type-annotations:preserve|strip|unspecified", ContentModel.TopLevel);
        E("transform", "id extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation input-type-annotations:preserve|strip|unspecified", ContentModel.TopLevel);
        E("import", "href!", ContentModel.Empty, declaration: true);
        E("include", "href!", ContentModel.Empty, declaration: true);
        E("import-schema", "namespace schema-location", ContentModel.Any, declaration: true);
        E("strip-space", "elements!", ContentModel.Empty, declaration: true);
        E("preserve-space", "elements!", ContentModel.Empty, declaration: true);
        E("template", "match name:qname priority mode as", ContentModel.ParamsThenSequence, declaration: true);
        E("attribute-set", "name!:qname use-attribute-sets", ContentModel.Attributes, declaration: true);
        E("function", "name!:qname as override:yn", ContentModel.ParamsThenSequence, declaration: true);
        E("namespace-alias", "stylesheet-prefix! result-prefix!", ContentModel.Empty, declaration: true);
        E("key", "name!:qname match! use collation", ContentModel.SequenceConstructor, declaration: true);
        E("decimal-format", "name:qname decimal-separator:char grouping-separator:char infinity minus-sign:char NaN percent:char per-mille:char zero-digit:char digit:char pattern-separator:char", ContentModel.Empty, declaration: true);
        E("output", "name:qname method byte-order-mark:yn cdata-section-elements doctype-public doctype-system encoding escape-uri-attributes:yn include-content-type:yn indent:yn media-type normalization-form omit-xml-declaration:yn standalone:yes|no|omit undeclare-prefixes:yn use-character-maps version html-version suppress-indentation", ContentModel.Empty, declaration: true);
        E("character-map", "name!:qname use-character-maps", ContentModel.OutputCharacters, declaration: true);
        E("output-character", "character! string!", ContentModel.Empty);

        // ---- instructions (xsl:param and xsl:variable double as declarations)
        E("variable", "name!:qname select as", ContentModel.SequenceConstructor, instruction: true, declaration: true);
        E("param", "name!:qname select as required:yn tunnel:yn", ContentModel.SequenceConstructor, declaration: true);
        E("with-param", "name!:qname select as tunnel:yn", ContentModel.SequenceConstructor);
        E("apply-templates", "select mode", ContentModel.SortsAndWithParams, instruction: true);
        E("apply-imports", "", ContentModel.WithParams, instruction: true);
        E("next-match", "", ContentModel.WithParamsAndFallback, instruction: true);
        E("for-each", "select!", ContentModel.SortsThenSequence, instruction: true);
        E("if", "test!", ContentModel.SequenceConstructor, instruction: true);
        E("choose", "", ContentModel.Choose, instruction: true);
        E("when", "test!", ContentModel.SequenceConstructor);
        E("otherwise", "", ContentModel.SequenceConstructor);
        E("call-template", "name!:qname", ContentModel.WithParams, instruction: true);
        E("element", "name!:~ namespace:~ inherit-namespaces:yn use-attribute-sets type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        E("attribute", "name!:~ namespace:~ select separator:~ type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        E("value-of", "select separator:~ disable-output-escaping:yn", ContentModel.SequenceConstructor, instruction: true);
        E("text", "disable-output-escaping:yn", ContentModel.TextOnly, instruction: true);
        E("document", "validation:validation type", ContentModel.SequenceConstructor, instruction: true);
        E("processing-instruction", "name!:~ select", ContentModel.SequenceConstructor, instruction: true);
        E("namespace", "name!:~ select", ContentModel.SequenceConstructor, instruction: true);
        E("comment", "select", ContentModel.SequenceConstructor, instruction: true);
        E("copy", "copy-namespaces:yn inherit-namespaces:yn use-attribute-sets type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        E("copy-of", "select! copy-namespaces:yn type validation:validation", ContentModel.Empty, instruction: true);
        E("sequence", "select", ContentModel.FallbackOnly, instruction: true);
        E("number", "value select level:single|multiple|any count from format:~ lang:~ letter-value:~ ordinal:~ grouping-separator:~ grouping-size:~", ContentModel.Empty, instruction: true);
        E("sort", "select lang:~ order:ascending|descending~ collation:~ stable:yn~ case-order:upper-first|lower-first~ data-type:~", ContentModel.SequenceConstructor);
        E("perform-sort", "select", ContentModel.SortsPlusSequence, instruction: true);
        E("for-each-group", "select! group-by group-adjacent group-starting-with group-ending-with collation:~", ContentModel.SortsThenSequence, instruction: true);
        E("analyze-string", "select! regex!:~ flags:~", ContentModel.AnalyzeString, instruction: true);
        E("matching-substring", "", ContentModel.SequenceConstructor);
        E("non-matching-substring", "", ContentModel.SequenceConstructor);
        E("message", "select terminate:yn~", ContentModel.SequenceConstructor, instruction: true);
        E("fallback", "", ContentModel.SequenceConstructor, instruction: true);
        E("result-document", "format:~ href:~ validation:validation type method:~ byte-order-mark:yn~ cdata-section-elements:~ doctype-public:~ doctype-system:~ encoding:~ escape-uri-attributes:yn~ include-content-type:yn~ indent:yn~ media-type:~ normalization-form:~ omit-xml-declaration:yn~ standalone:yes|no|omit~ undeclare-prefixes:yn~ use-character-maps output-version:~", ContentModel.SequenceConstructor, instruction: true);

        return d;
    }
}
