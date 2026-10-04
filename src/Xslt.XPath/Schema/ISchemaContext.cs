using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>
/// The in-scope schema components of a static or dynamic context: lookup of types and global declarations by expanded name.
/// It is never null in the evaluation contexts: when no schema is in use they expose <see cref="BuiltInSchemaContext.Instance"/>.
/// </summary>
internal interface ISchemaContext
{
    /// <summary>False for the built-in context (untyped processing); true when a user schema is in scope. The engine uses it to stay on the zero-cost untyped paths.</summary>
    bool IsSchemaAware { get; }
    bool TryGetType(QName name, out ISchemaType type);
    bool TryGetElement(QName name, out ISchemaElementDecl declaration);
    bool TryGetAttribute(QName name, out ISchemaAttributeDecl declaration);
    /// <summary>True when <paramref name="type"/> is <paramref name="ancestor"/> or derives from it.</summary>
    /// <summary>True when a schema for the target namespace (the empty string: no namespace) is available; the XQuery <c>import schema</c> of an unknown namespace is XQST0059. The default accepts every namespace.</summary>
    bool HasNamespace(string namespaceUri) => true;
    bool IsDerived(ISchemaType type, ISchemaType ancestor) => type.IsDerivedFrom(ancestor);
}
