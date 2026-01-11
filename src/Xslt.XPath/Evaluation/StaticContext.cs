using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// Static evaluation context: namespace bindings, function library, base URI, default collation and
/// (optionally) the statically known in-scope variable names. Instances are never mutated after construction;
/// the <c>With...</c> methods return modified copies. Do not mutate the exposed <see cref="Namespaces"/> or
/// <see cref="Functions"/> objects. Safe to share between threads.
/// </summary>
public sealed class StaticContext
{
    private static readonly Lazy<StaticContext> DefaultInstance = new(() => new StaticContext(new StaticNamespaces(), FunctionLibrary.Default, null, null));

    /// <summary>Default context: standard prefixes, core functions, no base URI, no static variable check.</summary>
    public static StaticContext Default => DefaultInstance.Value;

    /// <summary>Prefix bindings plus the default element and function namespaces used by the parser.</summary>
    public StaticNamespaces Namespaces { get; }
    /// <summary>The function library expressions are checked and evaluated against.</summary>
    public FunctionLibrary Functions { get; }
    /// <summary>Static base URI, or null when none was set.</summary>
    public string? BaseUri { get; }
    /// <summary>Statically known variable names, or null when unbound variables are not checked at compile time.</summary>
    public IReadOnlySet<QName>? VariableNames { get; }
    /// <summary>Always the Unicode codepoint collation; no other collation is supported yet.</summary>
    public string DefaultCollation => DynamicContext.CodepointCollation;
    /// <summary>Namespace applied to unprefixed element name tests and type names ("" = none).</summary>
    public string DefaultElementNamespace => Namespaces.DefaultElementNamespace;
    /// <summary>Namespace applied to unprefixed function names (the fn: namespace by default).</summary>
    public string DefaultFunctionNamespace => Namespaces.DefaultFunctionNamespace;

    private StaticContext(StaticNamespaces ns, FunctionLibrary fns, string? baseUri, IReadOnlySet<QName>? vars)
    {
        Namespaces = ns; Functions = fns; BaseUri = baseUri; VariableNames = vars;
    }

    public StaticContext WithNamespace(string prefix, string uri) =>
        new(Namespaces.Clone().Add(prefix, uri), Functions, BaseUri, VariableNames);

    public StaticContext WithDefaultElementNamespace(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var ns = Namespaces.Clone(); ns.DefaultElementNamespace = uri;
        return new(ns, Functions, BaseUri, VariableNames);
    }

    public StaticContext WithDefaultFunctionNamespace(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        var ns = Namespaces.Clone(); ns.DefaultFunctionNamespace = uri;
        return new(ns, Functions, BaseUri, VariableNames);
    }

    /// <summary>Replaces the namespace bindings with a private copy of <paramref name="ns"/>.</summary>
    public StaticContext WithNamespaces(StaticNamespaces ns) =>
        new(ns.Clone(), Functions, BaseUri, VariableNames);

    /// <summary>Uses <paramref name="library"/> as is (it must not be modified afterwards).</summary>
    public StaticContext WithFunctions(FunctionLibrary library) =>
        new(Namespaces, library ?? throw new ArgumentNullException(nameof(library)), BaseUri, VariableNames);

    /// <summary>Adds one function to a private copy of the current library.</summary>
    public StaticContext WithFunction(QName name, int minArgs, int maxArgs, XPathFunction fn) =>
        new(Namespaces, Functions.Clone().Register(name, minArgs, maxArgs, fn), BaseUri, VariableNames);

    public StaticContext WithBaseUri(string? baseUri) => new(Namespaces, Functions, baseUri, VariableNames);

    /// <summary>Declares the statically known variables (enables XPST0008 detection at compile time). Replaces earlier declarations.</summary>
    public StaticContext WithVariables(IEnumerable<QName> names) =>
        new(Namespaces, Functions, BaseUri, new HashSet<QName>(names));

    /// <summary>Declares variables in no namespace by local name.</summary>
    public StaticContext WithVariableNames(params string[] localNames) =>
        WithVariables(localNames.Select(n => new QName("", n)));

    /// <summary>Disables compile-time variable checking.</summary>
    public StaticContext WithoutVariableCheck() => new(Namespaces, Functions, BaseUri, null);

    /// <summary>Mutable builder producing an immutable <see cref="StaticContext"/>.</summary>
    public static Builder CreateBuilder() => new();

    public sealed class Builder
    {
        private readonly StaticNamespaces _ns = new();
        private FunctionLibrary _fns = FunctionLibrary.Default;
        private bool _fnsOwned;
        private string? _baseUri;
        private HashSet<QName>? _vars;

        public Builder AddNamespace(string prefix, string uri) { _ns.Add(prefix, uri); return this; }
        public Builder DefaultElementNamespace(string uri) { _ns.DefaultElementNamespace = uri; return this; }
        public Builder DefaultFunctionNamespace(string uri) { _ns.DefaultFunctionNamespace = uri; return this; }
        public Builder BaseUri(string? uri) { _baseUri = uri; return this; }
        public Builder Functions(FunctionLibrary library) { _fns = library; _fnsOwned = false; return this; }
        public Builder AddFunction(QName name, int minArgs, int maxArgs, XPathFunction fn)
        {
            if (!_fnsOwned) { _fns = _fns.Clone(); _fnsOwned = true; }
            _fns.Register(name, minArgs, maxArgs, fn);
            return this;
        }
        public Builder AddVariable(QName name) { (_vars ??= []).Add(name); return this; }
        public Builder AddVariable(string localName) => AddVariable(new QName("", localName));

        public StaticContext Build() =>
            new(_ns.Clone(), _fnsOwned ? _fns.Clone() : _fns, _baseUri, _vars == null ? null : new HashSet<QName>(_vars));
    }
}
