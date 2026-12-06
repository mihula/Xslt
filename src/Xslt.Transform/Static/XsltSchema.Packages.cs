namespace Xslt.Transform.Static;

// The XSLT 3.0 element and attribute rows of packages (b.E(..., since30: true) for a new element, a leading '^' on an attribute
// that is new on an existing element).
internal static partial class XsltSchema
{
    private static void RegisterPackages(Builder b)
    {
        // xsl:package is the explicit package; its children are the declarations of a stylesheet plus xsl:use-package and xsl:expose.
        b.E("package", "id name package-version input-type-annotations:preserve|strip|unspecified declared-modes:yn extension-element-prefixes exclude-result-prefixes version! xpath-default-namespace default-validation default-collation",
            ContentModel.TopLevel, since30: true);
        // The children of xsl:use-package and xsl:override are checked by StylesheetValidator.CheckS6 (ContentModel.Any: no generic check).
        b.E("use-package", "name! package-version", ContentModel.Any, declaration: true, since30: true);
        b.E("expose", "component!:template|function|attribute-set|variable|mode|* visibility!:public|private|final|abstract names!", ContentModel.Empty, declaration: true, since30: true);
        b.E("accept", "component!:template|function|attribute-set|variable|mode|* visibility!:public|private|final|abstract|hidden|absent names!", ContentModel.Empty, since30: true);
        b.E("override", "", ContentModel.Any, since30: true);
        // The visibility of a component can be declared on its declaration (xsl:function and xsl:mode have it in their own rows).
        foreach (var name in new[] { "template", "variable", "param", "attribute-set", "accumulator" })
            b.A(name, "^visibility:public|private|final|abstract");
    }
}
