namespace Xslt.XPath.Parsing;

/// <summary>Static namespace context used by the parser to resolve prefixes.</summary>
public sealed class StaticNamespaces
{
    public const string XPathFunctionsNamespace = "http://www.w3.org/2005/xpath-functions";

    private readonly Dictionary<string, string> _map = new(StringComparer.Ordinal)
    {
        ["xml"] = "http://www.w3.org/XML/1998/namespace",
        ["xs"] = "http://www.w3.org/2001/XMLSchema",
        ["xsi"] = "http://www.w3.org/2001/XMLSchema-instance",
        ["fn"] = XPathFunctionsNamespace,
        ["local"] = "http://www.w3.org/2005/xquery-local-functions",
    };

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

    /// <summary>Independent copy of this namespace context.</summary>
    public StaticNamespaces Clone()
    {
        var c = new StaticNamespaces { DefaultElementNamespace = DefaultElementNamespace, DefaultFunctionNamespace = DefaultFunctionNamespace };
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
