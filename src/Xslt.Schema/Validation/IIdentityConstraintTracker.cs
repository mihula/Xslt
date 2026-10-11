using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Validation;

/// <summary>What a simple-typed node is for the document-level ID checks (XSD Part 2, 3.3.8 to 3.3.11, Part 1 3.3.4 cvc-id).</summary>
internal enum IdentityIdKind
{
    /// <summary>Not of a type derived from xs:ID, xs:IDREF, xs:ENTITY (or a list of them).</summary>
    None,
    /// <summary>xs:ID: the node is an ID; the XDM <c>is-id</c> property is true.</summary>
    Id,
    /// <summary>xs:IDREF or xs:IDREFS: the XDM <c>is-idrefs</c> property is true.</summary>
    IdRef,
    /// <summary>xs:ENTITY or xs:ENTITIES (checked against the unparsed entity declarations, nothing is stored in the XDM).</summary>
    Entity,
}

/// <summary>One violation found by the tracker; <see cref="Code"/> is an XSD constraint id (<c>cvc-identity-constraint.4.1</c>, <c>cvc-id.2</c>, ...), see <see cref="SchemaErrors"/>.</summary>
internal readonly record struct IdentityError(string Code, string Message, QName Constraint = default);

/// <summary>Result of <see cref="IIdentityConstraintTracker.Attribute"/> and <see cref="IIdentityConstraintTracker.EndElement"/>.</summary>
internal readonly struct IdentityResult(IdentityIdKind kind, IReadOnlyList<IdentityError> errors)
{
    public static readonly IdentityResult None = new(IdentityIdKind.None, []);
    /// <summary>The ID role of the node just reported: the validator driver uses it to fill the XDM ID tables.</summary>
    public IdentityIdKind Kind { get; } = kind;
    public IReadOnlyList<IdentityError> Errors { get; } = errors;
}

/// <summary>
/// The hook the validator core (SC5a) calls for identity constraints and ID/IDREF/ENTITY bookkeeping, as events in document order. One instance tracks one document or
/// validated subtree; <see cref="EndDocument"/> resets it. Calls per element: <see cref="StartElement"/>, then <see cref="Attribute"/> for every attribute (xsi:* and xmlns
/// excluded), then the children, then <see cref="EndElement"/>.
/// </summary>
internal interface IIdentityConstraintTracker
{
    /// <summary>An element starts; <paramref name="declaration"/> is the element declaration it was assessed against (null for lax/skip content without one). Opens a scope when the declaration owns identity constraints.</summary>
    void StartElement(QName name, XsdElementDecl? declaration);

    /// <summary>An attribute of the current element, with its lexical value and its simple type (null when untyped). Feeds attribute fields and the ID checks.</summary>
    IdentityResult Attribute(QName name, string value, ISchemaType? type);

    /// <summary>
    /// The current element ends. <paramref name="simpleContent"/> is its text when the type has simple content (null for element-only, mixed or empty complex content),
    /// <paramref name="simpleType"/> that simple type (or the simple content type of the complex type), <paramref name="nilled"/> the xsi:nil outcome.
    /// Returns the errors of selections and scopes that close here; <see cref="IdentityResult.Kind"/> is the ID role of the element itself (xs:ID typed element).
    /// </summary>
    IdentityResult EndElement(string? simpleContent, ISchemaType? simpleType, bool nilled);

    /// <summary>The document (or validated subtree) ends: dangling IDREF checks that need the whole document (cvc-id.1). Resets the tracker.</summary>
    IReadOnlyList<IdentityError> EndDocument();
}
