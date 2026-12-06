# `XPathDynamicException` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public class XPathDynamicException : XPathErrorException
```

Dynamic/type XPath error carrying a W3C error code (FORG0001, XPTY0004, FOAR0001, ...). Static errors are `XPathStaticException`; both derive from [`XPathErrorException`](Xslt.XPathErrorException.md).

Inherits from [`XPathErrorException`](Xslt.XPathErrorException.md) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

Derived in this API by [`SecurityPolicyException`](Xslt.SecurityPolicyException.md)

## Constructors

<a id="m-xpathdynamicexception-string-string"></a>
### `XPathDynamicException(string, string)`

```
public XPathDynamicException(string errorCode, string message);
```

Creates a dynamic error with its W3C error code; the message is prefixed with the code.

<a id="m-xpathdynamicexception-string-string-exception"></a>
### `XPathDynamicException(string, string, Exception)`

```
public XPathDynamicException(string errorCode, string message, Exception? innerException);
```

As above, keeping the exception that caused the error (for example the exception a host extension function threw).
