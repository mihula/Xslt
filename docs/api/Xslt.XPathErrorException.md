# `XPathErrorException` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public abstract class XPathErrorException : Exception
```

Root of every error that carries a W3C error code, in XPath, XQuery and XSLT: catch this to handle any of them by its code. The family:

- [`XPathStaticException`](Xslt.XPathStaticException.md): parse and static-analysis errors of XPath and XQuery (XPST, XQST, ...).
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): dynamic and type errors (FORG, XPTY, FOAR, ...); [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) (XSEC) is a special kind of it that `xsl:try` and `try/catch` never catch.
- `XsltStaticException` and `XsltDynamicException` (package Xslt.Transform): the same split for stylesheets; XPath errors found in a stylesheet keep their XPath code.

The leaves are siblings, so a `catch (XPathDynamicException)` keeps catching only dynamic errors. Not part of the family by design: `ExtensionRegistrationException` (an [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception): the host passed a bad registration, nothing a query or stylesheet can cause) and `SchemaCompilationException` (a list of schema diagnostics, no single code). Every member of the family has [`XPathErrorException.ErrorCode`](#m-errorcode), [`XPathErrorException.ErrorName`](#m-errorname) and [`XPathErrorException.Location`](#m-location).

Inherits from [`Exception`](https://learn.microsoft.com/dotnet/api/system.exception)

Derived in this API by [`XPathDynamicException`](Xslt.XPathDynamicException.md), [`XPathStaticException`](Xslt.XPathStaticException.md), [`XsltDynamicException`](Xslt.XsltDynamicException.md), [`XsltStaticException`](Xslt.XsltStaticException.md)

## Constructors

<a id="m-xpatherrorexception-string-string"></a>
### `XPathErrorException(string, string)`

```
protected XPathErrorException(string errorCode, string message);
```

Creates the exception for the W3C error `errorCode`.

<a id="m-xpatherrorexception-string-string-exception"></a>
### `XPathErrorException(string, string, Exception)`

```
protected XPathErrorException(string errorCode, string message, Exception? innerException);
```

Creates the exception for the W3C error `errorCode`, keeping the exception that caused it.

## Properties

<a id="m-errorcode"></a>
### `ErrorCode`

```
public string ErrorCode { get; }
```

The local part of the W3C error code, e.g. XPST0003, FORG0001, XPTY0004.

<a id="m-errorname"></a>
### `ErrorName`

```
public QName ErrorName { get; set; }
```

The error code as a QName (namespace plus code), never null: the name the error was raised with (XQuery `$err:code` of an error raised by `fn:error` with a namespaced code), else the standard `err` namespace (`http://www.w3.org/2005/xqt-errors`).

<a id="m-location"></a>
### `Location`

```
public ErrorLocation? Location { get; set; }
```

Where the error was raised (`$err:module`, `$err:line-number`, `$err:column-number`), or null when unknown.

<a id="m-value"></a>
### `Value`

```
public ISequence? Value { get; set; }
```

The value passed to `fn:error` (`$err:value`), or null.
