# `XsltStaticException` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltStaticException : XPathErrorException
```

Static (compile-time) stylesheet error carrying the W3C code (XTSE0010, ...). XPath static errors found in stylesheet expressions (XPST0003, XPST0008, ...) are reported through this type with their own XPath code.

Inherits from [`XPathErrorException`](Xslt.XPathErrorException.md) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-xsltstaticexception-string-string"></a>
### `XsltStaticException(string, string)`

```
public XsltStaticException(string errorCode, string message);
```

Creates a static error with its W3C error code; the message is prefixed with the code.
