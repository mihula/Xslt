# `XPathTypeAttribute` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathTypeAttribute : Attribute
```

Declares the XDM type of a parameter or of the return value of a host function when the .NET type alone does not say it: a `string` that is an `xs:anyURI`, a `byte[]` that is `xs:hexBinary`, an `object` or [`IItem`](Xslt.Xdm.IItem.md) restricted to `element()`, a [`ISequence`](Xslt.Xdm.ISequence.md) declared `xs:integer*`, an `IReadOnlyList<T>` that is `array(*)`. The text is a sequence type (`xs:anyURI`, `xs:string?`, `element()*`, `map(xs:string, item()*)`); the occurrence indicator, when given, must suit the .NET type. An override the .NET type cannot hold, or an unknown type name, is rejected at registration ([`ExtensionErrorCodes.UnsupportedType`](Xslt.ExtensionErrorCodes.md#m-unsupportedtype)). Works on lambda parameters too: `([XPathType("xs:anyURI")] string u) => ...`.

Inherits from [`Attribute`](https://learn.microsoft.com/dotnet/api/system.attribute)

## Constructors

<a id="m-xpathtypeattribute-string"></a>
### `XPathTypeAttribute(string)`

```
public XPathTypeAttribute(string type);
```

Declares the XPath sequence type (for example `xs:string*`) of the parameter or return value, overriding the one inferred from the .NET type.

## Properties

<a id="m-type"></a>
### `Type`

```
public string Type { get; }
```

The sequence type text.
