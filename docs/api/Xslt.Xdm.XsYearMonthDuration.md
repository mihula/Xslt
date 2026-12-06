# `XsYearMonthDuration` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsYearMonthDuration : XsDuration
```

xs:yearMonthDuration.

Inherits from [`XsDuration`](Xslt.Xdm.XsDuration.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsyearmonthduration-long"></a>
### `XsYearMonthDuration(long)`

```
public XsYearMonthDuration(long months);
```

Creates an xs:yearMonthDuration of the given number of months.

## Properties

<a id="m-type"></a>
### `Type`

```
public override XsType Type { get; }
```

Always [`XsType.YearMonthDuration`](Xslt.Xdm.XsType.md#m-yearmonthduration).

<a id="m-zeroismonths"></a>
### `ZeroIsMonths`

```
protected override bool ZeroIsMonths { get; }
```

Always true.

## Methods

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsYearMonthDuration Parse(string text);
```

Parses the lexical form of xs:yearMonthDuration; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
