# `XsDecimal` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsDecimal : ItemBase, IAtomicValue
```

xs:decimal. Values that fit System.Decimal (28 digits) are held as a plain decimal (the fast path, no extra allocation); anything larger or finer is held as an exact BigInteger unscaled value and a decimal scale (value = Unscaled / 10^Scale), so xs:decimal has no digit limit. The two forms never overlap: [`XsDecimal.FromScaled(BigInteger, Int32)`](#m-fromscaled-biginteger-int) always picks the decimal form when it fits.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

## Constructors

<a id="m-xsdecimal-decimal"></a>
### `XsDecimal(decimal)`

```
public XsDecimal(decimal value);
```

Creates an xs:decimal item for a `System.Decimal` value.

## Properties

<a id="m-isbig"></a>
### `IsBig`

```
public bool IsBig { get; }
```

True when the value does not fit System.Decimal; [`XsDecimal.Value`](#m-value) then throws.

<a id="m-sign"></a>
### `Sign`

```
public int Sign { get; }
```

The sign of the value: -1, 0 or 1.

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
public decimal Value { get; }
```

The value as System.Decimal. Throws [`OverflowException`](https://learn.microsoft.com/dotnet/api/system.overflowexception) when [`XsDecimal.IsBig`](#m-isbig).

## Methods

<a id="m-fromscaled-biginteger-int"></a>
### `FromScaled(BigInteger, int)`

```
public static XsDecimal FromScaled(BigInteger unscaled, int scale);
```

The decimal `unscaled / 10^scale` (scale may be negative), in the decimal form when it fits.

<a id="m-of-decimal"></a>
### `Of(decimal)`

```
public static XsDecimal Of(decimal v);
```

Returns an xs:decimal item for the value.

<a id="m-parts"></a>
### `Parts()`

```
public (BigInteger, int) Parts();
```

The exact value as `Unscaled / 10^Scale` (Scale is never negative).

<a id="m-todecimallossy"></a>
### `ToDecimalLossy()`

```
public decimal ToDecimalLossy();
```

The value as System.Decimal, saturated (and rounded to 28 digits) when it does not fit.

<a id="m-todouble"></a>
### `ToDouble()`

```
public double ToDouble();
```

The value converted to `double` (rounded to the nearest double).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
