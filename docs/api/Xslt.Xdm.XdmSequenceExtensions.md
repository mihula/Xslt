# `XdmSequenceExtensions` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public static class XdmSequenceExtensions
```

Conversions to [`XdmSequence`](Xslt.Xdm.XdmSequence.md).

## Methods

<a id="m-toxdm-isequence"></a>
### `ToXdm(ISequence)`

```
public static XdmSequence ToXdm(this ISequence sequence);
```

Converts any ISequence to XdmSequence; cheap (no copy) for XdmSequence, items, ArraySequence and the empty sequence.
