using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Xslt;
using Xslt.XPath.Xdm;

namespace XsltRunner;

/// <summary>
/// Loads the source documents of the test environments. Like a SAX-based processor with a validating parser, the runner drops whitespace-only
/// text under elements that the DTD declares with element-only content (the infoset calls it element content whitespace); without that,
/// the built-in text rule would copy indentation that the expected results do not contain. Whitespace under undeclared elements, mixed
/// content, ANY content and in documents without a DOCTYPE stays. The element declarations are read from the internal subset and from an
/// external subset that is a local file; parameter entity references inside declarations are not expanded. External entities are
/// resolved from the local file system only.
/// </summary>
public static partial class SourceLoader
{
    private sealed class FileOnlyResolver : XmlUrlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            absoluteUri.IsFile ? base.GetEntity(absoluteUri, role, ofObjectToReturn) : throw new XmlException("only file: entities are resolved: " + absoluteUri);
    }

    public static XdmDocument Load(byte[] bytes, string baseUri) =>
        Load(() => XmlReader.Create(new MemoryStream(bytes), Settings(), baseUri), baseUri);

    public static XdmDocument LoadText(string xml, string baseUri) =>
        Load(() => XmlReader.Create(new StringReader(xml), Settings(), baseUri), baseUri);

    private static XdmDocument Load(Func<XmlReader> create, string baseUri)
    {
        if (!HasDoctype(create))
        {
            using var plain = create();
            return XdmTreeBuilder.Load(plain, baseUri);
        }
        XDocument doc;
        using (var reader = create())
            doc = XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetBaseUri);
        var elementOnly = ElementOnlyNames(doc.DocumentType, baseUri);
        if (elementOnly.Count > 0)
        {
            var drop = doc.DescendantNodes().OfType<XText>()
                .Where(t => t.Parent is { } p && t.Value.AsSpan().Trim(" \t\r\n").IsEmpty && elementOnly.Contains(QName(p)))
                .ToList();
            foreach (var t in drop) t.Remove();
        }
        using var tree = doc.CreateReader();
        return XdmTreeBuilder.Load(tree, baseUri);
    }

    private static string QName(XElement e)
    {
        var prefix = e.GetPrefixOfNamespace(e.Name.Namespace);
        return string.IsNullOrEmpty(prefix) ? e.Name.LocalName : prefix + ":" + e.Name.LocalName;
    }

    private static XmlReaderSettings Settings() => new() { DtdProcessing = DtdProcessing.Parse, XmlResolver = new FileOnlyResolver() };

    private static bool HasDoctype(Func<XmlReader> create)
    {
        try
        {
            using var r = create();
            while (r.Read())
            {
                if (r.NodeType == XmlNodeType.DocumentType) return true;
                if (r.NodeType == XmlNodeType.Element) return false;
            }
        }
        catch (XmlException) { }
        return false;
    }

    /// <summary>The (prefixed) names of the elements declared with element-only content: a content model with no #PCDATA, not EMPTY, not ANY.</summary>
    internal static HashSet<string> ElementOnlyNames(XDocumentType? doctype, string baseUri)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (doctype == null) return names;
        var subsets = new List<string>();
        if (!string.IsNullOrEmpty(doctype.InternalSubset)) subsets.Add(doctype.InternalSubset);
        if (!string.IsNullOrEmpty(doctype.SystemId) && Uri.TryCreate(new Uri(baseUri), doctype.SystemId, out var ext) && ext.IsFile && File.Exists(ext.LocalPath))
        {
            try { subsets.Add(File.ReadAllText(ext.LocalPath)); } catch (IOException) { }
        }
        foreach (var subset in subsets)
            foreach (Match m in ElementDeclaration().Matches(subset))
            {
                var model = m.Groups[2].Value.Trim();
                if (model.StartsWith('(') && !model.Contains("#PCDATA", StringComparison.Ordinal)) names.Add(m.Groups[1].Value);
            }
        return names;
    }

    [GeneratedRegex(@"<!ELEMENT\s+([^\s>]+)\s+([^>]*)>", RegexOptions.CultureInvariant)]
    private static partial Regex ElementDeclaration();
}
