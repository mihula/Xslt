# `XdmResult` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XdmResult
```

A result tree (a document node) together with the serialization parameters that apply to it.

## Properties

<a id="m-document"></a>
### `Document`

```
public XdmDocument Document { get; }
```

The result tree.

<a id="m-isstreamed"></a>
### `IsStreamed`

```
public bool IsStreamed { get; }
```

True for a result that was serialized incrementally while the transformation ran ([`XsltTransformation.TransformTo(TextWriter)`](Xslt.XsltTransformation.md#m-transformto-textwriter), T11): [`XdmResult.Document`](#m-document) is then empty and [`XdmResult.Serialize()`](#m-serialize) is not available because the text has already been written.

<a id="m-items"></a>
### `Items`

```
public XdmSequence Items { get; }
```

The result as a sequence: the items of [`XdmResult.ResultSequence`](#m-resultsequence) when the run delivered items (the initial function, `build-tree="no"`, the json and adaptive methods), otherwise the one document node of [`XdmResult.Document`](#m-document).

<a id="m-resultsequence"></a>
### `ResultSequence`

```
public ISequence? ResultSequence { get; }
```

The items the invocation delivered before they were wrapped in [`XdmResult.Document`](#m-document): the result of the initial function ([`XsltTransformation.InitialFunction`](Xslt.XsltTransformation.md#m-initialfunction)); null for the other entry points.

<a id="m-root"></a>
### `Root`

```
public XdmNode Root { get; }
```

The document node of [`XdmResult.Document`](#m-document).

<a id="m-serialization"></a>
### `Serialization`

```
public SerializationParameters Serialization { get; }
```

The effective serialization parameters of this result (the stylesheet's `xsl:output` with its defaults resolved: an unspecified method reads as `xml`, an unspecified `omit-xml-declaration` as false) as the one public parameter type of the library. A new object on every call: changing it changes nothing; pass it to [`XdmResult.Serialize(SerializationParameters)`](#m-serialize-serializationparameters) to serialize with a changed copy.

## Methods

<a id="m-serialize"></a>
### `Serialize()`

```
public string Serialize();
```

Serializes with the stylesheet's xsl:output parameters.

<a id="m-serialize-serializationparameters"></a>
### `Serialize(SerializationParameters)`

```
public string Serialize(SerializationParameters parameters);
```

Serializes with explicit parameters (for example without the XML declaration).

**Parameters**

- `parameters`: The serialization parameters to use instead of the stylesheet's.

**Returns**

The serialized output.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `parameters` is `null`.
- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The result was written to the output while the transformation ran, so it holds no tree to serialize.

<a id="m-serialize-textwriter"></a>
### `Serialize(TextWriter)`

```
public void Serialize(TextWriter writer);
```

Serializes [`XdmResult.Output`]() to the writer with the stylesheet's output definition; [`XdmResult.Serialize()`](#m-serialize) returns the text instead.

**Parameters**

- `writer`: The writer that receives the serialized output.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The result was written to the output while the transformation ran, so it holds no tree to serialize.
