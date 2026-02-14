using System.Globalization;
using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Variables;

/// <summary>Backwards compatible behavior (XSLT 2.0 section 3.8): in effect for an element when its effective version is below 2.0.</summary>
internal static class Compat
{
    public static bool IsBackwardsCompatible(XElement el)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            var a = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "version" : XsltNs.Xsl + "version");
            if (a == null) continue;
            return double.TryParse(a.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && v < 2.0;
        }
        return false;
    }
}
