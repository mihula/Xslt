# `IModuleResolver` interface

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public interface IModuleResolver
```

Finds the modules of an `import module` declaration. The resolver a host sets on [`XQueryCompiler.ModuleResolver`](Xslt.XQueryCompiler.md#m-moduleresolver) is trusted: it is not subject to the security policy (like `DocumentResolver`), and it decides what the location hints mean.

Implemented in this API by [`FileModuleResolver`](Xslt.FileModuleResolver.md), [`InMemoryModuleResolver`](Xslt.InMemoryModuleResolver.md)

## Methods

<a id="m-resolve-string-ireadonlylist-string-string"></a>
### `Resolve(string, IReadOnlyList<string>, string)`

```
public abstract IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri);
```

Returns the modules for the target namespace `namespaceUri` and the location hints exactly as written in the import (possibly relative, to be resolved against `baseUri`, the static base URI of the importing module). An empty list means "not found" (XQST0059). May throw [`XPathStaticException`](Xslt.XPathStaticException.md) to report another static error.
