# `IItem` interface

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface IItem : ISequence
```

An XDM item: atomic value or node. Every item is also a singleton sequence (no wrapper allocation).

Extends [`ISequence`](Xslt.Xdm.ISequence.md)

Implemented in this API by [`ItemBase`](Xslt.Xdm.ItemBase.md), [`NamespaceNode`](Xslt.Xdm.NamespaceNode.md), [`StreamNode`](Xslt.Xdm.StreamNode.md), [`XdmArray`](Xslt.Xdm.XdmArray.md), [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md), [`XdmMap`](Xslt.Xdm.XdmMap.md), [`XdmNode`](Xslt.Xdm.XdmNode.md), [`XsAnyUri`](Xslt.Xdm.XsAnyUri.md), [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md), [`XsBinary`](Xslt.Xdm.XsBinary.md), [`XsBoolean`](Xslt.Xdm.XsBoolean.md), [`XsDate`](Xslt.Xdm.XsDate.md), [`XsDateTime`](Xslt.Xdm.XsDateTime.md), [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md), [`XsDecimal`](Xslt.Xdm.XsDecimal.md), [`XsDouble`](Xslt.Xdm.XsDouble.md), [`XsDuration`](Xslt.Xdm.XsDuration.md), [`XsFloat`](Xslt.Xdm.XsFloat.md), [`XsGDay`](Xslt.Xdm.XsGDay.md), [`XsGMonth`](Xslt.Xdm.XsGMonth.md), [`XsGMonthDay`](Xslt.Xdm.XsGMonthDay.md), [`XsGYear`](Xslt.Xdm.XsGYear.md), [`XsGYearMonth`](Xslt.Xdm.XsGYearMonth.md), [`XsInteger`](Xslt.Xdm.XsInteger.md), [`XsQName`](Xslt.Xdm.XsQName.md), [`XsString`](Xslt.Xdm.XsString.md), [`XsTemporal`](Xslt.Xdm.XsTemporal.md), [`XsTime`](Xslt.Xdm.XsTime.md), [`XsUntypedAtomic`](Xslt.Xdm.XsUntypedAtomic.md), [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md)

## Properties

<a id="m-stringvalue"></a>
### `StringValue`

```
public abstract string StringValue { get; }
```

The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).
