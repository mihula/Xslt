# `StaticContext` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class StaticContext
```

Static evaluation context: namespace bindings, function library, base URI, default collation and (optionally) the statically known in-scope variable names. Instances are never mutated after construction; the `With...` methods return modified copies. Do not mutate the exposed [`StaticContext.Namespaces`](#m-namespaces) or [`StaticContext.Functions`]() objects. Safe to share between threads.

## Properties

<a id="m-baseuri"></a>
### `BaseUri`

```
public string? BaseUri { get; internal set; }
```

Static base URI, or null when none was set.

<a id="m-collations"></a>
### `Collations`

```
public CollationRegistry Collations { get; internal set; }
```

The collations known to this context (collation URIs of function arguments are resolved here).

<a id="m-default"></a>
### `Default`

```
public static StaticContext Default { get; }
```

Default context: standard prefixes, core functions, no base URI, no static variable check, codepoint default collation.

<a id="m-defaultcollation"></a>
### `DefaultCollation`

```
public string DefaultCollation { get; }
```

URI of the default collation (the codepoint collation unless one was set with `WithDefaultCollation` / the builder).

<a id="m-defaultcollationinstance"></a>
### `DefaultCollationInstance`

```
public XPathCollation DefaultCollationInstance { get; internal set; }
```

The default collation used by string comparison operators and by the collation-taking functions when no collation argument is given.

<a id="m-defaultelementnamespace"></a>
### `DefaultElementNamespace`

```
public string DefaultElementNamespace { get; }
```

Namespace applied to unprefixed element name tests and type names ("" = none).

<a id="m-defaultfunctionnamespace"></a>
### `DefaultFunctionNamespace`

```
public string DefaultFunctionNamespace { get; }
```

Namespace applied to unprefixed function names (the fn: namespace by default).

<a id="m-extensionfunctions"></a>
### `ExtensionFunctions`

```
public IReadOnlyList<ExtensionFunctionSet> ExtensionFunctions { get; }
```

The host extension function sets registered with [`StaticContext.WithExtensionFunctions()`](#m-withextensionfunctions-extensionfunctionset) / the builder (empty when none).

<a id="m-languageversion"></a>
### `LanguageVersion`

```
public XPathLanguageVersion LanguageVersion { get; internal set; }
```

The XPath language level (default [`XPathLanguageVersion.XPath20`](Xslt.XPathLanguageVersion.md#m-xpath20)). It is part of the compiled expression: the parser and the static checker read [`StaticContext.Features`](), so a 2.0 expression rejects every 3.x construct (XPST0003, unknown functions XPST0017).

<a id="m-maxexpressiondepth"></a>
### `MaxExpressionDepth`

```
public int MaxExpressionDepth { get; internal set; }
```

Maximum nesting depth of an expression; a deeper expression is rejected with XSEC0002 instead of exhausting the stack. Default 500.

<a id="m-namespaces"></a>
### `Namespaces`

```
public StaticNamespaces Namespaces { get; internal set; }
```

Prefix bindings plus the default element and function namespaces used by the parser.

<a id="m-strictqnameconstructor"></a>
### `StrictQNameConstructor`

```
public bool StrictQNameConstructor { get; internal set; }
```

XPath 2.0 rule for the constructor function `xs:QName(x)`: it is the same as `x cast as xs:QName?`, so a string operand must be a literal (XPTY0004 otherwise). XPath 3.0 (the default) accepts any string, resolving the prefix in the static namespaces.

<a id="m-variablenames"></a>
### `VariableNames`

```
public IReadOnlySet<QName>? VariableNames { get; internal set; }
```

Statically known variable names, or null when unbound variables are not checked at compile time.

<a id="m-xpath10compatibility"></a>
### `XPath10Compatibility`

```
public bool XPath10Compatibility { get; internal set; }
```

XPath 1.0 compatibility mode (XPath 2.0 section 3.x, "backwards compatible behavior"; used by XSLT for `version` below 2.0). It is part of the compiled expression: first-item reduction and string/number conversion of function arguments, XPath 1.0 general comparison rules and fn:number conversion of arithmetic and unary operands.

<a id="m-xsd11"></a>
### `Xsd11`

```
public bool Xsd11 { get; internal set; }
```

XSD 1.1 value and regular expression rules (`+INF` as xs:double, a hyphen anywhere in a regex character class) at XPath 3.1; the default is XSD 1.0, which is what a stylesheet processor reports. A host that implements XSD 1.1 (the QT3 runner) turns it on.

## Methods

<a id="m-createbuilder"></a>
### `CreateBuilder()`

```
public static StaticContext.Builder CreateBuilder();
```

Mutable builder producing an immutable [`StaticContext`]().

<a id="m-withbaseuri-uri"></a>
### `WithBaseUri(Uri)`

```
public StaticContext WithBaseUri(Uri baseUri);
```

As [`StaticContext.WithBaseUri()`](#m-withbaseuri-string) with a [`Uri`](https://learn.microsoft.com/dotnet/api/system.uri) (`Uri.AbsoluteUri` for an absolute one, else `Uri.OriginalString`).

<a id="m-withbaseuri-string"></a>
### `WithBaseUri(string)`

```
public StaticContext WithBaseUri(string? baseUri);
```

Returns a copy with the static base URI set; this instance is not changed.

<a id="m-withcollations-collationregistry"></a>
### `WithCollations(CollationRegistry)`

```
public StaticContext WithCollations(CollationRegistry registry);
```

Returns a copy using `registry` to resolve collation URIs (the default collation is re-resolved only if set again).

<a id="m-withdefaultcollation-xpathcollation"></a>
### `WithDefaultCollation(XPathCollation)`

```
public StaticContext WithDefaultCollation(XPathCollation collation);
```

Returns a copy using `collation` as the default collation.

<a id="m-withdefaultcollation-string"></a>
### `WithDefaultCollation(string)`

```
public StaticContext WithDefaultCollation(string uriOrList);
```

Returns a copy whose default collation is the first supported URI of `uriOrList` (a whitespace-separated list is allowed, as for the XSLT `default-collation` attribute; relative URIs resolve against the static base URI). Throws [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) when none of them is known to [`StaticContext.Collations`](#m-collations).

<a id="m-withdefaultelementnamespace-string"></a>
### `WithDefaultElementNamespace(string)`

```
public StaticContext WithDefaultElementNamespace(string uri);
```

Returns a copy with the default element and type namespace set; this instance is not changed.

<a id="m-withdefaultfunctionnamespace-string"></a>
### `WithDefaultFunctionNamespace(string)`

```
public StaticContext WithDefaultFunctionNamespace(string uri);
```

Returns a copy with the default function namespace set; this instance is not changed.

<a id="m-withextensionfunctions-extensionfunctionset"></a>
### `WithExtensionFunctions(ExtensionFunctionSet)`

```
public StaticContext WithExtensionFunctions(ExtensionFunctionSet set);
```

Adds the functions of a host extension function set (with their signatures) to a private copy of the current library.

<a id="m-withlanguageversion-xpathlanguageversion"></a>
### `WithLanguageVersion(XPathLanguageVersion)`

```
public StaticContext WithLanguageVersion(XPathLanguageVersion version);
```

Returns a copy compiled at another language level. A standard function library (or a clone of one carrying host functions, such as the XSLT library) follows the version; a library installed with [`StaticContext.WithFunctions()`]() from scratch is left as is.

<a id="m-withmaxexpressiondepth-int"></a>
### `WithMaxExpressionDepth(int)`

```
public StaticContext WithMaxExpressionDepth(int depth);
```

Returns a copy with the given expression nesting limit (see [`StaticContext.MaxExpressionDepth`](#m-maxexpressiondepth)).

<a id="m-withnamespace-string-string"></a>
### `WithNamespace(string, string)`

```
public StaticContext WithNamespace(string prefix, string uri);
```

Returns a copy with the prefix bound to the namespace URI; this instance is not changed.

<a id="m-withnamespaces-staticnamespaces"></a>
### `WithNamespaces(StaticNamespaces)`

```
public StaticContext WithNamespaces(StaticNamespaces ns);
```

Replaces the namespace bindings with a private copy of `ns`.

<a id="m-withstrictqnameconstructor-bool"></a>
### `WithStrictQNameConstructor(bool)`

```
public StaticContext WithStrictQNameConstructor(bool enabled = true);
```

Returns a copy with the XPath 2.0 rule for `xs:QName()` switched on (default) or off (see [`StaticContext.StrictQNameConstructor`](#m-strictqnameconstructor)).

<a id="m-withvariablenames-string"></a>
### `WithVariableNames(string[])`

```
public StaticContext WithVariableNames(params string[] localNames);
```

Declares variables in no namespace by local name.

<a id="m-withvariables-ienumerable-qname"></a>
### `WithVariables(IEnumerable<QName>)`

```
public StaticContext WithVariables(IEnumerable<QName> names);
```

Declares the statically known variables (enables XPST0008 detection at compile time). Replaces earlier declarations.

<a id="m-withxpath10compatibility-bool"></a>
### `WithXPath10Compatibility(bool)`

```
public StaticContext WithXPath10Compatibility(bool enabled = true);
```

Returns a copy with XPath 1.0 compatibility mode switched on (default) or off.

<a id="m-withxsd11-bool"></a>
### `WithXsd11(bool)`

```
public StaticContext WithXsd11(bool enabled = true);
```

A copy with the XSD 1.1 rules switched on or off (see [`StaticContext.Xsd11`](#m-xsd11)).

<a id="m-withoutpredeclaredprefix-string"></a>
### `WithoutPredeclaredPrefix(string)`

```
public StaticContext WithoutPredeclaredPrefix(string prefix);
```

Returns a copy without the predeclared binding of `prefix` (see [`StaticNamespaces.RemovePredeclared()`](Xslt.StaticNamespaces.md#m-removepredeclared-string)).

<a id="m-withoutvariablecheck"></a>
### `WithoutVariableCheck()`

```
public StaticContext WithoutVariableCheck();
```

Disables compile-time variable checking.

## Nested types

- [`StaticContext.Builder`](Xslt.StaticContext.Builder.md): Fluent builder of a [`StaticContext`]().
