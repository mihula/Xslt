using System.Xml;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Functions.Defined;

/// <summary>
/// The XML parser behind <c>fn:parse-xml</c> and <c>fn:parse-xml-fragment</c> in a transformation (and in static expressions such as static
/// variables). External entities and DTDs are never fetched; a document that is not well-formed is FODC0006.
/// </summary>
internal sealed class XsltXmlParser : IXmlParserHook
{
    public static readonly XsltXmlParser Instance = new();

    public INode ParseXml(string text, string? baseUri, DynamicContext context)
    {
        try
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null };
            using var sr = new StringReader(text);
            using var reader = XmlReader.Create(sr, settings, baseUri ?? "");
            var doc = XdmTreeBuilder.Load(reader, baseUri, new XdmTreeBuilderOptions { AllowDtd = true });
            doc.NoDocumentUri = true;
            return doc.Root;
        }
        catch (XmlException ex) { throw new XPathException("FODC0006", ex.Message); }
        catch (IOException ex) { throw new XPathException("FODC0006", ex.Message); }
    }

    public INode ParseXmlFragment(string text, string? baseUri, DynamicContext context)
    {
        try
        {
            // A text declaration (optional version, mandatory encoding) at the start is allowed and ignored; any other XML declaration is an error.
            if (System.Text.RegularExpressions.Regex.IsMatch(text, @"^<\?xml\s"))
            {
                var decl = System.Text.RegularExpressions.Regex.Match(text,
                    @"^<\?xml(\s+version\s*=\s*(""[^""]*""|'[^']*'))?\s+encoding\s*=\s*(""[A-Za-z][A-Za-z0-9._-]*""|'[A-Za-z][A-Za-z0-9._-]*')\s*\?>");
                if (!decl.Success) throw new XPathException("FODC0006", "invalid text declaration in the fragment");
                text = text[decl.Length..];
            }
            var wrapped = XdmTreeBuilder.Parse("<w>" + text + "</w>").Root;
            var b = new XdmTreeBuilder(baseUri);
            foreach (var n in wrapped.Children.First().Children) Copy(b, n);
            var fragment = b.Complete();
            fragment.NoDocumentUri = true;
            return fragment.Root;
        }
        catch (XmlException ex) { throw new XPathException("FODC0006", ex.Message); }
    }

    private static void Copy(XdmTreeBuilder b, INode n)
    {
        switch (n.Kind)
        {
            case NodeKind.Element:
                b.StartElement(n.Name);
                foreach (var a in n.Attributes) b.Attribute(a.Name, a.StringValue);
                foreach (var c in n.Children) Copy(b, c);
                b.EndElement();
                break;
            case NodeKind.Text: b.Text(n.StringValue); break;
            case NodeKind.Comment: b.Comment(n.StringValue); break;
            case NodeKind.ProcessingInstruction: b.ProcessingInstruction(n.Name.Local, n.StringValue); break;
        }
    }
}
