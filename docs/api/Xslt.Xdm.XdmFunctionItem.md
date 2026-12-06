# `XdmFunctionItem` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class XdmFunctionItem : ItemBase
```

A function item (XPath 3.0): a named function reference, an inline function, a partial application, a host function, and maps and arrays. A function item is a single XDM item. `Call` applies the coercion rules to arguments and result; [`XdmFunctionItem.Invoke(ReadOnlySpan<ISequence>, DynamicContext)`](#m-invoke-readonlyspan-isequence-dynamiccontext) is the raw body and receives arguments that already have the declared types.

Inherits from [`ItemBase`](Xslt.Xdm.ItemBase.md)

Derived in this API by [`XdmArray`](Xslt.Xdm.XdmArray.md), [`XdmMap`](Xslt.Xdm.XdmMap.md)

## Properties

<a id="m-arity"></a>
### `Arity`

```
public abstract int Arity { get; }
```

The number of arguments.

<a id="m-name"></a>
### `Name`

```
public virtual QName? Name { get; }
```

The function name, or null for an anonymous function.

<a id="m-stringvalue"></a>
### `StringValue`

```
public override string StringValue { get; }
```

A function item has no string value (FOTY0014).

## Methods

<a id="m-call-isequence-dynamiccontext"></a>
### `Call(ISequence[], DynamicContext)`

```
public ISequence Call(ISequence[] args, DynamicContext ctx);
```

Convenience for hosts: `Call` with an array.

<a id="m-call-readonlyspan-isequence-dynamiccontext"></a>
### `Call(ReadOnlySpan<ISequence>, DynamicContext)`

```
public ISequence Call(ReadOnlySpan<ISequence> args, DynamicContext ctx);
```

Dynamic function call: coerces each argument to the declared parameter type, invokes, and coerces the result to the declared result type (XPath 3.1 section 3.1.5.2). `args` must have [`XdmFunctionItem.Arity`](#m-arity) elements.

<a id="m-invoke-readonlyspan-isequence-dynamiccontext"></a>
### `Invoke(ReadOnlySpan<ISequence>, DynamicContext)`

```
public abstract ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx);
```

Runs the function with arguments of the declared parameter types; the result is of the declared result type unless the item is untyped.
