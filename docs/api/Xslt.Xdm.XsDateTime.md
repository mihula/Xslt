# `XsDateTime` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsDateTime : XsTemporal
```

xs:dateTime: proleptic Gregorian, year 0 = 1 BCE, decimal seconds, optional timezone.

Inherits from [`XsTemporal`](Xslt.Xdm.XsTemporal.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsdatetime-long-int-int-int-int-decimal-int"></a>
### `XsDateTime(long, int, int, int, int, decimal, int?)`

```
public XsDateTime(long year, int month, int day, int hour, int minute, decimal second, int? tz = null);
```

Creates an xs:dateTime from local fields; the timezone is in minutes from UTC or null. Throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

## Properties

<a id="m-day"></a>
### `Day`

```
public int Day { get; }
```

The day of the month component.

<a id="m-hour"></a>
### `Hour`

```
public int Hour { get; }
```

The hour (0 to 23) component.

<a id="m-localdays"></a>
### `LocalDays`

```
public long LocalDays { get; }
```

Whole days since 1970-01-01 of the local date.

<a id="m-minute"></a>
### `Minute`

```
public int Minute { get; }
```

The minute (0 to 59) component.

<a id="m-month"></a>
### `Month`

```
public int Month { get; }
```

The month (1 to 12) component.

<a id="m-second"></a>
### `Second`

```
public decimal Second { get; }
```

Seconds including the fraction (0 \<= value \< 60).

<a id="m-secondsofday"></a>
### `SecondsOfDay`

```
public decimal SecondsOfDay { get; }
```

Seconds since local midnight.

<a id="m-type"></a>
### `Type`

```
public override XsType Type { get; }
```

The type tag of the value.

<a id="m-year"></a>
### `Year`

```
public long Year { get; }
```

The year component.

## Methods

<a id="m-addmonths-long"></a>
### `AddMonths(long)`

```
public XsDateTime AddMonths(long months);
```

Adds months (XML Schema Appendix E: the day is clamped to the length of the target month).

<a id="m-addseconds-decimal"></a>
### `AddSeconds(decimal)`

```
public XsDateTime AddSeconds(decimal seconds);
```

Adds seconds to the local time, keeping the timezone.

<a id="m-format-stringbuilder"></a>
### `Format(StringBuilder)`

```
protected override void Format(StringBuilder sb);
```

Appends the lexical form without the timezone.

<a id="m-fromlocal-long-decimal-int"></a>
### `FromLocal(long, decimal, int?)`

```
public static XsDateTime FromLocal(long days, decimal secondsOfDay, int? tz);
```

Creates a value from whole days since 1970-01-01 and seconds since midnight; the seconds are normalised into one day by carrying into the date.

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsDateTime Parse(string text);
```

Parses the lexical form of xs:dateTime; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.

<a id="m-tryparse-string-xsdatetime"></a>
### `TryParse(string, XsDateTime)`

```
public static bool TryParse(string? text, out XsDateTime result);
```

Parses the lexical form of xs:dateTime; returns false instead of throwing when the text is not valid.

<a id="m-withtimezone-int"></a>
### `WithTimezone(int?)`

```
public XsDateTime WithTimezone(int? tz);
```

Returns a value with the same local fields and the given timezone (not an adjustment of the instant); null removes the timezone.
