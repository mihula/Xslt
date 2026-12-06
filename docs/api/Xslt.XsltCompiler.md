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

## Methods

<a id="m-compile-uri-cancellationtoken"></a>
### `Compile(Uri, CancellationToken)`

```
public XsltExecutable Compile(Uri location, CancellationToken token = default);
```

Compiles the stylesheet at `location`, which is its base URI. It is opened by the [`XsltCompilerOptions.StylesheetResolver`](Xslt.XsltCompilerOptions.md#m-stylesheetresolver) when one is set, else read from the file system (`file:` URIs only). The host named it, so it is not checked against the security policy (as with a [`Stream`](https://learn.microsoft.com/dotnet/api/system.io.stream) the host opened).

<a id="m-compile-uri-stream"></a>
### `Compile(Uri, Stream)`

```
public XsltExecutable Compile(Uri baseUri, Stream stylesheet);
```

Compiles the principal stylesheet module. Static errors raise [`XsltStaticException`](Xslt.XsltStaticException.md) (XTSE\*, XPST\*).

<a id="m-compile-stream-uri-cancellationtoken"></a>
### `Compile(Stream, Uri, CancellationToken)`

```
public XsltExecutable Compile(Stream stylesheet, Uri baseUri, CancellationToken token = default);
```

As [`XsltCompiler.Compile(Uri, Stream, CancellationToken)`](#m-compile-uri-stream-cancellationtoken), with the stream first like the [`String`](https://learn.microsoft.com/dotnet/api/system.string) and [`TextReader`](https://learn.microsoft.com/dotnet/api/system.io.textreader) overloads (the base URI last).

<a id="m-compile-textreader-uri-cancellationtoken"></a>
### `Compile(TextReader, Uri, CancellationToken)`

```
public XsltExecutable Compile(TextReader stylesheet, Uri? baseUri = null, CancellationToken token = default);
```

Compiles the stylesheet read from `stylesheet`. It is text, so an `encoding` in its XML declaration plays no role and is dropped. `baseUri` is the base URI of the module (default: none).

<a id="m-compile-uri-stream-cancellationtoken"></a>
### `Compile(Uri, Stream, CancellationToken)`

```
public XsltExecutable Compile(Uri baseUri, Stream stylesheet, CancellationToken token);
```

As [`XsltCompiler.Compile(Uri, Stream)`](#m-compile-uri-stream); `token` cancels the compilation with [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) (`XSEC0004`).

<a id="m-compile-string-uri-cancellationtoken"></a>
### `Compile(string, Uri, CancellationToken)`

```
public XsltExecutable Compile(string stylesheet, Uri? baseUri = null, CancellationToken token = default);
```

Compiles the stylesheet in `stylesheet`; `baseUri` (default: none, so relative `xsl:include` locations cannot be resolved) is the base URI of the module.
