# `XQueryExecutable` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class XQueryExecutable
```

A compiled query; immutable, evaluated with one [`DynamicContext`](Xslt.DynamicContext.md) per thread.

## Properties

<a id="m-isupdating"></a>
### `IsUpdating`

```
public bool IsUpdating { get; }
```

Always false (XQuery Update is out of scope).

<a id="m-options"></a>
### `Options`

```
public IReadOnlyList<XQueryOption> Options { get; }
```

The options of the `declare option` declarations, in order.

<a id="m-security"></a>
### `Security`

```
public SecurityPolicy? Security { get; }
```

The policy of the compiler that made this query; applied to runs whose context carries none (each run gets its own document cache).

<a id="m-staticcontext"></a>
### `StaticContext`

```
public StaticContext StaticContext { get; }
```

The static context of the module after its prolog (namespaces, base URI, default collation, ...).

## Methods

<a id="m-evaluate-dynamiccontext"></a>
### `Evaluate(DynamicContext)`

```
public XdmSequence Evaluate(DynamicContext context);
```

Evaluates the query. The context item, its position and size and the variable bindings of `context` are the dynamic context supplied by the host (external variables are taken from its bindings). Dynamic errors surface as [`XPathDynamicException`](Xslt.XPathDynamicException.md).

**Parameters**

- `context`: The dynamic context supplied by the host.

**Returns**

The value of the query.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `context` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-xquerycontext"></a>
### `Evaluate(XQueryContext)`

```
public XdmSequence Evaluate(XQueryContext context);
```

Evaluates against an [`XQueryContext`](Xslt.XQueryContext.md).

**Parameters**

- `context`: The run-time inputs of the query.

**Returns**

The value of the query.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-dynamiccontext-cancellationtoken"></a>
### `Evaluate(DynamicContext, CancellationToken)`

```
public XdmSequence Evaluate(DynamicContext context, CancellationToken token);
```

As [`XQueryExecutable.Evaluate(DynamicContext)`](#m-evaluate-dynamiccontext), with an execution budget: `token` cancels the run (`XSEC0004`), and a policy (the context's or the compiler's) that sets `MaxSteps`, `WallClockTimeout` or `MaxRecursionDepth` bounds it (`XSEC0003`). Each call gets its own budget; a context that already has one (a query run inside an XSLT run) keeps it.

**Parameters**

- `context`: The dynamic context supplied by the host.
- `token`: Cancels the run.

**Returns**

The value of the query.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `context` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`) or a limit of the policy was exceeded (`XSEC0003`).

<a id="m-evaluate-iitem-ireadonlydictionary-qname-isequence"></a>
### `Evaluate(IItem, IReadOnlyDictionary<QName, ISequence>)`

```
public XdmSequence Evaluate(IItem? contextItem, IReadOnlyDictionary<QName, ISequence>? externals = null);
```

Evaluates with `contextItem` as the context item and `externals` bound as external variables.

**Parameters**

- `contextItem`: The context item, or `null` for none.
- `externals`: The values of the external variables by expanded name, or `null`.

**Returns**

The value of the query.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-xquerycontext-cancellationtoken"></a>
### `Evaluate(XQueryContext, CancellationToken)`

```
public XdmSequence Evaluate(XQueryContext context, CancellationToken token);
```

Evaluates against an [`XQueryContext`](Xslt.XQueryContext.md) with a cancellation token (see [`XQueryExecutable.Evaluate(DynamicContext, CancellationToken)`](#m-evaluate-dynamiccontext-cancellationtoken)).

**Parameters**

- `context`: The run-time inputs of the query.
- `token`: Cancels the run.

**Returns**

The value of the query.

**Exceptions**

- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluate-iitem-securitypolicy-cancellationtoken-ireadonlydictionary-qname-isequence"></a>
### `Evaluate(IItem, SecurityPolicy, CancellationToken, IReadOnlyDictionary<QName, ISequence>)`

```
public XdmSequence Evaluate(IItem? contextItem, SecurityPolicy policy, CancellationToken token = default, IReadOnlyDictionary<QName, ISequence>? externals = null);
```

As [`XQueryExecutable.Evaluate(IItem, IReadOnlyDictionary<QName, ISequence>)`](#m-evaluate-iitem-ireadonlydictionary-qname-isequence) under `policy` (overrides that of the compiler for this run) and a cancellation `token`.

**Parameters**

- `contextItem`: The context item, or `null` for none.
- `policy`: The security policy of this run.
- `token`: Cancels the run.
- `externals`: The values of the external variables by expanded name, or `null`.

**Returns**

The value of the query.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `policy` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluatetostream-xquerycontext-stream-xdmmap"></a>
### `EvaluateToStream(XQueryContext, Stream, XdmMap)`

```
public void EvaluateToStream(XQueryContext context, Stream stream, XdmMap? parameters = null);
```

Evaluates the query and serializes the result to `stream`.

**Parameters**

- `context`: The run-time inputs of the query.
- `stream`: The stream that receives the encoded result.
- `parameters`: A serialization parameter map of the host, or `null`.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `context` or `stream` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-evaluatetowriter-xquerycontext-textwriter-xdmmap"></a>
### `EvaluateToWriter(XQueryContext, TextWriter, XdmMap)`

```
public void EvaluateToWriter(XQueryContext context, TextWriter writer, XdmMap? parameters = null);
```

Evaluates the query and serializes the result to `writer`.

**Parameters**

- `context`: The run-time inputs of the query.
- `writer`: The writer that receives the serialized result.
- `parameters`: A serialization parameter map of the host, or `null`.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `context` or `writer` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): A dynamic error occurred.

<a id="m-getserializationparameters-xdmmap-xquerycontext"></a>
### `GetSerializationParameters(XdmMap, XQueryContext)`

```
public SerializationParameters GetSerializationParameters(XdmMap? parameters = null, XQueryContext? context = null);
```

The serialization parameters of this query: Serialization 3.1 defaults (the XML declaration is written unless omitted), then `output:parameter-document`, then the `declare option output:*` declarations, then `parameters` (a parameter map of a host, which wins). Throws SEPM0016 for an invalid declared value, XQST0119 when the parameter document cannot be read, and the serializer's SESU/SEPM codes. The parameter document is read as `fn:doc` does (host [`XQueryContext.DocumentResolver`](Xslt.XQueryContext.md#m-documentresolver), then the security policy).

**Parameters**

- `parameters`: A serialization parameter map of the host, which wins over the query's own declarations, or `null`.
- `context`: The run-time inputs used to read the parameter document, or `null` for none.

**Returns**

The resolved serialization parameters.

<a id="m-serialize-xdmsequence-serializationparameters-xquerycontext"></a>
### `Serialize(XdmSequence, SerializationParameters, XQueryContext)`

```
public string Serialize(XdmSequence result, SerializationParameters parameters, XQueryContext? context = null);
```

Serializes `result` with explicit parameters, ignoring the query's output declarations.

**Parameters**

- `result`: The sequence to serialize.
- `parameters`: The serialization parameters to use.
- `context`: The run-time inputs that carry the security policy, or `null` for none.

**Returns**

The serialized text.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `parameters` is `null`.

<a id="m-serialize-xdmsequence-xdmmap-xquerycontext"></a>
### `Serialize(XdmSequence, XdmMap, XQueryContext)`

```
public string Serialize(XdmSequence result, XdmMap? parameters = null, XQueryContext? context = null);
```

Serializes `result` (the value of [`XQueryExecutable.Evaluate(DynamicContext)`](#m-evaluate-dynamiccontext)) as text with the parameters of [`XQueryExecutable.GetSerializationParameters(XdmMap, XQueryContext)`](#m-getserializationparameters-xdmmap-xquerycontext).

**Parameters**

- `result`: The sequence to serialize.
- `parameters`: A serialization parameter map of the host, or `null`.
- `context`: The run-time inputs used to resolve the parameters, or `null` for none.

**Returns**

The serialized text.

<a id="m-serialize-xdmsequence-stream-xdmmap-xquerycontext"></a>
### `Serialize(XdmSequence, Stream, XdmMap, XQueryContext)`

```
public void Serialize(XdmSequence result, Stream stream, XdmMap? parameters = null, XQueryContext? context = null);
```

Serializes `result` to `stream` in the encoding of the `encoding` parameter (UTF-8 by default), with a byte order mark when `byte-order-mark` is yes.

**Parameters**

- `result`: The sequence to serialize.
- `stream`: The stream that receives the encoded bytes.
- `parameters`: A serialization parameter map of the host, or `null`.
- `context`: The run-time inputs used to resolve the parameters, or `null` for none.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stream` is `null`.

<a id="m-serialize-xdmsequence-textwriter-xdmmap-xquerycontext"></a>
### `Serialize(XdmSequence, TextWriter, XdmMap, XQueryContext)`

```
public void Serialize(XdmSequence result, TextWriter writer, XdmMap? parameters = null, XQueryContext? context = null);
```

Serializes `result` to `writer` (the encoding parameter only decides which characters are written as references).

**Parameters**

- `result`: The sequence to serialize.
- `writer`: The writer that receives the text.
- `parameters`: A serialization parameter map of the host, or `null`.
- `context`: The run-time inputs used to resolve the parameters, or `null` for none.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `writer` is `null`.
