# `XPathFunctionAttribute` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathFunctionAttribute : Attribute
```

Marks a public method as an extension function. Only methods carrying it are ever registered. The method name defaults to the kebab-case of the .NET name (`ConcatAll` becomes `concat-all`). Optional (default-valued) and [`XPathOptionalAttribute`](Xslt.XPathOptionalAttribute.md) parameters and `params` arrays produce a range of arities. Generic, `ref`/`out`, and `Task`-returning methods are rejected at registration.

Inherits from [`Attribute`](https://learn.microsoft.com/dotnet/api/system.attribute)

## Constructors

<a id="m-xpathfunctionattribute"></a>
### `XPathFunctionAttribute()`

```
public XPathFunctionAttribute();
```

Marks a method as an extension function named after the method in kebab-case (`ConcatAll` becomes `concat-all`).

<a id="m-xpathfunctionattribute-string"></a>
### `XPathFunctionAttribute(string)`

```
public XPathFunctionAttribute(string name);
```

Marks a method as an extension function with an explicit local name.

## Properties

<a id="m-description"></a>
### `Description`

```
public string? Description { get; set; }
```

See [`ExtensionFunctionOptions.Description(String)`](Xslt.ExtensionFunctionOptions.md#m-description-string).

<a id="m-deterministic"></a>
### `Deterministic`

```
public bool Deterministic { get; set; }
```

See [`ExtensionFunctionOptions.Deterministic(Boolean)`](Xslt.ExtensionFunctionOptions.md#m-deterministic-bool).

<a id="m-name"></a>
### `Name`

```
public string? Name { get; }
```

The local name; null derives it from the method name.

<a id="m-streamability"></a>
### `Streamability`

```
public ExtensionStreamability Streamability { get; set; }
```

See [`ExtensionFunctionOptions.Streamability(ExtensionStreamability)`](Xslt.ExtensionFunctionOptions.md#m-streamability-extensionstreamability).

<a id="m-trusted"></a>
### `Trusted`

```
public bool Trusted { get; set; }
```

See [`ExtensionFunctionOptions.Trusted(Boolean)`](Xslt.ExtensionFunctionOptions.md#m-trusted-bool).

<a id="m-visibleindynamicevaluation"></a>
### `VisibleInDynamicEvaluation`

```
public bool VisibleInDynamicEvaluation { get; set; }
```

See [`ExtensionFunctionOptions.VisibleInDynamicEvaluation(Boolean)`](Xslt.ExtensionFunctionOptions.md#m-visibleindynamicevaluation-bool).
