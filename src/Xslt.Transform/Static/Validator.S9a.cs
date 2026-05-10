using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

// Work package S9a: the streaming-related static rules that do not need a streamability analysis (they are plain syntactic constraints on
// the declarations). The streamability analysis itself (XTSE3430 and friends) is not implemented: the engine runs streamable code in memory.
internal sealed partial class StylesheetValidator
{
    private void CheckS9a(XElement el, ElementSpec spec)
    {
        if (cc.Options.ProcessorVersion != XsltProcessorVersion.Xslt30 || el.Name.Namespace != XsltNs.Xsl) return;
        switch (el.Name.LocalName)
        {
            case "function":
                // XTSE3155: a function with a streamability category other than "unclassified" needs at least one parameter.
                if (el.Attribute("streamability")?.Value.Trim() is { Length: > 0 } cat && cat != "unclassified"
                    && !el.Elements(XsltNs.Xsl + "param").Any())
                    throw Err("XTSE3155", $"A function with streamability=\"{cat}\" must have at least one parameter");
                break;
            case "attribute-set":
                // XTSE0730: every attribute set referenced by a streamable attribute set must be streamable too.
                if (IsYes(el.Attribute("streamable")) && el.Attribute("use-attribute-sets")?.Value is { } used)
                {
                    var root = el.Parent;
                    foreach (var name in used.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var target = ResolveName(el, name);
                        if (target == null || root == null) continue;
                        foreach (var other in root.Elements(XsltNs.Xsl + "attribute-set"))
                            if (other.Attribute("name") is { } n && ResolveName(other, n.Value.Trim()) == target && !IsYes(other.Attribute("streamable")))
                                throw Err("XTSE0730", $"The attribute set '{name}' is used by a streamable attribute set but is not streamable");
                    }
                }
                break;
        }
    }

    private static bool IsYes(XAttribute? a) => a != null && a.Value.Trim() is "yes" or "true" or "1";

    private static XName? ResolveName(XElement context, string lexical)
    {
        if (lexical.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = lexical.IndexOf('}');
            return close < 0 ? null : XName.Get(lexical[(close + 1)..], lexical[2..close]);
        }
        int colon = lexical.IndexOf(':');
        if (colon < 0) return XName.Get(lexical, "");
        var ns = context.GetNamespaceOfPrefix(lexical[..colon]);
        return ns == null ? null : ns + lexical[(colon + 1)..];
    }
}
