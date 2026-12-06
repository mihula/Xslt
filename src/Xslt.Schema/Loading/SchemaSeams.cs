using Xslt.Schema.Components;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.Loading;

// The loader turns schema documents into the data-only components and does the purely structural checks. Everything that needs the value spaces
// (SimpleTypes) or the content models (ContentModels) plugs in through the seams below; with every seam null the loader still succeeds.
//
// What the components hold after loading ("declared" versus "effective"):
//   XsdSimpleType      effective: Variety, Derivation, BaseType, ItemType, Members and PrimitiveType (copied from the base for a restriction) are set;
//                      Facets holds only the facets written in THIS derivation step (Patterns gets one entry for the step); no facet is validated or applicable-checked.
//   XsdComplexType     effective (the form ComplexTypeChecker works on): Particle is the effective content model (for an extension the base particle followed by the
//                      declared one, DerivationBuilders.ExtendParticle), AttributeUses and AttributeWildcard are complete (inherited uses, attribute groups expanded, wildcards
//                      intersected/united: DerivationBuilders.ResolveAttributes). Content/Mixed follow the declaration (an extension that writes no particle takes the base's kind);
//                      SimpleContentType is the restricted or extended simple type. Base types are made effective before derived ones.
//   XsdElementDecl     Type is set (anyType when unspecified, the substitution group head's type when that is inherited); IdentityConstraints are parsed only.
//   XsdParticle        the Term of a group reference is the referenced XsdModelGroup (shared), min/maxOccurs are those of the reference; particles with maxOccurs 0 are dropped.
//   Anonymous and local components are created too; they are listed in the SchemaCompilationContext (base before derived), the builder only holds named globals.

/// <summary>Simple-type seam: built-in types the loader cannot get from <see cref="BuiltInSchemaContext"/> (<c>xs:NMTOKENS</c>, <c>xs:IDREFS</c>, <c>xs:ENTITIES</c>, <c>xs:NOTATION</c> ...). Consulted first.</summary>
internal interface IBuiltInTypeProvider
{
    bool TryGetType(QName name, out ISchemaType type);
}

/// <summary>Simple-type seam: called for every simple type (named or anonymous, base before derived) after loading. Typically sets <see cref="XsdSimpleType.Validator"/>, checks facets (cos-*, src-simple-type.* beyond the structural ones) and reports through the context.</summary>
internal interface ISimpleTypeCompleter
{
    void Complete(XsdSimpleType type, SchemaCompilationContext context);
}

/// <summary>Content-model seam: called for every complex type (named or anonymous, base before derived) after the simple types are completed. Typically computes the effective content model, the automaton, UPA and the derivation checks and reports through the context.</summary>
internal interface IComplexTypeCompleter
{
    void Complete(XsdComplexType type, SchemaCompilationContext context);
}

/// <summary>A step that needs the whole schema (substitution groups, Element Declarations Consistent across types, identity constraint resolution, ...). Runs after the type completers.</summary>
internal interface ISchemaCompletionStep
{
    void Run(SchemaCompilationContext context);
}

/// <summary>What the completers see: the built schema set, every component the loader created and a diagnostics sink.</summary>
internal sealed class SchemaCompilationContext
{
    private readonly Action<string, SchemaDiagnosticSeverity, string, SchemaComponent?> _report;

    internal SchemaCompilationContext(XsdSchemaSet schema, IReadOnlyList<XsdSimpleType> simple, IReadOnlyList<XsdComplexType> complex,
        IReadOnlyList<XsdElementDecl> elements, IReadOnlyList<XsdAttributeDecl> attributes, Action<string, SchemaDiagnosticSeverity, string, SchemaComponent?> report)
    {
        Schema = schema; SimpleTypes = simple; ComplexTypes = complex; ElementDeclarations = elements; AttributeDeclarations = attributes; _report = report;
    }

    /// <summary>The named global components (also an <see cref="ISchemaContext"/>).</summary>
    public XsdSchemaSet Schema { get; }
    /// <summary>Every simple type created by the loader, anonymous ones included, base types before derived types.</summary>
    public IReadOnlyList<XsdSimpleType> SimpleTypes { get; }
    /// <summary>Every complex type, anonymous ones included, base types before derived types.</summary>
    public IReadOnlyList<XsdComplexType> ComplexTypes { get; }
    /// <summary>Every element declaration, local ones included (element references are not declarations).</summary>
    public IReadOnlyList<XsdElementDecl> ElementDeclarations { get; }
    public IReadOnlyList<XsdAttributeDecl> AttributeDeclarations { get; }

    /// <summary>Reports an error with a code of <see cref="SchemaErrors"/> (message from the table, <paramref name="args"/> fill it); the location is taken from <paramref name="component"/>.</summary>
    public void Error(string code, SchemaComponent? component, params object?[] args) => _report(code, SchemaDiagnosticSeverity.Error, SchemaErrors.Format(code, args), component);
    /// <summary>Reports a diagnostic with a ready message (for packages whose codes and messages come from their own tables).</summary>
    public void Report(string code, string message, SchemaComponent? component, SchemaDiagnosticSeverity severity = SchemaDiagnosticSeverity.Error) => _report(code, severity, message, component);
    public void Warning(string code, SchemaComponent? component, params object?[] args) => _report(code, SchemaDiagnosticSeverity.Warning, SchemaErrors.Format(code, args), component);
}
