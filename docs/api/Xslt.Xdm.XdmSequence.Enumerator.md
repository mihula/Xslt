# `XdmSequence.Enumerator` struct

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public struct Enumerator
```

Allocation-free enumerator of an [`XdmSequence`](Xslt.Xdm.XdmSequence.md).

## Properties

<a id="m-current"></a>
### `Current`

```
public IItem Current { get; }
```

The current item.

## Methods

<a id="m-movenext"></a>
### `MoveNext()`

```
public bool MoveNext();
```

Advances to the next item; false at the end.
