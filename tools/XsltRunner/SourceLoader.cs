using System.Xml;
using Xslt.XPath.Xdm.Nodes;

namespace XsltRunner;

/// <summary>
/// Loads the source documents of the test environments. A document with a DOCTYPE is read with DTD validation switched on (errors
/// ignored), for one reason: a validating parser classifies the whitespace in element-only content as ignorable, and, like SAX-based
/// processors, the runner drops it (whitespace in mixed content stays). Without that, the built-in text rule would copy indentation that
/// the expected results (written for such processors) do not contain. Documents without a DOCTYPE are read as they are, and external
/// entities are resolved from the local file system only.
/// </summary>
public static class SourceLoader
{
    private sealed class FileOnlyResolver : XmlUrlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            absoluteUri.IsFile ? base.GetEntity(absoluteUri, role, ofObjectToReturn) : throw new XmlException("only file: entities are resolved: " + absoluteUri);
    }

    public static XdmDocument Load(byte[] bytes, string baseUri) =>
        Load(validateDtd => XmlReader.Create(new MemoryStream(bytes), Settings(validateDtd), baseUri), baseUri);

    public static XdmDocument LoadText(string xml, string baseUri) =>
        Load(validateDtd => XmlReader.Create(new StringReader(xml), Settings(validateDtd), baseUri), baseUri);

    private static XdmDocument Load(Func<bool, XmlReader> create, string baseUri)
    {
        if (!HasDoctype(() => create(false)))
        {
            using var plain = create(false);
            return XdmTreeBuilder.Load(plain, baseUri);
        }
        // The inner reader validates and so tells ignorable whitespace (node type Whitespace) from whitespace in mixed content
        // (SignificantWhitespace); the outer one, which only wraps it, then drops the nodes of type Whitespace.
        using var inner = create(true);
        using var outer = XmlReader.Create(inner, new XmlReaderSettings { IgnoreWhitespace = true, DtdProcessing = DtdProcessing.Parse });
        return XdmTreeBuilder.Load(outer, baseUri);
    }

    private static XmlReaderSettings Settings(bool validateDtd)
    {
        var s = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = new FileOnlyResolver() };
        if (validateDtd)
        {
            s.ValidationType = ValidationType.DTD;
            s.ValidationEventHandler += static (_, _) => { }; // validity is not the runner's business; well-formedness errors still throw
        }
        return s;
    }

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
}
