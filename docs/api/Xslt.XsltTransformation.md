# `XsltTransformation` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltTransformation
```

The state of one run of a compiled stylesheet: inputs, handlers and the result. Not thread-safe; create one per run.

## Properties

<a id="m-baseoutputuri"></a>
### `BaseOutputUri`

```
public Uri? BaseOutputUri { get; set; }
```

The base output URI against which relative `xsl:result-document/@href` values are resolved.

<a id="m-cancellationtoken"></a>
### `CancellationToken`

```
public CancellationToken CancellationToken { get; set; }
```

Cooperative cancellation of this run (also honoured by `TransformTo`): polled every 1024 execution steps, so it works only together with a token that can be cancelled; the run then fails with XSEC0004, which `xsl:try` does not catch. Default: none, and no cost. Together with `SecurityLimits.MaxSteps` and `WallClockTimeout` it forms the `ExecutionBudget` of the run.

<a id="m-collectionresolver"></a>
### `CollectionResolver`

```
public Func<string?, ISequence?>? CollectionResolver { get; set; }
```

Resolves `collection()`: receives the collection URI (null for the default collection), returns null when unknown.

<a id="m-documentresolver"></a>
### `DocumentResolver`

```
public Func<string, INode?>? DocumentResolver { get; set; }
```

Resolves absolute URIs for `doc()`, `document()` and source documents. Null: files are loaded from the file system.

<a id="m-initialcontextitem"></a>
### `InitialContextItem`

```
public IItem? InitialContextItem { get; set; }
```

The initial context item (usually a document node, but any item); may be null when [`XsltTransformation.InitialTemplate`](#m-initialtemplate) is used.

<a id="m-initialfunction"></a>
### `InitialFunction`

```
public QName? InitialFunction { get; set; }
```

XSLT 3.0 "call function" entry point: the stylesheet function (public, with this name and as many parameters as [`XsltTransformation.InitialFunctionArguments`](#m-initialfunctionarguments) has items) that is called instead of applying templates. A missing, private or wrong-arity function is XTDE0041. The result is [`XdmResult.ResultSequence`](Xslt.XdmResult.md#m-resultsequence), and wrapped as a document in the usual way. Only in XSLT 3.0 mode.

<a id="m-initialfunctionarguments"></a>
### `InitialFunctionArguments`

```
public IList<ISequence> InitialFunctionArguments { get; }
```

The arguments of [`XsltTransformation.InitialFunction`](#m-initialfunction), in order; each is converted to the declared parameter type (XPTY0004 when that fails).

<a id="m-initialmatchselection"></a>
### `InitialMatchSelection`

```
public ISequence? InitialMatchSelection { get; set; }
```

Initial match selection: the items to which templates are applied in [`XsltTransformation.InitialMode`](#m-initialmode) instead of the context item (XSLT 3.0 "initial match selection"). The global context item is unaffected.

<a id="m-initialmode"></a>
### `InitialMode`

```
public QName? InitialMode { get; set; }
```

The initial mode; null selects the default mode.

<a id="m-initialtemplate"></a>
### `InitialTemplate`

```
public QName? InitialTemplate { get; set; }
```

When set, the run starts by calling this named template instead of applying templates to the context item.

<a id="m-messagehandler"></a>
### `MessageHandler`

```
public Action<string>? MessageHandler { get; set; }
```

Receives the text of every `xsl:message`.

<a id="m-messagenodehandler"></a>
### `MessageNodeHandler`

```
public Action<INode>? MessageNodeHandler { get; set; }
```

Receives the content of every `xsl:message` as a document node (called before [`XsltTransformation.MessageHandler`](#m-messagehandler)), for hosts that inspect structured messages.

<a id="m-parameters"></a>
### `Parameters`

```
public IDictionary<QName, ISequence> Parameters { get; }
```

Values of global parameters, by name.

<a id="m-rawresult"></a>
### `RawResult`

```
public bool RawResult { get; set; }
```

Delivers the principal result as the raw sequence of items instead of building a document (`fn:transform` with `delivery-format` "raw"): [`XdmResult.ResultSequence`](Xslt.XdmResult.md#m-resultsequence) holds the items. XSLT 3.0 mode only.

**Remarks**

Runtime-only switch of the run; it is not a compile option and not an output parameter of the stylesheet. Read the items from [`XdmResult.ResultSequence`](Xslt.XdmResult.md#m-resultsequence) or [`XdmResult.Items`](Xslt.XdmResult.md#m-items).

<a id="m-resultdocumenthandler"></a>
### `ResultDocumentHandler`

```
public Action<Uri, XdmResult>? ResultDocumentHandler { get; set; }
```

Receives secondary results of `xsl:result-document` (not implemented yet).

<a id="m-resultdocumentwriter"></a>
### `ResultDocumentWriter`

```
public Func<Uri, SerializationParameters, TextWriter?>? ResultDocumentWriter { get; set; }
```

T11 (docs/streaming-execution.md, section 9): receives the secondary results (`xsl:result-document`) of the run as they are produced, when [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) is on and the result's serialization parameters are eligible. Gets the absolute URI and the serialization parameters; returns the writer to serialize into (disposed by the transformation when the result is complete), or null to handle the result as before ([`XsltTransformation.ResultDocumentHandler`](#m-resultdocumenthandler), or the file system for a `file:` URI). Without this property, an eligible result for a `file:` URI is still written to the file incrementally when no [`XsltTransformation.ResultDocumentHandler`](#m-resultdocumenthandler) is set.

<a id="m-security"></a>
### `Security`

```
public SecurityPolicyBuilder Security { get; set; }
```

Security policy of this run (default: a copy of the compiler's). Applies to the built-in loaders only; supplied resolvers and handlers are trusted. See docs/security.md.

<a id="m-serviceprovider"></a>
### `ServiceProvider`

```
public IServiceProvider? ServiceProvider { get; set; }
```

The host's service provider for this transformation: extension functions reach it through `ExtensionContext.Services` and `GetService`, which keeps one instance per type for the run. It takes precedence over the provider of the function set; the engine never creates instances itself. Not inherited by nested transformations (`fn:transform`). Default null.

<a id="m-streamresolver"></a>
### `StreamResolver`

```
public Func<string, Stream?>? StreamResolver { get; set; }
```

T3 (streaming execution, see docs/streaming-execution.md): opens the source of an `xsl:source-document` as a stream. Receives the absolute URI (fragment removed) and returns a new readable stream per call (each streamed instruction of the body reads the source on its own), or null when the source cannot be streamed, which makes the instruction run in memory. The stream must deliver the same content as [`XsltTransformation.DocumentResolver`](#m-documentresolver) would build the document from. Null (the default): without a [`XsltTransformation.DocumentResolver`](#m-documentresolver) the built-in file loader is used (same security policy as the in-memory load), with one the streamed path is not used, because the host document cannot be streamed. Only consulted when [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) is on.

<a id="m-streamingstatistics"></a>
### `StreamingStatistics`

```
public XsltStreamingStatistics StreamingStatistics { get; }
```

T9: statistics of the streaming executor for this transformation (read-only for hosts).

<a id="m-templateparameters"></a>
### `TemplateParameters`

```
public IDictionary<QName, ISequence> TemplateParameters { get; }
```

Non-tunnel parameters passed to the initial template or to the initial apply-templates.

<a id="m-tunnelparameters"></a>
### `TunnelParameters`

```
public IDictionary<QName, ISequence> TunnelParameters { get; }
```

Tunnel parameters supplied at the initial boundary; visible to tunnel parameters of the initial template rules (consumed once tunnel parameters exist).

<a id="m-unparsedtextresolver"></a>
### `UnparsedTextResolver`

```
public Func<Uri, TextReader>? UnparsedTextResolver { get; set; }
```

Opens the text for `unparsed-text()` and related functions for an absolute URI. Null: files are read from the file system under the security policy.

<a id="m-warninghandler"></a>
### `WarningHandler`

```
public Action<string>? WarningHandler { get; set; }
```

Receives the warnings of the run: no template rule matches in a mode with `warning-on-no-match="yes"`, and several rules of equal rank match in a mode with `warning-on-multiple-match` (the default). Null: warnings are not reported.

## Methods

<a id="m-setparameter-string-isequence"></a>
### `SetParameter(string, ISequence)`

```
public XsltTransformation SetParameter(string name, ISequence value);
```

Sets the global parameter `name` (a name in no namespace; use [`XsltTransformation.Parameters`](#m-parameters) with a [`QName`](Xslt.Xdm.QName.md) for a namespaced one). Any [`XdmSequence`](Xslt.Xdm.XdmSequence.md) or item is an [`ISequence`](Xslt.Xdm.ISequence.md). Returns this transformation.

**Parameters**

- `name`: The parameter name, in no namespace.
- `value`: The parameter value.

**Returns**

This transformation, so calls can be chained.

**Exceptions**

- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception): `name` is `null` or empty.
- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `value` is `null`.

<a id="m-transform"></a>
### `Transform()`

```
public XdmResult Transform();
```

Runs the transformation. Dynamic errors raise [`XsltDynamicException`](Xslt.XsltDynamicException.md) with the W3C code.

<a id="m-transform-cancellationtoken"></a>
### `Transform(CancellationToken)`

```
public XdmResult Transform(CancellationToken cancellationToken);
```

Runs the transformation; cancelling `cancellationToken` aborts it with XSEC0004 (see [`XsltTransformation.CancellationToken`](#m-cancellationtoken)).

**Parameters**

- `cancellationToken`: Cancels the run; it is stored in [`XsltTransformation.CancellationToken`](#m-cancellationtoken).

**Returns**

The result of the transformation.

**Exceptions**

- [`XsltDynamicException`](Xslt.XsltDynamicException.md): A dynamic error occurred, or the run was cancelled (`XSEC0004`).

<a id="m-transformto-stream"></a>
### `TransformTo(Stream)`

```
public StreamedTransformResult TransformTo(Stream stream);
```

Like [`XsltTransformation.TransformTo(TextWriter)`](#m-transformto-textwriter), encoding the result into `stream` with the `encoding` of the serialization parameters (UTF-8 without byte order mark by default). The stream is flushed, not closed.

**Parameters**

- `stream`: The stream that receives the encoded principal result.

**Returns**

A description of how the principal result was produced.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stream` is `null`.
- [`XsltDynamicException`](Xslt.XsltDynamicException.md): A dynamic error occurred.

<a id="m-transformto-textwriter"></a>
### `TransformTo(TextWriter)`

```
public StreamedTransformResult TransformTo(TextWriter writer);
```

Runs the transformation and writes the principal result to `writer` with the stylesheet's serialization parameters. With [`XsltCompilerOptions.EnableStreaming`](Xslt.XsltCompilerOptions.md#m-enablestreaming) on and an eligible output definition the result is serialized while the transformation runs and no result tree is built (memory stays bounded for a large result); otherwise the result is built and serialized afterwards, with the same characters. A dynamic error after output has started leaves the part already written in the writer (the in-memory path writes nothing). The writer is flushed, not closed. Existing overloads are unchanged.

**Parameters**

- `writer`: The writer that receives the serialized principal result.

**Returns**

A description of how the principal result was produced.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `writer` is `null`.
- [`XsltDynamicException`](Xslt.XsltDynamicException.md): A dynamic error occurred.
