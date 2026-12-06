# `ISequence` interface

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface ISequence : IEnumerable<IItem>
```

XDM sequence. Always flat; never contains a nested sequence. Items are themselves singleton sequences.

Extends [`IEnumerable<IItem>`](https://learn.microsoft.com/dotnet/api/system.collections.generic.ienumerable-1)

Implemented in this API by [`ItemBase`](Xslt.Xdm.ItemBase.md), [`NamespaceNode`](Xslt.Xdm.NamespaceNode.md), [`StreamNode`](Xslt.Xdm.StreamNode.md), [`XdmArray`](Xslt.Xdm.XdmArray.md), [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md), [`XdmMap`](Xslt.Xdm.XdmMap.md), [`XdmNode`](Xslt.Xdm.XdmNode.md), [`XdmSequence`](Xslt.Xdm.XdmSequence.md), [`XsAnyUri`](Xslt.Xdm.XsAnyUri.md), [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md), [`XsBinary`](Xslt.Xdm.XsBinary.md), [`XsBoolean`](Xslt.Xdm.XsBoolean.md), [`XsDate`](Xslt.Xdm.XsDate.md), [`XsDateTime`](Xslt.Xdm.XsDateTime.md), [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md), [`XsDecimal`](Xslt.Xdm.XsDecimal.md), [`XsDouble`](Xslt.Xdm.XsDouble.md), [`XsDuration`](Xslt.Xdm.XsDuration.md), [`XsFloat`](Xslt.Xdm.XsFloat.md), [`XsGDay`](Xslt.Xdm.XsGDay.md), [`XsGMonth`](Xslt.Xdm.XsGMonth.md), [`XsGMonthDay`](Xslt.Xdm.XsGMonthDay.md), [`XsGYear`](Xslt.Xdm.XsGYear.md), [`XsGYearMonth`](Xslt.Xdm.XsGYearMonth.md), [`XsInteger`](Xslt.Xdm.XsInteger.md), [`XsQName`](Xslt.Xdm.XsQName.md), [`XsString`](Xslt.Xdm.XsString.md), [`XsTemporal`](Xslt.Xdm.XsTemporal.md), [`XsTime`](Xslt.Xdm.XsTime.md), [`XsUntypedAtomic`](Xslt.Xdm.XsUntypedAtomic.md), [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md)

## Properties

<a id="m-count"></a>
### `Count`

```
public abstract int Count { get; }
```

The number of items.

<a id="m-isempty"></a>
### `IsEmpty`

```
public virtual bool IsEmpty { get; }
```

True when the sequence has no items.

<a id="m-this-int"></a>
### `this[int]`

```
public abstract IItem this[int index] { get; }
```

The item at the 0-based position.
