# `StreamingOptions` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class StreamingOptions
```

Options of a [`StreamingCursor`](Xslt.Xdm.StreamingCursor.md).

## Constructors

<a id="m-streamingoptions"></a>
### `StreamingOptions()`

```
public StreamingOptions();
```

## Properties

<a id="m-stripwhitespace"></a>
### `StripWhitespace`

```
public bool StripWhitespace { get; set; }
```

Drop whitespace-only text nodes. Default false.

<a id="m-subtreebuffering"></a>
### `SubtreeBuffering`

```
public bool SubtreeBuffering { get; set; }
```

Allow [`StreamNode.Materialize()`](Xslt.Xdm.StreamNode.md#m-materialize) (bounded subtree buffering). Default false.
