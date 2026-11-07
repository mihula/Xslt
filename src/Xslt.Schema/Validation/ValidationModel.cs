using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Schema.Validation;

/// <summary>How the root of a validated tree (or of a subtree) is assessed (XSD Part 1, 5.2; the XSLT <c>validation</c> attribute without preserve/strip).</summary>
public enum ValidationMode
{
    /// <summary>A declaration (or <c>xsi:type</c>) must be found for the root and for every element matched by a strict wildcard.</summary>
    Strict,
    /// <summary>Elements without a declaration are assessed laxly: their attributes and children are validated when declarations exist.</summary>
    Lax,
    /// <summary>No assessment at all; the content is passed through without annotations.</summary>
    Skip,
}

/// <summary>The <c>[validity]</c> of an assessed item.</summary>
public enum Validity
{
    /// <summary>The item was not assessed.</summary>
    NotKnown,
    /// <summary>The item is valid.</summary>
    Valid,
    /// <summary>The item is invalid.</summary>
    Invalid,
}

/// <summary>One validity error: the <c>cvc-*</c> id, a message and the location path of the offending node (<c>/a/b[2]/@id</c>).</summary>
/// <param name="Code">The outer constraint id (for example <c>cvc-complex-type.2.4.a</c>, <c>cvc-type.3.1.3</c>, <c>cvc-attribute.3</c>).</param>
/// <param name="Message">Human readable text; tests assert <paramref name="Code"/>, never the message.</param>
/// <param name="Path">Location path of the element or attribute; <c>/</c> for errors outside the root element.</param>
/// <param name="Line">Line in the source document or 0 when unknown.</param>
/// <param name="Column">Column in the source document or 0 when unknown.</param>
/// <param name="InnerCode">For value errors the datatype constraint id of the simple type package (<c>cvc-pattern-valid</c>, <c>cvc-datatype-valid.1.2.1</c>, ...), else null.</param>
public sealed record ValidationError(string Code, string Message, string Path, int Line = 0, int Column = 0, string? InnerCode = null)
{
    /// <inheritdoc/>
    public override string ToString() => (Line > 0 ? $"{Line}:{Column} " : "") + $"{Path}: {Code}: {Message}";
}

/// <summary>The outcome of a validation run: the validity of the root, the errors, and for the tree drivers the annotated tree.</summary>
public sealed class ValidationResult
{
    /// <summary>Creates a result from its parts.</summary>
    public ValidationResult(Validity validity, IReadOnlyList<ValidationError> errors, IReadOnlyList<string> warnings, XdmDocument? document = null, XdmNode? root = null)
    {
        Validity = validity; Errors = errors; Warnings = warnings; Document = document; Root = root;
    }

    /// <summary><see cref="Validity.Valid"/> when no error was found and at least one element was assessed, <see cref="Validity.NotKnown"/> when nothing was assessed.</summary>
    public Validity Validity { get; }
    /// <summary>True when there is no error (note that a document in which nothing was assessed has no errors; see <see cref="Validity"/>).</summary>
    public bool IsValid => Errors.Count == 0;
    /// <summary>True only when <see cref="Validity"/> is <see cref="Validity.Valid"/>: no error and at least one element was assessed. Unlike <see cref="IsValid"/> it is false for a document in which nothing was assessed (lax or skip mode without a declaration).</summary>
    public bool IsAssessedValid => Validity == Validity.Valid;
    /// <summary>The validity errors, empty when the document is valid.</summary>
    public IReadOnlyList<ValidationError> Errors { get; }
    /// <summary>Non-fatal notes, for example a schema location hint that could not be loaded.</summary>
    public IReadOnlyList<string> Warnings { get; }
    /// <summary>The annotated tree when the driver was asked to build one, else null.</summary>
    public XdmDocument? Document { get; }
    /// <summary>The root of the built tree: the document node, or the element when an element was validated.</summary>
    public XdmNode? Root { get; }
}

/// <summary>Options of one <see cref="SchemaValidator"/>/<see cref="XsdValidator"/>.</summary>
public sealed class SchemaValidatorOptions
{
    /// <summary>Assessment of the root element (default strict).</summary>
    public ValidationMode Mode { get; set; } = ValidationMode.Strict;
    /// <summary>Honour <c>xsi:schemaLocation</c> and <c>xsi:noNamespaceSchemaLocation</c> hints (default off: instance documents are untrusted input).</summary>
    public bool AllowSchemaLocationHints { get; set; }
    /// <summary>Policy of the loader for hinted schema documents; relative to <see cref="BaseUri"/> (default: <see cref="Loading.SchemaSecurityOptions"/> defaults).</summary>
    public Loading.SchemaSecurityOptions? Security { get; set; }
    /// <summary>Trusted host hook that opens hinted schema documents (bypasses <see cref="Security"/>).</summary>
    public Loading.SchemaResolver? SchemaResolver { get; set; }
    /// <summary>Base URI of the instance document: resolves relative hints and is the referrer of the security check.</summary>
    public string? BaseUri { get; set; }
    /// <summary>Insert default and fixed attribute and element values (default true).</summary>
    public bool InsertDefaults { get; set; } = true;
    /// <summary>Drop whitespace-only text from the built tree where the type has element-only content (the data model built from a PSVI, XDM 3.1 section 6.7.1; default false: the text is kept).</summary>
    public bool StripElementOnlyWhitespace { get; set; }
    /// <summary>Check identity constraints (unique, key, keyref) and ID/IDREF with the default <see cref="IdentityConstraintTracker"/> (default true).</summary>
    public bool CheckIdentityConstraints { get; set; } = true;
    /// <summary>Creates the tracker of a run instead of the default one; a factory returning null disables identity checking. Every use of the tracker is null-safe.</summary>
    internal Func<XsdSchemaSet, IIdentityConstraintTracker?>? IdentityTrackerFactory { get; set; }
    /// <summary>Stop recording errors after this many (0 = unlimited); validation continues so that the result stays correct.</summary>
    public int MaxErrors { get; set; }
}

/// <summary>An attribute after assessment, as delivered to an <see cref="IValidatedContentSink"/>.</summary>
public sealed class ValidatedAttribute
{
    /// <summary>The attribute name.</summary>
    public QName Name { get; init; }
    /// <summary>The value as written (or the default value inserted).</summary>
    public string Value { get; init; } = "";
    /// <summary>The simple type it was validated against; null when not assessed (<c>xs:untypedAtomic</c>).</summary>
    internal ISchemaType? Type { get; init; }
    /// <summary>The typed value (several for a list type); null when not assessed or invalid.</summary>
    public IReadOnlyList<IAtomicValue>? TypedValue { get; init; }
    /// <summary>True for an attribute inserted from a default or fixed value.</summary>
    public bool Defaulted { get; init; }
    /// <summary>The validity of the attribute after assessment.</summary>
    public Validity Validity { get; init; }
    internal XsdAttributeDecl? Declaration { get; init; }
    /// <summary>The ID role the identity tracker assigned (xs:ID, xs:IDREF(S)); the tree sink marks the XDM id tables from it.</summary>
    internal IdentityIdKind IdKind { get; set; }
}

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
/// text. <see cref="XdmTreeSink"/> builds an annotated tree from it; the XSLT layer wraps it behind an <c>IResultSink</c> (SC9) or a streaming cursor (SC10).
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
