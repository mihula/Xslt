# `ValidationError` record

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed record ValidationError : IEquatable<ValidationError>
```

One validity error: the `cvc-*` id, a message and the location path of the offending node (`/a/b[2]/@id`).

Implements [`IEquatable<ValidationError>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-validationerror-string-string-string-int-int-string"></a>
### `ValidationError(string, string, string, int, int, string)`

```
public ValidationError(string Code, string Message, string Path, int Line = 0, int Column = 0, string? InnerCode = null);
```

One validity error: the `cvc-*` id, a message and the location path of the offending node (`/a/b[2]/@id`).

**Parameters**

- `Code`: The outer constraint id (for example `cvc-complex-type.2.4.a`, `cvc-type.3.1.3`, `cvc-attribute.3`).
- `Message`: Human readable text; tests assert `Code`, never the message.
- `Path`: Location path of the element or attribute; `/` for errors outside the root element.
- `Line`: Line in the source document or 0 when unknown.
- `Column`: Column in the source document or 0 when unknown.
- `InnerCode`: For value errors the datatype constraint id of the simple type package (`cvc-pattern-valid`, `cvc-datatype-valid.1.2.1`, ...), else null.

## Properties

<a id="m-code"></a>
### `Code`

```
public string Code { get; init; }
```

The outer constraint id (for example `cvc-complex-type.2.4.a`, `cvc-type.3.1.3`, `cvc-attribute.3`).

<a id="m-column"></a>
### `Column`

```
public int Column { get; init; }
```

Column in the source document or 0 when unknown.

<a id="m-innercode"></a>
### `InnerCode`

```
public string? InnerCode { get; init; }
```

For value errors the datatype constraint id of the simple type package (`cvc-pattern-valid`, `cvc-datatype-valid.1.2.1`, ...), else null.

<a id="m-line"></a>
### `Line`

```
public int Line { get; init; }
```

Line in the source document or 0 when unknown.

<a id="m-message"></a>
### `Message`

```
public string Message { get; init; }
```

Human readable text; tests assert `Code`, never the message.

<a id="m-path"></a>
### `Path`

```
public string Path { get; init; }
```

Location path of the element or attribute; `/` for errors outside the root element.

## Methods

<a id="m-tostring"></a>
### `ToString()`

```
public override string ToString();
```

Overrides or implements `object.ToString`.
