using System.Text.RegularExpressions;
using System.Xml;

namespace XsltRunner;

/// <summary>Finds the embedded stylesheet that a source document names in its <c>xml-stylesheet</c> processing instruction.</summary>
public static class EmbeddedStylesheet
{
    /// <summary>
    /// The fragment identifier (without <c>#</c>) of the first xml-stylesheet PI before the document element whose <c>href</c> is a
    /// same-document reference and whose type (if given) is an XSLT media type, or null if there is none.
    /// </summary>
    public static string? FindFragment(byte[] document)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(document), settings);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element) break;
                if (reader.NodeType != XmlNodeType.ProcessingInstruction || reader.Name != "xml-stylesheet") continue;
                var type = Pseudo(reader.Value, "type");
                var href = Pseudo(reader.Value, "href");
                if (href is { Length: > 1 } && href[0] == '#' && (type == null || type is "text/xsl" or "text/xml" or "application/xslt+xml" or "application/xml"))
                    return href[1..];
            }
        }
        catch (XmlException) { }
        return null;
    }

    /// <summary>The <c>name</c> and <c>package-version</c> attributes of the document element of a package file (null when absent or not an xsl:package).</summary>
    public static (string? Name, string? Version) PackageIdentity(byte[] document)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null };
            using var reader = XmlReader.Create(new MemoryStream(document), settings);
            while (reader.Read())
            {
                if (reader.NodeType != XmlNodeType.Element) continue;
                return reader.LocalName == "package" ? (reader.GetAttribute("name"), reader.GetAttribute("package-version")) : (null, null);
            }
        }
        catch (XmlException) { }
        return (null, null);
    }

    private static string? Pseudo(string data, string name)
    {
        var m = Regex.Match(data, @"(?:^|\s)" + name + @"\s*=\s*(?:""([^""]*)""|'([^']*)')");
        return m.Success ? (m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value) : null;
    }
}
