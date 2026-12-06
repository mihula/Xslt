# `XsTime` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsTime : XsTemporal
```

xs:time.

Inherits from [`XsTemporal`](Xslt.Xdm.XsTemporal.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xstime-int-int-decimal-int"></a>
### `XsTime(int, int, decimal, int?)`

```
public XsTime(int hour, int minute, decimal second, int? tz = null);
```

Creates an xs:time; the timezone is in minutes from UTC or null. Throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

## Properties

<a id="m-hour"></a>
### `Hour`

```
public int Hour { get; }
```

The hour (0 to 23) component.

<a id="m-minute"></a>
### `Minute`

```
public int Minute { get; }
```

The minute (0 to 59) component.

<a id="m-second"></a>
### `Second`

```
public decimal Second { get; }
```

The seconds, including the fraction component.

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

## Methods

<a id="m-format-stringbuilder"></a>
### `Format(StringBuilder)`

```
protected override void Format(StringBuilder sb);
```

Appends the lexical form without the timezone.

<a id="m-fromseconds-decimal-int"></a>
### `FromSeconds(decimal, int?)`

```
public static XsTime FromSeconds(decimal secondsOfDay, int? tz);
```

Time from seconds since midnight, wrapping modulo 24 hours.

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsTime Parse(string text);
```

Parses the lexical form of xs:time; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
