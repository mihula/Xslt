using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

using Xslt.XPath.Evaluation;
using Xslt.XPath;
namespace Xslt;

/// <summary>
/// Static evaluation context: namespace bindings, function library, base URI, default collation and
/// (optionally) the statically known in-scope variable names. Instances are never mutated after construction;
/// the <c>With...</c> methods return modified copies. Do not mutate the exposed <see cref="Namespaces"/> or
/// <see cref="Functions"/> objects. Safe to share between threads.
/// </summary>
public sealed class StaticContext
{
    private static readonly Lazy<StaticContext> DefaultInstance = new(() => new StaticContext(new StaticNamespaces(), FunctionLibrary.Default));

    /// <summary>Default context: standard prefixes, core functions, no base URI, no static variable check, codepoint default collation.</summary>
    public static StaticContext Default => DefaultInstance.Value;

    /// <summary>Prefix bindings plus the default element and function namespaces used by the parser.</summary>
    public StaticNamespaces Namespaces { get; private set; }
    /// <summary>The function library expressions are checked and evaluated against.</summary>
    internal FunctionLibrary Functions { get; private set; }
    /// <summary>Static base URI, or null when none was set.</summary>
    public string? BaseUri { get; private set; }
    /// <summary>Statically known variable names, or null when unbound variables are not checked at compile time.</summary>
    public IReadOnlySet<QName>? VariableNames { get; private set; }
    /// <summary>The collations known to this context (collation URIs of function arguments are resolved here).</summary>
    public CollationRegistry Collations { get; private set; } = CollationRegistry.Default;
    /// <summary>The default collation used by string comparison operators and by the collation-taking functions when no collation argument is given.</summary>
    public XPathCollation DefaultCollationInstance { get; private set; } = CodepointCollation.Instance;
    /// <summary>URI of the default collation (the codepoint collation unless one was set with <c>WithDefaultCollation</c> / the builder).</summary>
    public string DefaultCollation => DefaultCollationInstance.Uri;
    /// <summary>The default collation, or null when it is the codepoint collation (the fast path of the operators and functions).</summary>
    internal XPathCollation? NonCodepointDefaultCollation => DefaultCollationInstance is CodepointCollation ? null : DefaultCollationInstance;
    /// <summary>Namespace applied to unprefixed element name tests and type names ("" = none).</summary>
    public string DefaultElementNamespace => Namespaces.DefaultElementNamespace;
    /// <summary>Namespace applied to unprefixed function names (the fn: namespace by default).</summary>
    public string DefaultFunctionNamespace => Namespaces.DefaultFunctionNamespace;
    /// <summary>
    /// XPath 1.0 compatibility mode (XPath 2.0 section 3.x, "backwards compatible behavior"; used by XSLT for <c>version</c> below 2.0).
    /// It is part of the compiled expression: first-item reduction and string/number conversion of function arguments,
    /// XPath 1.0 general comparison rules and fn:number conversion of arithmetic and unary operands.
    /// </summary>
    public bool XPath10Compatibility { get; private set; }
    /// <summary>
    /// XSD 1.1 value and regular expression rules (<c>+INF</c> as xs:double, a hyphen anywhere in a regex character class) at XPath 3.1; the default is
    /// XSD 1.0, which is what a stylesheet processor reports. A host that implements XSD 1.1 (the QT3 runner) turns it on.
    /// </summary>
    public bool Xsd11 { get; private set; }
    /// <summary>
    /// XPath 2.0 rule for the constructor function <c>xs:QName(x)</c>: it is the same as <c>x cast as xs:QName?</c>, so a string
    /// operand must be a literal (XPTY0004 otherwise). XPath 3.0 (the default) accepts any string, resolving the prefix in the static namespaces.
    /// </summary>
    public bool StrictQNameConstructor { get; private set; }
    /// <summary>Maximum nesting depth of an expression; a deeper expression is rejected with XSEC0002 instead of exhausting the stack. Default 500.</summary>
    public int MaxExpressionDepth { get; private set; } = ParserCore.DefaultMaxDepth;
    /// <summary>
    /// The in-scope schema components (types and global element/attribute declarations). Never null: the default is
    /// <see cref="BuiltInSchemaContext.Instance"/> (untyped processing, built-in types only), which keeps the untyped fast paths.
    /// </summary>
    internal ISchemaContext Schema { get; private set; } = BuiltInSchemaContext.Instance;

    /// <summary>XQuery prolog settings of the module (boundary-space, ordering, empty order, construction, copy-namespaces); the defaults at every other level.</summary>
    internal XQueryStaticSettings XQuery { get; private set; } = XQueryStaticSettings.Default;

    /// <summary>
    /// The XPath language level (default <see cref="XPathLanguageVersion.XPath20"/>). It is part of the compiled expression: the parser and the
    /// static checker read <see cref="Features"/>, so a 2.0 expression rejects every 3.x construct (XPST0003, unknown functions XPST0017).
    /// </summary>
    public XPathLanguageVersion LanguageVersion { get; private set; } = XPathLanguageVersion.XPath20;
    /// <summary>The syntax and semantics switches of <see cref="LanguageVersion"/> (see <see cref="LanguageFeatureTable"/>).</summary>
    internal LanguageFeatures Features => LanguageFeatureTable.For(LanguageVersion);

    private IReadOnlyList<ExtensionFunctionSet>? _extensionSets;

    /// <summary>The host extension function sets registered with <see cref="WithExtensionFunctions"/> / the builder (empty when none).</summary>
    public IReadOnlyList<ExtensionFunctionSet> ExtensionFunctions => _extensionSets ?? [];

    private StaticContext(StaticNamespaces ns, FunctionLibrary fns) { Namespaces = ns; Functions = fns; }

    private StaticContext With(Action<StaticContext> change)
    {
        var c = (StaticContext)MemberwiseClone();
        change(c);
        return c;
    }

    /// <summary>Returns a copy with the prefix bound to the namespace URI; this instance is not changed.</summary>
    /// <param name="prefix">The namespace prefix.</param>
    /// <param name="uri">The namespace URI.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> or <paramref name="uri"/> is <c>null</c>.</exception>
    public StaticContext WithNamespace(string prefix, string uri) => With(c => c.Namespaces = Namespaces.Clone().Add(prefix, uri));

    /// <summary>Returns a copy with the default element and type namespace set; this instance is not changed.</summary>
    /// <param name="uri">The namespace URI; the empty string means no namespace.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <c>null</c>.</exception>
    public StaticContext WithDefaultElementNamespace(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return With(c => { c.Namespaces = Namespaces.Clone(); c.Namespaces.DefaultElementNamespace = uri; });
    }

    /// <summary>Returns a copy with the default function namespace set; this instance is not changed.</summary>
    /// <param name="uri">The namespace URI of unprefixed function names.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uri"/> is <c>null</c>.</exception>
    public StaticContext WithDefaultFunctionNamespace(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        return With(c => { c.Namespaces = Namespaces.Clone(); c.Namespaces.DefaultFunctionNamespace = uri; });
    }

    /// <summary>Returns a copy without the predeclared binding of <paramref name="prefix"/> (see <see cref="StaticNamespaces.RemovePredeclared"/>).</summary>
    /// <param name="prefix">The predeclared prefix to drop (<c>xs</c>, <c>xsi</c>, <c>fn</c> or <c>local</c>).</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <c>null</c>.</exception>
    public StaticContext WithoutPredeclaredPrefix(string prefix) => With(c => c.Namespaces = Namespaces.Clone().RemovePredeclared(prefix));

    /// <summary>Replaces the namespace bindings with a private copy of <paramref name="ns"/>.</summary>
    /// <param name="ns">The namespace bindings to copy.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithNamespaces(StaticNamespaces ns) => With(c => c.Namespaces = ns.Clone());

    /// <summary>Uses <paramref name="library"/> as is (it must not be modified afterwards).</summary>
    internal StaticContext WithFunctions(FunctionLibrary library)
    {
        ArgumentNullException.ThrowIfNull(library);
        return With(c => { c.Functions = library; c._extensionSets = null; });
    }

    /// <summary>Adds the functions of a host extension function set (with their signatures) to a private copy of the current library.</summary>
    /// <param name="set">The extension function set; it is kept in <see cref="ExtensionFunctions"/>.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="set"/> is <c>null</c>.</exception>
    public StaticContext WithExtensionFunctions(ExtensionFunctionSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        return With(c =>
        {
            var lib = Functions.Clone();
            set.RegisterInto(lib);
            c.Functions = lib;
            c._extensionSets = [.. ExtensionFunctions, set];
        });
    }

    /// <summary>Adds one function to a private copy of the current library.</summary>
    internal StaticContext WithFunction(QName name, int minArgs, int maxArgs, XPathFunction fn) =>
        With(c => c.Functions = Functions.Clone().Register(name, minArgs, maxArgs, fn));

    /// <summary>
    /// Returns a copy compiled at another language level. A standard function library (or a clone of one carrying host functions, such as
    /// the XSLT library) follows the version; a library installed with <see cref="WithFunctions"/> from scratch is left as is.
    /// </summary>
    /// <param name="version">The language level.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a defined <see cref="XPathLanguageVersion"/>.</exception>
    public StaticContext WithLanguageVersion(XPathLanguageVersion version)
    {
        LanguageFeatureTable.For(version); // validates
        return With(c =>
        {
            c.LanguageVersion = version;
            c.Functions = Functions.WithVersion(version);
            // A library rebuilt for another version replays the host functions but not their signatures.
            if (_extensionSets != null && !ReferenceEquals(c.Functions, Functions)) foreach (var set in _extensionSets) set.RegisterSignaturesInto(c.Functions);
        });
    }

    /// <summary>Returns a copy with XPath 1.0 compatibility mode switched on (default) or off.</summary>
    /// <param name="enabled"><c>true</c> to switch the mode on.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithXPath10Compatibility(bool enabled = true) => With(c => c.XPath10Compatibility = enabled);

    /// <summary>A copy with the XSD 1.1 rules switched on or off (see <see cref="Xsd11"/>).</summary>
    /// <param name="enabled"><c>true</c> to switch the XSD 1.1 rules on.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithXsd11(bool enabled = true) => With(c => c.Xsd11 = enabled);

    /// <summary>A copy with the given schema context in scope (null restores the built-in one); see <see cref="Schema"/>.</summary>
    internal StaticContext WithSchema(ISchemaContext? schema) => With(c => c.Schema = schema ?? BuiltInSchemaContext.Instance);

    /// <summary>Returns a copy with the XPath 2.0 rule for <c>xs:QName()</c> switched on (default) or off (see <see cref="StrictQNameConstructor"/>).</summary>
    /// <param name="enabled"><c>true</c> to apply the rule.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithStrictQNameConstructor(bool enabled = true) => With(c => c.StrictQNameConstructor = enabled);

    /// <summary>Returns a copy with the given expression nesting limit (see <see cref="MaxExpressionDepth"/>).</summary>
    /// <param name="depth">The maximum expression nesting depth.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithMaxExpressionDepth(int depth) => With(c => c.MaxExpressionDepth = depth);

    /// <summary>Returns a copy with the XQuery prolog settings <paramref name="settings"/>.</summary>
    internal StaticContext WithXQuerySettings(XQueryStaticSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return With(c => c.XQuery = settings);
    }

    /// <summary>Returns a copy with the static base URI set; this instance is not changed.</summary>
    /// <param name="baseUri">The static base URI, or <c>null</c> for none.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithBaseUri(string? baseUri) => With(c => c.BaseUri = baseUri);

    /// <summary>As <see cref="WithBaseUri(string?)"/> with a <see cref="Uri"/> (<see cref="Uri.AbsoluteUri"/> for an absolute one, else <see cref="Uri.OriginalString"/>).</summary>
    /// <param name="baseUri">The static base URI.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="baseUri"/> is <c>null</c>.</exception>
    public StaticContext WithBaseUri(Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        return WithBaseUri(baseUri.IsAbsoluteUri ? baseUri.AbsoluteUri : baseUri.OriginalString);
    }

    /// <summary>XQuery construction settings (copy-namespaces and construction mode of the prolog); the defaults are preserve, inherit, strip.</summary>
    internal Xslt.XPath.Xdm.Nodes.ConstructionOptions Construction { get; private set; } = Xslt.XPath.Xdm.Nodes.ConstructionOptions.Default;

    /// <summary>A copy with other XQuery construction settings (the prolog processor of the XQuery module sets them).</summary>
    internal StaticContext WithConstruction(Xslt.XPath.Xdm.Nodes.ConstructionOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return With(c => c.Construction = options);
    }

    /// <summary>Declares the statically known variables (enables XPST0008 detection at compile time). Replaces earlier declarations.</summary>
    /// <param name="names">The expanded names of the variables.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="names"/> is <c>null</c>.</exception>
    public StaticContext WithVariables(IEnumerable<QName> names) => With(c => c.VariableNames = new HashSet<QName>(names));

    /// <summary>Declares variables in no namespace by local name.</summary>
    /// <param name="localNames">The local names of the variables.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    public StaticContext WithVariableNames(params string[] localNames) =>
        WithVariables(localNames.Select(n => new QName("", n)));

    /// <summary>Disables compile-time variable checking.</summary>
    public StaticContext WithoutVariableCheck() => With(c => c.VariableNames = null);

    /// <summary>
    /// Returns a copy whose default collation is the first supported URI of <paramref name="uriOrList"/> (a whitespace-separated list is
    /// allowed, as for the XSLT <c>default-collation</c> attribute; relative URIs resolve against the static base URI).
    /// Throws <see cref="ArgumentException"/> when none of them is known to <see cref="Collations"/>.
    /// </summary>
    /// <param name="uriOrList">A collation URI, or a whitespace-separated list of candidate URIs.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="uriOrList"/> is <c>null</c>.</exception>
    /// <exception cref="ArgumentException">None of the URIs is a known collation.</exception>
    public StaticContext WithDefaultCollation(string uriOrList)
    {
        ArgumentNullException.ThrowIfNull(uriOrList);
        var k = Collations.TryResolveList(uriOrList, BaseUri) ?? throw new ArgumentException($"No supported collation in \"{uriOrList}\"", nameof(uriOrList));
        return With(c => c.DefaultCollationInstance = k);
    }

    /// <summary>Returns a copy using <paramref name="collation"/> as the default collation.</summary>
    /// <param name="collation">The collation.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="collation"/> is <c>null</c>.</exception>
    public StaticContext WithDefaultCollation(XPathCollation collation)
    {
        ArgumentNullException.ThrowIfNull(collation);
        return With(c => c.DefaultCollationInstance = collation);
    }

    /// <summary>Returns a copy using <paramref name="registry"/> to resolve collation URIs (the default collation is re-resolved only if set again).</summary>
    /// <param name="registry">The collation registry.</param>
    /// <returns>A copy with the change; this instance is not changed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <c>null</c>.</exception>
    public StaticContext WithCollations(CollationRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return With(c => c.Collations = registry);
    }

    /// <summary>Mutable builder producing an immutable <see cref="StaticContext"/>.</summary>
    public static Builder CreateBuilder() => new();

    /// <summary>Fluent builder of a <see cref="StaticContext"/>.</summary>
    public sealed class Builder
    {
        private readonly StaticNamespaces _ns = new();
        private FunctionLibrary _fns = FunctionLibrary.Default;
        private bool _fnsOwned;
        private string? _baseUri;
        private bool _xp10;
        private XPathLanguageVersion _version = XPathLanguageVersion.XPath20;
        private bool _strictQName;
        private int _maxDepth = ParserCore.DefaultMaxDepth;
        private HashSet<QName>? _vars;
        private CollationRegistry _collations = CollationRegistry.Default;
        private string? _defaultCollationList;
        private XPathCollation? _defaultCollation;

        /// <summary>Binds a prefix to a namespace URI.</summary>
        /// <param name="prefix">The namespace prefix.</param>
        /// <param name="uri">The namespace URI.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="prefix"/> or <paramref name="uri"/> is <c>null</c>.</exception>
        public Builder AddNamespace(string prefix, string uri) { _ns.Add(prefix, uri); return this; }
        /// <summary>
        /// Drops the predeclared binding of a prefix (xs, xsi, fn, local) unless it has been rebound, so that only declared prefixes resolve.
        /// The XSLT compiler calls <c>WithoutPredeclaredPrefix("fn")</c> before adding the stylesheet's in-scope namespaces
        /// (unprefixed function names still use the default function namespace).
        /// </summary>
        /// <param name="prefix">The predeclared prefix to drop.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <c>null</c>.</exception>
        public Builder WithoutPredeclaredPrefix(string prefix) { _ns.RemovePredeclared(prefix); return this; }
        /// <summary>Sets the default element and type namespace.</summary>
        /// <param name="uri">The namespace URI; the empty string means no namespace.</param>
        /// <returns>This builder.</returns>
        public Builder DefaultElementNamespace(string uri) { _ns.DefaultElementNamespace = uri; return this; }
        /// <summary>Sets the default function namespace.</summary>
        /// <param name="uri">The namespace URI of unprefixed function names.</param>
        /// <returns>This builder.</returns>
        public Builder DefaultFunctionNamespace(string uri) { _ns.DefaultFunctionNamespace = uri; return this; }
        /// <summary>Sets the static base URI.</summary>
        /// <param name="uri">The static base URI, or <c>null</c> for none.</param>
        /// <returns>This builder.</returns>
        public Builder BaseUri(string? uri) { _baseUri = uri; return this; }
        /// <summary>Sets XPath 1.0 compatibility mode (see <see cref="StaticContext.XPath10Compatibility"/>).</summary>
        /// <param name="enabled"><c>true</c> to switch the mode on.</param>
        /// <returns>This builder.</returns>
        public Builder XPath10Compatibility(bool enabled = true) { _xp10 = enabled; return this; }

        /// <summary>Sets the XSD 1.1 rules (see <see cref="StaticContext.Xsd11"/>).</summary>
        /// <param name="enabled"><c>true</c> to switch the XSD 1.1 rules on.</param>
        /// <returns>This builder.</returns>
        public Builder Xsd11(bool enabled = true) { _xsd11 = enabled; return this; }
        private bool _xsd11;
        /// <summary>Sets the XPath 2.0 rule for <c>xs:QName()</c> (see <see cref="StaticContext.StrictQNameConstructor"/>).</summary>
        /// <summary>Sets the XPath language level (see <see cref="StaticContext.LanguageVersion"/>); standard function libraries follow it.</summary>
        /// <param name="version">The language level.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentOutOfRangeException"><paramref name="version"/> is not a defined <see cref="XPathLanguageVersion"/>.</exception>
        public Builder LanguageVersion(XPathLanguageVersion version) { LanguageFeatureTable.For(version); _version = version; return this; }
        /// <summary>Sets the XPath 2.0 rule for the constructor function <c>xs:QName(x)</c>: a string operand must be a literal (see <see cref="StaticContext.StrictQNameConstructor"/>).</summary>
        /// <param name="enabled"><c>true</c> to apply the rule.</param>
        /// <returns>This builder.</returns>
        public Builder StrictQNameConstructor(bool enabled = true) { _strictQName = enabled; return this; }

        /// <summary>Sets the expression nesting limit (see <see cref="StaticContext.MaxExpressionDepth"/>).</summary>
        /// <param name="depth">The maximum expression nesting depth.</param>
        /// <returns>This builder.</returns>
        public Builder MaxExpressionDepth(int depth) { _maxDepth = depth; return this; }
        internal Builder Functions(FunctionLibrary library) { _fns = library; _fnsOwned = false; return this; }
        internal Builder AddFunction(QName name, int minArgs, int maxArgs, XPathFunction fn)
        {
            if (!_fnsOwned) { _fns = _fns.Clone(); _fnsOwned = true; }
            _fns.Register(name, minArgs, maxArgs, fn);
            return this;
        }
        /// <summary>Makes the functions of a host extension function set callable (registered with their signatures when the context is built).</summary>
        /// <param name="set">The extension function set.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="set"/> is <c>null</c>.</exception>
        public Builder AddExtensionFunctions(ExtensionFunctionSet set)
        {
            ArgumentNullException.ThrowIfNull(set);
            (_extSets ??= []).Add(set);
            return this;
        }
        private List<ExtensionFunctionSet>? _extSets;
        /// <summary>Declares an in-scope variable, so that references to it compile; its value is supplied at evaluation.</summary>
        /// <param name="name">The expanded name of the variable.</param>
        /// <returns>This builder.</returns>
        public Builder AddVariable(QName name) { (_vars ??= []).Add(name); return this; }
        /// <summary>
        /// Declares the statically known variables as a ready-made set that is used as is (not copied), so that many contexts can share a persistent set instead of each
        /// holding a copy (so a chain of n local variables does not cost n sets of up to n names). Variables added with <see cref="AddVariable(QName)"/> are added on top.
        /// </summary>
        /// <param name="names">The set of variable names; it is used as is, so it must not change afterwards.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="names"/> is <c>null</c>.</exception>
        public Builder VariableNames(IReadOnlySet<QName> names) { _varSet = names ?? throw new ArgumentNullException(nameof(names)); return this; }
        private IReadOnlySet<QName>? _varSet;
        /// <summary>Declares an in-scope variable with a name in no namespace.</summary>
        /// <param name="localName">The local name of the variable.</param>
        /// <returns>This builder.</returns>
        public Builder AddVariable(string localName) => AddVariable(new QName("", localName));
        /// <summary>The registry collation URIs are resolved in (default: <see cref="CollationRegistry.Default"/>).</summary>
        /// <param name="registry">The collation registry.</param>
        /// <returns>This builder.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="registry"/> is <c>null</c>.</exception>
        public Builder Collations(CollationRegistry registry) { _collations = registry ?? throw new ArgumentNullException(nameof(registry)); return this; }
        /// <summary>
        /// Sets the default collation by URI, or by a whitespace-separated list of candidate URIs of which the first supported one wins
        /// (relative URIs resolve against the base URI). <see cref="Build"/> throws <see cref="InvalidOperationException"/> if none is known.
        /// </summary>
        /// <param name="uriOrList">A collation URI, or a whitespace-separated list of candidate URIs.</param>
        /// <returns>This builder.</returns>
        public Builder DefaultCollation(string uriOrList) { _defaultCollationList = uriOrList; _defaultCollation = null; return this; }
        /// <summary>Sets the default collation object directly.</summary>
        /// <param name="collation">The collation.</param>
        /// <returns>This builder.</returns>
        public Builder DefaultCollation(XPathCollation collation) { _defaultCollation = collation; _defaultCollationList = null; return this; }

        /// <summary>Creates the immutable static context.</summary>
        /// <returns>The static context.</returns>
        /// <exception cref="InvalidOperationException">The default collation was set by URI and none of the URIs is a known collation.</exception>
        public StaticContext Build()
        {
            var lib = (_fnsOwned ? _fns.Clone() : _fns).WithVersion(_version);
            if (_extSets != null)
            {
                lib = lib.Clone();
                foreach (var set in _extSets) set.RegisterInto(lib);
            }
            var sc = new StaticContext(_ns.Clone(), lib)
            {
                _extensionSets = _extSets == null ? null : [.. _extSets],
                LanguageVersion = _version,
                BaseUri = _baseUri,
                VariableNames = _varSet != null ? (_vars == null ? _varSet : new HashSet<QName>(_varSet.Concat(_vars))) : _vars == null ? null : new HashSet<QName>(_vars),
                XPath10Compatibility = _xp10,
                Xsd11 = _xsd11,
                StrictQNameConstructor = _strictQName,
                MaxExpressionDepth = _maxDepth,
                Collations = _collations,
            };
            if (_defaultCollation != null) sc.DefaultCollationInstance = _defaultCollation;
            else if (_defaultCollationList != null)
                sc.DefaultCollationInstance = _collations.TryResolveList(_defaultCollationList, _baseUri)
                    ?? throw new InvalidOperationException($"No supported collation in \"{_defaultCollationList}\"");
            return sc;
        }
    }
}
