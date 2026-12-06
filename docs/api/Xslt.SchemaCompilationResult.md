# `SchemaCompilationResult` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class SchemaCompilationResult
```

The outcome of [`XsdSchemaCompiler.Compile()`](Xslt.XsdSchemaCompiler.md#m-compile): a best-effort schema set (always built) and every diagnostic.

## Constructors

<a id="m-schemacompilationresult-xsdschemaset-ireadonlylist-schemadiagnostic"></a>
### `SchemaCompilationResult(XsdSchemaSet, IReadOnlyList<SchemaDiagnostic>)`

```
public SchemaCompilationResult(XsdSchemaSet schemas, IReadOnlyList<SchemaDiagnostic> diagnostics);
```

The outcome of [`XsdSchemaCompiler.Compile()`](Xslt.XsdSchemaCompiler.md#m-compile): a best-effort schema set (always built) and every diagnostic.

## Properties

<a id="m-diagnostics"></a>
### `Diagnostics`

```
public IReadOnlyList<SchemaDiagnostic> Diagnostics { get; }
```

Every diagnostic, errors and warnings, in the order they were found.

<a id="m-errors"></a>
### `Errors`

```
public IEnumerable<SchemaDiagnostic> Errors { get; }
```

The diagnostics of severity [`SchemaDiagnosticSeverity.Error`](Xslt.SchemaDiagnosticSeverity.md#m-error).

<a id="m-haserrors"></a>
### `HasErrors`

```
public bool HasErrors { get; }
```

True when at least one diagnostic is an error.

<a id="m-schemas"></a>
### `Schemas`

```
public XsdSchemaSet Schemas { get; }
```

The schema set built from the schema documents; it is always built, also when there are errors.

<a id="m-warnings"></a>
### `Warnings`

```
public IEnumerable<SchemaDiagnostic> Warnings { get; }
```

The diagnostics of severity [`SchemaDiagnosticSeverity.Warning`](Xslt.SchemaDiagnosticSeverity.md#m-warning).

## Methods

<a id="m-getschemaorthrow"></a>
### `GetSchemaOrThrow()`

```
public XsdSchemaSet GetSchemaOrThrow();
```

Returns [`SchemaCompilationResult.Schemas`](#m-schemas), or throws [`SchemaCompilationException`](Xslt.SchemaCompilationException.md) when [`SchemaCompilationResult.HasErrors`](#m-haserrors).
