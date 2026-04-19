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
            case "variable":
            case "param":
            case "attribute-set":
            case "accumulator":
                CheckVisibilityVersion(el);
                break;
            case "template":
                CheckVisibilityVersion(el);
                // A template without a name cannot be exposed: its visibility attribute is meaningless (XTSE0500).
                if (el.Attribute("visibility") != null && el.Attribute("name") == null) throw Err("XTSE0500", "xsl:template without a name must not have a visibility attribute");
                break;
        }
    }

    /// <summary>The visibility attribute exists from XSLT 3.0 on: in a module whose version is below 3.0 it is as unknown as in a 2.0 processor (XTSE0090).</summary>
    private static void CheckVisibilityVersion(XElement el)
    {
        if (el.Attribute("visibility") == null) return;
        for (var e = el; e != null; e = e.Parent)
        {
            var v = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "version" : XsltNs.Xsl + "version");
            if (v == null) continue;
            // An xsl:package exists only from XSLT 3.0 on: whatever version it names, its components have a visibility.
            if (e.Name != XsltNs.Xsl + "package" && Scope.ParseVersion(v.Value) < 3.0m) throw Err("XTSE0090", $"The attribute 'visibility' is not allowed on xsl:{el.Name.LocalName} in a module of version {v.Value.Trim()}");
            return;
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
