using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Packages;

/// <summary>The visibility of a component (XSLT 3.0 section 3.6.3.1).</summary>
internal enum Visibility { Private, Public, Final, Abstract, Hidden, Absent }

/// <summary>The kinds of component that <c>xsl:expose</c> and <c>xsl:accept</c> can select.</summary>
internal enum ComponentKind { Template, Function, AttributeSet, Variable, Mode }

/// <summary>The symbolic identifier of a component: kind, expanded name and, for a stylesheet function, the arity.</summary>
internal readonly record struct ComponentId(ComponentKind Kind, QName Name, int Arity = -1)
{
    public override string ToString() => Kind switch
    {
        ComponentKind.Function => $"function {Name}#{Arity}",
        ComponentKind.Template => $"template {Name}",
        ComponentKind.AttributeSet => $"attribute set {Name}",
        ComponentKind.Variable => $"variable {Name}",
        _ => $"mode {Name}",
    };
}

internal static class VisibilityText
{
    public static Visibility? Parse(string? text) => text?.Trim() switch
    {
        "public" => Visibility.Public,
        "private" => Visibility.Private,
        "final" => Visibility.Final,
        "abstract" => Visibility.Abstract,
        "hidden" => Visibility.Hidden,
        "absent" => Visibility.Absent,
        _ => null,
    };

    public static ComponentKind? ParseKind(string? text) => text?.Trim() switch
    {
        "template" => ComponentKind.Template,
        "function" => ComponentKind.Function,
        "attribute-set" => ComponentKind.AttributeSet,
        "variable" => ComponentKind.Variable,
        "mode" => ComponentKind.Mode,
        _ => null,
    };

    /// <summary>True for public and final: the component may be referenced from a using package.</summary>
    public static bool IsExposed(Visibility v) => v is Visibility.Public or Visibility.Final or Visibility.Abstract;
}

/// <summary>One token of the <c>names</c> attribute of <c>xsl:expose</c> / <c>xsl:accept</c>: a name test or a function reference.</summary>
internal sealed class NameToken
{
    public bool AnyName { get; init; }
    public string? Namespace { get; init; }
    public string? Local { get; init; }
    public int Arity { get; init; } = -1;
    /// <summary>A function name without arity in xsl:expose (erratum E36): XTSE3020, reported after the other checks of the package.</summary>
    public bool MissingArity { get; init; }

    /// <summary>A wildcard of the form <c>*</c>, <c>p:*</c>, <c>*:local</c> or <c>Q{uri}*</c>.</summary>
    public bool IsWildcard => AnyName || Namespace == null || Local == null;
    public bool IsExplicit => !IsWildcard;

    public bool Matches(ComponentId id)
    {
        if (Arity >= 0 && (id.Kind != ComponentKind.Function || id.Arity != Arity)) return false;
        if (AnyName) return true;
        if (Namespace != null && id.Name.Namespace != Namespace) return false;
        if (Local != null && id.Name.Local != Local) return false;
        return true;
    }

    /// <summary>Parses the whitespace-separated tokens; <paramref name="el"/> supplies the in-scope namespaces.</summary>
    public static List<NameToken> ParseList(string names, XElement el, ComponentKind? kind, bool accept)
    {
        var result = new List<NameToken>();
        foreach (var tok in names.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) result.Add(Parse(tok, el, kind, accept));
        return result;
    }

    private static NameToken Parse(string tok, XElement el, ComponentKind? kind, bool accept)
    {
        string noMatch = accept ? "XTSE3030" : "XTSE3020";
        int arity = -1;
        string name = tok;
        int hash = tok.IndexOf('#', tok.LastIndexOf('}') + 1);
        if (hash > 0)
        {
            // A function reference names the arity; for any other component a token with an arity names nothing.
            if (kind != ComponentKind.Function || !int.TryParse(tok[(hash + 1)..], out arity) || arity < 0)
                throw new XsltStaticException(noMatch, $"The token '{tok}' is not allowed in the names attribute");
            name = tok[..hash];
        }
        var token = ParseName(tok, name, el);
        // Erratum E36: the name of a stylesheet function in names must be followed by its arity (xsl:expose; xsl:accept lets the name stand for every arity).
        if (kind == ComponentKind.Function && arity < 0 && token.IsExplicit && !accept)
            return new NameToken { Namespace = token.Namespace, Local = token.Local, MissingArity = true };
        return arity < 0 ? token : new NameToken { AnyName = token.AnyName, Namespace = token.Namespace, Local = token.Local, Arity = arity };
    }

    private static NameToken ParseName(string tok, string name, XElement el)
    {
        int arity = -1;
        if (name == "*") return new NameToken { AnyName = true, Arity = arity };
        if (name.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = name.IndexOf('}');
            if (close < 0) throw new XsltStaticException("XTSE0020", $"The token '{tok}' is not a valid EQName");
            string uri = name[2..close].Trim(), local = name[(close + 1)..];
            if (local == "*") return new NameToken { Namespace = uri, Arity = arity };
            if (!XsltNs.IsNCName(local)) throw new XsltStaticException("XTSE0020", $"The token '{tok}' is not a valid EQName");
            return new NameToken { Namespace = uri, Local = local, Arity = arity };
        }
        int colon = name.IndexOf(':');
        if (colon < 0)
        {
            if (!XsltNs.IsNCName(name)) throw new XsltStaticException("XTSE0020", $"The token '{tok}' is not a valid name");
            return new NameToken { Namespace = "", Local = name, Arity = arity };
        }
        string prefix = name[..colon], lp = name[(colon + 1)..];
        if (prefix == "*")
        {
            if (!XsltNs.IsNCName(lp)) throw new XsltStaticException("XTSE0020", $"The token '{tok}' is not a valid name test");
            return new NameToken { Local = lp, Arity = arity };
        }
        if (!XsltNs.IsNCName(prefix) || (lp != "*" && !XsltNs.IsNCName(lp))) throw new XsltStaticException("XTSE0020", $"The token '{tok}' is not a valid name test");
        string? ns = prefix == "xml" ? XsltNs.XmlUri : el.GetNamespaceOfPrefix(prefix)?.NamespaceName;
        if (string.IsNullOrEmpty(ns)) throw new XsltStaticException("XTSE0020", $"The prefix '{prefix}' in '{tok}' is not declared");
        return lp == "*" ? new NameToken { Namespace = ns, Arity = arity } : new NameToken { Namespace = ns, Local = lp, Arity = arity };
    }
}

/// <summary>An <c>xsl:expose</c> or <c>xsl:accept</c> element: which components it selects and the visibility it gives them.</summary>
internal sealed class VisibilityRule(XElement element, ComponentKind? kind, List<NameToken> tokens, Visibility visibility)
{
    public XElement Element { get; } = element;
    /// <summary>The kind of component the rule selects; null for <c>component="*"</c> (every kind).</summary>
    public ComponentKind? Kind { get; } = kind;
    public IReadOnlyList<NameToken> Tokens { get; } = tokens;
    public Visibility Visibility { get; } = visibility;

    /// <summary>Reads and validates an xsl:expose (<paramref name="accept"/> false) or xsl:accept element.</summary>
    public static VisibilityRule Parse(XElement el, bool accept)
    {
        string local = el.Name.LocalName;
        string componentText = el.Attribute("component")?.Value.Trim() ?? "";
        ComponentKind? kind = componentText == "*" ? null
            : VisibilityText.ParseKind(componentText) ?? throw new XsltStaticException("XTSE0020", $"The component attribute of xsl:{local} must be template, function, attribute-set, variable, mode or *");
        var vis = VisibilityText.Parse(el.Attribute("visibility")?.Value) ?? throw new XsltStaticException("XTSE0020", $"Invalid visibility on xsl:{local}");
        if (vis is Visibility.Hidden or Visibility.Absent && !accept) throw new XsltStaticException("XTSE0020", $"The visibility '{vis}' is not allowed on xsl:expose");
        if (kind == ComponentKind.Mode && vis == Visibility.Abstract) throw new XsltStaticException(accept ? "XTSE3040" : "XTSE3025", "A mode cannot be abstract");
        var tokens = NameToken.ParseList(el.Attribute("names")?.Value ?? "", el, kind, accept);
        // component="*" selects every kind of component: it can only go with wildcards in names.
        if (kind == null && tokens.Any(t => t.IsExplicit)) throw new XsltStaticException(accept ? "XTSE3032" : "XTSE3022", $"xsl:{local} with component=\"*\" must use a wildcard in names");
        return new VisibilityRule(el, kind, tokens, vis);
    }

    /// <summary>The best match: an explicit token beats the declared visibility, which beats a partial wildcard, which beats <c>*</c>.</summary>
    public enum MatchClass { None, All, Partial, Explicit }

    public MatchClass Match(ComponentId id)
    {
        if (Kind != null && id.Kind != Kind) return MatchClass.None;
        var best = MatchClass.None;
        foreach (var t in Tokens)
        {
            if (!t.Matches(id)) continue;
            var c = t.IsExplicit ? MatchClass.Explicit : t.AnyName ? MatchClass.All : MatchClass.Partial;
            if (c > best) best = c;
        }
        return best;
    }
}
