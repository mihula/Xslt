# `XsBoolean` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsBoolean : ItemBase, IAtomicValue
```

xs:boolean.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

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
public bool Value { get; }
```

The value as a `bool`.

## Methods

<a id="m-of-bool"></a>
### `Of(bool)`

```
public static XsBoolean Of(bool v);
```

Returns the shared item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.

## Fields

<a id="m-false"></a>
### `False`

```
public static readonly XsBoolean False;
```

The shared `false` item.

<a id="m-true"></a>
### `True`

```
public static readonly XsBoolean True;
```

The shared `true` item.
