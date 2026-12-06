# `SchemaErrorInfo` record

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed record SchemaErrorInfo : IEquatable<SchemaErrorInfo>
```

One catalogue entry. [`SchemaErrorInfo.Spec`](#m-spec) names the specification and topic of the code.

Implements [`IEquatable<SchemaErrorInfo>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-schemaerrorinfo-string-schemaerrorfamily-string-string"></a>
### `SchemaErrorInfo(string, SchemaErrorFamily, string, string)`

```
public SchemaErrorInfo(string Code, SchemaErrorFamily Family, string Spec, string Message);
```

One catalogue entry. [`SchemaErrorInfo.Spec`](#m-spec) names the specification and topic of the code.

**Parameters**

- `Code`: The error code, for example `XSEC0001`.
- `Family`: The family the code belongs to.
- `Spec`: The specification and topic the code stems from.
- `Message`: The standard message text of the code.

## Properties

<a id="m-code"></a>
### `Code`

```
public string Code { get; init; }
```

The error code, for example `XSEC0001`.

<a id="m-family"></a>
### `Family`

```
public SchemaErrorFamily Family { get; init; }
```

The family the code belongs to.

<a id="m-message"></a>
### `Message`

```
public string Message { get; init; }
```

The standard message text of the code.

<a id="m-spec"></a>
### `Spec`

```
public string Spec { get; init; }
```

The specification and topic the code stems from.
