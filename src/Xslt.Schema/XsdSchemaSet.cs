using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema;

/// <summary>
/// The compiled components of a set of schema documents: global types, element and attribute declarations, groups, attribute groups,
/// notations and identity constraints. Read-only once built (see <see cref="XsdSchemaSetBuilder"/>), so it can be shared between threads like a
/// compiled stylesheet. It is the <see cref="ISchemaContext"/> handed to the XPath static context; names that are not found fall back to
/// the built-in types. The loader (SC3) and the component compilers (SC2, SC4) fill it through the builder.
/// </summary>
public sealed class XsdSchemaSet : ISchemaContext
{
    /// <summary>A set without any user component: behaves like the built-in context but reports schema awareness.</summary>
    public static XsdSchemaSet Empty { get; } = new XsdSchemaSetBuilder().Build();

    private readonly Dictionary<QName, ISchemaType> _types;
    private readonly Dictionary<QName, XsdElementDecl> _elements;
    private readonly Dictionary<QName, XsdAttributeDecl> _attributes;
    private readonly Dictionary<QName, XsdGroupDefinition> _groups;
    private readonly Dictionary<QName, XsdAttributeGroup> _attributeGroups;
    private readonly Dictionary<QName, XsdNotation> _notations;
    private readonly Dictionary<QName, XsdIdentityConstraint> _constraints;

    internal XsdSchemaSet(XsdSchemaSetBuilder b)
    {
        _types = new(b.Types); _elements = new(b.Elements); _attributes = new(b.Attributes); _groups = new(b.Groups);
        _attributeGroups = new(b.AttributeGroups); _notations = new(b.Notations); _constraints = new(b.IdentityConstraints);
    }

    public bool IsSchemaAware => true;

    public IReadOnlyCollection<ISchemaType> Types => _types.Values;
    public IReadOnlyCollection<XsdElementDecl> Elements => _elements.Values;
    public IReadOnlyCollection<XsdAttributeDecl> Attributes => _attributes.Values;
    public IReadOnlyCollection<XsdGroupDefinition> Groups => _groups.Values;
    public IReadOnlyCollection<XsdAttributeGroup> AttributeGroups => _attributeGroups.Values;
    public IReadOnlyCollection<XsdNotation> Notations => _notations.Values;
    public IReadOnlyCollection<XsdIdentityConstraint> IdentityConstraints => _constraints.Values;

    /// <summary>User-defined type first, then the built-in types.</summary>
    public bool TryGetType(QName name, out ISchemaType type) => _types.TryGetValue(name, out type!) || BuiltInSchemaContext.Instance.TryGetType(name, out type);

    public bool TryGetElement(QName name, out ISchemaElementDecl declaration)
    {
        if (_elements.TryGetValue(name, out var e)) { declaration = e; return true; }
        declaration = null!;
        return false;
    }

    public bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration)
    {
        if (_attributes.TryGetValue(name, out var a)) { declaration = a; return true; }
        declaration = null!;
        return false;
    }

    public bool TryGetGroup(QName name, out XsdGroupDefinition group) => _groups.TryGetValue(name, out group!);
    public bool TryGetAttributeGroup(QName name, out XsdAttributeGroup group) => _attributeGroups.TryGetValue(name, out group!);
    public bool TryGetNotation(QName name, out XsdNotation notation) => _notations.TryGetValue(name, out notation!);
    public bool TryGetIdentityConstraint(QName name, out XsdIdentityConstraint constraint) => _constraints.TryGetValue(name, out constraint!);
}

/// <summary>Mutable collector for the components of an <see cref="XsdSchemaSet"/>; <see cref="Build"/> freezes a copy.</summary>
public sealed class XsdSchemaSetBuilder
{
    internal Dictionary<QName, ISchemaType> Types { get; } = [];
    internal Dictionary<QName, XsdElementDecl> Elements { get; } = [];
    internal Dictionary<QName, XsdAttributeDecl> Attributes { get; } = [];
    internal Dictionary<QName, XsdGroupDefinition> Groups { get; } = [];
    internal Dictionary<QName, XsdAttributeGroup> AttributeGroups { get; } = [];
    internal Dictionary<QName, XsdNotation> Notations { get; } = [];
    internal Dictionary<QName, XsdIdentityConstraint> IdentityConstraints { get; } = [];

    /// <summary>Adds a named global type; false when the name is already taken (a duplicate definition, the loader reports it).</summary>
    public bool AddType(ISchemaType type) => !type.IsAnonymous && Types.TryAdd(type.Name, type);
    public bool AddElement(XsdElementDecl e) => Elements.TryAdd(e.Name, e);
    public bool AddAttribute(XsdAttributeDecl a) => Attributes.TryAdd(a.Name, a);
    public bool AddGroup(XsdGroupDefinition g) => Groups.TryAdd(g.Name, g);
    public bool AddAttributeGroup(XsdAttributeGroup g) => AttributeGroups.TryAdd(g.Name, g);
    public bool AddNotation(XsdNotation n) => Notations.TryAdd(n.Name, n);
    public bool AddIdentityConstraint(XsdIdentityConstraint c) => IdentityConstraints.TryAdd(c.Name, c);

    public XsdSchemaSet Build() => new(this);
}
