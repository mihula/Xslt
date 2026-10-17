using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S4: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS4(XElement el, ElementSpec spec)
    {
        switch (spec.Name)
        {
            case "function" when cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && el.Attribute("name") is { } fname:
            {
                // the map and array function namespaces are reserved from XPath 3.1 on (XTSE0080); 2.0 mode keeps its old rule
                string s = fname.Value.Trim();
                int colon = s.IndexOf(':');
                if (colon > 0 && el.GetNamespaceOfPrefix(s[..colon])?.NamespaceName is "http://www.w3.org/2005/xpath-functions/map" or "http://www.w3.org/2005/xpath-functions/array")
                    throw Err("XTSE0080", $"The name '{s}' is in a reserved namespace");
                break;
            }
            case "map-entry":
                // xsl:fallback does not count as content (it is ignored by a processor that knows the instruction).
                if (el.Attribute("select") != null && el.Nodes().Any(n => Significant(n) && !(n is XElement e && e.Name == XsltNs.Xsl + "fallback")))
                    throw Err("XTSE3280", "xsl:map-entry has both a select attribute and content");
                break;
        }
    }
}
