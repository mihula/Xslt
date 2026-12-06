# `INode` interface

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public interface INode : IItem
```

An XDM node: document, element, attribute, text, comment, processing instruction or namespace node.

Extends [`IItem`](Xslt.Xdm.IItem.md)

Implemented in this API by [`NamespaceNode`](Xslt.Xdm.NamespaceNode.md), [`StreamNode`](Xslt.Xdm.StreamNode.md), [`XdmNode`](Xslt.Xdm.XdmNode.md)

## Properties

<a id="m-attributes"></a>
### `Attributes`

```
IEnumerable<INode> Attributes { get; }
```

The attribute nodes of an element (empty for other kinds).

<a id="m-children"></a>
### `Children`

```
IEnumerable<INode> Children { get; }
```

Children (document/element only; empty otherwise). Attributes excluded.

<a id="m-hasname"></a>
### `HasName`

```
bool HasName { get; }
```

True when the node has a name (element, attribute, processing instruction; namespace nodes with a non-empty prefix).

<a id="m-kind"></a>
### `Kind`

```
NodeKind Kind { get; }
```

The node kind.

<a id="m-name"></a>
### `Name`

```
QName Name { get; }
```

Node name; default(QName) for document/text/comment nodes. PI: Local = target. Namespace node: Local = prefix.

<a id="m-parent"></a>
### `Parent`

```
INode? Parent { get; }
```

The parent node, or null for a root.

<a id="m-typedvalue"></a>
### `TypedValue`

```
IAtomicValue TypedValue { get; }
```

Typed value as xs:untypedAtomic (no schema types).

## Methods

<a id="m-comparedocumentorder-inode"></a>
### `CompareDocumentOrder(INode)`

```
int CompareDocumentOrder(INode other);
```

Total order across all nodes: same tree by document order, different trees stable by tree id.

<a id="m-issamenode-inode"></a>
### `IsSameNode(INode)`

```
bool IsSameNode(INode other);
```

True when both are the same node (node identity, the `is` operator).
