# `SchemaCompilationException` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class SchemaCompilationException : Exception
```

Thrown by [`SchemaCompilationResult.GetSchemaOrThrow()`](Xslt.SchemaCompilationResult.md#m-getschemaorthrow) when the schema has errors.

Inherits from [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-schemacompilationexception-ireadonlylist-schemadiagnostic"></a>
### `SchemaCompilationException(IReadOnlyList<SchemaDiagnostic>)`

```
public SchemaCompilationException(IReadOnlyList<SchemaDiagnostic> diagnostics);
```

Thrown by [`SchemaCompilationResult.GetSchemaOrThrow()`](Xslt.SchemaCompilationResult.md#m-getschemaorthrow) when the schema has errors.

## Properties

<a id="m-diagnostics"></a>
### `Diagnostics`

```
public IReadOnlyList<SchemaDiagnostic> Diagnostics { get; }
```

Every diagnostic of the failed compilation (errors and warnings).

<a id="m-errorcode"></a>
### `ErrorCode`

```
public string ErrorCode { get; }
```

The [`SchemaDiagnostic.Code`](Xslt.SchemaDiagnostic.md#m-code) of the first error (the one in `Exception.Message`), or `schema-compilation-failed` when no diagnostic is an error. The exception carries a list of diagnostics, so this is the code a host would log or branch on first, not the only one.
