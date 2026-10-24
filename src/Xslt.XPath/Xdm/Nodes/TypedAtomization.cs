using Xslt.XPath.Schema;

namespace Xslt.XPath.Xdm.Nodes;

/// <summary>
/// The typed value of an element or attribute that carries a schema type annotation (XDM 3.1 section 5.15 "typed-value accessor"). Only reached
/// when <see cref="XdmDocument.Annotations"/> is not null, so untyped documents never enter this class. Typed values are not stored: they are
/// recomputed from the string value and the annotation.
/// </summary>
internal static class TypedAtomization
{
    /// <summary>True when the node is an annotated element or attribute (the only nodes whose typed value is not xs:untypedAtomic or xs:string).</summary>
    public static bool IsAnnotated(XdmNode n) =>
        n.Document.Annotations != null && n.Kind is NodeKind.Element or NodeKind.Attribute && n.Document.GetTypeAnnotation(n.Index) != null;

    /// <summary>Appends the typed value (zero, one or several atomic values) of an annotated element or attribute.</summary>
    public static void Append(XdmNode n, ref Seq.Builder b)
    {
        var type = n.Document.GetTypeAnnotation(n.Index)!;
        if (n.Kind == NodeKind.Element && n.Document.IsNilled(n.Index)) return;   // a nilled element has the empty sequence as typed value
        AppendOfType(n, type, ref b);
    }

    private static void AppendOfType(XdmNode n, ISchemaType type, ref Seq.Builder b)
    {
        if (type.Kind == SchemaTypeKind.Complex)
        {
            switch (type.ContentKind)
            {
                case ComplexContentKind.Empty: return;
                case ComplexContentKind.ElementOnly:
                    throw new XPathDynamicException("FOTY0012", $"The element has element-only content of type {Describe(type)}: it has no typed value");
                case ComplexContentKind.Simple when type.SimpleContentType is { } content:
                    AppendOfType(n, content, ref b);
                    return;
                default:
                    b.Add(new XsUntypedAtomic(n.StringValue));   // mixed content (and xs:anyType, xs:untyped): the string value as xs:untypedAtomic
                    return;
            }
        }
        if (type.Variety == SimpleTypeVariety.None || (type.Variety == SimpleTypeVariety.Atomic && type.PrimitiveType == null))
        {
            b.Add(new XsUntypedAtomic(n.StringValue));   // xs:anySimpleType, xs:anyAtomicType: nothing to validate against
            return;
        }
        string lexical = n.StringValue;
        if (!type.TryValidate(lexical, Resolver(n), out var values, out var error))
            throw new XPathDynamicException("FORG0001", $"The value \"{lexical}\" does not conform to its type annotation {Describe(type)}: {error}");
        foreach (var v in values) b.Add(v);
    }

    /// <summary>The single typed value, as <see cref="XdmNode.TypedValue"/> promises; XPTY0004 when the node atomizes to none or to several values.</summary>
    public static IAtomicValue Single(XdmNode n)
    {
        var b = new Seq.Builder();
        Append(n, ref b);
        var s = b.ToSequence();
        if (s.Count == 1) return (IAtomicValue)s[0];
        throw new XPathDynamicException("XPTY0004", s.Count == 0
            ? "The typed value of the node is the empty sequence where a single atomic value is required"
            : $"The typed value of the node is a sequence of {s.Count} values where a single atomic value is required");
    }

    private static Func<string, string?> Resolver(XdmNode n)
    {
        var scope = n.Kind == NodeKind.Attribute && n.Parent is XdmNode p ? p : n;
        return prefix =>
        {
            foreach (var (pfx, uri) in scope.InScopeNamespaces())
                if (pfx == prefix) return uri;
            return prefix.Length == 0 ? "" : null;
        };
    }

    private static string Describe(ISchemaType t) => t.IsAnonymous ? "(anonymous)" : t.Name.ToString();
}
