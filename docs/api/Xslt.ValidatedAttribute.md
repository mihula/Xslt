# `ValidatedAttribute` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class ValidatedAttribute
```

An attribute after assessment, as delivered to an `IValidatedContentSink`.

## Constructors

<a id="m-validatedattribute"></a>
### `ValidatedAttribute()`

```
public ValidatedAttribute();
```

## Properties

<a id="m-defaulted"></a>
### `Defaulted`

```
public bool Defaulted { get; init; }
```

True for an attribute inserted from a default or fixed value.

<a id="m-name"></a>
### `Name`

```
public QName Name { get; init; }
```

The attribute name.

<a id="m-typedvalue"></a>
### `TypedValue`

```
public IReadOnlyList<IAtomicValue>? TypedValue { get; init; }
```

The typed value (several for a list type); null when not assessed or invalid.

<a id="m-validity"></a>
### `Validity`

```
public Validity Validity { get; init; }
```

The validity of the attribute after assessment.

<a id="m-value"></a>
### `Value`

```
public string Value { get; init; }
```

The value as written (or the default value inserted).
