# `IAtomicValue` interface

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface IAtomicValue : IItem
```

An XDM atomic value; its XSD type is [`IAtomicValue.Type`](#m-type).

Extends [`IItem`](Xslt.Xdm.IItem.md)

Implemented in this API by [`XsAnyUri`](Xslt.Xdm.XsAnyUri.md), [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md), [`XsBinary`](Xslt.Xdm.XsBinary.md), [`XsBoolean`](Xslt.Xdm.XsBoolean.md), [`XsDate`](Xslt.Xdm.XsDate.md), [`XsDateTime`](Xslt.Xdm.XsDateTime.md), [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md), [`XsDecimal`](Xslt.Xdm.XsDecimal.md), [`XsDouble`](Xslt.Xdm.XsDouble.md), [`XsDuration`](Xslt.Xdm.XsDuration.md), [`XsFloat`](Xslt.Xdm.XsFloat.md), [`XsGDay`](Xslt.Xdm.XsGDay.md), [`XsGMonth`](Xslt.Xdm.XsGMonth.md), [`XsGMonthDay`](Xslt.Xdm.XsGMonthDay.md), [`XsGYear`](Xslt.Xdm.XsGYear.md), [`XsGYearMonth`](Xslt.Xdm.XsGYearMonth.md), [`XsInteger`](Xslt.Xdm.XsInteger.md), [`XsQName`](Xslt.Xdm.XsQName.md), [`XsString`](Xslt.Xdm.XsString.md), [`XsTemporal`](Xslt.Xdm.XsTemporal.md), [`XsTime`](Xslt.Xdm.XsTime.md), [`XsUntypedAtomic`](Xslt.Xdm.XsUntypedAtomic.md), [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md)

## Properties

<a id="m-type"></a>
### `Type`

```
public abstract XsType Type { get; }
```

The type tag of the value.
