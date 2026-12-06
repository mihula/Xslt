# `XsBigInteger` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsBigInteger : ItemBase, IAtomicValue
```

An integer outside the 64-bit range (reachable through xs:unsignedLong above long.MaxValue). Kept separate from [`XsInteger`](Xslt.Xdm.XsInteger.md) so the common path stays a plain long. Arithmetic treats it as a decimal (gap: result type).

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Properties

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

The canonical lexical form.

<a id="m-type"></a>
### `Type`

```
public XsType Type { get; }
```

The type tag of the value.

<a id="m-value"></a>
### `Value`

```
public BigInteger Value { get; }
```

The value.

## Methods

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
