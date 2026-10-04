using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>
/// An atomic value that carries the schema type it was validated against (option B of the annotated-atomic-values decision, see
/// docs/schema-design.md): a user-defined atomic type derives from a built-in one, so <see cref="Type"/> and the operators keep working
/// on the built-in ancestor (<see cref="Value"/>) while <see cref="Annotation"/> is the label that <c>instance of</c>, <c>treat as</c>
/// and function conversion test. Only schema-aware code creates it, so untyped processing allocates and branches exactly as before.
/// Code that pattern-matches a concrete class (<c>is XsInteger</c>) calls <see cref="Unwrap"/> first.
/// </summary>
internal sealed class XsAnnotated : ItemBase, IAtomicValue
{
    public IAtomicValue Value { get; }
    public ISchemaType Annotation { get; }

    public XsAnnotated(IAtomicValue value, ISchemaType annotation)
    {
        Value = value is XsAnnotated a ? a.Value : value;
        Annotation = annotation ?? throw new ArgumentNullException(nameof(annotation));
    }

    public override string StringValue => Value.StringValue;
    public XsType Type => Value.Type;
    public override string ToString() => Value.StringValue;

    /// <summary>The underlying value without its label (the value itself when it is not annotated).</summary>
    public static IAtomicValue Unwrap(IAtomicValue v) => v is XsAnnotated a ? a.Value : v;

    /// <summary>The schema type label of a value, or null when it carries none (its built-in type is then given by <see cref="IAtomicValue.Type"/>).</summary>
    public static ISchemaType? AnnotationOf(IAtomicValue v) => v is XsAnnotated a ? a.Annotation : null;
}
