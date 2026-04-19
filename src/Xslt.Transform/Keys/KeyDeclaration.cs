using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Patterns;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Keys;

/// <summary>One <c>xsl:key</c> declaration: the nodes it matches, how their key values are computed, and its collation.</summary>
internal sealed class KeyDefinition(QName name, Pattern[] match, XPathExpression? use, SequenceConstructor? body, XPathCollation collation, int precedence, bool composite = false, bool matchesNamespaces = false)
{
    public QName Name { get; } = name;
    public Pattern[] Match { get; } = match;
    public XPathExpression? Use { get; } = use;
    public SequenceConstructor? Body { get; } = body;
    public XPathCollation Collation { get; } = collation;
    public int Precedence { get; } = precedence;
    /// <summary>XSLT 3.0 composite="yes": the whole use sequence is one key value.</summary>
    public bool Composite { get; } = composite;
    /// <summary>The match pattern can select namespace nodes (the key index then has to visit them).</summary>
    public bool MatchesNamespaces { get; } = matchesNamespaces;

    /// <summary>XSLT 2.0 <c>xsl:key</c> declaration handler.</summary>
    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        string matchText = CompileContext.RequiredAttr(el, "match");
        var match = Pattern.Compile(cc, matchText, scope, el);
        var use = cc.OptionalXPath(el, "use", scope);
        bool hasContent = el.Nodes().Any();
        var body = hasContent ? cc.Body(el, scope) : null;   // compiled first: an element that is not an instruction is XTSE0010
        if (use != null && hasContent) throw new XsltStaticException("XTSE1205", "xsl:key has both a use attribute and content");
        if (use == null && !hasContent) throw new XsltStaticException("XTSE1205", "xsl:key requires a use attribute or content");
        bool composite = CompileContext.YesNo(el, "composite", false);

        XPathCollation collation;
        string? collationAttr = CompileContext.Attr(el, "collation");
        if (collationAttr != null)
            collation = Collations.TryResolve(collationAttr, scope.Ns.BaseUri) ?? throw new XsltStaticException("XTSE1210", $"The collation '{collationAttr}' is not supported");
        else collation = CollationScope.DefaultFor(el, scope);

        cc.Keys.Add(new KeyDefinition(name, match, use, body, collation, d.Precedence, composite, matchText.Contains("namespace-node", StringComparison.Ordinal) || matchText.Contains("namespace::", StringComparison.Ordinal)));
    }
}

/// <summary>All declarations of one key name; they must agree on the collation (XTSE1220).</summary>
internal sealed class KeySet(QName name, KeyDefinition[] definitions)
{
    public QName Name { get; } = name;
    public KeyDefinition[] Definitions { get; } = definitions;
    public XPathCollation Collation { get; } = definitions[0].Collation;
    public bool Composite { get; } = definitions[0].Composite;
    public bool MatchesNamespaces { get; } = definitions.Any(d => d.MatchesNamespaces);

    public static Dictionary<QName, KeySet> Build(IEnumerable<KeyDefinition> all)
    {
        var result = new Dictionary<QName, KeySet>();
        foreach (var g in all.GroupBy(k => k.Name))
        {
            var defs = g.ToArray();
            if (defs.Any(d => d.Collation.Uri != defs[0].Collation.Uri))
                throw new XsltStaticException("XTSE1220", $"The declarations of key '{g.Key}' use different collations");
            if (defs.Any(d => d.Composite != defs[0].Composite))
                throw new XsltStaticException("XTSE1222", $"The declarations of key '{g.Key}' differ in their composite attribute");
            result[g.Key] = new KeySet(g.Key, defs);
        }
        return result;
    }
}
