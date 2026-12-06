# `SerializationParameters` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class SerializationParameters
```

The serialization parameters of XSLT and XQuery Serialization 3.1 as far as `fn:serialize` needs them. Built from a parameter map ([`SerializationParameters.FromMap(XdmMap)`](#m-frommap-xdmmap)) or from an `output:serialization-parameters` element ([`SerializationParameters.FromElement(XdmNode)`](#m-fromelement-xdmnode)); errors use the codes of `fn:serialize` (XPTY0004 for a wrongly typed map value or element, SEPM0017 for an invalid parameter, SEPM0018/SEPM0019 for duplicates).

## Constructors

<a id="m-serializationparameters"></a>
### `SerializationParameters()`

```
public SerializationParameters();
```

## Properties

<a id="m-allowduplicatenames"></a>
### `AllowDuplicateNames`

```
public bool AllowDuplicateNames { get; set; }
```

JSON output: allow duplicate keys in a map (`allow-duplicate-names`).

<a id="m-byteordermark"></a>
### `ByteOrderMark`

```
public bool ByteOrderMark { get; set; }
```

Write a byte order mark when serializing to bytes (`byte-order-mark`).

<a id="m-cdatasectionelements"></a>
### `CdataSectionElements`

```
public HashSet<QName> CdataSectionElements { get; }
```

Names of the elements whose text is written as CDATA sections (`cdata-section-elements`).

<a id="m-charactermaps"></a>
### `CharacterMaps`

```
public Dictionary<int, string> CharacterMaps { get; }
```

The character map, from code point to replacement string, applied before escaping (`use-character-maps` after resolution).

<a id="m-doctypepublic"></a>
### `DoctypePublic`

```
public string? DoctypePublic { get; set; }
```

The public identifier of the DOCTYPE (`doctype-public`).

<a id="m-doctypesystem"></a>
### `DoctypeSystem`

```
public string? DoctypeSystem { get; set; }
```

The system identifier of the DOCTYPE (`doctype-system`).

<a id="m-encoding"></a>
### `Encoding`

```
public string Encoding { get; set; }
```

The output encoding name; default UTF-8.

<a id="m-escapeuriattributes"></a>
### `EscapeUriAttributes`

```
public bool EscapeUriAttributes { get; set; }
```

Escape URI attribute values in the html and xhtml methods (`escape-uri-attributes`); default true.

<a id="m-htmlversion"></a>
### `HtmlVersion`

```
public decimal HtmlVersion { get; set; }
```

The HTML version of the html and xhtml methods (`html-version`); default 5.0.

<a id="m-includecontenttype"></a>
### `IncludeContentType`

```
public bool IncludeContentType { get; set; }
```

Add a `meta` content-type element to the html and xhtml head (`include-content-type`); default true.

<a id="m-indent"></a>
### `Indent`

```
public bool Indent { get; set; }
```

Indent the output (`indent`); default false.

<a id="m-itemseparator"></a>
### `ItemSeparator`

```
public string? ItemSeparator { get; set; }
```

The string written between items of a sequence (`item-separator`); null: none.

<a id="m-jsonnodeoutputmethod"></a>
### `JsonNodeOutputMethod`

```
public string JsonNodeOutputMethod { get; set; }
```

The method used for nodes inside JSON output (`json-node-output-method`); default xml.

<a id="m-mediatype"></a>
### `MediaType`

```
public string? MediaType { get; set; }
```

The media type (`media-type`); null: not specified.

<a id="m-method"></a>
### `Method`

```
public string Method { get; set; }
```

The output method: xml, xhtml, html, text, json or adaptive; default xml.

<a id="m-nodeserializer"></a>
### `NodeSerializer`

```
public Func<INode, string, bool, string>? NodeSerializer { get; set; }
```

A host's serializer for the nodes inside JSON and adaptive output (arguments: the node, the output method, and whether the text goes into a JSON string). When null the markup writer of this namespace is used. The XSLT processor installs its own event serializer here so that nodes inside a JSON or adaptive result are written exactly as the markup methods of `xsl:output` write them.

<a id="m-normalizationform"></a>
### `NormalizationForm`

```
public string NormalizationForm { get; set; }
```

The Unicode normalization form: none, NFC, NFD, NFKC, NFKD or fully-normalized; default none.

<a id="m-omitxmldeclaration"></a>
### `OmitXmlDeclaration`

```
public bool OmitXmlDeclaration { get; set; }
```

Default yes: `fn:serialize` produces the markup without an XML declaration unless asked.

<a id="m-standalone"></a>
### `Standalone`

```
public string? Standalone { get; set; }
```

null (omit), "yes" or "no".

<a id="m-suppressindentation"></a>
### `SuppressIndentation`

```
public HashSet<QName> SuppressIndentation { get; }
```

Names of the elements whose content is never indented (`suppress-indentation`).

<a id="m-undeclareprefixes"></a>
### `UndeclarePrefixes`

```
public bool UndeclarePrefixes { get; set; }
```

XML 1.1 namespace undeclaration (`undeclare-prefixes`); default false.

<a id="m-version"></a>
### `Version`

```
public string Version { get; set; }
```

The version of the output method (`version`); default 1.0.

## Methods

<a id="m-fromelement-xdmnode"></a>
### `FromElement(XdmNode)`

```
public static SerializationParameters FromElement(XdmNode root);
```

The parameters described by an `output:serialization-parameters` element.

<a id="m-frommap-xdmmap"></a>
### `FromMap(XdmMap)`

```
public static SerializationParameters FromMap(XdmMap map);
```

The parameters described by a parameter map.

<a id="m-overlay-xdmmap"></a>
### `Overlay(XdmMap)`

```
public void Overlay(XdmMap map);
```

Applies the entries of a parameter map on top of the current values (the API parameters of a host that already holds defaults, such as the declared options of a query); validates the result.

<a id="m-overlay-xdmnode"></a>
### `Overlay(XdmNode)`

```
public void Overlay(XdmNode root);
```

Applies an `output:serialization-parameters` element on top of the current values (see [`SerializationParameters.Overlay(XdmMap)`](#m-overlay-xdmmap)); validates the result.

## Fields

<a id="m-outputnamespace"></a>
### `OutputNamespace`

```
public const string OutputNamespace = "http://www.w3.org/2010/xslt-xquery-serialization";
```

The namespace of the `output:serialization-parameters` element.
