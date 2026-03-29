using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Templates;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Modes;

/// <summary>Mode names in XSLT 3.0 mode: EQNames (<c>Q{uri}local</c>), <c>#unnamed</c>, and <c>#default</c> as the in-scope <c>default-mode</c>.</summary>
internal static class ModeSyntax
{
    /// <summary>Resolves a lexical QName or EQName; prefixes use <paramref name="namespaceOf"/>. An invalid name raises <paramref name="code"/>.</summary>
    public static QName ResolveEQName(string lexical, Func<string, string?> namespaceOf, string code)
    {
        string s = lexical.Trim();
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            string local = close < 0 ? "" : s[(close + 1)..];
            string uri = close < 0 ? "" : s[2..close].Trim();
            if (close < 0 || !XsltNs.IsNCName(local) || uri.Contains('{')) throw new XsltStaticException(code, $"'{lexical}' is not a valid EQName");
            return new QName(uri, local);
        }
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string name = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(name) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XsltStaticException(code, $"'{lexical}' is not a valid QName");
        if (colon < 0) return new QName("", name);
        if (prefix == "xml") return new QName(XsltNs.XmlUri, name, prefix);
        string? ns = namespaceOf(prefix);
        if (string.IsNullOrEmpty(ns)) throw new XsltStaticException("XTSE0280", $"The prefix '{prefix}' in '{lexical}' is not declared");
        return new QName(ns, name, prefix);
    }

    public static QName ResolveEQName(string lexical, Scope scope, string code) =>
        ResolveEQName(lexical, p => scope.Ns.Namespaces.TryGetValue(p, out var u) ? u : null, code);

    /// <summary>The mode that <c>#default</c> stands for at <paramref name="el"/>: the nearest <c>[xsl:]default-mode</c> on the element or an ancestor, else the unnamed mode.</summary>
    public static QName DefaultModeOf(XElement el)
    {
        for (var e = el; e != null; e = e.Parent)
        {
            var attr = e.Attribute(e.Name.Namespace == XsltNs.Xsl ? "default-mode" : XsltNs.Xsl + "default-mode");
            if (attr == null) continue;
            string v = attr.Value.Trim();
            if (v == "#unnamed") return ModeNames.Default;
            var owner = e;
            return ResolveEQName(v, p => owner.GetNamespaceOfPrefix(p)?.NamespaceName, "XTSE0020");
        }
        return ModeNames.Default;
    }

    /// <summary>The value of a boolean attribute (<c>yes</c>, <c>true</c>, <c>1</c>, <c>no</c>, <c>false</c>, <c>0</c>; surrounding space allowed), or null if it is none of them.</summary>
    public static bool? ParseBoolean(string value) => value.Trim() switch
    {
        "yes" or "true" or "1" => true,
        "no" or "false" or "0" => false,
        _ => null,
    };
}
