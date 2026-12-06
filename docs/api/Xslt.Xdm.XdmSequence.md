# `XdmSequence` struct

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public readonly struct XdmSequence : IEquatable<XdmSequence>, ISequence
```

High-performance value-type XDM sequence. Representation: empty (default), a single item, or a slice (array + offset + length, length \>= 2). Always flat. No allocation for 0 or 1 items; slicing is O(1) and shares the array.

Implements [`IEquatable<XdmSequence>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1), [`ISequence`](Xslt.Xdm.ISequence.md)

## Properties

<a id="m-count"></a>
### `Count`

```
public int Count { get; }
```

Number of items.

<a id="m-empty"></a>
### `Empty`

```
public static XdmSequence Empty { get; }
```

The empty sequence (same as `default` and `[]`).

<a id="m-first"></a>
### `First`

```
public IItem First { get; }
```

First item; throws on an empty sequence.

<a id="m-isempty"></a>
### `IsEmpty`

```
public bool IsEmpty { get; }
```

True for the empty sequence.

<a id="m-this-int"></a>
### `this[int]`

```
public IItem this[int index] { get; }
```

The item at the 0-based `index`; throws [`ArgumentOutOfRangeException`](https://learn.microsoft.com/dotnet/api/system.argumentoutofrangeexception) when out of range.

## Methods

<a id="m-concat-isequence"></a>
### `Concat(ISequence)`

```
public XdmSequence Concat(ISequence other);
```

The items of this sequence followed by those of `other`.

**Parameters**

- `other`: The sequence to append.

**Returns**

The items of this sequence followed by those of `other`.

<a id="m-concat-xdmsequence"></a>
### `Concat(XdmSequence)`

```
public XdmSequence Concat(XdmSequence other);
```

Flat concatenation. Returns an operand unchanged when the other is empty; otherwise allocates one exact-size array.

**Parameters**

- `other`: The sequence to append.

**Returns**

The items of this sequence followed by those of `other`.

<a id="m-copyto-iitem-int"></a>
### `CopyTo(IItem[], int)`

```
public void CopyTo(IItem[] destination, int index);
```

Copies the items into the array starting at `index`.

**Parameters**

- `destination`: The array that receives the items.
- `index`: The 0-based index in `destination` of the first copied item.

<a id="m-create-readonlyspan-iitem"></a>
### `Create(ReadOnlySpan<IItem>)`

```
public static XdmSequence Create(ReadOnlySpan<IItem> items);
```

Copies the items into a new exact-size array (0/1 items do not allocate).

**Parameters**

- `items`: The items to copy.

**Returns**

A sequence with the items in the same order.

<a id="m-equals-xdmsequence"></a>
### `Equals(XdmSequence)`

```
public bool Equals(XdmSequence other);
```

True when both sequences are the same value (same array and range, or the same single item).

**Parameters**

- `other`: The sequence to compare with.

**Returns**

`true` when both have the same number of items and every pair is the same item instance.

<a id="m-equals-object"></a>
### `Equals(object)`

```
public override bool Equals(object? obj);
```

True when `obj` is an [`XdmSequence`]() equal to this one (see [`XdmSequence.Equals(XdmSequence)`](#m-equals-xdmsequence)).

**Parameters**

- `obj`: The object to compare with.

**Returns**

`true` when the objects are equal.

<a id="m-firstordefault"></a>
### `FirstOrDefault()`

```
public IItem? FirstOrDefault();
```

The first item, or null for the empty sequence.

<a id="m-from-isequence"></a>
### `From(ISequence)`

```
public static XdmSequence From(ISequence sequence);
```

Converts any [`ISequence`](Xslt.Xdm.ISequence.md) (same as [`XdmSequenceExtensions.ToXdm(ISequence)`](Xslt.Xdm.XdmSequenceExtensions.md#m-toxdm-isequence)).

**Parameters**

- `sequence`: The sequence to convert.

**Returns**

The same items as an [`XdmSequence`]().

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `sequence` is `null`.

<a id="m-fromarray-iitem"></a>
### `FromArray(IItem[])`

```
public static XdmSequence FromArray(IItem[] items);
```

Wraps (does not copy) the array; the caller must not mutate it afterwards.

**Parameters**

- `items`: The array to wrap.

**Returns**

A sequence over the array.

<a id="m-getenumerator"></a>
### `GetEnumerator()`

```
public XdmSequence.Enumerator GetEnumerator();
```

Returns the allocation-free enumerator of the items.

<a id="m-gethashcode"></a>
### `GetHashCode()`

```
public override int GetHashCode();
```

Overrides or implements `object.GetHashCode`.

<a id="m-of-iitem"></a>
### `Of(IItem)`

```
public static XdmSequence Of(IItem item);
```

A one-item sequence (no allocation).

**Parameters**

- `item`: The item.

**Returns**

A sequence that holds `item`.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `item` is `null`.

<a id="m-single"></a>
### `Single()`

```
public IItem Single();
```

The only item; throws [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) unless the sequence holds exactly one item.

<a id="m-singlestring"></a>
### `SingleString()`

```
public string SingleString();
```

The string value of the only item (`Single().StringValue`); throws [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) unless the sequence holds exactly one item.

<a id="m-subsequence-int"></a>
### `Subsequence(int)`

```
public XdmSequence Subsequence(int start);
```

The items from the 0-based `start` to the end.

**Parameters**

- `start`: The 0-based index of the first item.

**Returns**

The items from `start` to the end, or the empty sequence.

<a id="m-subsequence-int-int"></a>
### `Subsequence(int, int)`

```
public XdmSequence Subsequence(int start, int length);
```

O(1) slice sharing the backing array. Out-of-range requests are clamped.

**Parameters**

- `start`: The 0-based index of the first item; a negative value shortens the length by its amount and starts at 0.
- `length`: The number of items.

**Returns**

The items in range, or the empty sequence.

<a id="m-toarray"></a>
### `ToArray()`

```
public IItem[] ToArray();
```

Copies the items into a new array.

<a id="m-tosequence"></a>
### `ToSequence()`

```
public ISequence ToSequence();
```

Converts to the classic ISequence representation (Seq.Empty / the item itself / ArraySequence).

<a id="m-tostringvalue-string"></a>
### `ToStringValue(string)`

```
public string ToStringValue(string separator = " ");
```

The string values of the items joined with `separator` (default one space); empty for the empty sequence. Not the XPath `fn:string`.

**Parameters**

- `separator`: The text between the string values.

**Returns**

The joined string values.

<a id="m-trygetfirst-iitem"></a>
### `TryGetFirst(IItem)`

```
public bool TryGetFirst(out IItem item);
```

Gets the first item; returns false when the sequence is empty.

**Parameters**

- `item`: Receives the first item; `null` when the sequence is empty.

**Returns**

`true` when the sequence is not empty.

<a id="m-trygetsingle-iitem"></a>
### `TryGetSingle(IItem)`

```
public bool TryGetSingle(out IItem item);
```

True when the sequence holds exactly one item.

**Parameters**

- `item`: Receives the item; `null` unless the sequence holds exactly one item.

**Returns**

`true` when the sequence holds exactly one item.

## Operators

<a id="m-operator"></a>
### `operator !=`

```
public static bool operator !=(XdmSequence a, XdmSequence b);
```

Negation of `==`.

**Parameters**

- `a`: The first sequence.
- `b`: The second sequence.

**Returns**

`true` when the sequences are not equal.

<a id="m-operator-2"></a>
### `operator ==`

```
public static bool operator ==(XdmSequence a, XdmSequence b);
```

Equality as in [`XdmSequence.Equals(XdmSequence)`](#m-equals-xdmsequence); it is not the XPath `=` comparison.

**Parameters**

- `a`: The first sequence.
- `b`: The second sequence.

**Returns**

`true` when the sequences are equal.

<a id="m-implicit-operator-xdmsequence-itembase"></a>
### `implicit operator XdmSequence(ItemBase)`

```
public static implicit operator XdmSequence(ItemBase item);
```

C# forbids user-defined conversions from interfaces, so the implicit conversion is defined from [`ItemBase`](Xslt.Xdm.ItemBase.md) (all built-in items derive from it); for an [`IItem`](Xslt.Xdm.IItem.md) use [`XdmSequence.Of(IItem)`](#m-of-iitem) or ToXdm().

**Parameters**

- `item`: The item.

**Returns**

A one-item sequence.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `item` is `null`.

## Nested types

- [`XdmSequence.Builder`](Xslt.Xdm.XdmSequence.Builder.md): Mutable flattening builder.
- [`XdmSequence.Enumerator`](Xslt.Xdm.XdmSequence.Enumerator.md): Allocation-free enumerator of an [`XdmSequence`]().
