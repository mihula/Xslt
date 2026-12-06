# `XsBinary` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsBinary : ItemBase, IAtomicValue
```

xs:hexBinary / xs:base64Binary value (immutable byte sequence plus the type tag).

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsbinary-byte-xstype"></a>
### `XsBinary(byte[], XsType)`

```
public XsBinary(byte[] bytes, XsType type);
```

Creates an xs:hexBinary or xs:base64Binary item (`type`) from the bytes.

## Properties

<a id="m-bytes"></a>
### `Bytes`

```
public ReadOnlySpan<byte> Bytes { get; }
```

The octets.

<a id="m-length"></a>
### `Length`

```
public int Length { get; }
```

The number of octets.

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

Canonical lexical form: upper-case hex, or canonical base64.

<a id="m-type"></a>
### `Type`

```
public XsType Type { get; }
```

The type tag of the value.

## Methods

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.

<a id="m-valueequals-xsbinary"></a>
### `ValueEquals(XsBinary)`

```
public bool ValueEquals(XsBinary o);
```

True when the types and the octets are equal.
