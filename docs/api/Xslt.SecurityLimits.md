# `SecurityLimits` record

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed record SecurityLimits : IEquatable<SecurityLimits>
```

Resource limits; null means unlimited. Every limit is enforced (see docs/security.md, "Resource limits" and "Execution budget"); a limit that is exceeded raises XSEC0002, except [`SecurityLimits.MaxSteps`](#m-maxsteps) and [`SecurityLimits.WallClockTimeout`](#m-wallclocktimeout) (XSEC0003) and [`SecurityLimits.RegexMatchTimeout`](#m-regexmatchtimeout) (XSEC0006).

Implements [`IEquatable<SecurityLimits>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-securitylimits"></a>
### `SecurityLimits()`

```
public SecurityLimits();
```

## Properties

<a id="m-maxdocumentbytes"></a>
### `MaxDocumentBytes`

```
public long? MaxDocumentBytes { get; init; }
```

Bytes of one input document (enforced when a resource is opened and for XML text given to `fn:parse-xml`; exceeding it is XSEC0002).

<a id="m-maxentitycharacters"></a>
### `MaxEntityCharacters`

```
public long? MaxEntityCharacters { get; init; }
```

Characters one document may get from entity expansion.

<a id="m-maxexpressiondepth"></a>
### `MaxExpressionDepth`

```
public int? MaxExpressionDepth { get; init; }
```

Nesting depth of expressions and stylesheet elements. The XSLT compiler enforces the smaller of this and `XsltCompilerOptions.MaxExpressionDepth`; XPath and XQuery compilation take the depth from `StaticContext.WithMaxExpressionDepth`, not from the policy.

<a id="m-maxmessagecharacters"></a>
### `MaxMessageCharacters`

```
public long? MaxMessageCharacters { get; init; }
```

Total characters of message text per run; exceeding it is XSEC0002.

<a id="m-maxmessages"></a>
### `MaxMessages`

```
public long? MaxMessages { get; init; }
```

Number of `xsl:message` outputs (and extension-function messages) per run; exceeding it is XSEC0002.

<a id="m-maxmodulecount"></a>
### `MaxModuleCount`

```
public int? MaxModuleCount { get; init; }
```

Number of stylesheet modules one compilation may load (the principal module plus every `xsl:include` and `xsl:import`, each occurrence counted, so a module included twice counts twice); exceeding it is XSEC0002. A module that two others both include is legal and its declarations are repeated, so an include "diamond" of depth n loads 2^n modules; this limit bounds it. [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted) sets 1 000; [`SecurityPolicy.Legacy`](Xslt.SecurityPolicy.md#m-legacy) and [`SecurityPolicy.Permissive`](Xslt.SecurityPolicy.md#m-permissive) leave it unset.

<a id="m-maxnestedtransforms"></a>
### `MaxNestedTransforms`

```
public int? MaxNestedTransforms { get; init; }
```

Nesting depth of `fn:transform` runs inside one another; exceeding it is XSEC0002. Each nested run is a thread with a large stack, so a stylesheet that transforms itself must be bounded.

<a id="m-maxnodes"></a>
### `MaxNodes`

```
public long? MaxNodes { get; init; }
```

Nodes per document and run (enforced for loaded documents, constructed trees and parsed text; exceeding it is XSEC0002).

<a id="m-maxoutputcharacters"></a>
### `MaxOutputCharacters`

```
public long? MaxOutputCharacters { get; init; }
```

Characters of output per run.

<a id="m-maxrecursiondepth"></a>
### `MaxRecursionDepth`

```
public int? MaxRecursionDepth { get; init; }
```

Depth of template and function recursion (enforced by the execution budget; exceeding it is XSEC0002).

<a id="m-maxsequencelength"></a>
### `MaxSequenceLength`

```
public long? MaxSequenceLength { get; init; }
```

Length of a sequence.

<a id="m-maxsteps"></a>
### `MaxSteps`

```
public long? MaxSteps { get; init; }
```

Evaluation steps.

<a id="m-maxstringlength"></a>
### `MaxStringLength`

```
public long? MaxStringLength { get; init; }
```

Length of a string.

<a id="m-regexmatchtimeout"></a>
### `RegexMatchTimeout`

```
public TimeSpan? RegexMatchTimeout { get; init; }
```

Regular expression match timeout.

<a id="m-wallclocktimeout"></a>
### `WallClockTimeout`

```
public TimeSpan? WallClockTimeout { get; init; }
```

Wall-clock time of a run.
