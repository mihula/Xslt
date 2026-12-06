# `StreamNode` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class StreamNode : ItemBase, IEquatable<StreamNode>, INode
```

Lightweight handle onto a node of a [`StreamingCursor`](Xslt.Xdm.StreamingCursor.md). See the design notes in StreamingCursor.cs for the validity rules: text/comment/PI handles die when the cursor moves; element/document handles live while the element is open; attribute handles live while their owner is open. Every member except identity operations ([`StreamNode.CompareDocumentOrder(INode)`](#m-comparedocumentorder-inode), [`StreamNode.IsSameNode(INode)`](#m-issamenode-inode), [`StreamNode.IsAlive`](#m-isalive), [`StreamNode.Kind`](#m-kind)) throws XPathDynamicException XTDE3365 on a dead handle.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Implements [`IEquatable<StreamNode>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [`INode`](Xslt.Xdm.INode.md)

## Properties

<a id="m-attributes"></a>
### `Attributes`

```
public IEnumerable<INode> Attributes { get; }
```

Only while this element is the current node.

<a id="m-children"></a>
### `Children`

```
public IEnumerable<INode> Children { get; }
```

Forward-only; only while this node is the current node, and invalidates what it walks past.

<a id="m-depth"></a>
### `Depth`

```
public int Depth { get; }
```

The depth of the node below the document node.

<a id="m-hasname"></a>
### `HasName`

```
public bool HasName { get; }
```

True for elements, attributes and processing instructions.

<a id="m-isalive"></a>
### `IsAlive`

```
public bool IsAlive { get; }
```

False once the cursor has moved past the node: its members then throw.

<a id="m-isconsumed"></a>
### `IsConsumed`

```
public bool IsConsumed { get; }
```

True when this element handle's subtree was already consumed (Consume\*, Materialize\*, CopyTo); such a handle cannot be consumed again.

<a id="m-iscurrentnode"></a>
### `IsCurrentNode`

```
public bool IsCurrentNode { get; }
```

True if this is the node the cursor is positioned on right now.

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

The node name; throws when the node is no longer alive.

<a id="m-parent"></a>
### `Parent`

```
public INode? Parent { get; }
```

The parent node, or null for a root.

<a id="m-position"></a>
### `Position`

```
public int Position { get; }
```

1-based position among all siblings at the time the node was reached (0 for attributes).

<a id="m-sequencenumber"></a>
### `SequenceNumber`

```
public long SequenceNumber { get; }
```

Global document-order sequence number (unique per cursor).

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

<a id="m-comparedocumentorder-inode"></a>
### `CompareDocumentOrder(INode)`

```
public int CompareDocumentOrder(INode other);
```

Total order across all nodes: same tree by document order, different trees stable by tree id.

<a id="m-consumestringvalue"></a>
### `ConsumeStringValue()`

```
public string ConsumeStringValue();
```

Consumes this element and returns its string value.

<a id="m-equals-streamnode"></a>
### `Equals(StreamNode)`

```
public bool Equals(StreamNode? o);
```

True when both are the same node of the same cursor.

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

<a id="m-materialize"></a>
### `Materialize()`

```
public XdmDocument Materialize();
```

Bounded materialization of just this node's subtree (requires [`StreamingOptions.SubtreeBuffering`](Xslt.Xdm.StreamingOptions.md#m-subtreebuffering)). Consumes the subtree from the stream; the returned document contains the element as its only child.

<a id="m-requirecurrent"></a>
### `RequireCurrent()`

```
public void RequireCurrent();
```

Throws XTDE3365 unless this handle is the cursor's current node and not yet consumed.

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
