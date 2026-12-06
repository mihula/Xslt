# `XdmDocument` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmDocument
```

Immutable XDM tree in struct-of-arrays form. Nodes are numbered in document order: an element is followed by its attributes, then by its children's subtrees. Hence a node's subtree is the index range (i, End\[i\]) and document order is index order.

## Properties

<a id="m-baseuri"></a>
### `BaseUri`

```
public string? BaseUri { get; set; }
```

The base URI of the document node; null when unknown.

<a id="m-entitybaseuris"></a>
### `EntityBaseUris`

```
public IReadOnlyDictionary<int, string>? EntityBaseUris { get; internal set; }
```

Elements read from an external entity, by node index: the entity's URI is their base URI (before any xml:base); null when there are none.

<a id="m-hastypeannotations"></a>
### `HasTypeAnnotations`

```
public bool HasTypeAnnotations { get; }
```

True when any node carries a schema type annotation.

<a id="m-id"></a>
### `Id`

```
public int Id { get; }
```

Creation counter used to order nodes of different trees stably.

<a id="m-nodocumenturi"></a>
### `NoDocumentUri`

```
public bool NoDocumentUri { get; set; }
```

True for a document that has a base URI but was not retrieved from a location (fn:parse-xml): fn:document-uri() is then empty.

<a id="m-nodecount"></a>
### `NodeCount`

```
public int NodeCount { get; }
```

The number of nodes in the tree.

<a id="m-root"></a>
### `Root`

```
public XdmNode Root { get; }
```

The document node (or the standalone root when the tree was built with [`XdmTreeBuilderOptions.StandaloneRoot`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-standaloneroot)).

## Methods

<a id="m-getnode-int"></a>
### `GetNode(int)`

```
public XdmNode GetNode(int index);
```

The node with the given index in document order.

<a id="m-isnilled-int"></a>
### `IsNilled(int)`

```
public bool IsNilled(int index);
```

True when the element is nilled.
