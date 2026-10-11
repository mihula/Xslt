using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Components;

/// <summary>Scope of a declaration: top level of a schema document, or local to a complex type.</summary>
internal enum DeclarationScope { Global, Local }

/// <summary>A term of a particle: element declaration, model group or wildcard (XSD Part 1, 3.9.1).</summary>
internal abstract class XsdTerm : SchemaComponent { }

/// <summary>An element declaration (XSD Part 1, 3.3).</summary>
internal sealed class XsdElementDecl : XsdTerm, ISchemaElementDecl
{
    public QName Name { get; set; }
    public DeclarationScope Scope { get; set; } = DeclarationScope.Global;
    public ISchemaType Type { get; set; } = null!;
    public bool Nillable { get; set; }
    public bool Abstract { get; set; }
    public string? Default { get; set; }
    public string? Fixed { get; set; }
    public XsdElementDecl? SubstitutionGroup { get; set; }
    public DerivationSet Block { get; set; }
    public DerivationSet Final { get; set; }
    public List<XsdIdentityConstraint> IdentityConstraints { get; } = [];
    /// <summary>Form of a local declaration: whether the element name is qualified (informational: <see cref="Name"/> already carries the namespace).</summary>
    public bool Qualified { get; set; }

    public bool IsAbstract => Abstract;
    public ISchemaElementDecl? SubstitutionGroupHead => SubstitutionGroup;
    public override string ToString() => Name.ToString();
}

/// <summary>An attribute declaration (XSD Part 1, 3.2).</summary>
internal sealed class XsdAttributeDecl : SchemaComponent, ISchemaAttributeDecl
{
    public QName Name { get; set; }
    public DeclarationScope Scope { get; set; } = DeclarationScope.Global;
    public ISchemaType Type { get; set; } = null!;
    public string? Default { get; set; }
    public string? Fixed { get; set; }
    public bool Qualified { get; set; }
    public override string ToString() => "@" + Name;
}

/// <summary>An attribute use (XSD Part 1, 3.5): the declaration plus required, default and fixed overrides.</summary>
internal sealed class XsdAttributeUse : SchemaComponent
{
    public XsdAttributeDecl Declaration { get; set; } = null!;
    public bool Required { get; set; }
    public string? Default { get; set; }
    public string? Fixed { get; set; }
    /// <summary>The attribute prohibited by a restriction (<c>use="prohibited"</c>).</summary>
    public bool Prohibited { get; set; }
}

/// <summary>A named attribute group definition (XSD Part 1, 3.6).</summary>
internal sealed class XsdAttributeGroup : SchemaComponent
{
    public QName Name { get; set; }
    public List<XsdAttributeUse> AttributeUses { get; } = [];
    public XsdWildcard? AttributeWildcard { get; set; }
}

/// <summary>Compositor of a model group (XSD Part 1, 3.8.1).</summary>
internal enum Compositor { Sequence, Choice, All }

/// <summary>A particle: a term with occurrence bounds (XSD Part 1, 3.9). <see cref="Unbounded"/> as <see cref="MaxOccurs"/> means no upper bound.</summary>
internal sealed class XsdParticle : SchemaComponent
{
    public const int Unbounded = -1;
    public int MinOccurs { get; set; } = 1;
    public int MaxOccurs { get; set; } = 1;
    public XsdTerm Term { get; set; } = null!;
    public bool IsEmptiable => MinOccurs == 0;
}

/// <summary>A model group (sequence, choice, all) of particles (XSD Part 1, 3.8).</summary>
internal sealed class XsdModelGroup : XsdTerm
{
    public Compositor Compositor { get; set; }
    public List<XsdParticle> Particles { get; } = [];
}

/// <summary>A named model group definition, <c>xs:group</c> at top level (XSD Part 1, 3.7).</summary>
internal sealed class XsdGroupDefinition : SchemaComponent
{
    public QName Name { get; set; }
    public XsdModelGroup Group { get; set; } = null!;
}

/// <summary>How a wildcard constrains namespaces (XSD Part 1, 3.10.1).</summary>
internal enum NamespaceConstraintVariety { Any, Not, Enumeration }

/// <summary>Assessment of wildcard matches.</summary>
internal enum ProcessContents { Strict, Lax, Skip }

/// <summary>An <c>xs:any</c> or <c>xs:anyAttribute</c> wildcard (XSD Part 1, 3.10).</summary>
internal sealed class XsdWildcard : XsdTerm
{
    public NamespaceConstraintVariety Variety { get; set; } = NamespaceConstraintVariety.Any;
    /// <summary>Namespaces of <see cref="NamespaceConstraintVariety.Enumeration"/>, or the excluded ones of <see cref="NamespaceConstraintVariety.Not"/> (the empty string stands for absent, "no namespace").</summary>
    public List<string> Namespaces { get; } = [];
    public ProcessContents ProcessContents { get; set; } = ProcessContents.Strict;

    public bool Allows(string ns) => Variety switch
    {
        NamespaceConstraintVariety.Any => true,
        NamespaceConstraintVariety.Not => !Namespaces.Contains(ns),
        _ => Namespaces.Contains(ns),
    };
}

/// <summary>Category of an identity constraint (XSD Part 1, 3.11).</summary>
internal enum IdentityConstraintCategory { Unique, Key, KeyRef }

/// <summary>An identity constraint: selector and field XPaths in the restricted XSD subset, kept as text (matcher: SC5b).</summary>
internal sealed class XsdIdentityConstraint : SchemaComponent
{
    public QName Name { get; set; }
    public IdentityConstraintCategory Category { get; set; }
    public string Selector { get; set; } = "";
    public List<string> Fields { get; } = [];
    /// <summary>In-scope prefix bindings used by the selector and field expressions.</summary>
    public Dictionary<string, string> Namespaces { get; } = [];
    /// <summary>For <see cref="IdentityConstraintCategory.KeyRef"/>: the constraint it refers to.</summary>
    public XsdIdentityConstraint? Refer { get; set; }
    public QName ReferName { get; set; }
}

/// <summary>A notation declaration (XSD Part 1, 3.12).</summary>
internal sealed class XsdNotation : SchemaComponent
{
    public QName Name { get; set; }
    public string? PublicId { get; set; }
    public string? SystemId { get; set; }
}
