# `CodepointCollation` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class CodepointCollation : XPathCollation
```

The Unicode codepoint collation (the default of the default).

Inherits from [`XPathCollation`](Xslt.XPathCollation.md)

## Constructors

<a id="m-codepointcollation"></a>
### `CodepointCollation()`

```
public CodepointCollation();
```

## Properties

<a id="m-uri"></a>
### `Uri`

```
public override string Uri { get; }
```

The collation URI.

## Methods

<a id="m-compare-string-string"></a>
### `Compare(string, string)`

```
public override int Compare(string a, string b);
```

Orders two strings: negative, zero or positive as `a` sorts before, equal to or after `b`.

<a id="m-equal-string-string"></a>
### `Equal(string, string)`

```
public override bool Equal(string a, string b);
```

True when the two strings compare equal under the collation.

<a id="m-key-string"></a>
### `Key(string)`

```
public override string Key(string s);
```

Equal strings under the collation produce equal keys.

## Fields

<a id="m-instance"></a>
### `Instance`

```
public static readonly CodepointCollation Instance;
```

The shared instance.
