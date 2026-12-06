namespace Xslt.Transform.Static;

// The XSLT 3.0 element and attribute rows of maps and arrays (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element).
internal static partial class XsltSchema
{
    private static void RegisterMapsAndArrays(Builder b)
    {
        // xsl:map and xsl:map-entry (22.1); the XTSE3280 rule (select together with content) is in Validator.MapsAndArrays.cs.
        b.E("map", "on-duplicates", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("map-entry", "key! select", ContentModel.SequenceConstructor, instruction: true, since30: true);
        // xsl:copy/@select (3.0, S4b); copy-accumulators belongs to S5a. A: add to the existing row, so no package overwrites another's attributes.
        b.A("copy", "^select");
        b.A("decimal-format", "^exponent-separator:char");
    }
}
