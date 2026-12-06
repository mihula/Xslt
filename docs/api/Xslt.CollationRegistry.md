# `CollationRegistry` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class CollationRegistry
```

The collations known to an XPath/XSLT processor, looked up by URI. [`CollationRegistry.Default`](#m-default) holds the built-in collations (codepoint, html-ascii-case-insensitive, UCA URIs); an instance can be given more collations with [`CollationRegistry.Register(XPathCollation)`](#m-register-xpathcollation) or a resolver function, and be injected into a static context with `StaticContext.Builder.Collations(registry)`.

## Constructors

<a id="m-collationregistry"></a>
### `CollationRegistry()`

```
public CollationRegistry();
```

## Properties

<a id="m-default"></a>
### `Default`

```
public static CollationRegistry Default { get; }
```

The shared registry with the built-in collations; registering on it affects the whole process.

## Methods

<a id="m-register-func-string-xpathcollation"></a>
### `Register(Func<string, XPathCollation>)`

```
public CollationRegistry Register(Func<string, XPathCollation?> resolver);
```

Adds a resolver consulted (after exact registrations, before the built-ins) with the absolute collation URI; null = not mine.

<a id="m-register-xpathcollation"></a>
### `Register(XPathCollation)`

```
public CollationRegistry Register(XPathCollation collation);
```

Makes `collation` available under its [`XPathCollation.Uri`](Xslt.XPathCollation.md#m-uri) (replaces an earlier registration).

<a id="m-tryresolve-string-string"></a>
### `TryResolve(string, string)`

```
public XPathCollation? TryResolve(string uri, string? baseUri);
```

Resolves a collation URI (relative URIs against `baseUri`). Returns null when the URI names no collation this processor supports.

<a id="m-tryresolvelist-string-string"></a>
### `TryResolveList(string, string)`

```
public XPathCollation? TryResolveList(string list, string? baseUri);
```

Resolves a whitespace-separated list of candidate URIs (the form of `default-collation`): the first supported one wins.
