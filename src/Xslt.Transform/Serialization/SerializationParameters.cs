using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Serialization parameters of one output definition (<c>xsl:output</c>, optionally overridden by <c>xsl:result-document</c>).
/// Every parameter distinguishes "explicitly specified" (the <c>...Raw</c> property is non-null) from "absent": defaults that
/// depend on the output method or on the result tree (method itself, indent, media type, encoding behaviour) are resolved when the
/// result is serialized, by <see cref="Serializer"/>. The public properties return the effective value with the XML-method default.
/// </summary>
public sealed record SerializationParameters
{
    public string? MethodRaw { get; init; }
    public string? VersionRaw { get; init; }
    public string? EncodingRaw { get; init; }
    public bool? OmitXmlDeclarationRaw { get; init; }
    public bool? IndentRaw { get; init; }
    /// <summary>"yes", "no" or "omit"; null when not specified.</summary>
    public string? StandaloneRaw { get; init; }
    public string? MediaTypeRaw { get; init; }
    /// <summary>Zero length means "explicitly absent".</summary>
    public string? DoctypePublicRaw { get; init; }
    /// <summary>Zero length means "explicitly absent".</summary>
    public string? DoctypeSystemRaw { get; init; }
    public bool? EscapeUriAttributesRaw { get; init; }
    public bool? IncludeContentTypeRaw { get; init; }
    public bool? UndeclarePrefixesRaw { get; init; }
    public bool? ByteOrderMarkRaw { get; init; }
    public string? NormalizationFormRaw { get; init; }
    // XSLT 3.0 parameters (S7); they stay null in XSLT 2.0 mode.
    /// <summary>The item-separator; the text <c>#absent</c> means "explicitly absent".</summary>
    public string? ItemSeparatorRaw { get; init; }
    public string? JsonNodeOutputMethodRaw { get; init; }
    public bool? AllowDuplicateNamesRaw { get; init; }
    public bool? BuildTreeRaw { get; init; }
    /// <summary>The html-version, as written (a decimal such as 5 or 5.0).</summary>
    public string? HtmlVersionRaw { get; init; }
    /// <summary>The absolute URI of the <c>parameter-document</c>, merged in when the run starts (null when there is none).</summary>
    internal string? ParameterDocumentUri { get; init; }
    /// <summary>Set for the nodes inside JSON and adaptive output: an element in the XHTML namespace counts as an HTML element for the html method whatever the html-version (as Saxon does).</summary>
    internal bool TreatXhtmlNamespaceAsHtml { get; init; }
    /// <summary>The implicit principal result of a version 1.0 stylesheet is never detected as XHTML: the default method is xml (XSLT 2.0, section 20).</summary>
    public bool ImplicitXhtmlAsXml { get; init; }
    /// <summary>Set when an <c>xsl:result-document</c> attribute value turned out to be invalid at run time: reported as SEPM0016 when the result is serialized.</summary>
    public string? InvalidValue { get; init; }
    /// <summary>Union of all declared cdata-section-elements.</summary>
    public IReadOnlyList<QName> CdataSectionElements { get; init; } = [];
    /// <summary>Union of the declared suppress-indentation element names (XSLT 3.0).</summary>
    public IReadOnlyList<QName> SuppressIndentation { get; init; } = [];
    /// <summary>The expanded character map (code point to replacement string); null or empty when no character map applies.</summary>
    public IReadOnlyDictionary<int, string>? CharacterMap { get; init; }

    /// <summary>The output method; the XML default when not specified (see <see cref="MethodRaw"/>: when null the serializer picks the method from the result tree).</summary>
    public string Method { get => MethodRaw ?? "xml"; init => MethodRaw = value; }
    public string Version { get => VersionRaw ?? "1.0"; init => VersionRaw = value; }
    public string Encoding { get => EncodingRaw ?? "UTF-8"; init => EncodingRaw = value; }
    public bool OmitXmlDeclaration { get => OmitXmlDeclarationRaw ?? false; init => OmitXmlDeclarationRaw = value; }
    public bool Indent { get => IndentRaw ?? false; init => IndentRaw = value; }
    /// <summary>"yes", "no" or null (omit).</summary>
    public string? Standalone { get => StandaloneRaw is null or "omit" ? null : StandaloneRaw; init => StandaloneRaw = value ?? "omit"; }
    public string? MediaType { get => MediaTypeRaw; init => MediaTypeRaw = value; }
    public string? DoctypePublic { get => string.IsNullOrEmpty(DoctypePublicRaw) ? null : DoctypePublicRaw; init => DoctypePublicRaw = value; }
    public string? DoctypeSystem { get => string.IsNullOrEmpty(DoctypeSystemRaw) ? null : DoctypeSystemRaw; init => DoctypeSystemRaw = value; }
    public bool EscapeUriAttributes { get => EscapeUriAttributesRaw ?? true; init => EscapeUriAttributesRaw = value; }
    public bool IncludeContentType { get => IncludeContentTypeRaw ?? true; init => IncludeContentTypeRaw = value; }
    public bool UndeclarePrefixes { get => UndeclarePrefixesRaw ?? false; init => UndeclarePrefixesRaw = value; }
    public string NormalizationForm { get => NormalizationFormRaw ?? "none"; init => NormalizationFormRaw = value; }

    public string? ItemSeparator => ItemSeparatorRaw is null or "#absent" ? null : ItemSeparatorRaw;
    public string JsonNodeOutputMethod => JsonNodeOutputMethodRaw ?? "xml";
    public bool AllowDuplicateNames => AllowDuplicateNamesRaw ?? false;

    /// <summary>True when the output method is the XSLT 3.0 <c>json</c> or <c>adaptive</c> one.</summary>
    internal bool IsItemMethod => MethodRaw is "json" or "adaptive";

    /// <summary>XSLT 3.0: whether the principal result is built as a tree (the default is yes, except for the json and adaptive methods).</summary>
    internal bool BuildsTree => BuildTreeRaw ?? !IsItemMethod;

    /// <summary>True when the html-version is 5 (5, 5.0, 5.00 ...).</summary>
    internal bool IsHtml5 => decimal.TryParse(HtmlVersionRaw, System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var v) && v == 5m;

    public static SerializationParameters Default { get; } = new();

    /// <summary>
    /// Overlays <paramref name="over"/> on this definition the way one <c>xsl:output</c> overrides another: explicit values win,
    /// cdata-section-elements are united and character maps supplement (the overlay takes precedence).
    /// </summary>
    public SerializationParameters Overlay(SerializationParameters over)
    {
        var cdata = CdataSectionElements;
        if (over.CdataSectionElements.Count > 0)
        {
            var list = new List<QName>(cdata);
            foreach (var q in over.CdataSectionElements) if (!list.Contains(q)) list.Add(q);
            cdata = list;
        }
        var suppress = SuppressIndentation;
        if (over.SuppressIndentation.Count > 0)
        {
            var list = new List<QName>(suppress);
            foreach (var q in over.SuppressIndentation) if (!list.Contains(q)) list.Add(q);
            suppress = list;
        }
        var map = CharacterMap;
        if (over.CharacterMap is { Count: > 0 })
        {
            var d = map == null ? new Dictionary<int, string>() : new Dictionary<int, string>(map);
            foreach (var kv in over.CharacterMap) d[kv.Key] = kv.Value;
            map = d;
        }
        return this with
        {
            MethodRaw = over.MethodRaw ?? MethodRaw,
            VersionRaw = over.VersionRaw ?? VersionRaw,
            EncodingRaw = over.EncodingRaw ?? EncodingRaw,
            OmitXmlDeclarationRaw = over.OmitXmlDeclarationRaw ?? OmitXmlDeclarationRaw,
            IndentRaw = over.IndentRaw ?? IndentRaw,
            StandaloneRaw = over.StandaloneRaw ?? StandaloneRaw,
            MediaTypeRaw = over.MediaTypeRaw ?? MediaTypeRaw,
            DoctypePublicRaw = over.DoctypePublicRaw ?? DoctypePublicRaw,
            DoctypeSystemRaw = over.DoctypeSystemRaw ?? DoctypeSystemRaw,
            EscapeUriAttributesRaw = over.EscapeUriAttributesRaw ?? EscapeUriAttributesRaw,
            IncludeContentTypeRaw = over.IncludeContentTypeRaw ?? IncludeContentTypeRaw,
            UndeclarePrefixesRaw = over.UndeclarePrefixesRaw ?? UndeclarePrefixesRaw,
            ByteOrderMarkRaw = over.ByteOrderMarkRaw ?? ByteOrderMarkRaw,
            NormalizationFormRaw = over.NormalizationFormRaw ?? NormalizationFormRaw,
            ItemSeparatorRaw = over.ItemSeparatorRaw ?? ItemSeparatorRaw,
            JsonNodeOutputMethodRaw = over.JsonNodeOutputMethodRaw ?? JsonNodeOutputMethodRaw,
            AllowDuplicateNamesRaw = over.AllowDuplicateNamesRaw ?? AllowDuplicateNamesRaw,
            BuildTreeRaw = over.BuildTreeRaw ?? BuildTreeRaw,
            HtmlVersionRaw = over.HtmlVersionRaw ?? HtmlVersionRaw,
            ParameterDocumentUri = over.ParameterDocumentUri ?? ParameterDocumentUri,
            CdataSectionElements = cdata,
            SuppressIndentation = suppress,
            CharacterMap = map,
            InvalidValue = over.InvalidValue ?? InvalidValue,
        };
    }
}
