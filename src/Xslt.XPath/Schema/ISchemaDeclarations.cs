using Xslt.XPath.Xdm;

namespace Xslt.XPath.Schema;

/// <summary>A global or local element declaration as XPath sees it (<c>schema-element(N)</c>, <c>element(N, T)</c>).</summary>
internal interface ISchemaElementDecl
{
    QName Name { get; }
    ISchemaType Type { get; }
    bool Nillable { get; }
    bool IsAbstract { get; }
    /// <summary>The head of the substitution group this declaration belongs to, or null.</summary>
    ISchemaElementDecl? SubstitutionGroupHead { get; }
    /// <summary>True when this declaration is <paramref name="head"/> or is (transitively) in its substitution group.</summary>
    bool IsSubstitutableFor(ISchemaElementDecl head)
    {
        for (var d = this; d != null; d = d.SubstitutionGroupHead)
            if (ReferenceEquals(d, head) || d.Name == head.Name) return true;
        return false;
    }
}

/// <summary>A global or local attribute declaration (<c>schema-attribute(N)</c>, <c>attribute(N, T)</c>).</summary>
internal interface ISchemaAttributeDecl
{
    QName Name { get; }
    ISchemaType Type { get; }
}
