using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S6: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private static readonly string[] OverridableDeclarations = ["template", "function", "variable", "param", "attribute-set"];

    private void CheckS6(XElement el, ElementSpec spec)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || el.Name.Namespace != XsltNs.Xsl) return;
        switch (el.Name.LocalName)
        {
            case "expose":
            case "use-package":
                // Both are children of xsl:package; in a stylesheet module they are only found through xsl:include.
                if (el.Parent is not { } parent || parent.Name.Namespace != XsltNs.Xsl || parent.Name.LocalName is not ("package" or "stylesheet" or "transform"))
                    throw Err("XTSE0010", $"xsl:{el.Name.LocalName} is allowed only as a top-level declaration");
                if (el.Name.LocalName == "use-package") CheckUsePackage(el);
                break;
            case "accept":
            case "override":
                if (el.Parent is not { } owner || owner.Name != XsltNs.Xsl + "use-package") throw Err("XTSE0010", $"xsl:{el.Name.LocalName} is allowed only as a child of xsl:use-package");
                break;
            case "template":
                // A template without a name cannot be exposed: its visibility attribute is meaningless (XTSE0500).
                if (el.Attribute("visibility") != null && el.Attribute("name") == null) throw Err("XTSE0500", "xsl:template without a name must not have a visibility attribute");
                break;
        }
    }

    private void CheckUsePackage(XElement el)
    {
        ApplyUseWhen(el);
        foreach (var child in el.Elements().ToList())
        {
            if (child.Name == XsltNs.Xsl + "accept") ValidateXsl(child, SpecOf("accept"));
            else if (child.Name == XsltNs.Xsl + "override")
            {
                ValidateXsl(child, SpecOf("override"));
                ApplyUseWhen(child);
                if (child.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) throw Err("XTSE0010", "xsl:override must not contain text");
                foreach (var decl in child.Elements().ToList())
                {
                    if (decl.Name.Namespace != XsltNs.Xsl || !OverridableDeclarations.Contains(decl.Name.LocalName))
                        throw Err("XTSE0010", "xsl:override may contain only xsl:template, xsl:function, xsl:variable, xsl:param and xsl:attribute-set");
                    ValidateXsl(decl, SpecOf(decl.Name.LocalName));
                }
            }
            else throw Err("XTSE0010", "xsl:use-package may contain only xsl:accept and xsl:override");
        }
        if (el.Nodes().OfType<XText>().Any(t => !string.IsNullOrWhiteSpace(t.Value))) throw Err("XTSE0010", "xsl:use-package must not contain text");
    }
}
