# `XdmTreeBuilderOptions` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmTreeBuilderOptions
```

Options of [`XdmTreeBuilder`](Xslt.Xdm.XdmTreeBuilder.md) and its parsing helpers.

## Constructors

<a id="m-xdmtreebuilderoptions"></a>
### `XdmTreeBuilderOptions()`

```
public XdmTreeBuilderOptions();
```

## Properties

<a id="m-allowdtd"></a>
### `AllowDtd`

```
public bool AllowDtd { get; set; }
```

Allow DTDs (entities are expanded). Default false (DtdProcessing.Prohibit).

<a id="m-maxnodes"></a>
### `MaxNodes`

```
public long? MaxNodes { get; set; }
```

When set, parsing stops with XSEC0002 as soon as the tree has more nodes (elements, attributes, text, comments, processing instructions) than this. Null (default): unlimited, no counting.

<a id="m-standaloneroot"></a>
### `StandaloneRoot`

```
public bool StandaloneRoot { get; set; }
```

Build a tree whose root is the single top-level node itself (element, text, comment, processing instruction or attribute) instead of a document node: the root has no parent, `root()` returns it and a rooted path `/` on it raises XPDY0050. Exactly one top-level node must be added before [`XdmTreeBuilder.Complete()`](Xslt.Xdm.XdmTreeBuilder.md#m-complete). Default false (document-rooted).

<a id="m-stripwhitespace"></a>
### `StripWhitespace`

```
public bool StripWhitespace { get; set; }
```

Drop whitespace-only text nodes while parsing. Default false (strip nothing).
