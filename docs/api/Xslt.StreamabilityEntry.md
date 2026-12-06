# `StreamabilityEntry` record

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed record StreamabilityEntry : IEquatable<StreamabilityEntry>
```

A construct (template rule of a streamable mode, streamable accumulator, `xsl:source-document`, ...) and its verdict.

Implements [`IEquatable<StreamabilityEntry>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-streamabilityentry-string-int-streamabilityverdict"></a>
### `StreamabilityEntry(string, int, StreamabilityVerdict)`

```
public StreamabilityEntry(string Construct, int Line, StreamabilityVerdict Verdict);
```

A construct (template rule of a streamable mode, streamable accumulator, `xsl:source-document`, ...) and its verdict.

**Parameters**

- `Construct`: A short description, for example `xsl:template match='order'` or `xsl:source-document href='a.xml'`.
- `Line`: The line of the construct in its stylesheet module, or 0 when unknown.
- `Verdict`: The verdict.

## Properties

<a id="m-construct"></a>
### `Construct`

```
public string Construct { get; init; }
```

A short description, for example `xsl:template match='order'` or `xsl:source-document href='a.xml'`.

<a id="m-execution"></a>
### `Execution`

```
public StreamingExecutionStatus Execution { get; init; }
```

Whether the construct runs on the streaming cursor. Decided at compile time from the same rules the executor applies, so it is the best case: a run can still fall back for a reason only the run knows (an href with a fragment, a document with a DOCTYPE, a sequence output), which [`XsltTransformation.StreamingStatistics`](Xslt.XsltTransformation.md#m-streamingstatistics) reports. Without [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) nothing is streamed.

<a id="m-fallbackreason"></a>
### `FallbackReason`

```
public string? FallbackReason { get; init; }
```

For [`StreamingExecutionStatus.InMemory`](Xslt.StreamingExecutionStatus.md#m-inmemory) a short reason such as `analysis-rejected`, `for-each-sort` or `streaming-execution-off`; otherwise null.

<a id="m-line"></a>
### `Line`

```
public int Line { get; init; }
```

The line of the construct in its stylesheet module, or 0 when unknown.

<a id="m-verdict"></a>
### `Verdict`

```
public StreamabilityVerdict Verdict { get; init; }
```

The verdict.
