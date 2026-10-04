using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>Whether a schema type is a simple type (atomic, list, union) or a complex type.</summary>
internal enum SchemaTypeKind { Simple, Complex }

/// <summary>Variety of a simple type (XSD Part 2, 4.1.1); <see cref="None"/> for complex types.</summary>
internal enum SimpleTypeVariety { None, Atomic, List, Union }

/// <summary>Content type of a complex type (XSD Part 1, 3.4.1); <see cref="NotApplicable"/> for simple types.</summary>
internal enum ComplexContentKind { NotApplicable, Empty, Simple, ElementOnly, Mixed }

/// <summary>
/// What XPath needs to know about a schema type at run time (type annotations, <c>instance of</c>, <c>cast</c>, typed atomization).
/// <c>Xslt.XPath</c> only ever sees this interface; the component model that implements it lives in <c>Xslt.Schema</c>.
/// The built-in types are exposed by <see cref="BuiltInSchemaContext"/>.
/// </summary>
internal interface ISchemaType
{
    /// <summary>Expanded name; default(QName) (empty local name) for an anonymous type.</summary>
    QName Name { get; }
    bool IsAnonymous => string.IsNullOrEmpty(Name.Local);
    SchemaTypeKind Kind { get; }
    SimpleTypeVariety Variety { get; }
    ComplexContentKind ContentKind { get; }
    /// <summary>The base type, or null for xs:anyType.</summary>
    ISchemaType? BaseType { get; }
    /// <summary>For an atomic simple type: the built-in primitive (or built-in derived) type tag that decides the value space and the operators; null for list, union and complex types, xs:anySimpleType and xs:anyAtomicType.</summary>
    XsType? PrimitiveType { get; }
    /// <summary>List types: the item type; null otherwise.</summary>
    ISchemaType? ItemType { get; }
    /// <summary>Union types: the member types in declaration order; empty otherwise.</summary>
    IReadOnlyList<ISchemaType> MemberTypes { get; }
    bool IsAbstract { get; }
    /// <summary>Complex types with simple content: the simple type of the character data (typed value of such an element); null otherwise (the default, so existing implementations stay valid).</summary>
    ISchemaType? SimpleContentType => null;
    /// <summary>
    /// Validates a lexical form against a simple type and returns its typed value (atomic: one value; list: one per item; union: the value of the member type that accepted it).
    /// <paramref name="prefixResolver"/> resolves a namespace prefix (empty string = default namespace; null result = unbound) for xs:QName and xs:NOTATION values and may be null.
    /// Returns false (with a message, never an exception) when the lexical form is invalid; always false for complex types.
    /// </summary>
    bool TryValidate(string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error);
}

/// <summary>Derivation tests over <see cref="ISchemaType"/>.</summary>
internal static class SchemaTypeExtensions
{
    /// <summary>True when <paramref name="type"/> is <paramref name="ancestor"/> or reaches it through the <see cref="ISchemaType.BaseType"/> chain; named types are compared by expanded name when the instances differ.</summary>
    public static bool IsDerivedFrom(this ISchemaType type, ISchemaType ancestor)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            if (ReferenceEquals(t, ancestor)) return true;
            if (!t.IsAnonymous && !ancestor.IsAnonymous && t.Name == ancestor.Name) return true;
        }
        return false;
    }
}
