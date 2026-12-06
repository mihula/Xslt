using Xslt.Schema.Components;
using Xslt.Schema.ContentModels;
using Xslt.Schema.SimpleTypes;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

/// <summary>The simple-type package behind the loader seams: built-in types with validators (NMTOKENS, IDREFS, ENTITIES, NOTATION) and the simple-type schema-component checks, which also install <see cref="XsdSimpleType.Validator"/>.</summary>
internal sealed class SimpleTypesSeam : IBuiltInTypeProvider, ISimpleTypeCompleter
{
    public bool TryGetType(QName name, out ISchemaType type) => BuiltInSimpleTypes.TryGet(name, out type);

    public void Complete(XsdSimpleType type, SchemaCompilationContext context)
    {
        foreach (var e in XsdSimpleTypes.Compile(type)) context.Report(e.Code, e.Message, type);
    }
}

/// <summary>The content-model package behind the loader seam: effective content, content model compilation (UPA, Element Declarations Consistent, xs:all) and the derivation checks of every complex type.</summary>
internal sealed class ContentModelsSeam : IComplexTypeCompleter
{
    private XsdSchemaSet? _schema;
    private ContentModelFactory? _factory;

    private static bool Validates(ISchemaType t, string lexical) =>
        t.Name.Namespace == BuiltInSchemaContext.XsNamespace && t.Name.Local is "anySimpleType" or "anyAtomicType" // every lexical form is valid
        || t.TryValidate(lexical, null, out _, out _);

    public void Complete(XsdComplexType type, SchemaCompilationContext context)
    {
        if (!ReferenceEquals(_schema, context.Schema)) { _schema = context.Schema; _factory = new ContentModelFactory(context.Schema); }
        var checker = new ComplexTypeChecker(_factory!) { ValueValidator = Validates };
        foreach (var d in checker.Check(type)) context.Report(d.Code, d.Message, d.Component ?? type);
    }
}
