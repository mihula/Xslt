# `ExtensionRegistrationException` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionRegistrationException : ArgumentException
```

A registration of an extension function was rejected at build time; [`ExtensionRegistrationException.ErrorCode`](#m-errorcode) is one of [`ExtensionErrorCodes`](Xslt.ExtensionErrorCodes.md).

Inherits from [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception) > [`SystemException`](https://learn.microsoft.com/dotnet/api/system.systemexception) > [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

## Constructors

<a id="m-extensionregistrationexception-string-string-string"></a>
### `ExtensionRegistrationException(string, string, string)`

```
public ExtensionRegistrationException(string errorCode, string message, string? paramName = null);
```

Creates a registration error with its code, message and, when it concerns an argument, the parameter name.

## Properties

<a id="m-errorcode"></a>
### `ErrorCode`

```
public string ErrorCode { get; }
```

The registration error code (`XEXT*`), see [`ExtensionErrorCodes`](Xslt.ExtensionErrorCodes.md).
