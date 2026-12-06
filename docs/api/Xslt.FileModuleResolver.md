# `FileModuleResolver` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class FileModuleResolver : IModuleResolver
```

The default loader: reads the location hints as files (and, if the policy enables it, http/https resources) through the [`SecurityPolicy`](Xslt.SecurityPolicy.md) of the compiler, relative hints against the base URI of the importing module. Without hints nothing can be located. A denied access is `XSEC0001` (non-catchable); a hint that cannot be read is skipped, and an import left with no module is XQST0059.

What may be read is fixed when the resolver is made, never by the base URI of the importing module: a `declare base-uri` or a location hint only resolves relative hints. The engine's own instances (a compiler or `fn:load-xquery-module` without a host resolver) read below the roots of the compilation or run (the base URI the host gave the compiler, or the roots of the caller) and the directories of the policy. An instance a host creates itself reads below the directory of the base URI it was given (if any) and the directories of the policy.

Implements [`IModuleResolver`](Xslt.IModuleResolver.md)

## Constructors

<a id="m-filemoduleresolver-securitypolicy"></a>
### `FileModuleResolver(SecurityPolicy)`

```
public FileModuleResolver(SecurityPolicy policy);
```

A resolver that reads only what the policy itself allows (its `Read.BaseDirectories`; everything with unrestricted file access).

<a id="m-filemoduleresolver-securitypolicy-string"></a>
### `FileModuleResolver(SecurityPolicy, string)`

```
public FileModuleResolver(SecurityPolicy policy, string? baseUri);
```

A resolver that may also read below the directory of `baseUri` (a location the host trusts, typically the URI of the main module).

## Methods

<a id="m-resolve-string-ireadonlylist-string-string"></a>
### `Resolve(string, IReadOnlyList<string>, string)`

```
public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri);
```

Returns the modules for the target namespace `namespaceUri` and the location hints exactly as written in the import (possibly relative, to be resolved against `baseUri`, the static base URI of the importing module). An empty list means "not found" (XQST0059). May throw [`XPathStaticException`](Xslt.XPathStaticException.md) to report another static error.
