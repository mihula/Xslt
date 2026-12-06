# `ItemBase` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class ItemBase : IItem
```

Convenience base so items get sequence behaviour for free.

Implements [`IItem`](Xslt.Xdm.IItem.md)

Derived in this API by [`NamespaceNode`](Xslt.Xdm.NamespaceNode.md), [`StreamNode`](Xslt.Xdm.StreamNode.md), [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md), [`XdmNode`](Xslt.Xdm.XdmNode.md), [`XsAnyUri`](Xslt.Xdm.XsAnyUri.md), [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md), [`XsBinary`](Xslt.Xdm.XsBinary.md), [`XsBoolean`](Xslt.Xdm.XsBoolean.md), [`XsDate`](Xslt.Xdm.XsDate.md), [`XsDecimal`](Xslt.Xdm.XsDecimal.md), [`XsDouble`](Xslt.Xdm.XsDouble.md), [`XsDuration`](Xslt.Xdm.XsDuration.md), [`XsFloat`](Xslt.Xdm.XsFloat.md), [`XsInteger`](Xslt.Xdm.XsInteger.md), [`XsQName`](Xslt.Xdm.XsQName.md), [`XsString`](Xslt.Xdm.XsString.md), [`XsTemporal`](Xslt.Xdm.XsTemporal.md), [`XsUntypedAtomic`](Xslt.Xdm.XsUntypedAtomic.md)

## Properties

<a id="m-stringvalue"></a>
### `StringValue`

```
public abstract string StringValue { get; }
```

The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).

## Methods

<a id="m-getenumerator"></a>
### `GetEnumerator()`

```
public IEnumerator<IItem> GetEnumerator();
```

Enumerates the item itself, since an item is a singleton sequence.
