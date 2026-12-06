# `InMemoryModuleResolver` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class InMemoryModuleResolver : IModuleResolver
```

A resolver over registered texts: by target namespace and, when the import has location hints, by the location the module was registered under.

Implements [`IModuleResolver`](Xslt.IModuleResolver.md)

## Constructors

<a id="m-inmemorymoduleresolver"></a>
### `InMemoryModuleResolver()`

```
public InMemoryModuleResolver();
```

## Methods

<a id="m-add-string-string-string"></a>
### `Add(string, string, string)`

```
public InMemoryModuleResolver Add(string namespaceUri, string text, string? location = null);
```

Registers `text` as a module of `namespaceUri`; `location` (an absolute URI) is matched against location hints and becomes the module's base URI.

<a id="m-resolve-string-ireadonlylist-string-string"></a>
### `Resolve(string, IReadOnlyList<string>, string)`

```
public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri);
```

Returns the modules for the target namespace `namespaceUri` and the location hints exactly as written in the import (possibly relative, to be resolved against `baseUri`, the static base URI of the importing module). An empty list means "not found" (XQST0059). May throw [`XPathStaticException`](Xslt.XPathStaticException.md) to report another static error.
