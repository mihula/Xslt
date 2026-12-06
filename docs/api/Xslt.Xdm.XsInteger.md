# `XsInteger` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsInteger : ItemBase, IAtomicValue
```

xs:integer and the integer types derived from it that fit a `long`; [`XsInteger.Type`](#m-type) tells which. Larger values are [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md).

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsinteger-long"></a>
### `XsInteger(long)`

```
public XsInteger(long value);
```

Creates an xs:integer (and the types derived from it that fit a long) item for the value.

## Properties

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).

<a id="m-type"></a>
### `Type`

```
public XsType Type { get; }
```

The type tag of the value.

<a id="m-value"></a>
### `Value`

```
public long Value { get; }
```

The value as a `long`.

## Methods

<a id="m-of-long"></a>
### `Of(long)`

```
public static XsInteger Of(long v);
```

Returns an xs:integer item for the value (small values are cached).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
