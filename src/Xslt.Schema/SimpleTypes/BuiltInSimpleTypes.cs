using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.SimpleTypes;

/// <summary>
/// The built-in simple types that <see cref="BuiltInSchemaContext"/> does not have: <c>xs:NOTATION</c> and the list types <c>xs:NMTOKENS</c>,
/// <c>xs:IDREFS</c> and <c>xs:ENTITIES</c> (each a restriction of an anonymous list of its item type with <c>minLength</c> 1). Every other built-in type
/// is the <see cref="BuiltInSchemaContext"/> instance; <see cref="TryGet"/> answers for both. Loaders resolve <c>xs:</c> names through it.
/// </summary>
internal static class BuiltInSimpleTypes
{
    private static readonly BuiltInSchemaContext Core = BuiltInSchemaContext.Instance;

    public static XsdSimpleType Notation { get; } = new()
    {
        Name = new QName(BuiltInSchemaContext.XsNamespace, "NOTATION", "xs"),
        BaseType = Core.AnyAtomicType,
        Variety = SimpleTypeVariety.Atomic,
        Derivation = DerivationMethod.Restriction,
        PrimitiveType = XsType.QName,
        Validator = XsdSimpleTypes.ValidatorDelegate,
    };

    public static XsdSimpleType NmTokens { get; } = ListOf("NMTOKENS", XsType.NmToken);
    public static XsdSimpleType IdRefs { get; } = ListOf("IDREFS", XsType.IdRef);
    public static XsdSimpleType Entities { get; } = ListOf("ENTITIES", XsType.Entity);

    private static XsdSimpleType ListOf(string local, XsType itemTag)
    {
        var item = Core.Of(itemTag);
        var anon = new XsdSimpleType { Name = new QName("", ""), BaseType = Core.AnySimpleType, Variety = SimpleTypeVariety.List, Derivation = DerivationMethod.List, ItemType = item, Validator = XsdSimpleTypes.ValidatorDelegate };
        var t = new XsdSimpleType
        {
            Name = new QName(BuiltInSchemaContext.XsNamespace, local, "xs"),
            BaseType = anon, Variety = SimpleTypeVariety.List, Derivation = DerivationMethod.Restriction, ItemType = item,
            Validator = XsdSimpleTypes.ValidatorDelegate,
        };
        t.Facets.MinLength = 1;
        return t;
    }

    /// <summary>Looks a built-in type up by expanded name (the XML Schema namespace): <see cref="BuiltInSchemaContext"/> types plus NOTATION, NMTOKENS, IDREFS and ENTITIES.</summary>
    public static bool TryGet(QName name, out ISchemaType type)
    {
        if (name.Namespace == BuiltInSchemaContext.XsNamespace)
        {
            switch (name.Local)
            {
                case "NOTATION": type = Notation; return true;
                case "NMTOKENS": type = NmTokens; return true;
                case "IDREFS": type = IdRefs; return true;
                case "ENTITIES": type = Entities; return true;
            }
        }
        return Core.TryGetType(name, out type);
    }
}
