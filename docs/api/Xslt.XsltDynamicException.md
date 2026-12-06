# `XsltDynamicException` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltDynamicException : XPathErrorException
```

Dynamic error raised while running a transformation, carrying the W3C code (XTDE0040, ...). Dynamic XPath errors (FORG0001, XPTY0004, ...) are reported through this type with their own code.

Inherits from [`XPathErrorException`](Xslt.XPathErrorException.md) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-xsltdynamicexception-string-string"></a>
### `XsltDynamicException(string, string)`

```
public XsltDynamicException(string errorCode, string message);
```

Creates a dynamic error with its W3C error code; the message is prefixed with the code.
