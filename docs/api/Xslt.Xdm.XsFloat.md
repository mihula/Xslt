# `XsFloat` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsFloat : ItemBase, IAtomicValue
```

xs:float.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsfloat-float"></a>
### `XsFloat(float)`

```
public XsFloat(float value);
```

Creates an xs:float item for the value.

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
public float Value { get; }
```

The value as a `float`.

## Methods

<a id="m-of-float"></a>
### `Of(float)`

```
public static XsFloat Of(float v);
```

Returns an xs:float item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
