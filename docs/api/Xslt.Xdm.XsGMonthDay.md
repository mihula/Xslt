# `XsGMonthDay` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsGMonthDay : XsTemporal
```

xs:gMonthDay.

Inherits from [`XsTemporal`](Xslt.Xdm.XsTemporal.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsgmonthday-int-int-int"></a>
### `XsGMonthDay(int, int, int?)`

```
public XsGMonthDay(int month, int day, int? tz = null);
```

Creates an xs:gMonthDay value; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

## Properties

<a id="m-day"></a>
### `Day`

```
public int Day { get; }
```

The day of the month component.

<a id="m-month"></a>
### `Month`

```
public int Month { get; }
```

The month (1 to 12) component.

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

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsGMonthDay Parse(string text);
```

Parses the lexical form of xs:gMonthDay; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
