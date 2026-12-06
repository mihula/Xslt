# `ExtensionErrorCodes` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public static class ExtensionErrorCodes
```

The `XEXT` error code family of host extension functions (a project code family like `XSEC`). Run-time codes are raised as [`XPathDynamicException`](Xslt.XPathDynamicException.md) (catchable by `xsl:try` and XQuery `try/catch`); registration codes appear in [`ExtensionRegistrationException.ErrorCode`](Xslt.ExtensionRegistrationException.md#m-errorcode).

## Fields

<a id="m-asyncnotsupported"></a>
### `AsyncNotSupported`

```
public const string AsyncNotSupported = "XEXT0011";
```

Registration: an asynchronous method (`Task`, `ValueTask`) was registered.

<a id="m-denied"></a>
### `Denied`

```
public const string Denied = "XEXT0003";
```

Denied: a function that is not usable at compile time (not deterministic, uses the focus, or switched off) called in `use-when` or a static expression, or a read through `ExtensionContext.ResolveReadAccess` by a function not registered as trusted, outside a transformation, or with a relative URI and no absolute static base URI; raised by the XSLT integration and the extension context.

<a id="m-duplicate"></a>
### `Duplicate`

```
public const string Duplicate = "XEXT0013";
```

Registration: the same (namespace, name, arity) was registered twice.

<a id="m-hostfailure"></a>
### `HostFailure`

```
public const string HostFailure = "XEXT0001";
```

Run time: the host code threw an exception (the original is the `Exception.InnerException`).

<a id="m-instanceunavailable"></a>
### `InstanceUnavailable`

```
public const string InstanceUnavailable = "XEXT0016";
```

Run time: an instance method was called but the host supplied no instance (no service of the type, a factory returned null).

<a id="m-invalidregistration"></a>
### `InvalidRegistration`

```
public const string InvalidRegistration = "XEXT0015";
```

Registration: the function name, delegate or options are invalid.

<a id="m-namespacenotallowed"></a>
### `NamespaceNotAllowed`

```
public const string NamespaceNotAllowed = "XEXT0014";
```

Registration: the namespace is not in the allow-list of the builder.

<a id="m-reservednamespace"></a>
### `ReservedNamespace`

```
public const string ReservedNamespace = "XEXT0012";
```

Registration: the namespace is reserved by the engine or by a standard, or empty.

<a id="m-resultnotconvertible"></a>
### `ResultNotConvertible`

```
public const string ResultNotConvertible = "XEXT0002";
```

Run time: the result of the host code cannot be converted to the declared type (null for a mandatory result, unmapped value).

<a id="m-unsupportedtype"></a>
### `UnsupportedType`

```
public const string UnsupportedType = "XEXT0010";
```

Registration: a .NET type in a signature cannot be mapped to an XDM type (or an XDM type name is unknown).
