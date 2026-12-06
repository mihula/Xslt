using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema;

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
