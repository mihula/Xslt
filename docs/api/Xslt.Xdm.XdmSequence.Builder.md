# `XdmSequence.Builder` struct

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public struct Builder
```

Mutable flattening builder. Use as a local (never copy it). Temporary growth uses ArrayPool\<IItem\>; [`Builder.ToSequence()`](#m-tosequence) produces an exact-size array and returns the pooled buffer.

## Properties

<a id="m-count"></a>
### `Count`

```
public int Count { get; }
```

The number of items added so far.

## Methods

<a id="m-add-iitem"></a>
### `Add(IItem)`

```
public void Add(IItem item);
```

Appends one item.

**Parameters**

- `item`: The item to append.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `item` is `null`.

<a id="m-add-isequence"></a>
### `Add(ISequence)`

```
public void Add(ISequence s);
```

Adds an item (as a singleton) or flattens a sequence.

**Parameters**

- `s`: The item or sequence to add.

<a id="m-addrange-readonlyspan-iitem"></a>
### `AddRange(ReadOnlySpan<IItem>)`

```
public void AddRange(ReadOnlySpan<IItem> items);
```

Appends all items of a span.

**Parameters**

- `items`: The items to append.

<a id="m-addrange-xdmsequence"></a>
### `AddRange(XdmSequence)`

```
public void AddRange(XdmSequence s);
```

Appends all items of a sequence.

**Parameters**

- `s`: The sequence whose items are appended.

<a id="m-clear"></a>
### `Clear()`

```
public void Clear();
```

Discards the content and returns any pooled buffer.

<a id="m-tosequence"></a>
### `ToSequence()`

```
public XdmSequence ToSequence();
```

Produces the sequence and resets the builder (releasing the pooled buffer).
