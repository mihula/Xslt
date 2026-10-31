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
public sealed class XsdSchemaSet : ISchemaContext, ISchemaNodeValidator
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

    /// <summary>Always true: a compiled schema set makes the evaluation schema-aware.</summary>
    public bool IsSchemaAware => true;

    /// <summary>
    /// A set with the components of <paramref name="first"/> and, for names it does not define, those of <paramref name="second"/>
    /// (SC8: the schemas of a host-supplied set plus the ones <c>xsl:import-schema</c> adds). The components are shared, not copied; a component of
    /// <paramref name="second"/> that refers to one of <paramref name="first"/> was resolved when <paramref name="second"/> was compiled.
    /// </summary>
    public static XsdSchemaSet Merge(XsdSchemaSet first, XsdSchemaSet second)
    {
        var b = new XsdSchemaSetBuilder();
        foreach (var set in new[] { first, second })
        {
            foreach (var t in set._types) b.Types.TryAdd(t.Key, t.Value);
            foreach (var e in set._elements) b.Elements.TryAdd(e.Key, e.Value);
            foreach (var a in set._attributes) b.Attributes.TryAdd(a.Key, a.Value);
            foreach (var g in set._groups) b.Groups.TryAdd(g.Key, g.Value);
            foreach (var g in set._attributeGroups) b.AttributeGroups.TryAdd(g.Key, g.Value);
            foreach (var n in set._notations) b.Notations.TryAdd(n.Key, n.Value);
            foreach (var c in set._constraints) b.IdentityConstraints.TryAdd(c.Key, c.Value);
        }
        return b.Build();
    }

    /// <summary>True when the set defines at least one global component in <paramref name="namespaceUri"/> (the empty string is no namespace).</summary>
    public bool ContainsNamespace(string namespaceUri) =>
        _types.Keys.Any(k => k.Namespace == namespaceUri) || _elements.Keys.Any(k => k.Namespace == namespaceUri) || _attributes.Keys.Any(k => k.Namespace == namespaceUri)
        || _groups.Keys.Any(k => k.Namespace == namespaceUri) || _attributeGroups.Keys.Any(k => k.Namespace == namespaceUri) || _notations.Keys.Any(k => k.Namespace == namespaceUri);

    /// <summary>XQuery <c>import schema</c> (XQST0059 when false): the set defines the namespace, or it is the XML Schema namespace.</summary>
    bool ISchemaContext.HasNamespace(string namespaceUri) => namespaceUri == BuiltInSchemaContext.XsNamespace || ContainsNamespace(namespaceUri);

    INode ISchemaNodeValidator.Validate(INode node, string mode, ISchemaType? type) => XQueryValidation.Validate(this, node, mode, type);

    bool ISchemaContext.TryGetType(QName name, out ISchemaType type) => TryGetType(name, out type);
    bool ISchemaContext.TryGetElement(QName name, out ISchemaElementDecl declaration) => TryGetElement(name, out declaration);
    bool ISchemaContext.TryGetAttribute(QName name, out ISchemaAttributeDecl declaration) => TryGetAttribute(name, out declaration);

    internal IReadOnlyCollection<ISchemaType> Types => _types.Values;
    internal IReadOnlyCollection<XsdElementDecl> Elements => _elements.Values;
    internal IReadOnlyCollection<XsdAttributeDecl> Attributes => _attributes.Values;
    internal IReadOnlyCollection<XsdGroupDefinition> Groups => _groups.Values;
    internal IReadOnlyCollection<XsdAttributeGroup> AttributeGroups => _attributeGroups.Values;
    internal IReadOnlyCollection<XsdNotation> Notations => _notations.Values;
    internal IReadOnlyCollection<XsdIdentityConstraint> IdentityConstraints => _constraints.Values;

    /// <summary>User-defined type first, then the built-in types.</summary>
    internal bool TryGetType(QName name, out ISchemaType type) => _types.TryGetValue(name, out type!) || Xslt.Schema.SimpleTypes.BuiltInSimpleTypes.TryGet(name, out type);

    internal bool TryGetElement(QName name, out ISchemaElementDecl declaration)
    {
        if (_elements.TryGetValue(name, out var e)) { declaration = e; return true; }
        declaration = null!;
        return false;
    }

    internal bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration)
    {
        if (_attributes.TryGetValue(name, out var a)) { declaration = a; return true; }
        declaration = null!;
        return false;
    }

    internal bool TryGetGroup(QName name, out XsdGroupDefinition group) => _groups.TryGetValue(name, out group!);
    internal bool TryGetAttributeGroup(QName name, out XsdAttributeGroup group) => _attributeGroups.TryGetValue(name, out group!);
    internal bool TryGetNotation(QName name, out XsdNotation notation) => _notations.TryGetValue(name, out notation!);
    internal bool TryGetIdentityConstraint(QName name, out XsdIdentityConstraint constraint) => _constraints.TryGetValue(name, out constraint!);
}

/// <summary>Mutable collector for the components of an <see cref="XsdSchemaSet"/>; <see cref="Build"/> freezes a copy.</summary>
internal sealed class XsdSchemaSetBuilder
{
    internal Dictionary<QName, ISchemaType> Types { get; } = [];
    internal Dictionary<QName, XsdElementDecl> Elements { get; } = [];
    internal Dictionary<QName, XsdAttributeDecl> Attributes { get; } = [];
    internal Dictionary<QName, XsdGroupDefinition> Groups { get; } = [];
    internal Dictionary<QName, XsdAttributeGroup> AttributeGroups { get; } = [];
    internal Dictionary<QName, XsdNotation> Notations { get; } = [];
    internal Dictionary<QName, XsdIdentityConstraint> IdentityConstraints { get; } = [];

    /// <summary>Adds a named global type; false when the name is already taken (a duplicate definition, the loader reports it).</summary>
    internal bool AddType(ISchemaType type) => !type.IsAnonymous && Types.TryAdd(type.Name, type);
    internal bool AddElement(XsdElementDecl e) => Elements.TryAdd(e.Name, e);
    internal bool AddAttribute(XsdAttributeDecl a) => Attributes.TryAdd(a.Name, a);
    internal bool AddGroup(XsdGroupDefinition g) => Groups.TryAdd(g.Name, g);
    internal bool AddAttributeGroup(XsdAttributeGroup g) => AttributeGroups.TryAdd(g.Name, g);
    internal bool AddNotation(XsdNotation n) => Notations.TryAdd(n.Name, n);
    internal bool AddIdentityConstraint(XsdIdentityConstraint c) => IdentityConstraints.TryAdd(c.Name, c);

    internal XsdSchemaSet Build() => new(this);
}
