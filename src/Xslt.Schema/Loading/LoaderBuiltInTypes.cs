using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

/// <summary>
/// Placeholder for the built-in types that <see cref="BuiltInSchemaContext"/> lacks: <c>xs:NMTOKENS</c>, <c>xs:IDREFS</c>, <c>xs:ENTITIES</c> (lists with minLength 1) and
/// <c>xs:NOTATION</c>. It is the default of <see cref="XsdSchemaCompiler.BuiltInTypes"/> so that schemas using them load; the simple-type package (SC2) replaces it with
/// types that carry validators. The types are data only (no <see cref="XsdSimpleType.Validator"/>).
/// </summary>
public sealed class LoaderBuiltInTypes : IBuiltInTypeProvider
{
    private readonly Dictionary<string, XsdSimpleType> _types = [];

    public LoaderBuiltInTypes()
    {
        var ctx = BuiltInSchemaContext.Instance;
        foreach (var (list, item) in new[] { ("NMTOKENS", "NMTOKEN"), ("IDREFS", "IDREF"), ("ENTITIES", "ENTITY") })
        {
            ctx.TryGetType(new QName(BuiltInSchemaContext.XsNamespace, item), out var itemType);
            var t = new XsdSimpleType
            {
                Name = new QName(BuiltInSchemaContext.XsNamespace, list), BaseType = ctx.AnySimpleType, Variety = SimpleTypeVariety.List,
                Derivation = DerivationMethod.Restriction, ItemType = itemType,
            };
            t.Facets.MinLength = 1;
            _types[list] = t;
        }
        _types["NOTATION"] = new XsdSimpleType
        {
            Name = new QName(BuiltInSchemaContext.XsNamespace, "NOTATION"), BaseType = ctx.AnyAtomicType, Variety = SimpleTypeVariety.Atomic,
            Derivation = DerivationMethod.Restriction,
        };
    }

    public bool TryGetType(QName name, out ISchemaType type)
    {
        if (name.Namespace == BuiltInSchemaContext.XsNamespace && _types.TryGetValue(name.Local, out var t)) { type = t; return true; }
        type = null!;
        return false;
    }
}
