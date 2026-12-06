# `XsdSchemaCompiler` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class XsdSchemaCompiler
```

Loads XSD 1.0 schema documents and compiles them into an immutable [`XsdSchemaSet`](Xslt.XsdSchemaSet.md). Usage: configure ([`XsdSchemaCompiler.Security`](#m-security), [`XsdSchemaCompiler.Resolver`](#m-resolver), [`XsdSchemaCompiler.Catalog`](#m-catalog)), add documents with [`XsdSchemaCompiler.Load(Uri)`](#m-load-uri), [`XsdSchemaCompiler.Load(Stream, Uri)`](#m-load-stream-uri), [`XsdSchemaCompiler.Load(XmlReader)`](#m-load-xmlreader) or [`XsdSchemaCompiler.Add(XElement, String)`](#m-add-xelement-string), then [`XsdSchemaCompiler.Compile()`](#m-compile). Problems in the schema are diagnostics with a location, never exceptions ([`SchemaCompilationResult.GetSchemaOrThrow()`](Xslt.SchemaCompilationResult.md#m-getschemaorthrow) converts them when wanted). [`XsdSchemaCompiler.Compile()`](#m-compile) can be called repeatedly (it re-reads nothing: the added documents are kept as XML trees).

## Constructors

<a id="m-xsdschemacompiler"></a>
### `XsdSchemaCompiler()`

```
public XsdSchemaCompiler();
```

## Properties

<a id="m-cancellation"></a>
### `Cancellation`

```
public CancellationToken Cancellation { get; set; }
```

A token that stops loading and compiling. It is polled while a schema document is read ([`XsdSchemaCompiler.Load(Uri)`](#m-load-uri), [`XsdSchemaCompiler.Load(Stream, Uri)`](#m-load-stream-uri), [`XsdSchemaCompiler.Load(XmlReader)`](#m-load-xmlreader), and the documents that `import`, `include` and `redefine` pull in), before every schema document is processed and while [`XsdSchemaCompiler.Compile()`](#m-compile) builds and checks the components; a cancelled token ends the call with a `SecurityPolicyException` with the code XSEC0004 (an exception, not a diagnostic: the result would be incomplete). The default (`default`, which cannot be cancelled) adds nothing: the readers are not wrapped and no delegate is allocated. Set it before the first `Load`; it applies to every later call on this instance. It is not part of [`XsdSchemaCompiler.Security`](#m-security) (a policy is copied and compared, a token is neither) and not read by `XsdValidator`, which does not poll (see docs/security.md, "Known limitations"). Not polled: a [`XsdSchemaCompiler.Resolver`](#m-resolver) stream that blocks inside its own `Read` (trusted host code) and the host-configured [`XsdSchemaCompiler.Catalog`](#m-catalog) files. The XSLT compiler sets it from the token of its compilation for `xsl:import-schema`.

<a id="m-catalog"></a>
### `Catalog`

```
public SchemaCatalog Catalog { get; }
```

Namespace and location redirections, consulted before the location written in the schema.

<a id="m-followimporthints"></a>
### `FollowImportHints`

```
public bool FollowImportHints { get; set; }
```

When false, `schemaLocation` hints of `xs:import` are ignored (the catalog and [`XsdSchemaCompiler.Resolver`](#m-resolver) still apply to [`XsdSchemaCompiler.LoadNamespace(String)`](#m-loadnamespace-string)); `include` and `redefine` always load.

<a id="m-resolver"></a>
### `Resolver`

```
public SchemaResolver? Resolver { get; set; }
```

Host hook that opens referenced schema documents; trusted, tried before the built-in loader.

<a id="m-security"></a>
### `Security`

```
public SchemaSecurityOptions Security { get; set; }
```

Policy of the built-in loader for `import`, `include` and `redefine` locations (default: restrictive, see [`SchemaSecurityOptions`](Xslt.SchemaSecurityOptions.md)).

## Methods

<a id="m-add-xdocument-string"></a>
### `Add(XDocument, string)`

```
public void Add(XDocument document, string? baseUri = null);
```

Adds a schema document that is already parsed; `baseUri` resolves its includes, imports and redefines.

<a id="m-add-xelement-string"></a>
### `Add(XElement, string)`

```
public void Add(XElement schema, string? baseUri = null);
```

Adds an `xs:schema` element (for example the inline schema of `xsl:import-schema`); `baseUri` resolves its relative locations.

<a id="m-compile"></a>
### `Compile()`

```
public SchemaCompilationResult Compile();
```

Resolves, checks and builds every component of the added documents.

<a id="m-load-uri"></a>
### `Load(Uri)`

```
public void Load(Uri location);
```

Reads the schema document at `location` (a root document: its directory becomes readable for its own references; the read itself is checked by [`XsdSchemaCompiler.Security`](#m-security) like any other, a network location needs [`SchemaSecurityOptions.AllowNetwork`](Xslt.SchemaSecurityOptions.md#m-allownetwork) and an allowed host, [`FileAccessMode.Deny`](Xslt.FileAccessMode.md#m-deny) denies it). A [`XsdSchemaCompiler.Resolver`](#m-resolver) is trusted and tried first.

<a id="m-load-xmlreader"></a>
### `Load(XmlReader)`

```
public void Load(XmlReader reader);
```

Reads a schema document from `reader` (not closed). The reader should have DTD processing prohibited.

<a id="m-load-stream-uri"></a>
### `Load(Stream, Uri)`

```
public void Load(Stream stream, Uri? baseUri = null);
```

Reads a schema document from `stream` (closed afterwards). `baseUri` resolves relative `schemaLocation` values.

<a id="m-loadnamespace-string"></a>
### `LoadNamespace(string)`

```
public void LoadNamespace(string namespaceUri);
```

Loads the schema for `namespaceUri` through the [`XsdSchemaCompiler.Catalog`](#m-catalog) or the [`XsdSchemaCompiler.Resolver`](#m-resolver) (`xsl:import-schema namespace=""` without a location).

<a id="m-usefullchecking"></a>
### `UseFullChecking()`

```
public XsdSchemaCompiler UseFullChecking();
```

Installs the simple-type package (built-ins, facet checks, validators) and the content-model package (effective content, UPA, derivation checks) behind the seams.
