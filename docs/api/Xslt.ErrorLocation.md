# `ErrorLocation` record struct

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public readonly record struct ErrorLocation : IEquatable<ErrorLocation>
```

Source position of an error: module URI (null for the main module), 1-based line and column (0 = unknown).

Implements [`IEquatable<ErrorLocation>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-errorlocation-string-int-int"></a>
### `ErrorLocation(string, int, int)`

```
public ErrorLocation(string? Module, int Line, int Column);
```

Source position of an error: module URI (null for the main module), 1-based line and column (0 = unknown).

**Parameters**

- `Module`: The URI of the module; null for the main module.
- `Line`: The 1-based line; 0 when unknown.
- `Column`: The 1-based column; 0 when unknown.

## Properties

<a id="m-column"></a>
### `Column`

```
public int Column { get; init; }
```

The 1-based column; 0 when unknown.

<a id="m-line"></a>
### `Line`

```
public int Line { get; init; }
```

The 1-based line; 0 when unknown.

<a id="m-module"></a>
### `Module`

```
public string? Module { get; init; }
```

The URI of the module; null for the main module.
