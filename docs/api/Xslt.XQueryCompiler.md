# `XQueryCompiler` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class XQueryCompiler
```

Compiles XQuery 3.1 main modules: the optional prolog (version, namespaces, defaults, setters, decimal formats, options, variables, functions, context item declaration) and the query body. Library modules and module imports are compiled by the module classes. Static errors surface as [`XPathStaticException`](Xslt.XPathStaticException.md) (XPST, XQST codes).

## Constructors

<a id="m-xquerycompiler"></a>
### `XQueryCompiler()`

```
public XQueryCompiler();
```

## Properties

<a id="m-extensionfunctions"></a>
### `ExtensionFunctions`

```
public ExtensionFunctionSet? ExtensionFunctions { get; set; }
```

The host extension functions the compiled queries can call, or null for none (the default: nothing is registered, nothing is allocated). Same semantics as `XsltCompilerOptions.ExtensionFunctions` and `StaticContext.WithExtensionFunctions`: the set is the allow-list (a function that is not registered is XPST0017), and a prolog `declare function ns:f($x) external;` binds by name and arity to a function of the set (XPST0017 when there is none). Imported library modules see the same set. A module loaded by `fn:load-xquery-module` sees only the functions flagged `VisibleInDynamicEvaluation`, as `xsl:evaluate` does.

<a id="m-moduleresolver"></a>
### `ModuleResolver`

```
public IModuleResolver? ModuleResolver { get; set; }
```

Finds the library modules of `import module` declarations. A host resolver is trusted (it is not checked against [`XQueryCompiler.Security`](#m-security)). Null (the default): with a [`XQueryCompiler.Security`](#m-security) policy the location hints are read as files through the policy ([`FileModuleResolver`](Xslt.FileModuleResolver.md)); without a policy no module can be located and every import is XQST0059. The parsed library modules are cached by location for the lifetime of the compiler ([`XQueryCompiler.ClearModuleCache()`](#m-clearmodulecache) drops them); setting the resolver also drops them.

<a id="m-security"></a>
### `Security`

```
public SecurityPolicy? Security { get; set; }
```

The security policy the compiled queries run under, or null for none (today's behaviour: no restriction on `fn:doc` and friends, see docs/security.md). It governs `fn:doc`, `fn:doc-available`, `fn:unparsed-text*` and `fn:json-doc` when no resolver answers, and the evaluation limits. A policy on the [`XQueryContext`](Xslt.XQueryContext.md) or [`DynamicContext`](Xslt.DynamicContext.md) given to a run takes precedence. A host [`XQueryContext.DocumentResolver`](Xslt.XQueryContext.md#m-documentresolver) stays trusted.

<a id="m-staticbaseuri"></a>
### `StaticBaseUri`

```
public string? StaticBaseUri { get; set; }
```

The static base URI (a shortcut for the same property of [`XQueryCompiler.StaticContext`](#m-staticcontext)); a `declare base-uri` overrides it for URI resolution. Under a [`XQueryCompiler.Security`](#m-security) policy with base-relative file access its directory is the readable root of the query and of the modules it imports: that root is taken from this value as the host set it, never from a base URI declared in the query text.

<a id="m-staticcontext"></a>
### `StaticContext`

```
public StaticContext StaticContext { get; set; }
```

The static context the module is compiled under: host namespace bindings, base URI, collations, and the variables the host binds at run time ([`StaticContext.VariableNames`](Xslt.StaticContext.md#m-variablenames); in XQuery every variable must be declared, so null means none besides the prolog's).

## Methods

<a id="m-clearmodulecache"></a>
### `ClearModuleCache()`

```
public void ClearModuleCache();
```

Drops the parsed library modules kept for reuse (use after a module file changed).

<a id="m-compile-string"></a>
### `Compile(string)`

```
public XQueryExecutable Compile(string query);
```

Compiles `query`. Throws [`XPathStaticException`](Xslt.XPathStaticException.md) for static errors.

<a id="m-compile-textreader-cancellationtoken"></a>
### `Compile(TextReader, CancellationToken)`

```
public XQueryExecutable Compile(TextReader query, CancellationToken token = default);
```

Compiles the query text read from `query`.

<a id="m-compile-uri-cancellationtoken"></a>
### `Compile(Uri, CancellationToken)`

```
public XQueryExecutable Compile(Uri location, CancellationToken token = default);
```

Compiles the query in the file `location` (an absolute `file:` URI), which becomes its static base URI. The host named it, so it is not checked against [`XQueryCompiler.Security`](#m-security) (as with a [`Stream`](https://learn.microsoft.com/dotnet/api/system.io.stream) the host opened); see [`XQueryCompiler.Compile(Stream, Uri, CancellationToken)`](#m-compile-stream-uri-cancellationtoken) for the encoding.

<a id="m-compile-string-cancellationtoken"></a>
### `Compile(string, CancellationToken)`

```
public XQueryExecutable Compile(string query, CancellationToken token);
```

As [`XQueryCompiler.Compile(String)`](#m-compile-string), with a cancellation token: a cancelled `token` stops the compilation with [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) (`XSEC0004`), checked before parsing, every 256 tokens while parsing, after parsing and between the modules of the import chain (the imported modules are parsed with the same token); the analysis of one module is not interrupted in the middle. The compiler's properties are read when this method is called, and the executable keeps its own copies (the policy is an immutable value, the static context and the extension function set are immutable).

<a id="m-compile-stream-uri-cancellationtoken"></a>
### `Compile(Stream, Uri, CancellationToken)`

```
public XQueryExecutable Compile(Stream query, Uri? baseUri, CancellationToken token = default);
```

Compiles the query text in `query` (UTF-8, a byte order mark is honoured; an `encoding` declaration of the version declaration is not used to re-decode it) with `baseUri` as the static base URI (and, under a base-relative [`XQueryCompiler.Security`](#m-security) policy, the readable root of the query and its imports). A null `baseUri` keeps the base URI of [`XQueryCompiler.StaticContext`](#m-staticcontext). The compiler's own properties are not changed.

<a id="m-compilelibrary-string-string-cancellationtoken"></a>
### `CompileLibrary(string, string, CancellationToken)`

```
public XQueryLibrary CompileLibrary(string text, string? location = null, CancellationToken token = default);
```

Compiles `text` as a library module on its own (the compile step of `fn:load-xquery-module`). The module's imports are resolved as for `Compile` ([`XQueryCompiler.ModuleResolver`](#m-moduleresolver), else [`XQueryCompiler.Security`](#m-security)). `location` is the absolute URI the text came from: the base URI of the module and the origin of its relative location hints. Throws [`XPathStaticException`](Xslt.XPathStaticException.md) for static errors, XPST0003 when the text is a main module.

<a id="m-declarevariable-qname"></a>
### `DeclareVariable(QName)`

```
public XQueryCompiler DeclareVariable(QName name);
```

Declares a variable the host supplies at run time without a prolog declaration (visible to the whole module).
