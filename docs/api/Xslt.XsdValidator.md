# `XsdValidator` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class XsdValidator
```

Convenience drivers over `SchemaValidator`: (a) an [`XmlReader`](https://learn.microsoft.com/dotnet/api/system.xml.xmlreader), [`XDocument`](https://learn.microsoft.com/dotnet/api/system.xml.linq.xdocument), string or stream is validated and optionally built into an annotated [`XdmDocument`](Xslt.Xdm.XdmDocument.md); (b) an existing [`XdmNode`](Xslt.Xdm.XdmNode.md) tree (document or element) is re-validated into a new annotated tree (`xsl:validate`, `validation="strict|lax"` on copies); (c) `SchemaValidator` itself is the push API for a result-sink wrapper. The validator is created per call, so one [`XsdValidator`]() is safe to share between threads (the schema set is immutable).

## Constructors

<a id="m-xsdvalidator-xsdschemaset-schemavalidatoroptions"></a>
### `XsdValidator(XsdSchemaSet, SchemaValidatorOptions)`

```
public XsdValidator(XsdSchemaSet schemas, SchemaValidatorOptions? options = null);
```

Creates a validator over a compiled schema set; the options default to [`SchemaValidatorOptions`](Xslt.SchemaValidatorOptions.md) defaults.

## Properties

<a id="m-options"></a>
### `Options`

```
public SchemaValidatorOptions Options { get; }
```

The options every call of this validator uses.

## Methods

<a id="m-readersettings-bool"></a>
### `ReaderSettings(bool)`

```
public static XmlReaderSettings ReaderSettings(bool allowDtd = false);
```

Reader settings of the string and stream overloads: whitespace kept, DTD processing off (inline entities are not expanded), no resolver.

<a id="m-validate-xdocument-bool-validationmode"></a>
### `Validate(XDocument, bool, ValidationMode?)`

```
public ValidationResult Validate(XDocument document, bool buildTree = false, ValidationMode? mode = null);
```

Validates a LINQ to XML document.

<a id="m-validate-xelement-bool-validationmode"></a>
### `Validate(XElement, bool, ValidationMode?)`

```
public ValidationResult Validate(XElement element, bool buildTree = false, ValidationMode? mode = null);
```

Validates a LINQ to XML element as the root of the assessment.

<a id="m-validate-xmlreader-bool-validationmode"></a>
### `Validate(XmlReader, bool, ValidationMode?)`

```
public ValidationResult Validate(XmlReader reader, bool buildTree = false, ValidationMode? mode = null);
```

Validates the document the reader is positioned before; with `buildTree` the result carries the annotated tree.

<a id="m-validate-stream-uri-bool-validationmode"></a>
### `Validate(Stream, Uri, bool, ValidationMode?)`

```
public ValidationResult Validate(Stream stream, Uri baseUri, bool buildTree = false, ValidationMode? mode = null);
```

As [`XsdValidator.Validate(Stream, String, Boolean, Nullable<ValidationMode>)`](#m-validate-stream-string-bool-validationmode) with the base URI as a [`Uri`](https://learn.microsoft.com/dotnet/api/system.uri).

<a id="m-validate-stream-string-bool-validationmode"></a>
### `Validate(Stream, string, bool, ValidationMode?)`

```
public ValidationResult Validate(Stream stream, string? baseUri = null, bool buildTree = false, ValidationMode? mode = null);
```

Validates XML read from a stream; `baseUri` resolves relative schema location hints.

<a id="m-validate-string-bool-validationmode-string"></a>
### `Validate(string, bool, ValidationMode?, string)`

```
public ValidationResult Validate(string xml, bool buildTree = false, ValidationMode? mode = null, string? baseUri = null);
```

Validates XML text; with `buildTree` the result carries the annotated tree. `mode` overrides [`SchemaValidatorOptions.Mode`](Xslt.SchemaValidatorOptions.md#m-mode).
