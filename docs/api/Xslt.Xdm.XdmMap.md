# `XdmMap` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmMap : XdmFunctionItem
```

An XDM map (XPath 3.1 section 2.1.1): an immutable collection of entries from atomic keys to sequences. A map is a function item of arity 1 (the key to the value, the empty sequence for an absent key). Keys are compared with `op:same-key` (`MapKeyComparer`); the original key item is kept. Entries iterate in insertion order (the order is implementation-dependent in the specification).

Inherits from [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Properties

<a id="m-arity"></a>
### `Arity`

```
public override int Arity { get; }
```

Always 1: a map is a function from a key to a value.

<a id="m-entries"></a>
### `Entries`

```
public IReadOnlyList<XdmMap.Entry> Entries { get; }
```

The entries in insertion order.

<a id="m-keys"></a>
### `Keys`

```
public IEnumerable<IAtomicValue> Keys { get; }
```

The keys.

<a id="m-size"></a>
### `Size`

```
public int Size { get; }
```

The number of entries.

<a id="m-values"></a>
### `Values`

```
public IEnumerable<ISequence> Values { get; }
```

The values, in the order of [`XdmMap.Keys`](#m-keys).

## Methods

<a id="m-containskey-iatomicvalue"></a>
### `ContainsKey(IAtomicValue)`

```
public bool ContainsKey(IAtomicValue key);
```

True when the map has an entry for the key (keys are compared with the XDM 3.1 same-key rule).

<a id="m-get-iatomicvalue"></a>
### `Get(IAtomicValue)`

```
public ISequence Get(IAtomicValue key);
```

The value for `key`, the empty sequence when absent.

<a id="m-invoke-readonlyspan-isequence-dynamiccontext"></a>
### `Invoke(ReadOnlySpan<ISequence>, DynamicContext)`

```
public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx);
```

Returns the value for the key given as the argument (a single atomic value, else XPTY0004), or the empty sequence when there is none.

<a id="m-put-iatomicvalue-isequence"></a>
### `Put(IAtomicValue, ISequence)`

```
public XdmMap Put(IAtomicValue key, ISequence value);
```

A map with the entry added; an existing entry for the same key is replaced (keeping its position and the new key item).

<a id="m-remove-iatomicvalue"></a>
### `Remove(IAtomicValue)`

```
public XdmMap Remove(IAtomicValue key);
```

A map without the entry for `key` (the same map when absent).

<a id="m-tryget-iatomicvalue-isequence"></a>
### `TryGet(IAtomicValue, ISequence)`

```
public bool TryGet(IAtomicValue key, out ISequence value);
```

Gets the value for the key; returns false when there is no entry.

## Fields

<a id="m-empty"></a>
### `Empty`

```
public static readonly XdmMap Empty;
```

The map without entries.

## Nested types

- [`XdmMap.Builder`](Xslt.Xdm.XdmMap.Builder.md): Mutable builder for constructors: collects entries, rejecting duplicate keys.
- [`XdmMap.Entry`](Xslt.Xdm.XdmMap.Entry.md): One entry; [`Entry.Order`](Xslt.Xdm.XdmMap.Entry.md#m-order) is the insertion index used for deterministic iteration.
