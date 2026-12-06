# `XsltCompiler` class

Namespace: `Xslt` | Package: `Xslt.Transform` | [API reference](README.md)

```
public sealed class XsltCompiler
```

Compiles a stylesheet into an immutable, thread-safe [`XsltExecutable`](Xslt.XsltExecutable.md). The options are read when `Compile` is called: every call works on a snapshot of the [`XsltCompilerOptions`](Xslt.XsltCompilerOptions.md) object, which also becomes the executable's own copy, so later changes to the options object affect neither a compilation nor an executable. The stylesheet is given as a [`Stream`](https://learn.microsoft.com/dotnet/api/system.io.stream) with its base URI, as [`String`](https://learn.microsoft.com/dotnet/api/system.string) or [`TextReader`](https://learn.microsoft.com/dotnet/api/system.io.textreader) (optional base URI) or as a [`Uri`](https://learn.microsoft.com/dotnet/api/system.uri) to read. Every overload has a [`CancellationToken`](https://learn.microsoft.com/dotnet/api/system.threading.cancellationtoken) that stops the compilation with `XSEC0004` between modules and declarations and inside static expressions (`use-when`, static variables).

## Constructors

<a id="m-xsltcompiler-xsltcompileroptions"></a>
### `XsltCompiler(XsltCompilerOptions)`

```
public XsltCompiler(XsltCompilerOptions? options = null);
```

Creates a compiler; the options (default: a new [`XsltCompilerOptions`](Xslt.XsltCompilerOptions.md)) are copied at every `Compile` call.

**Parameters**

- `options`: The compiler options, or `null` for a new [`XsltCompilerOptions`](Xslt.XsltCompilerOptions.md) with default values. The object is kept, not copied, until a `Compile` call snapshots it.

## Methods

<a id="m-compile-uri-cancellationtoken"></a>
### `Compile(Uri, CancellationToken)`

```
public XsltExecutable Compile(Uri location, CancellationToken token = default);
```

Compiles the stylesheet at `location`, which is its base URI. It is opened by the [`XsltCompilerOptions.StylesheetResolver`](Xslt.XsltCompilerOptions.md#m-stylesheetresolver) when one is set, else read from the file system (`file:` URIs only). The host named it, so it is not checked against the security policy (as with a [`Stream`](https://learn.microsoft.com/dotnet/api/system.io.stream) the host opened).

**Parameters**

- `location`: The absolute URI of the stylesheet; it is also its base URI.
- `token`: Cancels the compilation.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `location` is `null`.
- [`ArgumentException`](https://learn.microsoft.com/dotnet/api/system.argumentexception): `location` is not absolute, or no [`XsltCompilerOptions.StylesheetResolver`](Xslt.XsltCompilerOptions.md#m-stylesheetresolver) is set (or it returns `null`) and the URI is not a `file:` URI.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).

<a id="m-compile-uri-stream"></a>
### `Compile(Uri, Stream)`

```
public XsltExecutable Compile(Uri baseUri, Stream stylesheet);
```

Compiles the principal stylesheet module. Static errors raise [`XsltStaticException`](Xslt.XsltStaticException.md) (XTSE\*, XPST\*).

**Parameters**

- `baseUri`: The base URI of the stylesheet module; relative `xsl:include` and `xsl:import` locations are resolved against it.
- `stylesheet`: The stream with the stylesheet XML.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `baseUri` or `stylesheet` is `null`.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.

<a id="m-compile-stream-uri-cancellationtoken"></a>
### `Compile(Stream, Uri, CancellationToken)`

```
public XsltExecutable Compile(Stream stylesheet, Uri baseUri, CancellationToken token = default);
```

As [`XsltCompiler.Compile(Uri, Stream, CancellationToken)`](#m-compile-uri-stream-cancellationtoken), with the stream first like the [`String`](https://learn.microsoft.com/dotnet/api/system.string) and [`TextReader`](https://learn.microsoft.com/dotnet/api/system.io.textreader) overloads (the base URI last).

**Parameters**

- `stylesheet`: The stream with the stylesheet XML.
- `baseUri`: The base URI of the stylesheet module.
- `token`: Cancels the compilation.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `baseUri` or `stylesheet` is `null`.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).

<a id="m-compile-textreader-uri-cancellationtoken"></a>
### `Compile(TextReader, Uri, CancellationToken)`

```
public XsltExecutable Compile(TextReader stylesheet, Uri? baseUri = null, CancellationToken token = default);
```

Compiles the stylesheet read from `stylesheet`. It is text, so an `encoding` in its XML declaration plays no role and is dropped. `baseUri` is the base URI of the module (default: none).

**Parameters**

- `stylesheet`: The reader with the stylesheet text.
- `baseUri`: The base URI of the module, or `null` for none.
- `token`: Cancels the compilation.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stylesheet` is `null`.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).

<a id="m-compile-uri-stream-cancellationtoken"></a>
### `Compile(Uri, Stream, CancellationToken)`

```
public XsltExecutable Compile(Uri baseUri, Stream stylesheet, CancellationToken token);
```

As [`XsltCompiler.Compile(Uri, Stream)`](#m-compile-uri-stream); `token` cancels the compilation with [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) (`XSEC0004`).

**Parameters**

- `baseUri`: The base URI of the stylesheet module.
- `stylesheet`: The stream with the stylesheet XML.
- `token`: Cancels the compilation.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `baseUri` or `stylesheet` is `null`.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).

<a id="m-compile-string-uri-cancellationtoken"></a>
### `Compile(string, Uri, CancellationToken)`

```
public XsltExecutable Compile(string stylesheet, Uri? baseUri = null, CancellationToken token = default);
```

Compiles the stylesheet in `stylesheet`; `baseUri` (default: none, so relative `xsl:include` locations cannot be resolved) is the base URI of the module.

**Parameters**

- `stylesheet`: The stylesheet text.
- `baseUri`: The base URI of the module, or `null` for none.
- `token`: Cancels the compilation.

**Returns**

The compiled, immutable executable.

**Exceptions**

- [`ArgumentNullException`](https://learn.microsoft.com/dotnet/api/system.argumentnullexception): `stylesheet` is `null`.
- [`XsltStaticException`](Xslt.XsltStaticException.md): The stylesheet has a static error.
- [`SecurityPolicyException`](Xslt.SecurityPolicyException.md): The token was cancelled (`XSEC0004`).
