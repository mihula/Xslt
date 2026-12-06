# `XPathCollation` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class XPathCollation
```

A collation as XSLT needs it for xsl:sort, xsl:for-each-group and xsl:key. Besides ordering it can produce a hash key: two strings are equal under the collation exactly when their keys are ordinally equal, so grouping and key indexes can use dictionaries instead of pairwise comparison (no O(N^2) behaviour).

Derived in this API by [`CodepointCollation`](Xslt.CodepointCollation.md)

## Constructors

<a id="m-xpathcollation"></a>
### `XPathCollation()`

```
protected XPathCollation();
```

## Properties

<a id="m-uri"></a>
### `Uri`

```
public abstract string Uri { get; }
```

The collation URI.

## Methods

<a id="m-compare-string-string"></a>
### `Compare(string, string)`

```
public abstract int Compare(string a, string b);
```

Orders two strings: negative, zero or positive as `a` sorts before, equal to or after `b`.

<a id="m-endswith-string-string"></a>
### `EndsWith(string, string)`

```
public virtual bool EndsWith(string s, string suffix);
```

True when `s` ends with `suffix` under the collation.

<a id="m-equal-string-string"></a>
### `Equal(string, string)`

```
public virtual bool Equal(string a, string b);
```

True when the two strings compare equal under the collation.

<a id="m-indexof-string-string-int"></a>
### `IndexOf(string, string, int)`

```
public virtual int IndexOf(string s, string sub, out int matchLength);
```

Index of the first occurrence of `sub` in `s` (-1 if none) and the length of the matching text.

<a id="m-key-string"></a>
### `Key(string)`

```
public abstract string Key(string s);
```

Equal strings under the collation produce equal keys.

<a id="m-startswith-string-string"></a>
### `StartsWith(string, string)`

```
public virtual bool StartsWith(string s, string prefix);
```

True when `s` starts with `prefix` under the collation.
