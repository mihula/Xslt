# `XsGDay` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsGDay : XsTemporal
```

xs:gDay.

Inherits from [`XsTemporal`](Xslt.Xdm.XsTemporal.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsgday-int-int"></a>
### `XsGDay(int, int?)`

```
public XsGDay(int day, int? tz = null);
```

Creates an xs:gDay value; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` or `FODT*`) for components out of range.

## Properties

<a id="m-day"></a>
### `Day`

```
public int Day { get; }
```

The day of the month component.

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
public static XsGDay Parse(string text);
```

Parses the lexical form of xs:gDay; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
