using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Serialization;

/// <summary>
/// The <c>parameter-document</c> attribute of <c>xsl:output</c> and <c>xsl:result-document</c> (XSLT 3.0, work package S7): an
/// <c>output:serialization-parameters</c> document whose values are the defaults for the serialization parameters; a parameter that is
/// also given on the instruction or declaration itself keeps the value of the attribute.
/// </summary>
internal static class ParameterDocuments
{
    private const string OutputNs = "http://www.w3.org/2010/xslt-xquery-serialization";

    /// <summary>Resolves the reference against the base URI (the static base URI of the declaration).</summary>
    public static string Resolve(string value, string? baseUri)
    {
        string v = value.Trim();
        if (Functions.Defined.BaseUris.IsAbsolute(v)) return v;
        if (!string.IsNullOrEmpty(baseUri) && Functions.Defined.BaseUris.TryResolve(baseUri, v) is { } r) return r;
        throw new XsltStaticException("XTSE0020", $"The parameter document '{value}' cannot be resolved against a base URI");
    }

    /// <summary>Loads the parameter document named by <paramref name="p"/> (when there is one) and merges it in.</summary>
    public static SerializationParameters Apply(SerializationParameters p, RunState run)
    {
        if (p.ParameterDocumentUri is not { } uri) return p;
        INode? doc;
        try { doc = run.DocumentResolver?.Invoke(uri); }
        catch (XPathErrorException e) { throw new XsltDynamicException("SEPM0017", $"The parameter document '{uri}' cannot be loaded: {e.Message}"); }
        if (doc == null) throw new XsltDynamicException("SEPM0017", $"The parameter document '{uri}' cannot be loaded");
        var fromDoc = FromDocument(doc);
        return fromDoc.Overlay(p with { ParameterDocumentUri = null });
    }

    private static bool Bool(XdmNode e)
    {
        string v = Value(e).Trim();
        return v switch
        {
            "yes" or "true" or "1" => true,
            "no" or "false" or "0" => false,
            _ => throw new XsltDynamicException("SEPM0017", $"Invalid value '{v}' for output:{e.Name.Local}"),
        };
    }

    private static string Value(XdmNode e)
    {
        string? value = null;
        foreach (var a in e.Attributes)
        {
            if (a.Name.Namespace.Length != 0) continue;
            if (a.Name.Local != "value") throw new XsltDynamicException("SEPM0017", $"Unexpected attribute '{a.Name.Local}' on output:{e.Name.Local}");
            value = a.StringValue;
        }
        return value ?? throw new XsltDynamicException("SEPM0017", $"output:{e.Name.Local} has no value attribute");
    }

    private static List<QName> QNames(XdmNode e)
    {
        var list = new List<QName>();
        foreach (var token in Value(e).Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (token.StartsWith("Q{", StringComparison.Ordinal))
            {
                int close = token.IndexOf('}');
                if (close < 0) throw new XsltDynamicException("SEPM0017", $"Invalid EQName '{token}'");
                list.Add(new QName(token[2..close], token[(close + 1)..]));
                continue;
            }
            int colon = token.IndexOf(':');
            if (colon < 0) { list.Add(new QName("", token)); continue; }
            string prefix = token[..colon];
            string? ns = e.InScopeNamespaces().Where(n => n.prefix == prefix).Select(n => n.uri).FirstOrDefault();
            if (ns == null) throw new XsltDynamicException("SEPM0017", $"The prefix '{prefix}' is not declared");
            list.Add(new QName(ns, token[(colon + 1)..], prefix));
        }
        return list;
    }

    internal static SerializationParameters FromDocument(INode doc)
    {
        XdmNode? root = null;
        if (doc is XdmNode d)
            root = d.Kind == NodeKind.Element ? d : d.Children.OfType<XdmNode>().FirstOrDefault(c => c.Kind == NodeKind.Element);
        if (root == null || root.Name.Namespace != OutputNs || root.Name.Local != "serialization-parameters")
            throw new XsltDynamicException("SEPM0017", "The parameter document must have an output:serialization-parameters element as its root");
        var a = new Dictionary<string, string>();
        var cdata = new List<QName>();
        var suppress = new List<QName>();
        Dictionary<int, string>? map = null;
        var seen = new HashSet<string>();
        foreach (var child in root.Children)
        {
            if (child is not XdmNode e || e.Kind != NodeKind.Element) continue;
            if (e.Name.Namespace.Length == 0) throw new XsltDynamicException("SEPM0017", $"Unexpected element '{e.Name.Local}' in the serialization parameters");
            if (!seen.Add("Q{" + e.Name.Namespace + "}" + e.Name.Local)) throw new XsltDynamicException("SEPM0019", $"The serialization parameter '{e.Name.Local}' is specified twice");
            if (e.Name.Namespace != OutputNs) continue;
            string n = e.Name.Local;
            switch (n)
            {
                case "method" or "json-node-output-method":
                {
                    string v = Value(e).Trim();
                    if (v is not ("xml" or "html" or "xhtml" or "text" or "json" or "adaptive") && !v.StartsWith("Q{", StringComparison.Ordinal) && v.IndexOf(':') < 0)
                        throw new XsltDynamicException("SEPM0017", $"Invalid value '{v}' for output:{n}");
                    a[n] = v;
                    break;
                }
                case "indent" or "omit-xml-declaration" or "byte-order-mark" or "escape-uri-attributes" or "include-content-type" or "undeclare-prefixes" or "allow-duplicate-names":
                    a[n] = Bool(e) ? "yes" : "no";
                    break;
                case "standalone":
                {
                    string v = Value(e).Trim();
                    a[n] = v switch { "yes" or "true" or "1" => "yes", "no" or "false" or "0" => "no", "omit" => "omit", _ => throw new XsltDynamicException("SEPM0017", $"Invalid value '{v}' for output:standalone") };
                    break;
                }
                case "version" or "encoding" or "media-type" or "normalization-form" or "html-version":
                    a[n] = Value(e).Trim();
                    break;
                case "doctype-public" or "doctype-system" or "item-separator":
                    a[n] = Value(e);
                    break;
                case "cdata-section-elements": cdata.AddRange(QNames(e)); break;
                case "suppress-indentation": suppress.AddRange(QNames(e)); break;
                case "use-character-maps":
                    map = [];
                    foreach (var cm in e.Children)
                    {
                        if (cm is not XdmNode m || m.Kind != NodeKind.Element) continue;
                        if (m.Name.Namespace != OutputNs || m.Name.Local != "character-map")
                            throw new XsltDynamicException("SEPM0017", "output:use-character-maps may contain only output:character-map elements");
                        string? ch = null, str = null;
                        foreach (var at in m.Attributes)
                        {
                            if (at.Name.Namespace.Length != 0) continue;
                            if (at.Name.Local == "character") ch = at.StringValue;
                            else if (at.Name.Local == "map-string") str = at.StringValue;
                            else throw new XsltDynamicException("SEPM0017", $"Unexpected attribute '{at.Name.Local}' on output:character-map");
                        }
                        if (ch == null || str == null || ch.Length == 0 || ch.EnumerateRunes().Count() != 1) throw new XsltDynamicException("SEPM0017", "output:character-map needs a single character and a map-string");
                        int cp = char.ConvertToUtf32(ch, 0);
                        if (!map.TryAdd(cp, str)) throw new XsltDynamicException("SEPM0018", $"The character U+{cp:X4} is mapped twice");
                    }
                    break;
                default:
                    throw new XsltDynamicException("SEPM0017", $"'output:{n}' is not a serialization parameter");
            }
        }
        var p = OutputAttributes.Parse(a, "SEPM0017", true);
        return p with { CdataSectionElements = cdata, SuppressIndentation = suppress, CharacterMap = map };
    }
}
