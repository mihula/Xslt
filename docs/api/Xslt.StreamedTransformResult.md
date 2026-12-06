# `StreamedTransformResult` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class StreamedTransformResult
```

T11: what [`XsltTransformation.TransformTo()`](Xslt.XsltTransformation.md#m-transformto-textwriter) did with the principal result.

## Constructors

<a id="m-streamedtransformresult"></a>
### `StreamedTransformResult()`

```
public StreamedTransformResult();
```

## Properties

<a id="m-fallbackreason"></a>
### `FallbackReason`

```
public string? FallbackReason { get; internal init; }
```

Why the principal result was built in memory and serialized afterwards (identical output), or null when it was streamed.

<a id="m-streamed"></a>
### `Streamed`

```
public bool Streamed { get; internal init; }
```

True when the principal result was serialized incrementally while the transformation ran (no result tree was built).
