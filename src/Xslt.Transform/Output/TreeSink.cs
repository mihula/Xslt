using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Output;

/// <summary>Builds an XDM tree (a document node) with <see cref="XdmTreeBuilder"/>: temporary trees, variables, principal and secondary results.</summary>
internal sealed class TreeSink : FixupSink
{
    private readonly XdmTreeBuilder _builder;

    public TreeSink(string? baseUri = null) { _builder = new XdmTreeBuilder(baseUri); }

    protected override void EmitStartElement(QName name, IReadOnlyList<(string Prefix, string Uri)> namespaces, IReadOnlyList<(QName Name, string Value)> attributes)
    {
        _builder.StartElement(name);
        foreach (var (p, u) in namespaces) _builder.Namespace(p, u);
        foreach (var (n, v) in attributes) _builder.Attribute(n, v);
    }

    protected override void EmitEndElement() => _builder.EndElement();
    protected override void EmitText(string value) => _builder.Text(value);
    protected override void EmitComment(string value) => _builder.Comment(value);
    protected override void EmitProcessingInstruction(string target, string data) => _builder.ProcessingInstruction(target, data);

    /// <summary>Completes and returns the tree; the sink must not be used afterwards.</summary>
    public XdmDocument Complete()
    {
        // Flush a pending empty element by closing nothing: callers always balance Start/End.
        return _builder.Complete();
    }
}
