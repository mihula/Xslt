# `XdmArray` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmArray : XdmFunctionItem
```

An XDM array (XPath 3.1 section 2.1.2): an immutable list of members, each a sequence (possibly empty or of several items). An array is a function item of arity 1 (position to member). Atomizing an array atomizes its members in order.

Inherits from [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md) > [`ItemBase`](Xslt.Xdm.ItemBase.md)

## Properties

<a id="m-arity"></a>
### `Arity`

```
public override int Arity { get; }
```

Always 1: an array is a function from a position to a member.

<a id="m-members"></a>
### `Members`

```
public IReadOnlyList<ISequence> Members { get; }
```

The members, in order.

<a id="m-size"></a>
### `Size`

```
public int Size { get; }
```

The number of members.

## Methods

<a id="m-get-long"></a>
### `Get(long)`

```
public ISequence Get(long position);
```

The member at the 1-based `position`; FOAY0001 when out of bounds.

<a id="m-invoke-readonlyspan-isequence-dynamiccontext"></a>
### `Invoke(ReadOnlySpan<ISequence>, DynamicContext)`

```
public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx);
```

Returns the member at the 1-based position given as the argument (a single xs:integer, else XPTY0004); raises FOAY0001 when it is out of range.

<a id="m-of-ienumerable-isequence"></a>
### `Of(IEnumerable<ISequence>)`

```
public static XdmArray Of(IEnumerable<ISequence> members);
```

Creates an array whose members are the given sequences.

## Fields

<a id="m-empty"></a>
### `Empty`

```
public static readonly XdmArray Empty;
```

The array without members.
