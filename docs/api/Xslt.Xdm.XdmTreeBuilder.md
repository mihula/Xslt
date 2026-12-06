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

<a id="m-xdmtreebuilder-string-xdmtreebuilderoptions"></a>
### `XdmTreeBuilder(string, XdmTreeBuilderOptions)`

```
public XdmTreeBuilder(string? baseUri, XdmTreeBuilderOptions? options);
```

Creates a builder with options.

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

<a id="m-comment-string"></a>
### `Comment(string)`

```
public void Comment(string value);
```

Adds a comment node.

<a id="m-complete"></a>
### `Complete()`

```
public XdmDocument Complete();
```

Finishes the tree and returns it; the builder cannot be used afterwards.

<a id="m-endelement"></a>
### `EndElement()`

```
public void EndElement();
```

Ends the innermost open element.

<a id="m-freetext-string"></a>
### `FreeText(string)`

```
public void FreeText(string value);
```

Adds the free-standing text node of a [`XdmTreeBuilderOptions.StandaloneRoot`](Xslt.Xdm.XdmTreeBuilderOptions.md#m-standaloneroot) tree; unlike [`XdmTreeBuilder.Text(String)`](#m-text-string) the value may be empty (an empty text node is a node, XQuery `text { "" }`).

<a id="m-hidenamespaces-string"></a>
### `HideNamespaces(string[])`

```
public void HideNamespaces(string[] prefixes);
```

Marks the element just started as not seeing the namespace bindings of the given prefixes of its ancestors.

<a id="m-load-stream-uri-xdmtreebuilderoptions"></a>
### `Load(Stream, Uri, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(Stream stream, Uri baseUri, XdmTreeBuilderOptions? options = null);
```

As [`XdmTreeBuilder.Load(Stream, String, XdmTreeBuilderOptions)`](#m-load-stream-string-xdmtreebuilderoptions) with the base URI as a [`Uri`](https://learn.microsoft.com/dotnet/api/system.uri) (`Uri.OriginalString` for a relative one, else `Uri.AbsoluteUri`).

<a id="m-load-stream-string-xdmtreebuilderoptions"></a>
### `Load(Stream, string, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(Stream stream, string? baseUri = null, XdmTreeBuilderOptions? options = null);
```

Parses XML from a stream into a document.

<a id="m-load-xmlreader-string-xdmtreebuilderoptions"></a>
### `Load(XmlReader, string, XdmTreeBuilderOptions)`

```
public static XdmDocument Load(XmlReader reader, string? baseUri = null, XdmTreeBuilderOptions? options = null);
```

Builds a document from the content of the reader.

<a id="m-markcurrentelementidkind-bool"></a>
### `MarkCurrentElementIdKind(bool)`

```
public void MarkCurrentElementIdKind(bool idRef);
```

Marks the open element as an ID (is-id) or IDREF/IDREFS (is-idrefs) because its typed value is of type xs:ID / xs:IDREF; call before [`XdmTreeBuilder.EndElement()`](#m-endelement).

<a id="m-marklastattributeidkind-bool"></a>
### `MarkLastAttributeIdKind(bool)`

```
public void MarkLastAttributeIdKind(bool idRef);
```

Marks the attribute added last as an ID (`idRef` false: is-id) or as IDREF/IDREFS (true: is-idrefs); used by schema validation for xs:ID / xs:IDREF typed attributes.

<a id="m-namespace-string-string"></a>
### `Namespace(string, string)`

```
public void Namespace(string prefix, string uri);
```

Records a namespace declaration on the element just started.

<a id="m-noinheritnamespaces"></a>
### `NoInheritNamespaces()`

```
public void NoInheritNamespaces();
```

Marks the element just started as not inheriting the namespaces of its parent (its in-scope namespaces are its own declarations only).

<a id="m-parse-string-xdmtreebuilderoptions"></a>
### `Parse(string, XdmTreeBuilderOptions)`

```
public static XdmDocument Parse(string xml, XdmTreeBuilderOptions? options = null);
```

Parses XML text into a document; DTDs are prohibited unless the options allow them.

<a id="m-processinginstruction-string-string"></a>
### `ProcessingInstruction(string, string)`

```
public void ProcessingInstruction(string target, string data);
```

Adds a processing-instruction node.

<a id="m-startelement-qname"></a>
### `StartElement(QName)`

```
public void StartElement(QName name);
```

Starts an element; attributes and namespace declarations are added next.

<a id="m-text-string"></a>
### `Text(string)`

```
public void Text(string value);
```

Adds a text node (adjacent text is merged; empty text adds nothing).
