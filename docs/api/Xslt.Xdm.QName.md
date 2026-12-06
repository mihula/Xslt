# `QName` struct

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public readonly struct QName : IEquatable<QName>
```

Expanded QName. Equality uses namespace URI + local name only (prefix is informational).

Implements [`IEquatable<QName>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-qname-string-string-string"></a>
### `QName(string, string, string)`

```
public QName(string ns, string local, string prefix = "");
```

Creates a name from namespace URI, local name and (optionally) prefix.

## Properties

<a id="m-local"></a>
### `Local`

```
public string Local { get; }
```

The local name.

<a id="m-namespace"></a>
### `Namespace`

```
public string Namespace { get; }
```

The namespace URI; empty for no namespace.

<a id="m-prefix"></a>
### `Prefix`

```
public string Prefix { get; }
```

The prefix as written; empty when none. It does not take part in equality.

## Methods

<a id="m-equals-qname"></a>
### `Equals(QName)`

```
public bool Equals(QName o);
```

Names are equal when namespace URI and local name are equal; the prefix is ignored.

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? o);
```

Overrides or implements `object.Equals`.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.

## Operators

<a id="m-operator"></a>
### `operator !=`

```
public static bool operator !=(QName a, QName b);
```

Negation of `==`.

<a id="m-operator-2"></a>
### `operator ==`

```
public static bool operator ==(QName a, QName b);
```

Equality as in [`QName.Equals(QName)`](#m-equals-qname).
