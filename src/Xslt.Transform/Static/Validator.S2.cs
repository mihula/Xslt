using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Modes;

namespace Xslt.Transform.Static;

// Work package S2: its static checks that depend only on the element itself. Called for every XSLT element after the shared checks
// (StylesheetValidator.ExtraChecks); see docs/xslt3-plan.md, decision 4.
internal sealed partial class StylesheetValidator
{
    private static readonly string[] OnNoMatchValues = ["text-only-copy", "shallow-copy", "deep-copy", "shallow-skip", "deep-skip", "fail"];

    /// <summary>The mode tokens that exist only in XSLT 3.0: <c>#unnamed</c> and EQNames.</summary>
    private bool IsS2ModeToken(string t) =>
        cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30
        && (t == "#unnamed" || (t.StartsWith("Q{", StringComparison.Ordinal) && t.IndexOf('}') is var c and > 0 && XsltNs.IsNCName(t[(c + 1)..])));

    private void CheckS2(XElement el, ElementSpec spec)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30) return;
        if (el.Attribute("default-mode") is { } dm && dm.Value.Trim() != "#unnamed")
            ModeSyntax.ResolveEQName(dm.Value, p => el.GetNamespaceOfPrefix(p)?.NamespaceName, "XTSE0020");
        if (el.Name != XsltNs.Xsl + "mode") return;
        foreach (var key in new[] { "streamable", "warning-on-no-match", "warning-on-multiple-match" })
            if (el.Attribute(key) is { } b && ModeSyntax.ParseBoolean(b.Value) == null)
                throw Err("XTSE0020", $"The value '{b.Value}' of the attribute {key} on xsl:mode is not a boolean");
        if (el.Attribute("typed") is { } typed && ModeSyntax.ParseBoolean(typed.Value) == null && typed.Value.Trim() is not ("strict" or "lax" or "unspecified"))
            throw Err("XTSE0020", $"The value '{typed.Value}' of the attribute typed on xsl:mode is not allowed");
        if (el.Attribute("on-no-match") is { } onNoMatch && !OnNoMatchValues.Contains(onNoMatch.Value.Trim()))
            throw Err("XTSE0020", $"The value '{onNoMatch.Value}' of the attribute on-no-match is not allowed");
        if (el.Attribute("on-multiple-match") is { } multiple && multiple.Value.Trim() is not ("use-last" or "fail"))
            throw Err("XTSE0020", $"The value '{multiple.Value}' of the attribute on-multiple-match is not allowed");
        bool unnamed = el.Attribute("name") == null || el.Attribute("name")!.Value.Trim() is "#unnamed" or "#default";
        if (!unnamed) ModeSyntax.ResolveEQName(el.Attribute("name")!.Value, p => el.GetNamespaceOfPrefix(p)?.NamespaceName, "XTSE0020");
        if (el.Attribute("visibility") is { } vis)
        {
            string v = vis.Value.Trim();
            // The unnamed mode is private; a named mode is public, private or final.
            if (!(v == "private" || (!unnamed && v is "public" or "final")))
                throw Err("XTSE0020", $"The value '{vis.Value}' of the attribute visibility is not allowed on this xsl:mode");
        }
    }
}
