# `ExtensionFunctionDescriptor` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionFunctionDescriptor
```

One registered extension function (a delegate, or a raw function that may cover several arities) as the set reports it.

## Properties

<a id="m-availableinusewhen"></a>
### `AvailableInUseWhen`

```
public bool AvailableInUseWhen { get; }
```

A call is allowed in `use-when` (availability checks are always possible).

<a id="m-calltimeout"></a>
### `CallTimeout`

```
public TimeSpan? CallTimeout { get; }
```

The per-call time limit, or null.

<a id="m-description"></a>
### `Description`

```
public string? Description { get; }
```

Optional text for tooling; null when none was given.

<a id="m-deterministic"></a>
### `Deterministic`

```
public bool Deterministic { get; }
```

True when the host declared the function deterministic (the result depends only on the arguments).

<a id="m-displayname"></a>
### `DisplayName`

```
public string DisplayName { get; }
```

The XPath 3.x expanded name text with the arity or arity range, such as `Q{urn:a}f#1`.

<a id="m-israw"></a>
### `IsRaw`

```
public bool IsRaw { get; }
```

True for a function registered with `RawFunction`.

<a id="m-localname"></a>
### `LocalName`

```
public string LocalName { get; }
```

The local part of the function name.

<a id="m-maxarity"></a>
### `MaxArity`

```
public int MaxArity { get; }
```

The largest arity; negative for a variadic raw function.

<a id="m-minarity"></a>
### `MinArity`

```
public int MinArity { get; }
```

The smallest arity (for a delegate function the only one).

<a id="m-name"></a>
### `Name`

```
public QName Name { get; }
```

The expanded name.

<a id="m-namespace"></a>
### `Namespace`

```
public string Namespace { get; }
```

The namespace URI of the function name.

<a id="m-parametertypes"></a>
### `ParameterTypes`

```
public IReadOnlyList<string>? ParameterTypes { get; }
```

The XDM parameter types as text (`xs:string?`) of the largest arity, without the [`ExtensionContext`](Xslt.ExtensionContext.md); a `params` parameter is its item type followed by `...`; null for a raw function without a signature.

<a id="m-returntype"></a>
### `ReturnType`

```
public string? ReturnType { get; }
```

The XDM result type as text, or null for a raw function without a signature.

<a id="m-streamability"></a>
### `Streamability`

```
public ExtensionStreamability Streamability { get; }
```

The declared streamability (default [`ExtensionStreamability.Unclassified`](Xslt.ExtensionStreamability.md#m-unclassified)).

<a id="m-trusted"></a>
### `Trusted`

```
public bool Trusted { get; }
```

The function may read through [`ExtensionContext.ResolveReadAccess(Uri)`](Xslt.ExtensionContext.md#m-resolvereadaccess-uri).

<a id="m-usescontext"></a>
### `UsesContext`

```
public bool UsesContext { get; }
```

The function receives an [`ExtensionContext`](Xslt.ExtensionContext.md) and therefore depends on the focus.

<a id="m-visibleindynamicevaluation"></a>
### `VisibleInDynamicEvaluation`

```
public bool VisibleInDynamicEvaluation { get; }
```

True when `xsl:evaluate` (dynamically evaluated expressions) may call the function.
