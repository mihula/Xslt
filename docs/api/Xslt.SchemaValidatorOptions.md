# `SchemaValidatorOptions` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class SchemaValidatorOptions
```

Options of one `SchemaValidator`/[`XsdValidator`](Xslt.XsdValidator.md).

## Constructors

<a id="m-schemavalidatoroptions"></a>
### `SchemaValidatorOptions()`

```
public SchemaValidatorOptions();
```

## Properties

<a id="m-allowschemalocationhints"></a>
### `AllowSchemaLocationHints`

```
public bool AllowSchemaLocationHints { get; set; }
```

Honour `xsi:schemaLocation` and `xsi:noNamespaceSchemaLocation` hints (default off: instance documents are untrusted input).

<a id="m-baseuri"></a>
### `BaseUri`

```
public string? BaseUri { get; set; }
```

Base URI of the instance document: resolves relative hints and is the referrer of the security check.

<a id="m-checkidentityconstraints"></a>
### `CheckIdentityConstraints`

```
public bool CheckIdentityConstraints { get; set; }
```

Check identity constraints (unique, key, keyref) and ID/IDREF with the default `IdentityConstraintTracker` (default true).

<a id="m-insertdefaults"></a>
### `InsertDefaults`

```
public bool InsertDefaults { get; set; }
```

Insert default and fixed attribute and element values (default true).

<a id="m-maxerrors"></a>
### `MaxErrors`

```
public int MaxErrors { get; set; }
```

Stop recording errors after this many (0 = unlimited); validation continues so that the result stays correct.

<a id="m-mode"></a>
### `Mode`

```
public ValidationMode Mode { get; set; }
```

Assessment of the root element (default strict).

<a id="m-schemaresolver"></a>
### `SchemaResolver`

```
public SchemaResolver? SchemaResolver { get; set; }
```

Trusted host hook that opens hinted schema documents (bypasses [`SchemaValidatorOptions.Security`](#m-security)).

<a id="m-security"></a>
### `Security`

```
public SchemaSecurityOptions? Security { get; set; }
```

Policy of the loader for hinted schema documents; relative to [`SchemaValidatorOptions.BaseUri`](#m-baseuri) (default: [`SchemaSecurityOptions`](Xslt.SchemaSecurityOptions.md) defaults).

<a id="m-stripelementonlywhitespace"></a>
### `StripElementOnlyWhitespace`

```
public bool StripElementOnlyWhitespace { get; set; }
```

Drop whitespace-only text from the built tree where the type has element-only content (the data model built from a PSVI, XDM 3.1 section 6.7.1; default false: the text is kept).
