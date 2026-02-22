using System.Xml;
using System.Xml.Linq;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Compilation;

internal static class XsltNs
{
    public const string Uri = "http://www.w3.org/1999/XSL/Transform";
    public static readonly XNamespace Xsl = Uri;
    public static readonly XName XmlBase = XNamespace.Xml + "base";
    public static readonly XName XmlSpace = XNamespace.Xml + "space";
    public static readonly XName XmlId = XNamespace.Xml + "id";
    public const string XmlUri = "http://www.w3.org/XML/1998/namespace";

    /// <summary>True if <paramref name="s"/> is a valid NCName (an XML name without a colon).</summary>
    public static bool IsNCName(string s)
    {
        if (s.Length == 0) return false;
        try { XmlConvert.VerifyNCName(s); return true; }
        catch (XmlException) { return false; }
    }
}

/// <summary>Namespace-related static information that changes only on some elements: shared between scopes that differ only in variables.</summary>
internal sealed class NsInfo
{
    /// <summary>In-scope namespace bindings by prefix ("" is the default namespace).</summary>
    public Dictionary<string, string> Namespaces { get; init; } = [];
    public string XPathDefaultNamespace { get; init; } = "";
    /// <summary>Namespace URIs that literal result elements must not copy (exclude-result-prefixes); the XSLT namespace is always excluded.</summary>
    public HashSet<string> ExcludedUris { get; init; } = [XsltNs.Uri];
    public string BaseUri { get; init; } = "";
    /// <summary>The in-scope default-collation attribute value (a list of URIs); empty when none (WP-B3: selects the collation-aware function library).</summary>
    public string DefaultCollation { get; init; } = "";
}

internal sealed record VarChain(QName Name, VarChain? Next);

/// <summary>
/// Compile-time scope of one stylesheet element: namespaces, xpath-default-namespace, excluded prefixes, base URI and the
/// local variables visible to following siblings. Immutable; <see cref="Enter"/> and <see cref="WithVariable"/> derive new scopes.
/// </summary>
internal sealed class Scope
{
    private readonly CompileContext _cc;
    private StaticContext? _static;

    public CompileContext Cc => _cc;
    public NsInfo Ns { get; }
    public VarChain? Vars { get; }

    public Scope(CompileContext cc, NsInfo ns, VarChain? vars) { _cc = cc; Ns = ns; Vars = vars; }

    public static Scope Initial(CompileContext cc) => new(cc, new NsInfo(), null);

    public Scope WithVariable(QName name) => new(_cc, Ns, new VarChain(name, Vars));

    /// <summary>The scope inside <paramref name="el"/> (same instance when the element changes nothing).</summary>
    public Scope Enter(XElement el)
    {
        bool isXsl = el.Name.Namespace == XsltNs.Xsl;
        XName xpd = isXsl ? "xpath-default-namespace" : XsltNs.Xsl + "xpath-default-namespace";
        XName erp = isXsl ? "exclude-result-prefixes" : XsltNs.Xsl + "exclude-result-prefixes";
        bool hasNsDecl = false;
        foreach (var a in el.Attributes()) if (a.IsNamespaceDeclaration) { hasNsDecl = true; break; }
        var xpdAttr = el.Attribute(xpd);
        // extension-element-prefixes excludes the namespaces from the result exactly like exclude-result-prefixes.
        var erpAttr = el.Attribute(erp);
        var eepAttr = el.Attribute(isXsl ? "extension-element-prefixes" : XsltNs.Xsl + "extension-element-prefixes");
        var baseAttr = el.Attribute(XsltNs.XmlBase);
        var dcAttr = el.Attribute(isXsl ? "default-collation" : XsltNs.Xsl + "default-collation");
        if (!hasNsDecl && xpdAttr == null && erpAttr == null && eepAttr == null && baseAttr == null && dcAttr == null) return this;

        var ns = hasNsDecl ? new Dictionary<string, string>(Ns.Namespaces) : Ns.Namespaces;
        if (hasNsDecl)
        {
            foreach (var a in el.Attributes())
            {
                if (!a.IsNamespaceDeclaration) continue;
                string prefix = a.Name.Namespace == XNamespace.Xmlns ? a.Name.LocalName : "";
                ns[prefix] = a.Value;
            }
        }
        var excluded = Ns.ExcludedUris;
        foreach (var list in new[] { erpAttr, eepAttr })
        {
            if (list == null) continue;
            if (ReferenceEquals(excluded, Ns.ExcludedUris)) excluded = new HashSet<string>(excluded);
            foreach (var tok in list.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (tok == "#all") foreach (var all in ns.Values) excluded.Add(all);
                else if (tok == "#default") { if (ns.TryGetValue("", out var d)) excluded.Add(d); }
                else if (ns.TryGetValue(tok, out var uri)) excluded.Add(uri);
                else throw new XsltStaticException("XTSE0808", $"{list.Name.LocalName} names the undeclared prefix '{tok}'");
            }
        }
        string baseUri = Ns.BaseUri;
        if (baseAttr != null)
        {
            baseUri = Uri.TryCreate(baseUri, UriKind.Absolute, out var b) && Uri.TryCreate(b, baseAttr.Value, out var r)
                ? r.AbsoluteUri
                : baseAttr.Value;
        }
        return new Scope(_cc, new NsInfo
        {
            Namespaces = ns,
            XPathDefaultNamespace = xpdAttr?.Value.Trim() ?? Ns.XPathDefaultNamespace,
            ExcludedUris = excluded,
            BaseUri = baseUri,
            DefaultCollation = dcAttr?.Value.Trim() ?? Ns.DefaultCollation,
        }, Vars);
    }

    /// <summary>The XPath static context for expressions in this scope (built once per scope).</summary>
    public StaticContext Static => _static ??= BuildStatic();

    private StaticContext BuildStatic()
    {
        var b = StaticContext.CreateBuilder().Functions(_cc.Functions);
        b.BaseUri(Ns.BaseUri.Length > 0 ? Ns.BaseUri : null);
        if (Ns.DefaultCollation.Length > 0)
        {
            if (Collations.TryResolveList(Ns.DefaultCollation, Ns.BaseUri) == null)
                throw new XsltStaticException("XTSE0125", $"None of the collations in default-collation=\"{Ns.DefaultCollation}\" is supported");
            b.DefaultCollation(Ns.DefaultCollation);
        }
        foreach (var (prefix, uri) in Ns.Namespaces)
            if (prefix.Length > 0) b.AddNamespace(prefix, uri);
        b.DefaultElementNamespace(Ns.XPathDefaultNamespace);
        // Always declare at least the reserved variable so that undeclared $variables are static errors (XPST0008).
        b.AddVariable(Runtime.CurrentHolder.VariableName);
        foreach (var g in _cc.GlobalVariableNames) b.AddVariable(g);
        for (var v = Vars; v != null; v = v.Next) b.AddVariable(v.Name);
        return b.Build();
    }

    /// <summary>Resolves a lexical QName using the in-scope namespaces. Unprefixed names use the default namespace only when <paramref name="useDefaultNamespace"/> is true.</summary>
    public QName ResolveQName(string lexical, bool useDefaultNamespace, XElement el, string errorCode = "XTSE0020")
    {
        string s = lexical.Trim();
        int colon = s.IndexOf(':');
        string prefix = colon < 0 ? "" : s[..colon];
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!XsltNs.IsNCName(local) || (colon >= 0 && !XsltNs.IsNCName(prefix)))
            throw new XsltStaticException(errorCode, $"'{lexical}' is not a valid QName");
        if (colon < 0)
        {
            string ns = useDefaultNamespace && Ns.Namespaces.TryGetValue("", out var d) ? d : "";
            return new QName(ns, local);
        }
        if (prefix == "xml") return new QName(XsltNs.XmlUri, local, prefix);
        if (!Ns.Namespaces.TryGetValue(prefix, out var uri) || uri.Length == 0)
            throw new XsltStaticException("XTSE0280", $"The prefix '{prefix}' in '{lexical}' is not declared");
        return new QName(uri, local, prefix);
    }
}
