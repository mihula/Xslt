# `XsltExecutable` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltExecutable
```

A compiled stylesheet. Immutable and safe to share between threads; each run uses its own [`XsltTransformation`](Xslt.XsltTransformation.md).

## Properties

<a id="m-streamability"></a>
### `Streamability`

```
public StreamabilityReport Streamability { get; }
```

The streamability verdicts of this stylesheet's constructs (XSLT 3.0): which template rules of streamable modes, accumulators and `xsl:source-document` instructions the analysis accepts. Empty unless the stylesheet was compiled at XSLT 3.0 with [`XsltCompilerOptions.EnableStreamabilityAnalysis`](Xslt.XsltCompilerOptions.md#m-enablestreamabilityanalysis) or [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) set; with only the latter nothing is thrown for a rejected construct, the report says so. Each entry also says whether the construct runs on the streaming cursor or falls back to memory and why ([`StreamabilityEntry.Execution`](Xslt.StreamabilityEntry.md#m-execution)), which is what [`XsltCompilerOptions.RequireStreamedExecution`](Xslt.XsltCompilerOptions.md#m-requirestreamedexecution) checks.

## Methods

<a id="m-createtransformation"></a>
### `CreateTransformation()`

```
public XsltTransformation CreateTransformation();
```

Creates the per-run state (cheap).

<a id="m-transform-iitem-cancellationtoken"></a>
### `Transform(IItem, CancellationToken)`

```
public XdmResult Transform(IItem input, CancellationToken token = default);
```

As [`XsltExecutable.Transform(Uri, CancellationToken)`](#m-transform-uri-cancellationtoken) with `input` (a node or any item) as the initial context item.

**Parameters**

- `input`: The initial context item.
- `token`: Cancels the transformation.

**Returns**

The result of the transformation.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `input` is `null`.

<a id="m-transform-uri-cancellationtoken"></a>
### `Transform(Uri, CancellationToken)`

```
public XdmResult Transform(Uri inputLocation, CancellationToken token = default);
```

Convenience for the common run: parses the `file:` document at `inputLocation` (DTDs prohibited), uses it as the initial context item and transforms. The host named the file, so it is not checked against the policy (as with [`XsltCompiler.Compile(Uri, CancellationToken)`](Xslt.XsltCompiler.md#m-compile-uri-cancellationtoken)); use [`XsltExecutable.CreateTransformation()`](#m-createtransformation) for anything else (parameters, mode, resolvers).

**Parameters**

- `inputLocation`: The absolute `file:` URI of the input document; it is also the base URI of the parsed document.
- `token`: Cancels the transformation.

**Returns**

The result of the transformation.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `inputLocation` is `null`.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception): `inputLocation` is not an absolute `file:` URI.

<a id="m-transform-stream-uri-cancellationtoken"></a>
### `Transform(Stream, Uri, CancellationToken)`

```
public XdmResult Transform(Stream input, Uri? baseUri = null, CancellationToken token = default);
```

As [`XsltExecutable.Transform(Uri, CancellationToken)`](#m-transform-uri-cancellationtoken) for a document read from `input`; `baseUri` (default: none) is its base URI. `token` also stops the parse of the input (`XSEC0004`, polled every 256 reads).

**Parameters**

- `input`: The stream with the input XML document.
- `baseUri`: The base URI of the input document, or `null` for none.
- `token`: Cancels the parse of the input and the transformation.

**Returns**

The result of the transformation.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `input` is `null`.
