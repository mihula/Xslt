# `SchemaResolver` delegate

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public delegate Stream? SchemaResolver(Uri location, string? namespaceUri);
```

Host hook that opens a schema document: `location` is the absolute URI (after the catalog), `namespaceUri` the namespace being imported or null. Return null for not found. Trusted.
