# `XsUntypedAtomic` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsUntypedAtomic : ItemBase, IAtomicValue
```

xs:untypedAtomic: text with no type, as produced by atomizing untyped nodes.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsuntypedatomic-string"></a>
### `XsUntypedAtomic(string)`

```
public XsUntypedAtomic(string value);
```

Creates an xs:untypedAtomic item for the value.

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
public string Value { get; }
```

The value as a `string`.

## Methods

<a id="m-of-string"></a>
### `Of(string)`

```
public static XsUntypedAtomic Of(string value);
```

Returns an xs:untypedAtomic item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
