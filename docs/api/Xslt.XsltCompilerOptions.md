# `XsltCompilerOptions` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltCompilerOptions
```

Options for [`XsltCompiler`](Xslt.XsltCompiler.md).

## Constructors

<a id="m-xsltcompileroptions"></a>
### `XsltCompilerOptions()`

```
public XsltCompilerOptions();
```

## Properties

<a id="m-allowdynamicevaluation"></a>
### `AllowDynamicEvaluation`

```
public bool AllowDynamicEvaluation { get; set; }
```

XSLT 3.0: false switches `xsl:evaluate` off (a security setting; XSLT 3.0 section 10.4): evaluating the instruction is the dynamic error XTDE3175 and `system-property('xsl:supports-dynamic-evaluation')` is "no". The default is true.

<a id="m-enableassertions"></a>
### `EnableAssertions`

```
public bool EnableAssertions { get; set; }
```

XSLT 3.0: when true, `xsl:assert` is evaluated and a false assertion is the dynamic error XTMM9001 (or the QName of its `error-code`); when false (the default) assertions are ignored. Has no effect in XSLT 2.0 mode, where `xsl:assert` does not exist.

<a id="m-enableschemaawareness"></a>
### `EnableSchemaAwareness`

```
public bool EnableSchemaAwareness { get; set; }
```

Switches schema awareness on: `xsl:import-schema` is processed (instead of XTSE1650), schema types are usable in `as` and in patterns, and `type-available` knows the schema types. Default false (today's behaviour, byte-identical). `system-property('xsl:is-schema-aware')` answers "yes" only when this is true and a schema set is available ([`XsltCompilerOptions.SchemaSet`](#m-schemaset) or a schema imported by the stylesheet).

<a id="m-enablestreamabilityanalysis"></a>
### `EnableStreamabilityAnalysis`

```
public bool EnableStreamabilityAnalysis { get; set; }
```

XSLT 3.0: run the streamability analysis (XSLT 3.0 chapter 19) at compile time and report a construct that is declared streamable (`xsl:mode streamable="yes"`, `xsl:accumulator`, `xsl:function streamability`, `xsl:source-document streamable="yes"`, ...) but is not guaranteed-streamable as the static error XTSE3430. The analysis changes nothing at run time (streamable code still runs in memory). The default is false; the option is ignored when [`XsltCompilerOptions.ProcessorVersion`](#m-processorversion) is [`XsltProcessorVersion.Xslt20`](Xslt.XsltProcessorVersion.md#m-xslt20). A doubtful construct is accepted, never rejected.

<a id="m-enablestreaming"></a>
### `EnableStreaming`

```
public bool EnableStreaming { get; set; }
```

XSLT 3.0: allow streamable constructs to be executed through the streaming cursor instead of in memory (docs/streaming-execution.md). Turning it on runs the streamability analysis in advisory mode when [`XsltCompilerOptions.EnableStreamabilityAnalysis`](#m-enablestreamabilityanalysis) is off: the per-construct result is recorded but XTSE3430 is never thrown, so compile-time verdicts do not change. The default is false; the option is ignored when [`XsltCompilerOptions.ProcessorVersion`](#m-processorversion) is [`XsltProcessorVersion.Xslt20`](Xslt.XsltProcessorVersion.md#m-xslt20).

<a id="m-extensionfunctions"></a>
### `ExtensionFunctions`

```
public ExtensionFunctionSet? ExtensionFunctions { get; set; }
```

The host functions stylesheets may call (see `docs/extension-functions-design.md`). Null (the default) switches the feature off and the compiler behaves as without extension functions. The set is immutable and may be shared by many compilers.

<a id="m-maxexpressiondepth"></a>
### `MaxExpressionDepth`

```
public int MaxExpressionDepth { get; set; }
```

Maximum nesting depth of an XPath expression (parentheses, function arguments, predicates, ...) and of the elements of a stylesheet module. A deeper input is the error XSEC0002 instead of a process-killing stack overflow. The default is 500.

<a id="m-onmultiplematch"></a>
### `OnMultipleMatch`

```
public MultipleMatchPolicy OnMultipleMatch { get; set; }
```

How ambiguous template rule matches are handled (default: recover by using the last matching rule). This is the XSLT 2.0 processor-wide recovery choice and it is combined with the per-mode `on-multiple-match` of XSLT 3.0 by "either says fail": [`MultipleMatchPolicy.UseLast`](Xslt.MultipleMatchPolicy.md#m-uselast) leaves the decision to the modes (a mode that declares `on-multiple-match="fail"` still raises XTRE0540), [`MultipleMatchPolicy.Fail`](Xslt.MultipleMatchPolicy.md#m-fail) makes every mode fail whatever it declares.

<a id="m-packageresolver"></a>
### `PackageResolver`

```
public Func<string, IEnumerable<XsltPackageSource>?>? PackageResolver { get; set; }
```

XSLT 3.0: finds the packages named by `xsl:use-package`. It receives the package name and returns every available version of the package (an empty sequence or null when there is none, which is the static error XTSE3000); the compiler selects the highest version that matches the `package-version` range of the declaration. Used packages are not looked up through [`XsltCompilerOptions.StylesheetResolver`](#m-stylesheetresolver).

<a id="m-packageversionselection"></a>
### `PackageVersionSelection`

```
public PackageVersionSelection PackageVersionSelection { get; set; }
```

XSLT 3.0: which of several matching versions of a used package the compiler picks. The specification leaves this to the processor (the conformance suite's `package_version_resolution` dependency); the default is the highest version.

<a id="m-processorversion"></a>
### `ProcessorVersion`

```
public XsltProcessorVersion ProcessorVersion { get; set; }
```

Which version's rules apply (default: [`XsltProcessorVersion.Xslt30`](Xslt.XsltProcessorVersion.md#m-xslt30); the XSLT 2.0 conformance run sets [`XsltProcessorVersion.Xslt20`](Xslt.XsltProcessorVersion.md#m-xslt20)).

<a id="m-requirestreamedexecution"></a>
### `RequireStreamedExecution`

```
public bool RequireStreamedExecution { get; set; }
```

XSLT 3.0: reject at compile time a stylesheet with a streamable construct that would silently run in memory instead of on the streaming cursor. Turning it on also turns on [`XsltCompilerOptions.EnableStreaming`](#m-enablestreaming). Compilation fails with an [`XsltStaticException`](Xslt.XsltStaticException.md) with the code `XSTR0001` whose message lists every such construct with its line and the reason, the same entries as [`XsltExecutable.Streamability`](Xslt.XsltExecutable.md#m-streamability) ([`StreamabilityEntry.Execution`](Xslt.StreamabilityEntry.md#m-execution)). Streamable constructs are `xsl:source-document streamable="yes"`, template rules of streamable modes, streamable accumulators and streamable attribute sets; of these only a source-document whose body has a shape the executor knows, and the template rules its `apply-templates` reaches, run on the cursor today. A stylesheet without a streamable construct compiles (nothing falls back). The check is static and judges the best case: a run can still fall back for a reason only the run knows (see [`XsltTransformation.StreamingStatistics`](Xslt.XsltTransformation.md#m-streamingstatistics)). Only the principal package is checked. The default is false; ignored when [`XsltCompilerOptions.ProcessorVersion`](#m-processorversion) is [`XsltProcessorVersion.Xslt20`](Xslt.XsltProcessorVersion.md#m-xslt20).

<a id="m-schemaresolver"></a>
### `SchemaResolver`

```
public SchemaResolver? SchemaResolver { get; set; }
```

Opens a schema document named by `xsl:import-schema` (absolute URI, and the namespace being imported or null); trusted like [`XsltCompilerOptions.StylesheetResolver`](#m-stylesheetresolver). Without it, schema documents are read through the security policy of [`XsltCompilerOptions.Security`](#m-security). For `xsl:import-schema namespace="..."` without a location the URI is `urn:x-schema:` followed by the namespace.

<a id="m-schemaset"></a>
### `SchemaSet`

```
public XsdSchemaSet? SchemaSet { get; set; }
```

Compiled schemas that are imported for every stylesheet (the equivalent of an `xsl:import-schema` in each module). Ignored unless [`XsltCompilerOptions.EnableSchemaAwareness`](#m-enableschemaawareness) is true. An `xsl:import-schema` adds to a copy of this set; the namespaces it already defines are not imported again.

<a id="m-security"></a>
### `Security`

```
public SecurityPolicyBuilder Security { get; set; }
```

Security policy (DTD handling, file and network access, limits, features); see docs/security.md. The executable keeps a copy as the default of its transformations. The default is the [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted) preset: a host that sets nothing gets the secure behaviour. Trusted input: assign [`SecurityPolicyBuilder.Permissive`](Xslt.SecurityPolicyBuilder.md#m-permissive) or [`SecurityPolicyBuilder.Legacy`](Xslt.SecurityPolicyBuilder.md#m-legacy). Null means [`SecurityPolicy.Restricted`](Xslt.SecurityPolicy.md#m-restricted) too.

<a id="m-staticparameters"></a>
### `StaticParameters`

```
public IDictionary<QName, ISequence> StaticParameters { get; }
```

Values of static parameters (`xsl:param static="yes"`), known at compile time. Consumed by `use-when` and static variables.

<a id="m-stylesheetresolver"></a>
### `StylesheetResolver`

```
public Func<Uri, Stream?>? StylesheetResolver { get; set; }
```

Opens a stylesheet module referenced by `xsl:include` / `xsl:import` (absolute URI). Return null when the resource cannot be retrieved (XTSE0165). Default: `file:` URIs are read from the file system, everything else fails.
