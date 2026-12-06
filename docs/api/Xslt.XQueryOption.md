# `XQueryOption` record

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed record XQueryOption : IEquatable<XQueryOption>
```

One `declare option` declaration of a query prolog.

Implements [`IEquatable<XQueryOption>`](https://learn.microsoft.com/dotnet/api/system.iequatable-1)

## Constructors

<a id="m-xqueryoption-qname-string"></a>
### `XQueryOption(QName, string)`

```
public XQueryOption(QName Name, string Value);
```

One `declare option` declaration of a query prolog.

**Parameters**

- `Name`: The expanded name of the option.
- `Value`: The string value of the option.

## Properties

<a id="m-name"></a>
### `Name`

```
public QName Name { get; init; }
```

The expanded name of the option.

<a id="m-value"></a>
### `Value`

```
public string Value { get; init; }
```

The string value of the option.
