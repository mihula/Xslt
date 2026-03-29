using System.Xml.Linq;

namespace Xslt.Transform.Static;

// Work package S5b: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); empty until the package fills it; see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS5b(XElement el, ElementSpec spec)
    {
    }
}
