# `ValidationResult` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class ValidationResult
```

The outcome of a validation run: the validity of the root, the errors, and for the tree drivers the annotated tree.

## Constructors

<a id="m-validationresult-validity-ireadonlylist-validationerror-ireadonlylist-string-xdmdocument-xdmnode"></a>
### `ValidationResult(Validity, IReadOnlyList<ValidationError>, IReadOnlyList<string>, XdmDocument, XdmNode)`

```
public ValidationResult(Validity validity, IReadOnlyList<ValidationError> errors, IReadOnlyList<string> warnings, XdmDocument? document = null, XdmNode? root = null);
```

Creates a result from its parts.

## Properties

<a id="m-document"></a>
### `Document`

```
public XdmDocument? Document { get; }
```

The annotated tree when the driver was asked to build one, else null.

<a id="m-errors"></a>
### `Errors`

```
public IReadOnlyList<ValidationError> Errors { get; }
```

The validity errors, empty when the document is valid.

<a id="m-isassessedvalid"></a>
### `IsAssessedValid`

```
public bool IsAssessedValid { get; }
```

True only when [`ValidationResult.Validity`](#m-validity) is [`Validity.Valid`](Xslt.Validity.md#m-valid): no error and at least one element was assessed. Unlike [`ValidationResult.IsValid`](#m-isvalid) it is false for a document in which nothing was assessed (lax or skip mode without a declaration).

<a id="m-isvalid"></a>
### `IsValid`

```
public bool IsValid { get; }
```

True when there is no error (note that a document in which nothing was assessed has no errors; see [`ValidationResult.Validity`](#m-validity)).

<a id="m-root"></a>
### `Root`

```
public XdmNode? Root { get; }
```

The root of the built tree: the document node, or the element when an element was validated.

<a id="m-validity"></a>
### `Validity`

```
public Validity Validity { get; }
```

[`Validity.Valid`](Xslt.Validity.md#m-valid) when no error was found and at least one element was assessed, [`Validity.NotKnown`](Xslt.Validity.md#m-notknown) when nothing was assessed.

<a id="m-warnings"></a>
### `Warnings`

```
public IReadOnlyList<string> Warnings { get; }
```

Non-fatal notes, for example a schema location hint that could not be loaded.
