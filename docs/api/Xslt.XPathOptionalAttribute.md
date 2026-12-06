# `XPathOptionalAttribute` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathOptionalAttribute : Attribute
```

Marks a nullable parameter (`string?`, `Nullable<T>`) without a C# default value as optional: the function is also callable without it (and without any parameter after it, which must be optional too), and the parameter is then `null`. Works on lambda parameters.

Inherits from [`Attribute`](https://learn.microsoft.com/dotnet/api/system.attribute)

## Constructors

<a id="m-xpathoptionalattribute"></a>
### `XPathOptionalAttribute()`

```
public XPathOptionalAttribute();
```
