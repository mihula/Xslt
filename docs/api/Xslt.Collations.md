# `Collations` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public static class Collations
```

The built-in collations and helpers; the lookup methods use [`CollationRegistry.Default`](Xslt.CollationRegistry.md#m-default).

## Properties

<a id="m-codepoint"></a>
### `Codepoint`

```
public static XPathCollation Codepoint { get; }
```

The Unicode codepoint collation (the default collation unless a static context says otherwise).

## Methods

<a id="m-forlang-string-string"></a>
### `ForLang(string, string)`

```
public static XPathCollation ForLang(string? lang, string? caseOrder);
```

The collation implied by `lang` and `case-order` (implementation-defined when no collation is given): culture ordering of the language, lower case first unless `caseOrder` is `upper-first`.

<a id="m-tryresolve-string-string"></a>
### `TryResolve(string, string)`

```
public static XPathCollation? TryResolve(string uri, string? baseUri);
```

Resolves a collation URI (relative URIs against `baseUri`). Returns null when the URI names no collation this processor supports.

<a id="m-tryresolvelist-string-string"></a>
### `TryResolveList(string, string)`

```
public static XPathCollation? TryResolveList(string list, string? baseUri);
```

Resolves a whitespace-separated list of candidate URIs (the form of `default-collation`): the first supported one wins.
