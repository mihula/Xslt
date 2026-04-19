namespace Xslt.Transform.Static;

// Work package S6: its XSLT 3.0 element and attribute rows (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element). See docs/xslt3-plan.md, decision 4.
internal static partial class XsltSchema
{
    private static void RegisterS6(Builder b)
    {
        // xsl:package is the explicit package; its children are the declarations of a stylesheet plus xsl:use-package and xsl:expose.
        b.E("package", "id name package-version input-type-annotations:preserve|strip|unspecified declared-modes:yn extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation",
            ContentModel.TopLevel, since30: true);
        // The children of xsl:use-package and xsl:override are checked by StylesheetValidator.CheckS6 (ContentModel.Any: no generic check).
        b.E("use-package", "name! package-version", ContentModel.Any, declaration: true, since30: true);
        b.E("expose", "component!:template|function|attribute-set|variable|mode|* visibility!:public|private|final|abstract names!", ContentModel.Empty, declaration: true, since30: true);
        b.E("accept", "component!:template|function|attribute-set|variable|mode|* visibility!:public|private|final|abstract|hidden|absent names!", ContentModel.Empty, since30: true);
        b.E("override", "", ContentModel.Any, since30: true);
        // The visibility of a component can be declared on its declaration (xsl:function and xsl:mode have it from S1 and S2).
        foreach (var name in new[] { "template", "variable", "param", "attribute-set", "accumulator" })
            b.A(name, "^visibility:public|private|final|abstract");
    }
}
