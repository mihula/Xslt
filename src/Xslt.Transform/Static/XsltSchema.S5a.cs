namespace Xslt.Transform.Static;

// Work package S5a: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). See docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    private static void RegisterS5a(Builder b)
    {
        // The children of xsl:accumulator are checked by StylesheetValidator.CheckS5a (ContentModel.Any: no generic check).
        b.E("accumulator", "name!:qname initial-value! as streamable:yn", ContentModel.Any, declaration: true, since30: true);
        b.E("accumulator-rule", "match! phase:start|end select", ContentModel.SequenceConstructor, since30: true);
        // xsl:copy and xsl:copy-of 3.0: copy-accumulators (a boolean, checked by CheckS5a). These re-register the 2.0 rows of RegisterCore plus the new attribute.
        b.E("copy", "copy-namespaces:yn inherit-namespaces:yn use-attribute-sets type validation:validation ^copy-accumulators", ContentModel.SequenceConstructor, instruction: true);
        b.E("copy-of", "select! copy-namespaces:yn type validation:validation ^copy-accumulators", ContentModel.Empty, instruction: true);
    }
}
