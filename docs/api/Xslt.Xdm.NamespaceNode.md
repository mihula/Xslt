# `NamespaceNode` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class NamespaceNode : ItemBase, IEquatable<NamespaceNode>, INode
```

A namespace node, produced only by the (optional, deprecated in XPath 2.0) `namespace::` axis. The document tree does not store namespace nodes; one is materialised on demand for an (element, prefix) pair. Identity is that pair, so the same prefix on two different elements yields two different nodes. Name: Local = prefix (empty for the default namespace, which has no name); string value = namespace URI. Document order: after its element, before the element's attributes and children, and among the element's namespace nodes by ordinal prefix.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IEquatable<NamespaceNode>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [`INode`](Xslt.Xdm.INode.md)

## Properties

<a id="m-attributes"></a>
### `Attributes`

```
public IEnumerable<INode> Attributes { get; }
```

The attribute nodes of an element (empty for other kinds).

<a id="m-children"></a>
### `Children`

```
public IEnumerable<INode> Children { get; }
```

Children (document/element only; empty otherwise). Attributes excluded.

<a id="m-element"></a>
### `Element`

```
public XdmNode Element { get; }
```

The element the namespace node belongs to.

<a id="m-hasname"></a>
### `HasName`

```
public bool HasName { get; }
```

True when the node has a name (element, attribute, processing instruction; namespace nodes with a non-empty prefix).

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

<a id="m-prefix"></a>
### `Prefix`

```
public string Prefix { get; }
```

The prefix; empty for the default namespace.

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

<a id="m-uri"></a>
### `Uri`

```
public string Uri { get; }
```

The namespace URI; this is also the string value.

## Methods

<a id="m-comparedocumentorder-inode"></a>
### `CompareDocumentOrder(INode)`

```
public int CompareDocumentOrder(INode other);
```

Total order across all nodes: same tree by document order, different trees stable by tree id.

<a id="m-equals-namespacenode"></a>
### `Equals(NamespaceNode)`

```
public bool Equals(NamespaceNode? o);
```

True when both are the same namespace node (same element and prefix).

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? o);
```

Overrides or implements `object.Equals`.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-issamenode-inode"></a>
### `IsSameNode(INode)`

```
public bool IsSameNode(INode other);
```

True when both are the same node (node identity, the `is` operator).

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
