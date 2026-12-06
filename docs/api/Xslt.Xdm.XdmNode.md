# `XdmNode` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmNode : ItemBase, IEquatable<XdmNode>, INode
```

Lightweight handle (document + index) onto a node of an [`XdmDocument`](Xslt.Xdm.XdmDocument.md). Equality is by (document, index).

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IEquatable<XdmNode>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [`INode`](Xslt.Xdm.INode.md)

## Properties

<a id="m-attributes"></a>
### `Attributes`

```
public IEnumerable<INode> Attributes { get; }
```

The attribute nodes of an element (empty for other kinds).

<a id="m-baseuri"></a>
### `BaseUri`

```
public string? BaseUri { get; }
```

The base URI of the document the node is in; null when unknown.

<a id="m-children"></a>
### `Children`

```
public IEnumerable<INode> Children { get; }
```

Children (document/element only; empty otherwise). Attributes excluded.

<a id="m-document"></a>
### `Document`

```
public XdmDocument Document { get; }
```

The tree the node is in.

<a id="m-hasname"></a>
### `HasName`

```
public bool HasName { get; }
```

True when the node has a name (element, attribute, processing instruction; namespace nodes with a non-empty prefix).

<a id="m-index"></a>
### `Index`

```
public int Index { get; }
```

The position of the node in document order within [`XdmNode.Document`](#m-document).

<a id="m-isnilled"></a>
### `IsNilled`

```
public bool IsNilled { get; }
```

True when this element is nilled (xsi:nil="true" validated against a nillable declaration).

<a id="m-kind"></a>
### `Kind`

```
public NodeKind Kind { get; }
```

The node kind.

<a id="m-name"></a>
### `Name`

```
public QName Name { get; }
```

Node name; default(QName) for document/text/comment nodes. PI: Local = target. Namespace node: Local = prefix.

<a id="m-parent"></a>
### `Parent`

```
public INode? Parent { get; }
```

The parent node, or null for a root.

<a id="m-root"></a>
### `Root`

```
public XdmNode Root { get; }
```

The root of the tree the node is in.

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

The string value of the item (nodes: XDM string-value; atomics: canonical lexical form).

<a id="m-typedvalue"></a>
### `TypedValue`

```
public IAtomicValue TypedValue { get; }
```

Typed value as xs:untypedAtomic (no schema types).

## Methods

<a id="m-ancestors"></a>
### `Ancestors()`

```
public IEnumerable<INode> Ancestors();
```

Nearest ancestor first.

<a id="m-ancestorsorself"></a>
### `AncestorsOrSelf()`

```
public IEnumerable<INode> AncestorsOrSelf();
```

The node followed by its ancestors, nearest first.

<a id="m-comparedocumentorder-inode"></a>
### `CompareDocumentOrder(INode)`

```
public int CompareDocumentOrder(INode other);
```

Total order across all nodes: same tree by document order, different trees stable by tree id.

<a id="m-descendants"></a>
### `Descendants()`

```
public IEnumerable<INode> Descendants();
```

The descendants in document order (without attributes and without the node itself).

<a id="m-descendantsorself"></a>
### `DescendantsOrSelf()`

```
public IEnumerable<INode> DescendantsOrSelf();
```

The node followed by its descendants in document order.

<a id="m-equals-xdmnode"></a>
### `Equals(XdmNode)`

```
public bool Equals(XdmNode? o);
```

True when both are the same node of the same tree.

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? o);
```

Overrides or implements `object.Equals`.

<a id="m-following"></a>
### `Following()`

```
public IEnumerable<INode> Following();
```

The nodes after this one in document order that are not descendants (the `following` axis).

<a id="m-followingsiblings"></a>
### `FollowingSiblings()`

```
public IEnumerable<INode> FollowingSiblings();
```

The following siblings in document order.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-inscopenamespaces"></a>
### `InScopeNamespaces()`

```
public IEnumerable<(string, string)> InScopeNamespaces();
```

In-scope namespaces of an element (including the implicit xml prefix). Empty for other kinds.

<a id="m-issamenode-inode"></a>
### `IsSameNode(INode)`

```
public bool IsSameNode(INode other);
```

True when both are the same node (node identity, the `is` operator).

<a id="m-preceding"></a>
### `Preceding()`

```
public IEnumerable<INode> Preceding();
```

Reverse document order, ancestors and attributes excluded.

<a id="m-precedingsiblings"></a>
### `PrecedingSiblings()`

```
public IEnumerable<INode> PrecedingSiblings();
```

Nearest sibling first (reverse document order).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
