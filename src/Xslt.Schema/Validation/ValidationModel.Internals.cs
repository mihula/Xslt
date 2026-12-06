using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

using Xslt.Schema.Validation;
namespace Xslt.Schema;

/// <summary>The assessed start tag of an element.</summary>
internal sealed class ValidatedElementStart
{
    public QName Name { get; init; }
    /// <summary>Namespace declarations written on this element (prefix, uri), in document order.</summary>
    public IReadOnlyList<(string Prefix, string Uri)> Namespaces { get; init; } = [];
    public IReadOnlyList<ValidatedAttribute> Attributes { get; init; } = [];
    /// <summary>The type annotation: the governing type, <c>xs:anyType</c> for elements that were skipped or assessed laxly without a declaration, null when the run was <see cref="ValidationMode.Skip"/>.</summary>
    public ISchemaType? Type { get; init; }
    public bool Nilled { get; init; }
    /// <summary>The element declaration that governed the element, if any.</summary>
    public XsdElementDecl? Declaration { get; init; }
    /// <summary>True when a declaration or type was found and applied (the element is not skipped).</summary>
    public bool Assessed { get; init; }
}

/// <summary>The end of an element with its final validity and typed value.</summary>
internal sealed class ValidatedElementEnd
{
    public QName Name { get; init; }
    public Validity Validity { get; init; }
    public ISchemaType? Type { get; init; }
    public bool Nilled { get; init; }
    /// <summary>Typed value of simple content (several values for a list type); null for element-only/mixed/empty content, nilled or invalid elements.</summary>
    public IReadOnlyList<IAtomicValue>? TypedValue { get; init; }
    /// <summary>True when the element had no content and its default value was delivered through <see cref="IValidatedContentSink.Text"/> just before the end.</summary>
    public bool DefaultInserted { get; init; }
    public XsdElementDecl? Declaration { get; init; }
    /// <summary>The ID role of the element itself (an element of type xs:ID or xs:IDREF).</summary>
    public IdentityIdKind IdKind { get; init; }
}

/// <summary>
/// Receives the assessed content stream of a <see cref="SchemaValidator"/>: the input events with annotations, defaulted attributes and inserted default
/// text. <see cref="XdmTreeSink"/> builds an annotated tree from it; the XSLT layer wraps it behind an <c>IResultSink</c> or a streaming cursor.
/// <see cref="StartElement"/> carries everything that must be set while the element is open (annotation, nilled, attributes with their annotations);
/// text, comments and processing instructions are passed through unchanged, in order.
/// </summary>
internal interface IValidatedContentSink
{
    void StartDocument(string? baseUri);
    void StartElement(ValidatedElementStart element);
    void Text(string value);
    void Comment(string value);
    void ProcessingInstruction(string target, string data);
    void EndElement(ValidatedElementEnd element);
    void EndDocument();
}
