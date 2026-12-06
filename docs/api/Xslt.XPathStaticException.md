# `XPathStaticException` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class XPathStaticException : XPathErrorException
```

Static (compile-time) XPath error. ErrorCode is the W3C code, e.g. XPST0003 (syntax), XPST0081 (unknown prefix). Derives from [`XPathErrorException`](Xslt.XPathErrorException.md), not from [`XPathDynamicException`](Xslt.XPathDynamicException.md).

Inherits from [`XPathErrorException`](Xslt.XPathErrorException.md) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-xpathstaticexception-string-string-int"></a>
### `XPathStaticException(string, string, int)`

```
public XPathStaticException(string errorCode, string message, int position = -1);
```

Creates a static error with its W3C error code and, when known, the 0-based character offset in the expression.

## Properties

<a id="m-position"></a>
### `Position`

```
public int Position { get; }
```

0-based character offset into the expression, or -1 if unknown.
