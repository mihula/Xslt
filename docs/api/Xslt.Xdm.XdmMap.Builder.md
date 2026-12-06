# `XdmMap.Builder` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class Builder
```

Mutable builder for constructors: collects entries, rejecting duplicate keys.

## Constructors

<a id="m-builder"></a>
### `Builder()`

```
public Builder();
```

## Properties

<a id="m-count"></a>
### `Count`

```
public int Count { get; }
```

The number of entries added so far.

## Methods

<a id="m-set-iatomicvalue-isequence"></a>
### `Set(IAtomicValue, ISequence)`

```
public void Set(IAtomicValue key, ISequence value);
```

Adds or replaces an entry.

<a id="m-tomap"></a>
### `ToMap()`

```
public XdmMap ToMap();
```

Creates the immutable map.

<a id="m-tryadd-iatomicvalue-isequence"></a>
### `TryAdd(IAtomicValue, ISequence)`

```
public bool TryAdd(IAtomicValue key, ISequence value);
```

Adds an entry; false when the key is already present (nothing changes).
