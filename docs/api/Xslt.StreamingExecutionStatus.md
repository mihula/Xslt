# `StreamingExecutionStatus` enum

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public enum StreamingExecutionStatus
```

Whether a construct of the report runs on the streaming cursor (as far as the compiler can tell before any run).

## Members

| Name | Value | Description |
| --- | --- | --- |
| <a id="m-inmemory"></a>`InMemory` | 2 | The construct runs in memory, exactly as if it were not declared streamable; [`StreamabilityEntry.FallbackReason`](Xslt.StreamabilityEntry.md#m-fallbackreason) says why. |
| <a id="m-notapplicable"></a>`NotApplicable` | 0 | The construct is not declared streamable (for example an `xsl:source-document` without `streamable="yes"`): there is nothing to stream. |
| <a id="m-streamed"></a>`Streamed` | 1 | The construct runs on the streaming cursor (bounded memory). |
