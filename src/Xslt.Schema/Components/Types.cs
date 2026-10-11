using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Components;

/// <summary>How a type is derived from its base (XSD Part 1, 3.4.2 and 3.14.2).</summary>
internal enum DerivationMethod { None, Restriction, Extension, List, Union }

/// <summary>Derivation sets for <c>block</c> and <c>final</c> (XSD Part 1, 3.3.2, 3.4.2, 3.14.2).</summary>
[Flags]
internal enum DerivationSet { None = 0, Extension = 1, Restriction = 2, Substitution = 4, List = 8, Union = 16, All = 31 }

/// <summary>The whiteSpace facet value (XSD Part 2, 4.3.6).</summary>
internal enum WhiteSpaceHandling { Preserve, Replace, Collapse }

/// <summary>Common base of the data-only component classes: an optional name, the schema document it came from and its annotation text.</summary>
internal abstract class SchemaComponent
{
    /// <summary>Base URI of the schema document that declared the component (null for programmatic components and built-ins).</summary>
    public string? SourceUri { get; set; }
    /// <summary>1-based line of the declaration in <see cref="SourceUri"/>, or 0.</summary>
    public int Line { get; set; }
}

/// <summary>The facets of a simple type restriction (XSD Part 2, chapter 4.3). A null or empty member means the facet is not specified.</summary>
internal sealed class FacetSet
{
    public int? Length { get; set; }
    public int? MinLength { get; set; }
    public int? MaxLength { get; set; }
    /// <summary>Pattern facets of one derivation step: a lexical value must match every entry of the step (steps are ANDed, entries of one step ORed, so a list of steps).</summary>
    public List<List<string>> Patterns { get; } = [];
    /// <summary>Enumeration members as lexical forms with the namespace context needed to read QName and NOTATION members.</summary>
    public List<EnumerationValue> Enumeration { get; } = [];
    public WhiteSpaceHandling? WhiteSpace { get; set; }
    public string? MaxInclusive { get; set; }
    public string? MaxExclusive { get; set; }
    public string? MinInclusive { get; set; }
    public string? MinExclusive { get; set; }
    public int? TotalDigits { get; set; }
    public int? FractionDigits { get; set; }
    /// <summary>Names of the facets declared <c>fixed="true"</c> (their value cannot be changed by further restriction).</summary>
    public HashSet<string> Fixed { get; } = [];
    /// <summary>RT-09: the match time limit the schema loader sets for the <see cref="Patterns"/> (null: none).</summary>
    internal TimeSpan? PatternTimeout { get; set; }

    public bool IsEmpty => Length is null && MinLength is null && MaxLength is null && Patterns.Count == 0 && Enumeration.Count == 0
        && WhiteSpace is null && MaxInclusive is null && MaxExclusive is null && MinInclusive is null && MinExclusive is null
        && TotalDigits is null && FractionDigits is null;
}

/// <summary>One enumeration member: its lexical form and the in-scope prefix bindings at the declaration.</summary>
internal sealed record EnumerationValue(string Lexical, IReadOnlyDictionary<string, string>? Namespaces = null);

/// <summary>
/// A simple type definition (XSD Part 2, 4.1): atomic restriction, list or union. Data only: the value space and the validation of lexical forms
/// are implemented by the simple-type package (SC2), which sets <see cref="Validator"/>.
/// </summary>
internal sealed class XsdSimpleType : SchemaComponent, ISchemaType
{
    public QName Name { get; set; }
    public ISchemaType? BaseType { get; set; }
    public SimpleTypeVariety Variety { get; set; } = SimpleTypeVariety.Atomic;
    public DerivationMethod Derivation { get; set; } = DerivationMethod.Restriction;
    /// <summary>The built-in type tag that decides the value space (the primitive ancestor); null for list and union types.</summary>
    public XsType? PrimitiveType { get; set; }
    public ISchemaType? ItemType { get; set; }
    public List<ISchemaType> Members { get; } = [];
    public FacetSet Facets { get; } = new();
    public DerivationSet Final { get; set; }
    public bool IsAbstract => false;

    public SchemaTypeKind Kind => SchemaTypeKind.Simple;
    public ComplexContentKind ContentKind => ComplexContentKind.NotApplicable;
    public IReadOnlyList<ISchemaType> MemberTypes => Members;

    /// <summary>Set by the validator package: lexical form, prefix resolver to values. Null until then.</summary>
    public SimpleTypeValidator? Validator { get; set; }

    public bool TryValidate(string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error)
    {
        if (Validator is { } v) return v(this, lexical, prefixResolver, out values, out error);
        values = [];
        error = "Simple type validation is not implemented yet";
        return false;
    }

    public override string ToString() => Name.Local.Length == 0 ? "(anonymous simple type)" : Name.ToString();
}

/// <summary>Validation delegate of a simple type (see <see cref="XsdSimpleType.Validator"/>).</summary>
internal delegate bool SimpleTypeValidator(XsdSimpleType type, string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error);

/// <summary>A complex type definition (XSD Part 1, 3.4).</summary>
internal sealed class XsdComplexType : SchemaComponent, ISchemaType
{
    public QName Name { get; set; }
    public ISchemaType? BaseType { get; set; }
    public DerivationMethod Derivation { get; set; } = DerivationMethod.Restriction;
    public ComplexContentKind Content { get; set; } = ComplexContentKind.Empty;
    public bool Abstract { get; set; }
    public bool Mixed { get; set; }
    public DerivationSet Block { get; set; }
    public DerivationSet Final { get; set; }
    /// <summary>Element-only and mixed content: the content model (null for empty and simple content).</summary>
    public XsdParticle? Particle { get; set; }
    /// <summary>Simple content: the simple type of the character data.</summary>
    public ISchemaType? SimpleContentType { get; set; }
    public List<XsdAttributeUse> AttributeUses { get; } = [];
    public XsdWildcard? AttributeWildcard { get; set; }
    public bool IsAbstract => Abstract;

    public SchemaTypeKind Kind => SchemaTypeKind.Complex;
    public SimpleTypeVariety Variety => SimpleTypeVariety.None;
    public ComplexContentKind ContentKind => Content;
    public XsType? PrimitiveType => null;
    public ISchemaType? ItemType => null;
    public IReadOnlyList<ISchemaType> MemberTypes => [];

    public bool TryValidate(string lexical, Func<string, string?>? prefixResolver, out IAtomicValue[] values, out string? error)
    {
        values = [];
        error = $"{Name} is a complex type: it has no lexical space";
        return false;
    }

    public override string ToString() => Name.Local.Length == 0 ? "(anonymous complex type)" : Name.ToString();
}
