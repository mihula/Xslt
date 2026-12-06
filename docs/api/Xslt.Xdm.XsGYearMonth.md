# `XsGYearMonth` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsGYearMonth : XsTemporal
```

xs:gYearMonth.

Inherits from [`XsTemporal`](Xslt.Xdm.XsTemporal.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsgyearmonth-long-int-int"></a>
### `XsGYearMonth(long, int, int?)`

```
public XsGYearMonth(long year, int month, int? tz = null);
```

Creates an xs:gYearMonth value; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

## Properties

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

<a id="m-year"></a>
### `Year`

```
public long Year { get; }
```

The year component.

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
public static XsGYearMonth Parse(string text);
```

Parses the lexical form of xs:gYearMonth; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
