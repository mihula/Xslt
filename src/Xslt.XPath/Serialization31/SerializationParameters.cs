using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Serialization31;

/// <summary>
/// The serialization parameters of XSLT and XQuery Serialization 3.1 as far as <c>fn:serialize</c> needs them. Built from a parameter map
/// (<see cref="FromMap"/>) or from an <c>output:serialization-parameters</c> element (<see cref="FromElement"/>); errors use the codes of
/// <c>fn:serialize</c> (XPTY0004 for a wrongly typed map value or element, SEPM0017 for an invalid parameter, SEPM0018/SEPM0019 for duplicates).
/// </summary>
public sealed class SerializationParameters
{
    /// <summary>The namespace of the <c>output:serialization-parameters</c> element.</summary>
    public const string OutputNamespace = "http://www.w3.org/2010/xslt-xquery-serialization";

    private static readonly HashSet<string> Methods = ["xml", "xhtml", "html", "text", "json", "adaptive"];

    /// <summary>The output method: xml, xhtml, html, text, json or adaptive; default xml.</summary>
    public string Method { get; set; } = "xml";
    /// <summary>JSON output: allow duplicate keys in a map (<c>allow-duplicate-names</c>).</summary>
    public bool AllowDuplicateNames { get; set; }
    /// <summary>Write a byte order mark when serializing to bytes (<c>byte-order-mark</c>).</summary>
    public bool ByteOrderMark { get; set; }
    /// <summary>Names of the elements whose text is written as CDATA sections (<c>cdata-section-elements</c>).</summary>
    public HashSet<QName> CdataSectionElements { get; } = [];
    /// <summary>The public identifier of the DOCTYPE (<c>doctype-public</c>).</summary>
    public string? DoctypePublic { get; set; }
    /// <summary>The system identifier of the DOCTYPE (<c>doctype-system</c>).</summary>
    public string? DoctypeSystem { get; set; }
    /// <summary>The output encoding name; default UTF-8.</summary>
    public string Encoding { get; set; } = "UTF-8";
    /// <summary>Escape URI attribute values in the html and xhtml methods (<c>escape-uri-attributes</c>); default true.</summary>
    public bool EscapeUriAttributes { get; set; } = true;
    /// <summary>Add a <c>meta</c> content-type element to the html and xhtml head (<c>include-content-type</c>); default true.</summary>
    public bool IncludeContentType { get; set; } = true;
    /// <summary>Indent the output (<c>indent</c>); default false.</summary>
    public bool Indent { get; set; }
    /// <summary>The string written between items of a sequence (<c>item-separator</c>); null: none.</summary>
    public string? ItemSeparator { get; set; }
    /// <summary>The method used for nodes inside JSON output (<c>json-node-output-method</c>); default xml.</summary>
    public string JsonNodeOutputMethod { get; set; } = "xml";
    /// <summary>The media type (<c>media-type</c>); null: not specified.</summary>
    public string? MediaType { get; set; }
    /// <summary>The Unicode normalization form: none, NFC, NFD, NFKC, NFKD or fully-normalized; default none.</summary>
    public string NormalizationForm { get; set; } = "none";
    /// <summary>Default yes: <c>fn:serialize</c> produces the markup without an XML declaration unless asked.</summary>
    public bool OmitXmlDeclaration { get; set; } = true;
    /// <summary>null (omit), "yes" or "no".</summary>
    public string? Standalone { get; set; }
    /// <summary>Names of the elements whose content is never indented (<c>suppress-indentation</c>).</summary>
    public HashSet<QName> SuppressIndentation { get; } = [];
    /// <summary>XML 1.1 namespace undeclaration (<c>undeclare-prefixes</c>); default false.</summary>
    public bool UndeclarePrefixes { get; set; }
    /// <summary>The character map, from code point to replacement string, applied before escaping (<c>use-character-maps</c> after resolution).</summary>
    public Dictionary<int, string> CharacterMaps { get; } = [];
    private string? _version;
    private decimal? _htmlVersion;
    /// <summary>The version of the output method (<c>version</c>); default 1.0.</summary>
    public string Version { get => _version ?? "1.0"; set => _version = value; }
    /// <summary>True when <see cref="Version"/> was set (the XSLT bridge passes only specified values on).</summary>
    internal bool HasVersion => _version != null;
    /// <summary>True when <see cref="HtmlVersion"/> was set.</summary>
    internal bool HasHtmlVersion => _htmlVersion != null;
    /// <summary>The HTML version of the html and xhtml methods (<c>html-version</c>); default 5.0.</summary>
    public decimal HtmlVersion { get => _htmlVersion ?? 5.0m; set => _htmlVersion = value; }
    /// <summary>The HTML version that governs the html and xhtml methods: <c>html-version</c>, else (html method only) <c>version</c> when it is numeric, else 5.0.</summary>
    internal decimal EffectiveHtmlVersion =>
        _htmlVersion ?? (Method == "html" && _version != null && decimal.TryParse(_version, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : 5.0m);
    /// <summary>
    /// A host's serializer for the nodes inside JSON and adaptive output (arguments: the node, the output method, and whether the text goes into a JSON string).
    /// When null the markup writer of this namespace is used. The XSLT processor installs its own event serializer here so that nodes inside a JSON
    /// or adaptive result are written exactly as the markup methods of <c>xsl:output</c> write them.
    /// </summary>
    public Func<INode, string, bool, string>? NodeSerializer { get; set; }

    // ------------------------------------------------------------------ from a map

    /// <summary>The parameters described by a parameter map.</summary>
    public static SerializationParameters FromMap(XdmMap map)
    {
        var p = new SerializationParameters();
        p.Overlay(map);
        return p;
    }

    /// <summary>Applies the entries of a parameter map on top of the current values (the API parameters of a host that already holds defaults, such as the declared options of a query); validates the result.</summary>
    public void Overlay(XdmMap map)
    {
        var p = this;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in map.Entries)
        {
            string? name = e.Key switch
            {
                XsString or XsUntypedAtomic or XsAnyUri => e.Key.StringValue,
                XsQName => null,   // an xs:QName key names an implementation-defined parameter (a no-namespace one is disallowed): ignored
                _ => throw new XPathDynamicException("XPTY0004", $"Serialization parameter keys must be xs:string or xs:QName, found {e.Key.Type}"),
            };
            if (name == null) continue;
            if (!seen.Add(name)) throw new XPathDynamicException("SEPM0019", $"The serialization parameter '{name}' is specified twice");
            p.ApplyMapValue(name, e.Value);
        }
        p.Validate();
    }

    private static IAtomicValue One(ISequence v, string name, bool atomizeNodes = true)
    {
        if (v.Count == 1 && v[0] is IAtomicValue a) return a;
        if (atomizeNodes && v.Count == 1 && v[0] is INode n) return n.TypedValue;
        throw new XPathDynamicException("XPTY0004", $"The value of the serialization parameter '{name}' must be a single atomic value");
    }

    private static bool Bool(ISequence v, string name)
    {
        var a = One(v, name);
        if (a is XsBoolean b) return b.Value;
        if (a is XsUntypedAtomic u && ParseBool(u.Value) is { } r) return r;
        throw new XPathDynamicException("XPTY0004", $"The value of the serialization parameter '{name}' must be an xs:boolean");
    }

    private static bool? ParseBool(string s) => s.Trim() switch
    {
        "true" or "1" or "yes" => true,
        "false" or "0" or "no" => false,
        _ => null,
    };

    private static string Str(ISequence v, string name, bool atomizeNodes = true)
    {
        var a = One(v, name, atomizeNodes);
        if (a is XsString or XsUntypedAtomic or XsAnyUri) return a.StringValue;
        throw new XPathDynamicException("XPTY0004", $"The value of the serialization parameter '{name}' must be an xs:string");
    }

    private static string StrOrQName(ISequence v, string name)
    {
        var a = One(v, name);
        if (a is XsQName q) return q.Value.Namespace.Length == 0 ? q.Value.Local : "Q{" + q.Value.Namespace + "}" + q.Value.Local;
        if (a is XsString or XsUntypedAtomic or XsAnyUri) return a.StringValue;
        throw new XPathDynamicException("XPTY0004", $"The value of the serialization parameter '{name}' must be an xs:string or xs:QName");
    }

    private static IEnumerable<QName> QNames(ISequence v, string name)
    {
        foreach (var item in Atomics.AtomizeToSequence(v))   // arrays are flattened
        {
            if (item is XsQName q) yield return q.Value;
            else throw new XPathDynamicException("XPTY0004", $"The value of the serialization parameter '{name}' must be a sequence of xs:QName");
        }
    }

    private void ApplyMapValue(string name, ISequence v)
    {
        switch (name)
        {
            case "method": Method = StrOrQName(v, name); break;
            case "allow-duplicate-names": AllowDuplicateNames = Bool(v, name); break;
            case "byte-order-mark": ByteOrderMark = Bool(v, name); break;
            case "escape-uri-attributes": EscapeUriAttributes = Bool(v, name); break;
            case "include-content-type": IncludeContentType = Bool(v, name); break;
            case "indent": Indent = Bool(v, name); break;
            case "omit-xml-declaration": OmitXmlDeclaration = Bool(v, name); break;
            case "undeclare-prefixes": UndeclarePrefixes = Bool(v, name); break;
            case "standalone":
                if (v.Count == 0) Standalone = null;
                else
                {
                    var a = One(v, name);
                    if (a is XsBoolean b) Standalone = b.Value ? "yes" : "no";
                    else if (a is XsUntypedAtomic) SetStandalone(a.StringValue);   // an xs:string is a type error (the parameter is xs:boolean?)
                    else throw new XPathDynamicException("XPTY0004", "The value of the serialization parameter 'standalone' must be an xs:boolean");
                }
                break;
            case "cdata-section-elements": foreach (var q in QNames(v, name)) CdataSectionElements.Add(q); break;
            case "suppress-indentation": foreach (var q in QNames(v, name)) SuppressIndentation.Add(q); break;
            case "doctype-public": DoctypePublic = Str(v, name); break;
            case "doctype-system": DoctypeSystem = Str(v, name); break;
            case "encoding": Encoding = Str(v, name); break;
            case "item-separator": ItemSeparator = Str(v, name); break;
            case "json-node-output-method": JsonNodeOutputMethod = StrOrQName(v, name); break;
            case "media-type": MediaType = Str(v, name); break;
            case "normalization-form": NormalizationForm = Str(v, name); break;
            case "version": Version = Str(v, name); break;
            case "html-version":
                {
                    var a = One(v, name);
                    HtmlVersion = a switch
                    {
                        XsInteger i => i.Value,
                        XsDecimal d => d.ToDecimalLossy(),
                        XsDouble x when double.IsFinite(x.Value) => (decimal)x.Value,
                        XsFloat f when float.IsFinite(f.Value) => (decimal)f.Value,
                        _ => throw new XPathDynamicException("XPTY0004", "The value of the serialization parameter 'html-version' must be an xs:decimal"),
                    };
                    break;
                }
            case "use-character-maps":
                {
                    if (v.Count != 1 || v[0] is not XdmMap cm)
                        throw new XPathDynamicException("XPTY0004", "The value of the serialization parameter 'use-character-maps' must be a map");
                    foreach (var e in cm.Entries)
                    {
                        if (e.Key is not (XsString or XsUntypedAtomic))
                            throw new XPathDynamicException("XPTY0004", "The keys of a character map must be xs:string");
                        string k = e.Key.StringValue;
                        string val = Str(e.Value, "use-character-maps", atomizeNodes: false);
                        AddCharacterMap(k, val, "SEPM0016");
                    }
                    break;
                }
            default:
                break;   // an unrecognised name of a parameter map is ignored (option parameter conventions, Serialization 3.1 section 3.1)
        }
    }

    private void AddCharacterMap(string character, string mapString, string errorForLength)
    {
        if (character.Length == 0 || (character.Length != (char.IsSurrogatePair(character, 0) ? 2 : 1)))
            throw new XPathDynamicException(errorForLength, "A character map key must be a single character");
        int cp = char.ConvertToUtf32(character, 0);
        if (!CharacterMaps.TryAdd(cp, mapString))
            throw new XPathDynamicException("SEPM0018", $"The character '{character}' is mapped twice");
    }

    private void SetStandalone(string v)
    {
        switch (v.Trim())
        {
            case "yes" or "true" or "1": Standalone = "yes"; break;
            case "no" or "false" or "0": Standalone = "no"; break;
            case "omit": Standalone = null; break;
            default: throw new XPathDynamicException("SEPM0017", $"Invalid value '{v}' for the serialization parameter 'standalone'");
        }
    }

    // ------------------------------------------------------------------ from an element

    /// <summary>The parameters described by an <c>output:serialization-parameters</c> element.</summary>
    public static SerializationParameters FromElement(XdmNode root)
    {
        var p = new SerializationParameters();
        p.Overlay(root);
        return p;
    }

    /// <summary>Applies an <c>output:serialization-parameters</c> element on top of the current values (see <see cref="Overlay(XdmMap)"/>); validates the result.</summary>
    public void Overlay(XdmNode root)
    {
        var p = this;
        if (root.Kind != NodeKind.Element || root.Name.Namespace != OutputNamespace || root.Name.Local != "serialization-parameters")
            throw new XPathDynamicException("XPTY0004", "The serialization parameters must be an output:serialization-parameters element");
        foreach (var a in root.Attributes)
            if (a.Name.Namespace.Length == 0) throw new XPathDynamicException("SEPM0017", $"Unexpected attribute '{a.Name.Local}' on output:serialization-parameters");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var child in root.Children)
        {
            if (child is not XdmNode e || e.Kind != NodeKind.Element) continue;
            if (e.Name.Namespace.Length == 0) throw new XPathDynamicException("SEPM0017", $"Unexpected element '{e.Name.Local}' in the serialization parameters");
            string name = e.Name.Local;
            if (!seen.Add("Q{" + e.Name.Namespace + "}" + name)) throw new XPathDynamicException("SEPM0019", $"The serialization parameter '{name}' is specified twice");
            if (e.Name.Namespace != OutputNamespace) continue;           // vendor extension
            p.ApplyElement(name, e);
        }
        p.Validate();
    }

    /// <summary>A method name from an attribute value: whitespace is ignored and an EQName in no namespace (<c>Q{}xml</c>) is the plain name.</summary>
    private static string MethodName(string v)
    {
        v = v.Trim();
        return v.StartsWith("Q{}", StringComparison.Ordinal) ? v[3..] : v;
    }

    private static string? ValueAttribute(XdmNode e, bool required = true)
    {
        string? value = null;
        foreach (var a in e.Attributes)
        {
            if (a.Name.Namespace.Length != 0) continue;
            if (a.Name.Local != "value") throw new XPathDynamicException("SEPM0017", $"Unexpected attribute '{a.Name.Local}' on output:{e.Name.Local}");
            value = a.StringValue;
        }
        if (value == null && required) throw new XPathDynamicException("SEPM0017", $"output:{e.Name.Local} has no value attribute");
        return value;
    }

    private static bool BoolAttr(XdmNode e) =>
        ParseBool(ValueAttribute(e)!) ?? throw new XPathDynamicException("SEPM0017", $"Invalid value for output:{e.Name.Local}");

    private static IEnumerable<QName> QNameList(XdmNode e)
    {
        foreach (var token in ValueAttribute(e)!.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("Q{", StringComparison.Ordinal))
            {
                int close = token.IndexOf('}');
                if (close < 0) throw new XPathDynamicException("SEPM0017", $"Invalid EQName '{token}'");
                yield return new QName(token[2..close], token[(close + 1)..]);
                continue;
            }
            int colon = token.IndexOf(':');
            if (colon < 0)
            {
                // Serialization 3.1: an unprefixed name is in the default namespace in scope of the element (the names are element names).
                string? dflt = e.InScopeNamespaces().Where(n => n.prefix.Length == 0).Select(n => n.uri).FirstOrDefault();
                yield return new QName(dflt ?? "", token);
                continue;
            }
            string prefix = token[..colon];
            string? uri = e.InScopeNamespaces().Where(n => n.prefix == prefix).Select(n => n.uri).FirstOrDefault();
            if (uri == null) throw new XPathDynamicException("SEPM0017", $"The prefix '{prefix}' is not declared");
            yield return new QName(uri, token[(colon + 1)..], prefix);
        }
    }

    private void ApplyElement(string name, XdmNode e)
    {
        switch (name)
        {
            case "method": Method = MethodName(ValueAttribute(e)!); break;
            case "allow-duplicate-names": AllowDuplicateNames = BoolAttr(e); break;
            case "byte-order-mark": ByteOrderMark = BoolAttr(e); break;
            case "escape-uri-attributes": EscapeUriAttributes = BoolAttr(e); break;
            case "include-content-type": IncludeContentType = BoolAttr(e); break;
            case "indent": Indent = BoolAttr(e); break;
            case "omit-xml-declaration": OmitXmlDeclaration = BoolAttr(e); break;
            case "undeclare-prefixes": UndeclarePrefixes = BoolAttr(e); break;
            case "standalone": SetStandalone(ValueAttribute(e)!); break;
            case "cdata-section-elements": foreach (var q in QNameList(e)) CdataSectionElements.Add(q); break;
            case "suppress-indentation": foreach (var q in QNameList(e)) SuppressIndentation.Add(q); break;
            case "doctype-public": DoctypePublic = ValueAttribute(e); break;
            case "doctype-system": DoctypeSystem = ValueAttribute(e); break;
            case "encoding": Encoding = ValueAttribute(e)!; break;
            case "item-separator": ItemSeparator = ValueAttribute(e); break;
            case "json-node-output-method": JsonNodeOutputMethod = MethodName(ValueAttribute(e)!); break;
            case "media-type": MediaType = ValueAttribute(e); break;
            case "normalization-form": NormalizationForm = ValueAttribute(e)!.Trim(); break;
            case "version": Version = ValueAttribute(e)!; break;
            case "html-version":
                if (!decimal.TryParse(ValueAttribute(e)!.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var hv))
                    throw new XPathDynamicException("SEPM0017", "Invalid value for output:html-version");
                HtmlVersion = hv;
                break;
            case "use-character-maps":
                if (ValueAttribute(e, required: false) != null) throw new XPathDynamicException("SEPM0017", "output:use-character-maps has no value attribute");
                foreach (var cm in e.Children)
                {
                    if (cm is not XdmNode m || m.Kind != NodeKind.Element) continue;
                    if (m.Name.Namespace != OutputNamespace || m.Name.Local != "character-map")
                        throw new XPathDynamicException("SEPM0017", "output:use-character-maps may contain only output:character-map elements");
                    string? character = null, mapString = null;
                    foreach (var a in m.Attributes)
                    {
                        if (a.Name.Namespace.Length != 0) continue;
                        if (a.Name.Local == "character") character = a.StringValue;
                        else if (a.Name.Local == "map-string") mapString = a.StringValue;
                        else throw new XPathDynamicException("SEPM0017", $"Unexpected attribute '{a.Name.Local}' on output:character-map");
                    }
                    if (character == null || mapString == null) throw new XPathDynamicException("SEPM0017", "output:character-map needs character and map-string");
                    AddCharacterMap(character, mapString, "SEPM0017");
                }
                break;
            default:
                throw new XPathDynamicException("SEPM0017", $"'output:{name}' is not a serialization parameter");
        }
    }

    // ------------------------------------------------------------------ validation

    private void Validate()
    {
        if (!Methods.Contains(Method)) throw new XPathDynamicException("SEPM0017", $"The serialization method '{Method}' is not supported");
        if (!Methods.Contains(JsonNodeOutputMethod)) throw new XPathDynamicException("SEPM0017", $"Invalid json-node-output-method '{JsonNodeOutputMethod}'");
        if (Version is not ("1.0" or "1.1") && Method is "xml" or "xhtml")
            throw new XPathDynamicException("SESU0013", $"Unsupported XML version '{Version}'");
        if (NormalizationForm is not ("none" or "NFC" or "NFD" or "NFKC" or "NFKD"))
            throw new XPathDynamicException("SESU0011", $"The normalization form '{NormalizationForm}' is not supported");
        if (EncodingSupport.CanEncode(Encoding) == EncodingSupport.Unsupported)
            throw new XPathDynamicException("SESU0007", $"The encoding '{Encoding}' is not supported");
    }

    /// <summary>A copy of the parameters with another method (used for nodes inside JSON and adaptive output).</summary>
    internal SerializationParameters With(string method, bool? indent = null, bool? omitDeclaration = null)
    {
        var c = (SerializationParameters)MemberwiseClone();
        c.Method = method;
        if (indent != null) c.Indent = indent.Value;
        if (omitDeclaration != null) c.OmitXmlDeclaration = omitDeclaration.Value;
        c.ItemSeparator = null;
        return c;
    }
}

/// <summary>Which code points an output encoding can represent (the serializer escapes the others).</summary>
internal static class EncodingSupport
{
    /// <summary>Marker returned for an unknown encoding name.</summary>
    public static readonly Func<int, bool> Unsupported = static _ => false;
    private static readonly Func<int, bool> All = static _ => true;
    private static bool _registered;

    /// <summary>The predicate for the encoding, null when every character is representable, <see cref="Unsupported"/> for an unknown name.</summary>
    public static Func<int, bool>? CanEncode(string name)
    {
        switch (name.Trim().ToLowerInvariant())
        {
            case "utf-8" or "utf8" or "utf-16" or "utf-16le" or "utf-16be" or "utf-32" or "utf-32le" or "utf-32be" or "utf-16 ": return null;
            case "us-ascii" or "ascii": return static cp => cp < 0x80;
            case "iso-8859-1" or "latin1" or "iso_8859-1": return static cp => cp < 0x100;
        }
        if (!_registered)
        {
            try { System.Text.Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); } catch (Exception) { /* optional */ }
            _registered = true;
        }
        try
        {
            var enc = System.Text.Encoding.GetEncoding(name, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            return cp =>
            {
                try { enc.GetBytes(char.ConvertFromUtf32(cp)); return true; }
                catch (Exception) { return false; }
            };
        }
        catch (ArgumentException) { return Unsupported; }
    }
}
