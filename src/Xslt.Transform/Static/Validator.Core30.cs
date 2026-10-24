using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S1: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS1(XElement el, ElementSpec spec)
    {
        // xsl:function: the 3.0 override-extension-function replaces the deprecated override; giving both with different values is XTSE0020.
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && el.Name == XsltNs.Xsl + "function"
            && el.Attribute("override") is { } oldName && el.Attribute("override-extension-function") is { } newName
            && IsTrue(oldName.Value) != IsTrue(newName.Value))
            throw Err("XTSE0020", "xsl:function has the conflicting attributes override and override-extension-function");
        // static="yes" is only for the top-level xsl:param and xsl:variable (XTSE0010 on a local one).
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && StaticDeclarations.IsStatic(el)
            && !(el.Parent is { } owner && owner.Name.Namespace == XsltNs.Xsl && owner.Name.LocalName is "stylesheet" or "transform" or "package"))
            throw Err("XTSE0020", $"static=\"yes\" is allowed only on a top-level xsl:{el.Name.LocalName}");
    }

    private static bool IsTrue(string yesNo) => yesNo.Trim() is "yes" or "true" or "1";

    /// <summary>XSLT 3.0: an xsl:context-item may be the first child of an xsl:template; it is checked here and left out of the rest of the content.</summary>
    private List<XNode> LeadingContextItem(XElement owner, List<XNode> nodes)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || owner.Name != XsltNs.Xsl + "template") return nodes;
        int i = 0;
        while (i < nodes.Count && nodes[i] is XText t && string.IsNullOrWhiteSpace(t.Value)) i++;
        if (i >= nodes.Count || !IsXsl(nodes[i], "context-item")) return nodes;
        ValidateXsl((XElement)nodes[i], SpecOf("context-item"));
        return nodes.Skip(i + 1).ToList();
    }
}
