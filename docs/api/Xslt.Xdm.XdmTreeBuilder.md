# `XdmTreeBuilder` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XdmTreeBuilder
```

Builds an [`XdmDocument`](Xslt.Xdm.XdmDocument.md). Use the static Parse/Load helpers for XML text, or the StartElement/Attribute/Text/... methods to construct a tree programmatically.

## Constructors

<a id="m-xdmtreebuilder-string"></a>
### `XdmTreeBuilder(string)`

```
public XdmTreeBuilder(string? baseUri = null);
```

Creates a builder; `baseUri` becomes the base URI of the document.

**Parameters**

- `baseUri`: The base URI of the document, or `null` for none.

<a id="m-xdmtreebuilder-string-xdmtreebuilderoptions"></a>
### `XdmTreeBuilder(string, XdmTreeBuilderOptions)`

```
public XdmTreeBuilder(string? baseUri, XdmTreeBuilderOptions? options);
```

Creates a builder with options.

**Parameters**

- `baseUri`: The base URI of the document, or `null` for none.
- `options`: The options ([`XdmTreeBuilderOptions.StandaloneRoot`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-standaloneroot) and [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) apply to the builder), or `null` for the defaults.

## Properties

<a id="m-baseuri"></a>
### `BaseUri`

```
public string? BaseUri { get; set; }
```

The base URI recorded for the finished tree (the base URI of its root: the document node, or the element of a standalone root). It may be changed until [`XdmTreeBuilder.Complete()`](#m-complete), so a caller that only learns it while building (a copied element keeps the base URI of its original, XDM element copy) can set it late.

## Methods

<a id="m-attribute-qname-string"></a>
### `Attribute(QName, string)`

```
public void Attribute(QName name, string value);
```

Adds an attribute to the element just started (must precede any content).

**Parameters**

- `name`: The name of the attribute.
- `value`: The value of the attribute.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): An attribute does not directly follow [`XdmTreeBuilder.StartElement(QName)`](#m-startelement-qname) or another attribute or namespace declaration.

<a id="m-comment-string"></a>
### `Comment(string)`

```
public void Comment(string value);
```

Adds a comment node.

**Parameters**

- `value`: The text of the comment.

<a id="m-complete"></a>
### `Complete()`

```
public XdmDocument Complete();
```

Finishes the tree and returns it; the builder cannot be used afterwards.

**Returns**

The finished document.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): An element is still open, or a standalone tree does not have exactly one top-level node.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The document has more nodes than [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) allows.

<a id="m-endelement"></a>
### `EndElement()`

```
public void EndElement();
```

Ends the innermost open element.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): No element is open.

<a id="m-freetext-string"></a>
### `FreeText(string)`

```
public void FreeText(string value);
```

Adds the free-standing text node of a [`XdmTreeBuilderOptions.StandaloneRoot`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-standaloneroot) tree; unlike [`XdmTreeBuilder.Text(String)`](#m-text-string) the value may be empty (an empty text node is a node, XQuery `text { "" }`).

**Parameters**

- `value`: The text, possibly empty.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The builder is not an empty standalone builder.

<a id="m-hidenamespaces-string"></a>
### `HideNamespaces(string[])`

```
public void HideNamespaces(string[] prefixes);
```

Marks the element just started as not seeing the namespace bindings of the given prefixes of its ancestors.

**Parameters**

- `prefixes`: The prefixes to hide.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The call does not directly follow [`XdmTreeBuilder.StartElement(QName)`](#m-startelement-qname).

<a id="m-load-stream-uri-xdmtreebuilderoptions"></a>
### `Load(Stream, Uri, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(Stream stream, Uri baseUri, XdmTreeBuilderOptions? options = null);
```

As [`XdmTreeBuilder.Load(Stream, String, XdmTreeBuilderOptions)`](#m-load-stream-string-xdmtreebuilderoptions) with the base URI as a [`Uri`](https://learn.microsoft.com/dotnet/api/system.uri) (`Uri.OriginalString` for a relative one, else `Uri.AbsoluteUri`).

**Parameters**

- `stream`: The stream with the XML document.
- `baseUri`: The base URI of the document.
- `options`: The parse options, or `null` for the defaults.

**Returns**

The document.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stream` or `baseUri` is `null`.
- [`XmlException`](https://learn.microsoft.com/dotnet/api/system.xml.xmlexception): The input is not well-formed XML, or it has a DTD and [`XdmTreeBuilderOptions.AllowDtd`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-allowdtd) is not set.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The document has more nodes than [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) allows.

<a id="m-load-stream-string-xdmtreebuilderoptions"></a>
### `Load(Stream, string, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(Stream stream, string? baseUri = null, XdmTreeBuilderOptions? options = null);
```

Parses XML from a stream into a document.

**Parameters**

- `stream`: The stream with the XML document.
- `baseUri`: The base URI of the document, or `null` for none.
- `options`: The parse options, or `null` for the defaults.

**Returns**

The document.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stream` is `null`.
- [`XmlException`](https://learn.microsoft.com/dotnet/api/system.xml.xmlexception): The input is not well-formed XML, or it has a DTD and [`XdmTreeBuilderOptions.AllowDtd`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-allowdtd) is not set.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The document has more nodes than [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) allows.

<a id="m-load-xmlreader-string-xdmtreebuilderoptions"></a>
### `Load(XmlReader, string, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(XmlReader reader, string? baseUri = null, XdmTreeBuilderOptions? options = null);
```

Builds a document from the content of the reader.

**Parameters**

- `reader`: The reader to read the document from.
- `baseUri`: The base URI of the document, or `null` to use the base URI of the reader.
- `options`: The parse options, or `null` for the defaults.

**Returns**

The document.

**Exceptions**

- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The document has more nodes than [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) allows.

<a id="m-markcurrentelementidkind-bool"></a>
### `MarkCurrentElementIdKind(bool)`

```
public void MarkCurrentElementIdKind(bool idRef);
```

Marks the open element as an ID (is-id) or IDREF/IDREFS (is-idrefs) because its typed value is of type xs:ID / xs:IDREF; call before [`XdmTreeBuilder.EndElement()`](#m-endelement).

**Parameters**

- `idRef`: `false` to mark an ID, `true` to mark IDREF or IDREFS.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): No element is open.

<a id="m-marklastattributeidkind-bool"></a>
### `MarkLastAttributeIdKind(bool)`

```
public void MarkLastAttributeIdKind(bool idRef);
```

Marks the attribute added last as an ID (`idRef` false: is-id) or as IDREF/IDREFS (true: is-idrefs); used by schema validation for xs:ID / xs:IDREF typed attributes.

**Parameters**

- `idRef`: `false` to mark an ID, `true` to mark IDREF or IDREFS.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The last node added is not an attribute.

<a id="m-namespace-string-string"></a>
### `Namespace(string, string)`

```
public void Namespace(string prefix, string uri);
```

Records a namespace declaration on the element just started.

**Parameters**

- `prefix`: The namespace prefix; the empty string declares the default namespace.
- `uri`: The namespace URI.

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The declaration does not directly follow [`XdmTreeBuilder.StartElement(QName)`](#m-startelement-qname).

<a id="m-noinheritnamespaces"></a>
### `NoInheritNamespaces()`

```
public void NoInheritNamespaces();
```

Marks the element just started as not inheriting the namespaces of its parent (its in-scope namespaces are its own declarations only).

**Exceptions**

- [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception): The call does not directly follow [`XdmTreeBuilder.StartElement(QName)`](#m-startelement-qname).

<a id="m-parse-string-xdmtreebuilderoptions"></a>
### `Parse(string, XdmTreeBuilderOptions)`

```
public static XdmDocument Parse(string xml, XdmTreeBuilderOptions? options = null);
```

Parses XML text into a document; DTDs are prohibited unless the options allow them.

**Parameters**

- `xml`: The XML text.
- `options`: The parse options, or `null` for the defaults.

**Returns**

The document.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `xml` is `null`.
- [`XmlException`](https://learn.microsoft.com/dotnet/api/system.xml.xmlexception): The input is not well-formed XML, or it has a DTD and [`XdmTreeBuilderOptions.AllowDtd`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-allowdtd) is not set.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The document has more nodes than [`XdmTreeBuilderOptions.MaxNodes`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-maxnodes) allows.

<a id="m-processinginstruction-string-string"></a>
### `ProcessingInstruction(string, string)`

```
public void ProcessingInstruction(string target, string data);
```

Adds a processing-instruction node.

**Parameters**

- `target`: The target of the processing instruction.
- `data`: The data of the processing instruction.

<a id="m-startelement-qname"></a>
### `StartElement(QName)`

```
public void StartElement(QName name);
```

Starts an element; attributes and namespace declarations are added next.

**Parameters**

- `name`: The name of the element.

<a id="m-text-string"></a>
### `Text(string)`

```
public void Text(string value);
```

Adds a text node (adjacent text is merged; empty text adds nothing).

**Parameters**

- `value`: The text.
