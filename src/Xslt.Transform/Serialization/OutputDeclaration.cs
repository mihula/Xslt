using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Serialization;

/// <summary>
/// Collects <c>xsl:output</c> and <c>xsl:character-map</c> declarations while the declarations are compiled and merges them into
/// output definitions (one per name, plus the unnamed one) when the model is built.
/// </summary>
internal sealed class OutputCollector
{
    private sealed record OutDecl(QName? Name, Dictionary<string, string> Attrs, QName[] Cdata, QName[] CharMaps, int Precedence, int Order, QName[] Suppress);

    private sealed record MapDecl(QName Name, QName[] Uses, (int Code, string Text)[] Mappings, int Precedence);

    private readonly List<OutDecl> _outputs = [];
    private readonly List<MapDecl> _maps = [];
    private int _order;

    /// <summary>The serialization attributes of <c>xsl:output</c> that carry a single value (the others, cdata-section-elements and use-character-maps, are lists).</summary>
    internal static readonly string[] SingleValued =
    [
        "method", "byte-order-mark", "doctype-public", "doctype-system", "encoding", "escape-uri-attributes", "include-content-type",
        "indent", "media-type", "normalization-form", "omit-xml-declaration", "standalone", "undeclare-prefixes", "version",
    ];

    /// <summary>The single-valued attributes that exist only in XSLT 3.0 mode (S7).</summary>
    internal static readonly string[] SingleValued30 = ["html-version", "item-separator", "json-node-output-method", "allow-duplicate-names", "build-tree", "parameter-document"];

    private static IEnumerable<string> Names(bool v30) => v30 ? SingleValued.Concat(SingleValued30) : SingleValued;

    /// <summary>True when the stylesheet is compiled in XSLT 3.0 mode (set by the first xsl:output declaration; json, adaptive, the boolean spellings and the 3.0 attributes depend on it).</summary>
    private bool _v30;

    /// <summary>Handler for <c>xsl:output</c>.</summary>
    public static void CompileOutput(CompileContext cc, Declaration d, Scope scope) => cc.Outputs.AddOutput(cc, d, scope);

    /// <summary>Handler for <c>xsl:character-map</c>.</summary>
    public static void CompileCharacterMap(CompileContext cc, Declaration d, Scope scope) => cc.Outputs.AddMap(d, scope);

    private void AddOutput(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        QName? name = el.Attribute("name") is { } n ? QNames.Resolve(scope, n.Value, false, el) : null;
        var attrs = new Dictionary<string, string>();
        bool v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
        _v30 = v30;
        foreach (var a in Names(v30))
        {
            if (el.Attribute(a) is { } at) attrs[a] = OutputAttributes.Normalize(a, at.Value, el, scope, "XTSE0020", "XTSE1570", v30);
        }
        // Validate the whole declaration now so that an invalid value is a static error even when a higher precedence declaration overrides it.
        OutputAttributes.Parse(attrs, "XTSE0020", v30);
        var cdata = new List<QName>();
        if (el.Attribute("cdata-section-elements") is { } cd)
            foreach (var tok in cd.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) cdata.Add(scope.ResolveQName(tok, true, el));
        var suppress = new List<QName>();
        if (v30 && el.Attribute("suppress-indentation") is { } si)
            foreach (var tok in si.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) suppress.Add(scope.ResolveQName(tok, true, el));
        _outputs.Add(new OutDecl(name, attrs, cdata.ToArray(), ParseMapNames(el, scope), d.Precedence, _order++, suppress.ToArray()));
    }

    private static QName[] ParseMapNames(XElement el, Scope scope)
    {
        var list = new List<QName>();
        if (el.Attribute("use-character-maps") is { } uc)
            foreach (var tok in uc.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) list.Add(QNames.Resolve(scope, tok, false, el, "XTSE1590"));
        return list.ToArray();
    }

    private void AddMap(Declaration d, Scope scope)
    {
        var el = d.Element;
        var name = QNames.Resolve(scope, CompileContext.RequiredAttr(el, "name"), false, el);
        var uses = ParseMapNames(el, scope);
        var list = new List<(int, string)>();
        foreach (var child in el.Elements())
        {
            if (child.Name != XsltNs.Xsl + "output-character")
                throw new XsltStaticException("XTSE0010", "xsl:character-map may only contain xsl:output-character");
            string ch = CompileContext.RequiredAttr(child, "character");
            string text = CompileContext.RequiredAttr(child, "string");
            if (ch.Length == 0 || (ch.Length == 1 ? char.IsSurrogate(ch[0]) : !(ch.Length == 2 && char.IsHighSurrogate(ch[0]) && char.IsLowSurrogate(ch[1]))))
                throw new XsltStaticException("XTSE0020", $"The character attribute of xsl:output-character must be a single character, found '{ch}'");
            list.Add((char.ConvertToUtf32(ch, 0), text));
        }
        _maps.Add(new MapDecl(name, uses, list.ToArray(), d.Precedence));
    }

    private readonly List<QName> _extraMapUses = [];

    /// <summary>The version attribute of the principal stylesheet module (it decides the default output method for XHTML results).</summary>
    public string? PrincipalVersion { get; set; }

    /// <summary>The version of the principal module: the module whose declarations have the highest import precedence.</summary>
    public static string? PrincipalVersionOf(List<Declaration> declarations)
    {
        if (declarations.Count == 0) return null;
        var top = declarations.MaxBy(d => d.Precedence)!;
        return top.Element.Parent?.Attribute("version")?.Value.Trim();
    }

    /// <summary>Records character maps referenced by <c>xsl:result-document</c>, checked (XTSE1590) when the definitions are built.</summary>
    public void NoteMapUses(IEnumerable<QName> names) => _extraMapUses.AddRange(names);

    /// <summary>Merges the collected declarations: the unnamed output definition, the named ones and the expanded character maps.</summary>
    public OutputDefinitions Build()
    {
        var maps = BuildMaps();
        foreach (var u in _extraMapUses)
            if (!maps.ContainsKey(u)) throw new XsltStaticException("XTSE1590", $"The character map '{u}' is not declared");
        var named = new Dictionary<QName, SerializationParameters>();
        foreach (var group in _outputs.Where(o => o.Name != null).GroupBy(o => o.Name!.Value))
            named[group.Key] = Merge(group.ToList(), maps);
        var unnamed = Merge(_outputs.Where(o => o.Name == null).ToList(), maps);
        return new OutputDefinitions(unnamed, named, maps);
    }

    private SerializationParameters Merge(List<OutDecl> group, Dictionary<QName, Dictionary<int, string>> maps)
    {
        var merged = new Dictionary<string, string>();
        foreach (var attr in Names(_v30))
        {
            var specified = group.Where(g => g.Attrs.ContainsKey(attr)).ToList();
            if (specified.Count == 0) continue;
            int best = specified.Max(g => g.Precedence);
            var top = specified.Where(g => g.Precedence == best).ToList();
            if (top.Select(g => g.Attrs[attr]).Distinct().Count() > 1)
                throw new XsltStaticException("XTSE1560", $"Conflicting values for the attribute '{attr}' in xsl:output declarations of the same precedence");
            merged[attr] = top[^1].Attrs[attr];
        }
        var cdata = new List<QName>();
        var suppressed = new List<QName>();
        var chain = new List<QName>();
        foreach (var g in group.OrderBy(g => g.Precedence).ThenBy(g => g.Order))
        {
            foreach (var q in g.Cdata) if (!cdata.Contains(q)) cdata.Add(q);
            foreach (var q in g.Suppress) if (!suppressed.Contains(q)) suppressed.Add(q);
            chain.AddRange(g.CharMaps);
        }
        var p = OutputAttributes.Parse(merged, "XTSE0020", _v30);
        p = p with { CdataSectionElements = cdata, SuppressIndentation = suppressed };
        if (chain.Count > 0) p = p with { CharacterMap = Combine(chain, maps) };
        return p;
    }

    private static Dictionary<int, string> Combine(IEnumerable<QName> names, Dictionary<QName, Dictionary<int, string>> maps)
    {
        var result = new Dictionary<int, string>();
        foreach (var n in names)
        {
            if (!maps.TryGetValue(n, out var m)) throw new XsltStaticException("XTSE1590", $"The character map '{n}' is not declared");
            foreach (var kv in m) result[kv.Key] = kv.Value;
        }
        return result;
    }

    /// <summary>Expands every character map (use-character-maps recursion, precedence, XTSE1580/1590/1600).</summary>
    private Dictionary<QName, Dictionary<int, string>> BuildMaps()
    {
        var byName = new Dictionary<QName, MapDecl>();
        foreach (var group in _maps.GroupBy(m => m.Name))
        {
            int best = group.Max(m => m.Precedence);
            var top = group.Where(m => m.Precedence == best).ToList();
            if (top.Count > 1) throw new XsltStaticException("XTSE1580", $"Duplicate character map '{group.Key}'");
            byName[group.Key] = top[0];
        }
        foreach (var m in _maps)
            foreach (var u in m.Uses)
                if (!byName.ContainsKey(u)) throw new XsltStaticException("XTSE1590", $"The character map '{u}' is not declared");
        var done = new Dictionary<QName, Dictionary<int, string>>();
        var active = new HashSet<QName>();
        Dictionary<int, string> Expand(QName name)
        {
            if (done.TryGetValue(name, out var r)) return r;
            if (!active.Add(name)) throw new XsltStaticException("XTSE1600", $"The character map '{name}' references itself");
            var decl = byName[name];
            var map = new Dictionary<int, string>();
            foreach (var u in decl.Uses) foreach (var kv in Expand(u)) map[kv.Key] = kv.Value;
            foreach (var (code, text) in decl.Mappings) map[code] = text;
            active.Remove(name);
            return done[name] = map;
        }
        foreach (var n in byName.Keys) Expand(n);
        return done;
    }
}

/// <summary>The merged output definitions of a stylesheet: the unnamed one, the named ones and the expanded character maps.</summary>
internal sealed class OutputDefinitions(SerializationParameters unnamed, Dictionary<QName, SerializationParameters> named, Dictionary<QName, Dictionary<int, string>> maps)
{
    public static readonly OutputDefinitions Empty = new(SerializationParameters.Default, [], []);

    public SerializationParameters Unnamed { get; } = unnamed;
    public IReadOnlyDictionary<QName, SerializationParameters> Named { get; } = named;
    public IReadOnlyDictionary<QName, Dictionary<int, string>> Maps { get; } = maps;

    /// <summary>The expanded character map for a list of character-map names (later names take precedence).</summary>
    public Dictionary<int, string> Combine(IEnumerable<QName> names)
    {
        var result = new Dictionary<int, string>();
        foreach (var n in names)
        {
            if (!Maps.TryGetValue(n, out var m)) throw new XsltDynamicException("XTDE1460", $"The character map '{n}' is not declared");
            foreach (var kv in m) result[kv.Key] = kv.Value;
        }
        return result;
    }
}

/// <summary>Parsing and validation of the single-valued serialization attributes (shared by xsl:output and xsl:result-document).</summary>
internal static class OutputAttributes
{
    /// <summary>Canonical text of an attribute value; validates the enumerations.</summary>
    public static string Normalize(string attr, string value, XElement? el, Scope? scope, string code, string methodCode, bool v30 = false)
    {
        string v = value.Trim();
        // XSLT 3.0: every yes-or-no value (and standalone) also takes true, false, 1 and 0.
        if (v30 && v is "true" or "1" && attr is "indent" or "omit-xml-declaration" or "escape-uri-attributes" or "include-content-type" or "undeclare-prefixes" or "byte-order-mark" or "standalone" or "allow-duplicate-names" or "build-tree") v = "yes";
        else if (v30 && v is "false" or "0" && attr is "indent" or "omit-xml-declaration" or "escape-uri-attributes" or "include-content-type" or "undeclare-prefixes" or "byte-order-mark" or "standalone" or "allow-duplicate-names" or "build-tree") v = "no";
        switch (attr)
        {
            case "method":
            {
                if (v is "xml" or "html" or "xhtml" or "text" || v30 && v is "json" or "adaptive") return v;
                int colon = v.IndexOf(':');
                if (colon < 0 || scope == null || el == null) throw new XsltStaticException(methodCode, $"Unknown output method '{value}'");
                var q = scope.ResolveQName(v, false, el, methodCode);
                return "{" + q.Namespace + "}" + q.Local;
            }
            case "indent" or "omit-xml-declaration" or "escape-uri-attributes" or "include-content-type" or "undeclare-prefixes" or "byte-order-mark" or "allow-duplicate-names" or "build-tree":
                if (v is "yes" or "no") return v;
                throw new XsltStaticException(code, $"The attribute {attr} must be yes or no, found '{value}'");
            case "standalone":
                if (v is "yes" or "no" or "omit") return v;
                throw new XsltStaticException(code, $"The attribute standalone must be yes, no or omit, found '{value}'");
            case "version" or "normalization-form":
                if (v.Length > 0 && v.All(IsNmtokenChar)) return v;
                throw new XsltStaticException(code, $"The attribute {attr} must be an NMTOKEN, found '{value}'");
            case "html-version":
                if (decimal.TryParse(v, System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out _)) return v;
                throw new XsltStaticException(code, $"The attribute html-version must be a decimal, found '{value}'");
            case "item-separator":
                return value;
            case "parameter-document":
                return ParameterDocuments.Resolve(value, scope?.Ns.BaseUri);
            case "json-node-output-method":
            {
                if (v is "xml" or "html" or "xhtml" or "text") return v;
                if (v.IndexOf(':') < 0 && !v.StartsWith("Q{", StringComparison.Ordinal) || scope == null || el == null)
                    throw new XsltStaticException(methodCode, $"Unknown json-node-output-method '{value}'");
                var q = scope.ResolveQName(v, false, el, methodCode);
                return "{" + q.Namespace + "}" + q.Local;
            }
            case "encoding":
                return v;
            case "doctype-public":
                // PubidLiteral: #x20 | #xD | #xA | [a-zA-Z0-9] | [-'()+,./:=?;!*#@$_%]
                foreach (char c in value)
                    if (!(c is ' ' or '\r' or '\n' || (c < 128 && (char.IsAsciiLetterOrDigit(c) || "-'()+,./:=?;!*#@$_%".Contains(c)))))
                        throw new XsltStaticException(code, $"'{value}' is not a valid public identifier");
                return value;
            default:
                return value; // media-type, doctype-public, doctype-system: free strings
        }
    }

    private static bool IsNmtokenChar(char c) => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ':';

    /// <summary>Builds the parameters from the (already normalized) attribute texts.</summary>
    public static SerializationParameters Parse(Dictionary<string, string> a, string code, bool v30 = false)
    {
        bool? Flag(string n) => a.TryGetValue(n, out var v) ? v == "yes" : null;
        a.TryGetValue("method", out var method);
        return new SerializationParameters
        {
            MethodRaw = method,
            VersionRaw = a.GetValueOrDefault("version"),
            EncodingRaw = a.GetValueOrDefault("encoding"),
            OmitXmlDeclarationRaw = Flag("omit-xml-declaration"),
            IndentRaw = Flag("indent"),
            StandaloneRaw = a.GetValueOrDefault("standalone"),
            MediaTypeRaw = a.GetValueOrDefault("media-type"),
            DoctypePublicRaw = a.GetValueOrDefault("doctype-public"),
            DoctypeSystemRaw = a.GetValueOrDefault("doctype-system"),
            EscapeUriAttributesRaw = Flag("escape-uri-attributes"),
            IncludeContentTypeRaw = Flag("include-content-type"),
            UndeclarePrefixesRaw = Flag("undeclare-prefixes"),
            ByteOrderMarkRaw = Flag("byte-order-mark"),
            NormalizationFormRaw = a.GetValueOrDefault("normalization-form"),
            ItemSeparatorRaw = v30 ? a.GetValueOrDefault("item-separator") : null,
            JsonNodeOutputMethodRaw = v30 ? a.GetValueOrDefault("json-node-output-method") : null,
            AllowDuplicateNamesRaw = v30 ? Flag("allow-duplicate-names") : null,
            BuildTreeRaw = v30 ? Flag("build-tree") : null,
            HtmlVersionRaw = v30 ? a.GetValueOrDefault("html-version") : null,
            ParameterDocumentUri = v30 ? a.GetValueOrDefault("parameter-document") : null,
        };
    }
}

/// <summary>Lexical QName and URIQualifiedName (<c>Q{uri}local</c>) resolution for the names of output definitions and character maps.</summary>
internal static class QNames
{
    public static QName Resolve(Scope scope, string lexical, bool useDefaultNamespace, XElement el, string errorCode = "XTSE0020")
    {
        string s = lexical.Trim();
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            string local = close < 0 ? "" : s[(close + 1)..];
            if (close < 0 || !XsltNs.IsNCName(local)) throw new XsltStaticException(errorCode, $"'{lexical}' is not a valid QName");
            return new QName(s[2..close].Trim(), local);
        }
        return scope.ResolveQName(s, useDefaultNamespace, el, errorCode);
    }
}
