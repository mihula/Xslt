# `XsString` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsString : ItemBase, IAtomicValue
```

xs:string and the string types derived from it; [`XsString.Type`](#m-type) tells which.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsstring-string"></a>
### `XsString(string)`

```
public XsString(string value);
```

Creates an xs:string item for the value.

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
public static XsString Of(string value);
```

Returns an xs:string item for the value (the empty string is shared).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.

## Fields

<a id="m-empty"></a>
### `Empty`

```
public static readonly XsString Empty;
```

The shared empty string.
