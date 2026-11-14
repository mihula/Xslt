using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S5b: its static checks that depend only on the element itself (xsl:merge and its parts, xsl:evaluate, xsl:source-document).
// Called for every XSLT element after the shared checks (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private void CheckS5b(XElement el, ElementSpec spec)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30) return;
        if (el.Name.Namespace != XsltNs.Xsl) return;
        // current-merge-group() and current-merge-key() must not be used in a pattern.
        foreach (var patternAttribute in PatternAttributes(el.Name.LocalName))
            if (el.Attribute(patternAttribute) is { } pattern)
            {
                string text = StringLiteral().Replace(pattern.Value, "''");
                if (CurrentMergeGroup().IsMatch(text)) throw Err("XTSE3470", "current-merge-group() must not be used in a pattern");
                if (CurrentMergeKey().IsMatch(text)) throw Err("XTSE3500", "current-merge-key() must not be used in a pattern");
            }
        switch (el.Name.LocalName)
        {
            case "merge":
            {
                int sources = 0, keys = -1;
                bool action = false;
                var sourceNames = new HashSet<string>();   // XTSE3190: sibling xsl:merge-source elements must have different names
                ApplyUseWhen(el);   // ContentModel.Any elements get no use-when or shadow attribute processing from the generic path
                foreach (var node in el.Nodes().ToList())
                {
                    if (node is XText t)
                    {
                        if (!string.IsNullOrWhiteSpace(t.Value)) throw Err("XTSE0010", "Text is not allowed in xsl:merge");
                        continue;
                    }
                    if (node is not XElement child || child.Name.Namespace != XsltNs.Xsl) throw Err("XTSE0010", "xsl:merge may contain only xsl:merge-source, xsl:merge-action and xsl:fallback");
                    switch (child.Name.LocalName)
                    {
                        case "merge-source" when !action:
                        {
                            ValidateXsl(child, SpecOf("merge-source"));
                            int n = child.Elements(XsltNs.Xsl + "merge-key").Count();
                            if (keys >= 0 && keys != n) throw Err("XTSE2200", "The xsl:merge-source elements of an xsl:merge have different numbers of xsl:merge-key children");
                            keys = n;
                            sources++;
                            if (child.Attribute("name")?.Value.Trim() is { } sourceName && !sourceNames.Add(sourceName))
                                throw Err("XTSE3190", $"Two xsl:merge-source elements have the name '{sourceName}'");
                            break;
                        }
                        case "merge-action" when sources > 0 && !action:
                            ValidateXsl(child, SpecOf("merge-action"));
                            action = true;
                            break;
                        case "fallback" when action:
                            ValidateXsl(child, SpecOf("fallback"));
                            break;
                        default:
                            throw Err("XTSE0010", $"xsl:{child.Name.LocalName} is not allowed here in xsl:merge (expected xsl:merge-source+, xsl:merge-action, xsl:fallback*)");
                    }
                }
                if (sources == 0 || !action) throw Err("XTSE0010", "xsl:merge requires at least one xsl:merge-source followed by an xsl:merge-action");
                break;
            }
            case "merge-source":
            {
                if (el.Parent is not { } parent || parent.Name != XsltNs.Xsl + "merge") throw Err("XTSE0010", "xsl:merge-source is allowed only as a child of xsl:merge");
                if (el.Attribute("for-each-item") != null && el.Attribute("for-each-source") != null)
                    throw Err("XTSE3195", "xsl:merge-source has both for-each-item and for-each-source");
                if (el.Attribute("name") is { } name && !XsltNs.IsNCName(name.Value.Trim()))
                    throw Err("XTSE0020", $"The name '{name.Value}' of xsl:merge-source is not an NCName");
                CheckSourceValidation(el);
                ApplyUseWhen(el);
                int keys = 0;
                foreach (var node in el.Nodes().ToList())
                {
                    if (node is XText t)
                    {
                        if (!string.IsNullOrWhiteSpace(t.Value)) throw Err("XTSE0010", "Text is not allowed in xsl:merge-source");
                        continue;
                    }
                    if (node is not XElement child || child.Name != XsltNs.Xsl + "merge-key") throw Err("XTSE0010", "xsl:merge-source may contain only xsl:merge-key");
                    ValidateXsl(child, SpecOf("merge-key"));
                    keys++;
                }
                if (keys == 0) throw Err("XTSE0010", "xsl:merge-source requires at least one xsl:merge-key");
                break;
            }
            case "merge-key":
                if (el.Parent is not { } owner || owner.Name != XsltNs.Xsl + "merge-source") throw Err("XTSE0010", "xsl:merge-key is allowed only as a child of xsl:merge-source");
                if (el.Attribute("select") != null && el.Nodes().Any(n => !(n is XText t && string.IsNullOrWhiteSpace(t.Value))))
                    throw Err("XTSE3200", "xsl:merge-key has both a select attribute and content");
                break;
            case "merge-action":
                if (el.Parent is not { } merge || merge.Name != XsltNs.Xsl + "merge") throw Err("XTSE0010", "xsl:merge-action is allowed only as a child of xsl:merge");
                break;
            case "source-document":
            case "stream":
                CheckSourceValidation(el);
                break;
        }
    }

    /// <summary>
    /// validation and type on xsl:source-document and xsl:merge-source: this processor is not schema-aware, so <c>strict</c> and <c>type</c> are
    /// XTSE1660; <c>lax</c>, <c>preserve</c> and <c>strip</c> do the same here (no type annotations exist), and giving both attributes is XTSE1505.
    /// </summary>
    private void CheckSourceValidation(XElement el)
    {
        var type = el.Attribute("type");
        var validation = el.Attribute("validation");
        if (type != null && validation != null) throw Err("XTSE1505", "Both type and validation are specified");
        if (cc.Options.EnableSchemaAwareness && el.Name.LocalName == "source-document")
        {
            // SC9: xsl:source-document validates the document it reads (xsl:stream and xsl:merge-source stay without validation).
            if (type != null) { (cc.TypeAttributeUses ??= []).Add(el); return; }
            if (validation != null && validation.Value.Trim() is not ("strict" or "lax" or "preserve" or "strip")) throw Err("XTSE0020", $"The value '{validation.Value}' is not a valid validation value");
            return;
        }
        if (type != null) throw Err("XTSE1660", "A basic XSLT processor does not support the type attribute");
        if (validation != null && validation.Value.Trim() == "strict")
            throw Err("XTSE1660", $"A basic XSLT processor does not support validation=\"{validation.Value.Trim()}\"");
    }

    [GeneratedRegex(@"(?<![-\w.])current-merge-group\s*\(")]
    private static partial Regex CurrentMergeGroup();

    [GeneratedRegex(@"(?<![-\w.])current-merge-key\s*\(")]
    private static partial Regex CurrentMergeKey();
}
