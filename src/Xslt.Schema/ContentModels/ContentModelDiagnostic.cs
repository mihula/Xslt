using Xslt.Schema.Components;

namespace Xslt.Schema.ContentModels;

/// <summary>
/// A schema-component constraint violation found by the content-model checks (XSD 1.0 constraint ids such as <c>cos-nonambig</c>).
/// The package keeps its own id list (<see cref="ContentModelCodes"/>) so that parallel tasks do not collide in <see cref="SchemaErrors"/>; tests assert codes, never messages.
/// </summary>
internal sealed record ContentModelDiagnostic(string Code, string Message, SchemaComponent? Component = null)
{
    public override string ToString() => Code + ": " + Message;
}

/// <summary>Constraint ids raised by the content-model package.</summary>
internal static class ContentModelCodes
{
    // Schema construction
    public const string NonAmbiguous = "cos-nonambig";
    public const string ElementConsistent = "cos-element-consistent";
    public const string AllLimitedPlacement = "cos-all-limited.1";
    public const string AllLimitedChildren = "cos-all-limited.2";
    public const string CtExtends = "cos-ct-extends";
    public const string DerivationOkRestriction = "derivation-ok-restriction";
    public const string ParticleRestrict = "cos-particle-restrict";
    public const string CtPropsCircular = "ct-props-correct.3";
    public const string CtPropsContent = "ct-props-correct.content";
    public const string CtPropsDuplicateAttribute = "ct-props-correct.4";
    public const string CtPropsMultipleId = "ct-props-correct.5";
    public const string FinalViolation = "cos-ct-final";
    public const string WildcardIntersect = "cos-aw-intersect";
    public const string WildcardUnion = "cos-aw-union";
    public const string ElementProps = "e-props-correct";
    public const string AttributeUseProps = "au-props-correct";
    public const string AttributeProps = "a-props-correct";
    public const string ParticleProps = "p-props-correct";
    public const string GroupCircular = "mg-props-correct.2";
    public const string SubstitutionGroup = "e-props-correct.4";

    // Instance validity raised by the matcher
    public const string EmptyContentHasElement = "cvc-complex-type.2.1";
    public const string SimpleContentHasElement = "cvc-complex-type.2.2";
    public const string UnexpectedElement = "cvc-complex-type.2.4.a";
    public const string ContentIncomplete = "cvc-complex-type.2.4.b";
    public const string NoElementExpected = "cvc-complex-type.2.4.d";
}
