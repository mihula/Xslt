namespace Xslt.XPath.Parsing;

/// <summary>Static namespace context used by the parser to resolve prefixes.</summary>
public sealed class StaticNamespaces
{
    public const string XPathFunctionsNamespace = "http://www.w3.org/2005/xpath-functions";

    private static readonly Dictionary<string, string> Predeclared = new(StringComparer.Ordinal)
    {
        ["xml"] = "http://www.w3.org/XML/1998/namespace",
        ["xs"] = "http://www.w3.org/2001/XMLSchema",
        ["xsi"] = "http://www.w3.org/2001/XMLSchema-instance",
        ["fn"] = XPathFunctionsNamespace,
        ["local"] = "http://www.w3.org/2005/xquery-local-functions",
    };

    private readonly Dictionary<string, string> _map = new(Predeclared, StringComparer.Ordinal);

    /// <summary>Namespace for unprefixed element name tests (and type names). "" = none.</summary>
    public string DefaultElementNamespace { get; set; } = "";

    /// <summary>Namespace for unprefixed function names.</summary>
    public string DefaultFunctionNamespace { get; set; } = XPathFunctionsNamespace;

    /// <summary>Binds (or rebinds) a prefix.</summary>
    public StaticNamespaces Add(string prefix, string uri)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(uri);
        _map[prefix] = uri;
        return this;
    }

    /// <summary>Removes the binding of <paramref name="prefix"/> (XQuery <c>declare namespace p = ""</c>); no effect when it is not bound.</summary>
    public StaticNamespaces Remove(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        _map.Remove(prefix);
        return this;
    }

    /// <summary>
    /// Removes the predeclared binding of <paramref name="prefix"/> (xs, xsi, fn, local; <c>xml</c> can never be removed) unless it has been
    /// rebound to another namespace in the meantime (call it before adding the host's own declarations). Used by hosts such as XSLT where only the namespaces declared in the stylesheet
    /// are in scope, so that e.g. <c>fn:foo()</c> without a declaration for <c>fn</c> is XPST0081.
    /// </summary>
    public StaticNamespaces RemovePredeclared(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (prefix != "xml" && Predeclared.TryGetValue(prefix, out var uri) && _map.TryGetValue(prefix, out var cur) && cur == uri)
            _map.Remove(prefix);
        return this;
    }

    /// <summary>Independent copy of this namespace context.</summary>
    public StaticNamespaces Clone()
    {
        var c = new StaticNamespaces { DefaultElementNamespace = DefaultElementNamespace, DefaultFunctionNamespace = DefaultFunctionNamespace };
        c._map.Clear();
        foreach (var kv in _map) c._map[kv.Key] = kv.Value;
        return c;
    }

    public bool TryResolve(string prefix, out string uri)
    {
        if (_map.TryGetValue(prefix, out var u)) { uri = u; return true; }
        uri = "";
        return false;
    }
}
