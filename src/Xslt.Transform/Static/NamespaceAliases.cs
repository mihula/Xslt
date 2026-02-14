using Xslt.Transform.Compilation;

namespace Xslt.Transform.Static;

/// <summary>
/// The <c>xsl:namespace-alias</c> declarations of a stylesheet (XSLT 2.0 section 11.1.4): a literal namespace URI used in literal
/// result elements is replaced by a target namespace URI (and its prefix) in the result tree. The highest import precedence wins;
/// a conflict at the same precedence is XTSE0810.
/// </summary>
internal sealed class NamespaceAliasTable
{
    private readonly record struct Declared(string Literal, string Target, string TargetPrefix, int Precedence);

    private readonly List<Declared> _declared = [];
    private Dictionary<string, (string Uri, string Prefix)> _resolved = [];
    private HashSet<(string Prefix, string Uri)> _targetBindings = [];
    private HashSet<string> _targetUris = [];

    public bool IsEmpty => _resolved.Count == 0;

    /// <summary>Handler of the xsl:namespace-alias declaration.</summary>
    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var (literal, _) = ResolvePrefix(el, scope, CompileContext.RequiredAttr(el, "stylesheet-prefix"));
        var (target, targetPrefix) = ResolvePrefix(el, scope, CompileContext.RequiredAttr(el, "result-prefix"));
        cc.Aliases._declared.Add(new Declared(literal, target, targetPrefix, d.Precedence));
    }

    private static (string Uri, string Prefix) ResolvePrefix(System.Xml.Linq.XElement el, Scope scope, string value)
    {
        string p = value.Trim();
        if (p == "#default") return (scope.Ns.Namespaces.TryGetValue("", out var d) ? d : "", "");
        if (p == "xml") return (XsltNs.XmlUri, p);
        if (!scope.Ns.Namespaces.TryGetValue(p, out var uri) || uri.Length == 0)
            throw new XsltStaticException("XTSE0812", $"The prefix '{p}' of xsl:namespace-alias has no in-scope binding");
        return (uri, p);
    }

    /// <summary>Picks the winning declaration for every literal URI once all declarations are known (XTSE0810).</summary>
    public void Resolve()
    {
        var resolved = new Dictionary<string, (string, string)>();
        foreach (var group in _declared.GroupBy(x => x.Literal))
        {
            int best = group.Max(x => x.Precedence);
            var winners = group.Where(x => x.Precedence == best).ToList();
            if (winners.Select(w => w.Target).Distinct().Count() > 1)
                throw new XsltStaticException("XTSE0810", $"The namespace '{group.Key}' is an alias for several target namespaces");
            resolved[group.Key] = (winners[0].Target, winners[0].TargetPrefix);
        }
        _resolved = resolved;
        _targetUris = new HashSet<string>(resolved.Values.Select(v => v.Item1));
        _targetBindings = new HashSet<(string, string)>(resolved.Values.Select(v => (v.Item2, v.Item1)));
    }

    /// <summary>True (with the target) if <paramref name="literalUri"/> is aliased.</summary>
    public bool TryMap(string literalUri, out (string Uri, string Prefix) target) => _resolved.TryGetValue(literalUri, out target);

    /// <summary>
    /// Decides whether the namespace node (<paramref name="prefix"/>, <paramref name="uri"/>) of a literal result element is copied.
    /// A literal namespace URI is not copied; the binding of a result-prefix to its target URI is copied even if the URI is excluded.
    /// (A URI that is both literal and target is copied only through the result-prefix binding: that is what the test suite expects
    /// for chains of aliases.)
    /// </summary>
    public bool? Decide(string prefix, string uri)
    {
        if (_targetBindings.Contains((prefix, uri))) return true;
        if (_resolved.ContainsKey(uri)) return false;
        if (_targetUris.Contains(uri)) return true;
        return null; // not affected by aliasing: the normal exclusion rules apply
    }
}
