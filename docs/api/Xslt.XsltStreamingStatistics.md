# `XsltStreamingStatistics` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltStreamingStatistics
```

T9: what the streaming executor did during one transformation. The differential gate of the conformance runner (`XsltRunner --streaming-execution`) reads it to report how many tests actually ran through the streamed path. Filled by the executor of `Streaming/Execution` (T3); stays empty while [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) is off.

## Constructors

<a id="m-xsltstreamingstatistics"></a>
### `XsltStreamingStatistics()`

```
public XsltStreamingStatistics();
```

## Properties

<a id="m-refusedreason"></a>
### `RefusedReason`

```
public string? RefusedReason { get; internal set; }
```

Reason the streamed path was refused (the transformation then ran in memory), or null.

<a id="m-refusedreasons"></a>
### `RefusedReasons`

```
public IReadOnlyDictionary<string, int> RefusedReasons { get; }
```

T3: how often each refusal reason occurred (a construct that was not executed streamed).

<a id="m-streamed"></a>
### `Streamed`

```
public bool Streamed { get; internal set; }
```

True when at least one construct of the transformation was executed through the streaming cursor.

<a id="m-streamedconstructs"></a>
### `StreamedConstructs`

```
public int StreamedConstructs { get; internal set; }
```

Number of constructs executed through the streaming cursor.
