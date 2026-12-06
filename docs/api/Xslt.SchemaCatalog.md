# `SchemaCatalog` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class SchemaCatalog
```

Maps namespaces and schema locations to the documents to load, the catalog of the loader. Entries come from [`SchemaCatalog.AddNamespace(String, Uri)`](#m-addnamespace-string-uri), [`SchemaCatalog.AddLocation(Uri, Uri)`](#m-addlocation-uri-uri) or an OASIS XML Catalog file (`uri`, `system` entries, relative to the catalog or its `xml:base`).

## Constructors

<a id="m-schemacatalog"></a>
### `SchemaCatalog()`

```
public SchemaCatalog();
```

## Methods

<a id="m-addlocation-uri-uri"></a>
### `AddLocation(Uri, Uri)`

```
public void AddLocation(Uri original, Uri replacement);
```

Redirects the location a schema document names (for example `http://www.w3.org/2001/xml.xsd`) to another one.

<a id="m-addnamespace-string-uri"></a>
### `AddNamespace(string, Uri)`

```
public void AddNamespace(string namespaceUri, Uri location);
```

Adds a document to load when the namespace is imported without (or in addition to) a schema location.

<a id="m-fornamespace-string"></a>
### `ForNamespace(string)`

```
public IReadOnlyList<Uri> ForNamespace(string namespaceUri);
```

The documents registered for the namespace by [`SchemaCatalog.AddNamespace(String, Uri)`](#m-addnamespace-string-uri) or a loaded catalog; empty when there are none.

<a id="m-load-uri"></a>
### `Load(Uri)`

```
public void Load(Uri catalog);
```

Reads `uri` (name is a namespace or location), `system` (systemId is a location) and `rewriteURI`-free OASIS catalog entries.

<a id="m-trymaplocation-uri-uri"></a>
### `TryMapLocation(Uri, Uri)`

```
public bool TryMapLocation(Uri original, out Uri replacement);
```

Looks up the replacement registered by [`SchemaCatalog.AddLocation(Uri, Uri)`](#m-addlocation-uri-uri) for a schema location; returns false when there is none.
