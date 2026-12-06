using System.Xml.Linq;

namespace Xslt.Transform.Static;

// The static checks of serialization that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks).
internal sealed partial class StylesheetValidator
{
    private void CheckS7(XElement el, ElementSpec spec)
    {
    }
}
