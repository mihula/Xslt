# `XsQName` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsQName : ItemBase, IAtomicValue
```

xs:QName.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsqname-qname"></a>
### `XsQName(QName)`

```
public XsQName(QName value);
```

Creates an xs:QName item for the value.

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
public QName Value { get; }
```

The value as a `QName`.

## Methods

<a id="m-of-qname"></a>
### `Of(QName)`

```
public static XsQName Of(QName v);
```

Returns an xs:QName item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
