# `XsDayTimeDuration` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XsDayTimeDuration : XsDuration
```

xs:dayTimeDuration.

Inherits from [`XsDuration`](Xslt.Xdm.XsDuration.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Constructors

<a id="m-xsdaytimeduration-decimal"></a>
### `XsDayTimeDuration(decimal)`

```
public XsDayTimeDuration(decimal seconds);
```

Creates an xs:dayTimeDuration of the given number of seconds.

## Properties

<a id="m-type"></a>
### `Type`

```
public override XsType Type { get; }
```

Always [`XsType.DayTimeDuration`](Xslt.Xdm.XsType.md#m-daytimeduration).

## Methods

<a id="m-parse-string"></a>
### `Parse(string)`

```
public static XsDayTimeDuration Parse(string text);
```

Parses the lexical form of xs:dayTimeDuration; throws [`XPathDynamicException`](Xslt.XPathDynamicException.md) (`FORG0001` for a malformed lexical form, `FODT*` codes for values out of range) when the text is not valid.
