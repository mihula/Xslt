# `XsDuration` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public class XsDuration : ItemBase, IAtomicValue
```

xs:duration: a month count plus a decimal second count (both carry the duration's sign, so they are never of opposite sign). The subtypes [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md) (seconds = 0) and [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md) (months = 0) fix one component.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md)

Derived in this API by [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md), [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md)

## Properties

<a id="m-isnegative"></a>
### `IsNegative`

```
public bool IsNegative { get; }
```

True when the duration is negative.

<a id="m-months"></a>
### `Months`

```
public long Months { get; }
```

The month component (total months; carries the sign).

<a id="m-seconds"></a>
### `Seconds`

```
public decimal Seconds { get; }
```

The seconds component (total seconds including the fraction; carries the sign).

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

The canonical lexical form (for example `P1Y2M`, `PT0.5S`).

<a id="m-type"></a>
### `Type`

```
public virtual XsType Type { get; }
```

The type tag: [`XsType.Duration`](Xslt.Xdm.XsType.md#m-duration), or the subtype's own tag.

<a id="m-zeroismonths"></a>
### `ZeroIsMonths`

```
protected virtual bool ZeroIsMonths { get; }
```

True for the year-month subtype, so that a zero duration is written as `P0M` instead of `PT0S`.

## Methods

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? obj);
```

Overrides or implements `object.Equals`.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-of-long-decimal"></a>
### `Of(long, decimal)`

```
public static XsDuration Of(long months, decimal seconds);
```

Creates an xs:duration; the two components must not have opposite signs (`FORG0001`).

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsDuration Parse(string text);
```

Parses the lexical form of xs:duration; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
