using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S1: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS1(XElement el, ElementSpec spec)
    {
        // static="yes" is only for the top-level xsl:param and xsl:variable (XTSE0010 on a local one).
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && StaticDeclarations.IsStatic(el)
            && !(el.Parent is { } owner && owner.Name.Namespace == XsltNs.Xsl && owner.Name.LocalName is "stylesheet" or "transform"))
            throw Err("XTSE0020", $"static=\"yes\" is allowed only on a top-level xsl:{el.Name.LocalName}");
    }
}
