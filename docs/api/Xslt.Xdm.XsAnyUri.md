# `XsAnyUri` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsAnyUri : ItemBase, IAtomicValue
```

xs:anyURI.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsanyuri-string"></a>
### `XsAnyUri(string)`

```
public XsAnyUri(string value);
```

Creates an xs:anyURI item for the value.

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
public static XsAnyUri Of(string value);
```

Returns an xs:anyURI item for the value.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
