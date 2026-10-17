using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;

namespace Xslt.Transform.Static;

// Work package S5a: its static checks that depend only on the element itself (xsl:accumulator, xsl:accumulator-rule, copy-accumulators).
// Called for every XSLT element after the shared checks (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS5a(XElement el, ElementSpec spec)
    {
        if (el.Name.Namespace != XsltNs.Xsl || cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30) return;
        switch (el.Name.LocalName)
        {
            case "accumulator":
            {
                int rules = 0;
                foreach (var node in el.Nodes().ToList())
                {
                    if (node is XText t)
                    {
                        if (!string.IsNullOrWhiteSpace(t.Value)) throw Err("XTSE0010", "Text is not allowed in xsl:accumulator");
                        continue;
                    }
                    if (node is not XElement child || child.Name != XsltNs.Xsl + "accumulator-rule")
                        throw Err("XTSE0010", "xsl:accumulator may contain only xsl:accumulator-rule");
                    ValidateXsl(child, SpecOf("accumulator-rule"));
                    rules++;
                }
                if (rules == 0) throw Err("XTSE0010", "xsl:accumulator requires at least one xsl:accumulator-rule");
                break;
            }
            case "accumulator-rule":
                if (el.Parent is not { } parent || parent.Name != XsltNs.Xsl + "accumulator")
                    throw Err("XTSE0010", "xsl:accumulator-rule is allowed only as a child of xsl:accumulator");
                if (el.Attribute("select") != null && el.Nodes().Any(n => !(n is XText t && string.IsNullOrWhiteSpace(t.Value))))
                    throw Err("XTSE0010", "xsl:accumulator-rule has both a select attribute and content");
                break;
            case "copy":
            case "copy-of":
                if (el.Attribute("copy-accumulators") is { } ca && ModeSyntax.ParseBoolean(ca.Value) == null)
                    throw Err("XTSE0020", $"The value '{ca.Value}' of the attribute copy-accumulators on xsl:{el.Name.LocalName} is not a boolean");
                break;
        }
    }
}
