# `ExtensionContext` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionContext
```

What a host function may read of the evaluation: the focus and a few dynamic context values. A function receives it when its first parameter is declared as [`ExtensionContext`](); such a function depends on the focus. The type wraps the engine's dynamic context so the engine can evolve; it must not be kept after the call.

## Properties

<a id="m-cancellationtoken"></a>
### `CancellationToken`

```
public CancellationToken CancellationToken { get; }
```

Cooperative cancellation of this call: the token of the transformation (`XsltTransformation.CancellationToken`), linked with the call timeout of the function ([`ExtensionFunctionOptions.CallTimeout(TimeSpan)`](Xslt.ExtensionFunctionOptions.md#m-calltimeout-timespan)) when one is set. `CancellationToken.None` outside a transformation. A host function that does I/O or loops is expected to observe it; throwing [`OperationCanceledException`](https://learn.microsoft.com/dotnet/api/system.operationcanceledexception) ends the run (XSEC0004) or, when only the call timeout expired, fails with XSEC0003. Neither can be caught by `xsl:try`.

<a id="m-contextitem"></a>
### `ContextItem`

```
public IItem ContextItem { get; }
```

The context item; throws XPDY0002 when it is absent.

<a id="m-currentdatetime"></a>
### `CurrentDateTime`

```
public DateTimeOffset CurrentDateTime { get; }
```

The current date and time (stable during one evaluation).

<a id="m-functionname"></a>
### `FunctionName`

```
public QName FunctionName { get; }
```

The expanded name of the function being called.

<a id="m-hascontextitem"></a>
### `HasContextItem`

```
public bool HasContextItem { get; }
```

True when a context item exists.

<a id="m-implicittimezoneminutes"></a>
### `ImplicitTimezoneMinutes`

```
public int ImplicitTimezoneMinutes { get; }
```

The implicit timezone in minutes from UTC.

<a id="m-istrusted"></a>
### `IsTrusted`

```
public bool IsTrusted { get; }
```

True when the function was registered with [`ExtensionFunctionOptions.Trusted(Boolean)`](Xslt.ExtensionFunctionOptions.md#m-trusted-bool).

<a id="m-position"></a>
### `Position`

```
public int Position { get; }
```

The context position; throws XPDY0002 when the context item is absent.

<a id="m-services"></a>
### `Services`

```
public IServiceProvider? Services { get; }
```

The service provider of this call: the one the host set on the transformation (`XsltTransformation.ServiceProvider`) when there is one, else the one of the function set, or null.

<a id="m-size"></a>
### `Size`

```
public int Size { get; }
```

The context size; throws XPDY0002 when the context item is absent.

<a id="m-staticbaseuri"></a>
### `StaticBaseUri`

```
public string? StaticBaseUri { get; }
```

The static base URI, or null.

## Methods

<a id="m-getrequiredservice-t"></a>
### `GetRequiredService<T>()`

```
public T GetRequiredService<T>() where T : class;
```

Like [`ExtensionContext.GetService()`](#m-getservice-t) but throws [`InvalidOperationException`](https://learn.microsoft.com/dotnet/api/system.invalidoperationexception) (reported as XEXT0001) when the service is missing.

<a id="m-getservice-t"></a>
### `GetService<T>()`

```
public T? GetService<T>() where T : class;
```

See [`ExtensionContext.GetService(Type)`](#m-getservice-type).

<a id="m-getservice-type"></a>
### `GetService(Type)`

```
public object? GetService(Type serviceType);
```

A service from the per-transformation provider, falling back to the provider of the function set. Instances obtained from the transformation provider are kept for the rest of the run (one per type and transformation); the engine never creates instances itself. Null when unavailable.

**Parameters**

- `serviceType`: The type of the service.

**Returns**

The service, or `null` when none is available.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `serviceType` is `null`.

<a id="m-message-string"></a>
### `Message(string)`

```
public void Message(string text);
```

Sends text to the message sink of the transformation, as if the stylesheet had run `xsl:message` (`XsltTransformation.MessageHandler`). Dropped outside a transformation.

**Parameters**

- `text`: The message text.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `text` is `null`.

<a id="m-openread-uri"></a>
### `OpenRead(Uri)`

```
public Stream OpenRead(Uri uri);
```

Opens the resource `uri` (file, http, https) for reading after [`ExtensionContext.ResolveReadAccess(Uri)`](#m-resolvereadaccess-uri); the policy also governs redirects and links. Throws [`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception) when it does not exist or its scheme is not handled.

**Parameters**

- `uri`: The URI to read; a relative URI is resolved against the static base URI.

**Returns**

A stream with the content of the resource.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `uri` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): The function is not trusted, there is no transformation, or a relative URI cannot be resolved (`XEXT0003`).
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The security policy denies the read (`XSEC0001`).
- [`FileNotFoundException`](https://learn.microsoft.com/dotnet/api/system.io.filenotfoundexception): The resource does not exist or its scheme is not handled.

<a id="m-resolvereadaccess-uri"></a>
### `ResolveReadAccess(Uri)`

```
public Uri ResolveReadAccess(Uri uri);
```

Checks a read of `uri` against the security policy of the transformation and returns the absolute URI to read (a relative URI is resolved against the static base URI). Only a function registered with [`ExtensionFunctionOptions.Trusted(Boolean)`](Xslt.ExtensionFunctionOptions.md#m-trusted-bool) may read at all: any other function, and any call outside a transformation, fails with XEXT0003 (catchable); a trusted function whose read the policy denies fails with XSEC0001 (not catchable). The policy only governs what the host code asks it about: nothing forces host code to call this.

**Parameters**

- `uri`: The URI to read; a relative URI is resolved against the static base URI.

**Returns**

The absolute URI to read.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `uri` is `null`.
- [`XPathDynamicException`](Xslt.XPathDynamicException.md): The function is not trusted, there is no transformation, or a relative URI cannot be resolved (`XEXT0003`).
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The security policy denies the read (`XSEC0001`).
