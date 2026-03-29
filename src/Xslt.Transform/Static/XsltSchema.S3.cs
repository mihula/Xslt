namespace Xslt.Transform.Static;

// Work package S3: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). See docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    private static void RegisterS3(Builder b)
    {
        // The content of these elements is checked by StylesheetValidator.CheckS3 (ContentModel.Any: no generic check).
        b.E("iterate", "select!", ContentModel.Any, instruction: true, since30: true);
        b.E("on-completion", "select", ContentModel.SequenceConstructor, since30: true);
        b.E("next-iteration", "", ContentModel.WithParams, instruction: true, since30: true);
        b.E("break", "select", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("try", "select rollback-output", ContentModel.Any, instruction: true, since30: true);
        b.E("catch", "errors select", ContentModel.SequenceConstructor, since30: true);
        b.E("where-populated", "", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("on-empty", "select", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("on-non-empty", "select", ContentModel.SequenceConstructor, instruction: true, since30: true);
        b.E("fork", "", ContentModel.Any, instruction: true, since30: true);
        // xsl:sequence 3.0 may have a sequence constructor instead of select; CheckS3 keeps the 2.0 rule (xsl:fallback only, select required) in 2.0 mode.
        b.E("sequence", "select", ContentModel.SequenceConstructor, instruction: true);
        // xsl:element/@inherit-namespaces is an xsl:boolean in 3.0 (yes, no, true, false, 1, 0); CheckS3 checks the value per mode.
        b.E("element", "name!:~ namespace:~ inherit-namespaces use-attribute-sets type validation:validation", ContentModel.SequenceConstructor, instruction: true);
        // xsl:message 3.0: error-code, and terminate is a boolean value template (yes, true, 1, no, false, 0; CheckS3 keeps yes/no in 2.0 mode).
        b.E("message", "select ^error-code:~ terminate:~", ContentModel.SequenceConstructor, instruction: true);
    }
}
