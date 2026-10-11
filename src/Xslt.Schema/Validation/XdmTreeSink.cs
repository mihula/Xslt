using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema.Validation;

/// <summary>
/// Builds an annotated <see cref="XdmDocument"/> from the assessed stream of a <see cref="SchemaValidator"/> through <see cref="XdmTreeBuilder"/>
/// (type annotations and <c>nilled</c> on elements, type annotations on attributes, defaulted attributes and inserted default text included).
/// </summary>
internal sealed class XdmTreeSink : IValidatedContentSink
{
    private readonly XdmTreeBuilder _builder;
    private int _depth;

    public XdmTreeSink(string? baseUri = null, bool standaloneRoot = false)
    {
        _builder = new XdmTreeBuilder(baseUri, standaloneRoot ? new XdmTreeBuilderOptions { StandaloneRoot = true } : null);
    }

    /// <summary>The built tree (call after <see cref="IValidatedContentSink.EndDocument"/>).</summary>
    public XdmDocument Complete() => _builder.Complete();

    public void StartDocument(string? baseUri) { if (baseUri != null && _builder.BaseUri == null) _builder.BaseUri = baseUri; }

    public void StartElement(ValidatedElementStart element)
    {
        _builder.StartElement(element.Name);
        _depth++;
        foreach (var (p, u) in element.Namespaces) _builder.Namespace(p, u);
        foreach (var a in element.Attributes)
        {
            _builder.Attribute(a.Name, a.Value);
            if (a.Type != null) _builder.AnnotateLastAttribute(a.Type);
            if (a.IdKind != IdentityIdKind.None && a.IdKind != IdentityIdKind.Entity) _builder.MarkLastAttributeIdKind(a.IdKind == IdentityIdKind.IdRef);
        }
        if (element.Type != null) _builder.AnnotateCurrentElement(element.Type, element.Nilled);
    }

    public void Text(string value) { if (_depth > 0) _builder.Text(value); }
    public void Comment(string value) => _builder.Comment(value);
    public void ProcessingInstruction(string target, string data) => _builder.ProcessingInstruction(target, data);
    public void EndElement(ValidatedElementEnd element)
    {
        if (element.IdKind != IdentityIdKind.None && element.IdKind != IdentityIdKind.Entity) _builder.MarkCurrentElementIdKind(element.IdKind == IdentityIdKind.IdRef);
        _builder.EndElement();
        _depth--;
    }
    public void EndDocument() { }
}
