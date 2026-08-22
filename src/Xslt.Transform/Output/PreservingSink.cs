using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>
/// SC9, <c>validation="preserve"</c>: the nodes that the content of the instruction copies implicitly (items of a sequence constructor) keep their type
/// annotations. Only the direct content of the instruction is affected (<paramref name="contentDepth"/> open elements below the wrapper: 1 inside an
/// element the instruction creates, 0 for a document node): items pushed inside an element that a nested instruction starts through this wrapper go
/// to <paramref name="inner"/> as they are, which strips them (the default of the nested instruction; a nested <c>preserve</c> has a wrapper of its own).
/// A new element gets <paramref name="rootElementType"/> (<c>xs:anyType</c>) when one is given.
/// </summary>
internal sealed class PreservingSink(IResultSink inner, int contentDepth, ISchemaType? rootElementType) : IResultSink
{
    private int _depth;

    public IResultSink Inner => inner;
    IResultSink? IResultSink.Wrapped => inner;

    public void StartElement(QName name)
    {
        inner.StartElement(name);
        if (_depth++ == 0 && rootElementType != null) inner.ElementType(rootElementType, false);
    }

    public void EndElement() { _depth--; inner.EndElement(); }
    public void Attribute(QName name, string value) => inner.Attribute(name, value);
    public void Namespace(string prefix, string uri) => inner.Namespace(prefix, uri);
    public void NoInheritNamespaces() => inner.NoInheritNamespaces();
    public void Text(string value) => inner.Text(value);
    public void RawText(string value) => inner.RawText(value);
    public void Comment(string value) => inner.Comment(value);
    public void ProcessingInstruction(string target, string data) => inner.ProcessingInstruction(target, data);
    public void ElementType(ISchemaType type, bool nilled) => inner.ElementType(type, nilled);
    public void TypedAttribute(QName name, string value, ISchemaType type) => inner.TypedAttribute(name, value, type);

    public void Item(IItem item)
    {
        if (_depth == contentDepth && item is XdmNode n)
        {
            switch (n.Kind)
            {
                case NodeKind.Attribute when n.TypeAnnotation is { } t:
                    inner.TypedAttribute(n.Name, n.StringValue, t);
                    return;
                case NodeKind.Element or NodeKind.Document when n.Document.HasTypeAnnotations:
                    inner.Text("");   // ends a run of atomic values (the separator rule), as a node item does
                    NodeCopier.Copy(inner, n, true, preserve: true);
                    return;
            }
        }
        inner.Item(item);
    }
}
