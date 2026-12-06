# `XsDouble` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsDouble : ItemBase, IAtomicValue
```

xs:double.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsdouble-double"></a>
### `XsDouble(double)`

```
public XsDouble(double value);
```

Creates an xs:double item for the value.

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
public double Value { get; }
```

The value as a `double`.

## Methods

<a id="m-of-double"></a>
### `Of(double)`

```
public static XsDouble Of(double v);
```

Returns an xs:double item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
