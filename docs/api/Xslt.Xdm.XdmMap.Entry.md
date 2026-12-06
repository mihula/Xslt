# `XdmMap.Entry` record struct

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public readonly record struct Entry : IEquatable<XdmMap.Entry>
```

One entry; [`Entry.Order`](#m-order) is the insertion index used for deterministic iteration.

Implements [`IEquatable<XdmMap.Entry>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-entry-iatomicvalue-isequence-long"></a>
### `Entry(IAtomicValue, ISequence, long)`

```
public Entry(IAtomicValue Key, ISequence Value, long Order);
```

One entry; [`Entry.Order`](#m-order) is the insertion index used for deterministic iteration.

**Parameters**

- `Key`: The key; the original key item is kept.
- `Value`: The value, any sequence.
- `Order`: The insertion index of the entry.

## Properties

<a id="m-key"></a>
### `Key`

```
public IAtomicValue Key { get; init; }
```

The key; the original key item is kept.

<a id="m-order"></a>
### `Order`

```
public long Order { get; init; }
```

The insertion index of the entry.

<a id="m-value"></a>
### `Value`

```
public ISequence Value { get; init; }
```

The value, any sequence.
