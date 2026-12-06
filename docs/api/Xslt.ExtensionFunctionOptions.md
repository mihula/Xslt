# `ExtensionFunctionOptions` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionFunctionOptions
```

Per-function metadata set while registering ([`ExtensionFunctionSetBuilder`](Xslt.ExtensionFunctionSetBuilder.md)).

## Constructors

<a id="m-extensionfunctionoptions"></a>
### `ExtensionFunctionOptions()`

```
public ExtensionFunctionOptions();
```

## Methods

<a id="m-availableinusewhen-bool"></a>
### `AvailableInUseWhen(bool)`

```
public ExtensionFunctionOptions AvailableInUseWhen(bool value);
```

Overrides whether a call is allowed in `use-when`; the default is `Deterministic` and no use of the context.

<a id="m-calltimeout-timespan"></a>
### `CallTimeout(TimeSpan)`

```
public ExtensionFunctionOptions CallTimeout(TimeSpan timeout);
```

A time limit for one call, delivered cooperatively through [`ExtensionContext.CancellationToken`](Xslt.ExtensionContext.md#m-cancellationtoken) (linked with the run's token). Synchronous host code that ignores the token cannot be interrupted; a function that throws [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) because of it fails with XSEC0003. Default none.

<a id="m-description-string"></a>
### `Description(string)`

```
public ExtensionFunctionOptions Description(string text);
```

Text shown in [`ExtensionFunctionSet.Describe()`](Xslt.ExtensionFunctionSet.md#m-describe).

<a id="m-deterministic-bool"></a>
### `Deterministic(bool)`

```
public ExtensionFunctionOptions Deterministic(bool value = true);
```

The function has no side effects and depends only on its arguments, so the engine may call it any number of times, in any order, at compile time. Default false.

<a id="m-returns-string"></a>
### `Returns(string)`

```
public ExtensionFunctionOptions Returns(string sequenceType);
```

Declares the XDM result type (for example `xs:string*`) of a function that returns [`ISequence`](Xslt.Xdm.ISequence.md), [`XdmSequence`](Xslt.Xdm.XdmSequence.md) or a raw function; the result is checked against it (XPTY0004). Not allowed for results the mapping types itself.

<a id="m-streamability-extensionstreamability"></a>
### `Streamability(ExtensionStreamability)`

```
public ExtensionFunctionOptions Streamability(ExtensionStreamability value);
```

Declares the streamability for the streamability analysis (default [`ExtensionStreamability.Unclassified`](Xslt.ExtensionStreamability.md#m-unclassified)). [`ExtensionStreamability.Motionless`](Xslt.ExtensionStreamability.md#m-motionless) requires atomic parameters.

<a id="m-trusted-bool"></a>
### `Trusted(bool)`

```
public ExtensionFunctionOptions Trusted(bool value = true);
```

The function is trusted by the host to read resources through [`ExtensionContext.ResolveReadAccess(Uri)`](Xslt.ExtensionContext.md#m-resolvereadaccess-uri) and [`ExtensionContext.OpenRead(Uri)`](Xslt.ExtensionContext.md#m-openread-uri), which then apply the transformation's security policy. Without it those calls are denied (XEXT0003). Default false.

<a id="m-visibleindynamicevaluation-bool"></a>
### `VisibleInDynamicEvaluation(bool)`

```
public ExtensionFunctionOptions VisibleInDynamicEvaluation(bool value = true);
```

The function can be called from dynamically evaluated code (`xsl:evaluate`, `fn:transform`). Default false. The XSLT integration reads it.
