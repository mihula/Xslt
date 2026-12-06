# `SchemaDiagnostic` record

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed record SchemaDiagnostic : IEquatable<SchemaDiagnostic>
```

One message of schema loading or compilation: a deterministic id (see [`SchemaErrors`](Xslt.SchemaErrors.md)), severity and the location in the schema document.

Implements [`IEquatable<SchemaDiagnostic>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-schemadiagnostic-string-schemadiagnosticseverity-string-string-int-int"></a>
### `SchemaDiagnostic(string, SchemaDiagnosticSeverity, string, string, int, int)`

```
public SchemaDiagnostic(string Code, SchemaDiagnosticSeverity Severity, string Message, string? SourceUri, int Line, int Column);
```

One message of schema loading or compilation: a deterministic id (see [`SchemaErrors`](Xslt.SchemaErrors.md)), severity and the location in the schema document.

**Parameters**

- `Code`: The deterministic id of the message, a code of [`SchemaErrors`](Xslt.SchemaErrors.md).
- `Severity`: Whether the message is a warning or an error.
- `Message`: The human-readable text of the message.
- `SourceUri`: The URI of the schema document the message refers to; null when it has none.
- `Line`: The line in the schema document.
- `Column`: The column in the schema document.

## Properties

<a id="m-code"></a>
### `Code`

```
public string Code { get; init; }
```

The deterministic id of the message, a code of [`SchemaErrors`](Xslt.SchemaErrors.md).

<a id="m-column"></a>
### `Column`

```
public int Column { get; init; }
```

The column in the schema document.

<a id="m-iserror"></a>
### `IsError`

```
public bool IsError { get; }
```

True when [`SchemaDiagnostic.Severity`](#m-severity) is [`SchemaDiagnosticSeverity.Error`](Xslt.SchemaDiagnosticSeverity.md#m-error).

<a id="m-line"></a>
### `Line`

```
public int Line { get; init; }
```

The line in the schema document.

<a id="m-message"></a>
### `Message`

```
public string Message { get; init; }
```

The human-readable text of the message.

<a id="m-severity"></a>
### `Severity`

```
public SchemaDiagnosticSeverity Severity { get; init; }
```

Whether the message is a warning or an error.

<a id="m-sourceuri"></a>
### `SourceUri`

```
public string? SourceUri { get; init; }
```

The URI of the schema document the message refers to; null when it has none.

## Methods

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
