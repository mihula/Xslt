namespace Xslt.Transform.Static;

// The XSLT 3.0 element and attribute rows of accumulators (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element).
internal static partial class XsltSchema
{
    private static void RegisterAccumulators(Builder b)
    {
        // The children of xsl:accumulator are checked by StylesheetValidator.CheckS5a (ContentModel.Any: no generic check).
        b.E("accumulator", "name!:qname initial-value! as streamable:yn", ContentModel.Any, declaration: true, since30: true);
        b.E("accumulator-rule", "match! phase:start|end select", ContentModel.SequenceConstructor, since30: true);
        // xsl:copy and xsl:copy-of 3.0: copy-accumulators (a boolean, checked by CheckS5a); added to the rows that exist, so that a package that replaces them keeps this.
        b.AddAttributes("copy", "^copy-accumulators");
        b.AddAttributes("copy-of", "^copy-accumulators");
    }
}
