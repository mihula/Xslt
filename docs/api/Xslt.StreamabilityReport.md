# `StreamabilityReport` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class StreamabilityReport
```

What the streamability analysis decided for a compiled stylesheet. Empty unless the stylesheet was compiled at XSLT 3.0 with [`XsltCompilerOptions.EnableStreamabilityAnalysis`](Xslt.XsltCompilerOptions.md#m-enablestreamabilityanalysis) or [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) set (the latter records the verdicts without raising XTSE3430, which is what a host wants to inspect the result).

## Properties

<a id="m-allaccepted"></a>
### `AllAccepted`

```
public bool AllAccepted { get; }
```

True when at least one construct was analysed and none was rejected or undecided.

<a id="m-entries"></a>
### `Entries`

```
public IReadOnlyList<StreamabilityEntry> Entries { get; }
```

The analysed constructs in document order of their module (modules in the order the analysis visited them).

<a id="m-fallbackentries"></a>
### `FallbackEntries`

```
public IReadOnlyList<StreamabilityEntry> FallbackEntries { get; }
```

The streamable constructs that would run in memory (the ones the [`XsltCompilerOptions.RequireStreamedExecution`](Xslt.XsltCompilerOptions.md#m-requirestreamedexecution) option rejects).
