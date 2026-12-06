# `SchemaErrors` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public static class SchemaErrors
```

The error code catalogue of the schema package, as `XQueryErrors` is planned for XQuery: one static table, codes asserted by tests (never messages). XSD ids are asserted only in the unit tests of this package; the conformance suites assert the XSLT and XPath codes. The table is seeded with the codes the existing engine already raises for schema constructs and the XSD ids the design names; the implementing tasks add the rest from the specifications.

## Properties

<a id="m-all"></a>
### `All`

```
public static IReadOnlyList<SchemaErrorInfo> All { get; }
```

Every error code the schema package can raise, with family, specification reference and message template.

## Methods

<a id="m-format-string-object"></a>
### `Format(string, object[])`

```
public static string Format(string code, params object?[] args);
```

The message of `code` with its placeholders filled.

<a id="m-get-string"></a>
### `Get(string)`

```
public static SchemaErrorInfo Get(string code);
```

Looks up an error code; throws [`KeyNotFoundException`](https://learn.microsoft.com/dotnet/api/system.collections.generic.keynotfoundexception) when the code is unknown.

<a id="m-tryget-string-schemaerrorinfo"></a>
### `TryGet(string, SchemaErrorInfo)`

```
public static bool TryGet(string code, out SchemaErrorInfo info);
```

Looks up an error code; returns false when the code is unknown.
