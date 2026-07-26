using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Validation;

/// <summary>
/// Hook for the document-level checks that need the whole instance: identity constraints (<c>unique</c>, <c>key</c>, <c>keyref</c>) and the
/// ID/IDREF/ENTITY rules (SC5b). One tracker is created per validation run by <see cref="SchemaValidatorOptions.IdentityTrackerFactory"/>; the validator
/// never calls it when the factory is null or returns null. The validator calls it for every element, skipped ones included (selectors apply to the
/// instance tree regardless of assessment; <see cref="IdentityElementStart.Type"/> and <see cref="IdentityElementStart.Declaration"/> are then null).
/// </summary>
public interface IIdentityConstraintTracker
{
    void StartDocument(IValidationErrorSink errors);

    /// <summary>The element start with its assessed attributes (type and typed values of ID/IDREF attributes are in <see cref="ValidatedAttribute"/>).</summary>
    void StartElement(IdentityElementStart element, IValidationErrorSink errors);

    /// <summary>The element end with the typed value of its simple content; constraint tables of the element's scope are evaluated here.</summary>
    void EndElement(IdentityElementEnd element, IValidationErrorSink errors);

    /// <summary>End of the document or validated subtree: ID/IDREF resolution and unresolved key references.</summary>
    void EndDocument(IValidationErrorSink errors);
}

public sealed class IdentityElementStart
{
    public QName Name { get; init; }
    public XsdElementDecl? Declaration { get; init; }
    public ISchemaType? Type { get; init; }
    public bool Nilled { get; init; }
    public IReadOnlyList<ValidatedAttribute> Attributes { get; init; } = [];
    /// <summary>Nesting depth, the root element is 1.</summary>
    public int Depth { get; init; }
}

public sealed class IdentityElementEnd
{
    public QName Name { get; init; }
    public XsdElementDecl? Declaration { get; init; }
    public ISchemaType? Type { get; init; }
    public bool Nilled { get; init; }
    /// <summary>The character content as written (simple content, or the concatenated text of mixed content; empty for element-only content).</summary>
    public string Text { get; init; } = "";
    /// <summary>The typed value of simple content, else null.</summary>
    public IReadOnlyList<IAtomicValue>? TypedValue { get; init; }
    public Validity Validity { get; init; }
    public int Depth { get; init; }
}
