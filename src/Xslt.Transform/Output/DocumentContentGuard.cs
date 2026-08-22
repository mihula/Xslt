using Xslt.XPath.Xdm;

namespace Xslt.Transform.Output;

/// <summary>
/// Wraps the sink that receives the children of a document node whose content is added to another tree (xsl:copy of a document
/// node): an attribute or namespace node directly in the content of the document node is XTDE0420, which the target sink alone
/// cannot tell from an attribute of its own open element.
/// </summary>
internal sealed class DocumentContentGuard(IResultSink inner) : IResultSink
{
    private int _depth;

    public void StartElement(QName name) { _depth++; inner.StartElement(name); }
    public void EndElement() { _depth--; inner.EndElement(); }

    public void Attribute(QName name, string value)
    {
        if (_depth == 0) throw new XsltDynamicException("XTDE0420", "Cannot add an attribute node to a document node");
        inner.Attribute(name, value);
    }

    public void Namespace(string prefix, string uri)
    {
        if (_depth == 0) throw new XsltDynamicException("XTDE0420", "Cannot add a namespace node to a document node");
        inner.Namespace(prefix, uri);
    }

    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void Text(string value) => inner.Text(value);
    public void Comment(string value) => inner.Comment(value);
    public void ProcessingInstruction(string target, string data) => inner.ProcessingInstruction(target, data);

    public void Item(IItem item)
    {
        if (_depth == 0 && item is INode { Kind: NodeKind.Attribute or NodeKind.Namespace })
            throw new XsltDynamicException("XTDE0420", "Cannot add an attribute or namespace node to a document node");
        inner.Item(item);
    }

    public void RawText(string value) => inner.RawText(value);
    public void ElementType(Xslt.XPath.Schema.ISchemaType type, bool nilled) => inner.ElementType(type, nilled);
    public void TypedAttribute(QName name, string value, Xslt.XPath.Schema.ISchemaType type)
    {
        if (_depth == 0) throw new XsltDynamicException("XTDE0420", "Cannot add an attribute node to a document node");
        inner.TypedAttribute(name, value, type);
    }
}
