# `ExtensionFunctionSet` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class ExtensionFunctionSet
```

The host functions a host exposes to XPath, XSLT and XQuery code: immutable and safe to share between threads and transformations. Build it with [`ExtensionFunctionSetBuilder`](Xslt.ExtensionFunctionSetBuilder.md); give it to a [`StaticContext`](Xslt.StaticContext.md) (`AddExtensionFunctions` / `WithExtensionFunctions`) or to a compiler option. Functions are registered into a `FunctionLibrary` together with their signatures, so a call, `function-lookup`, `function-arity` and `function-available` see them like any other function.

## Properties

<a id="m-empty"></a>
### `Empty`

```
public static ExtensionFunctionSet Empty { get; }
```

A set without functions.

<a id="m-exceptiondetail"></a>
### `ExceptionDetail`

```
public ExtensionExceptionDetail ExceptionDetail { get; }
```

What an error raised for a host exception contains.

<a id="m-functions"></a>
### `Functions`

```
public IReadOnlyList<ExtensionFunctionDescriptor> Functions { get; }
```

All registered functions, ordered by namespace, local name and arity.

<a id="m-namespaces"></a>
### `Namespaces`

```
public IReadOnlyList<string> Namespaces { get; }
```

The allow-listed namespaces: exactly the namespaces the host registered functions or namespace blocks in.

<a id="m-services"></a>
### `Services`

```
public IServiceProvider? Services { get; }
```

The service provider the host supplied, if any (reachable through [`ExtensionContext.Services`](Xslt.ExtensionContext.md#m-services)).

## Methods

<a id="m-contains-qname-int"></a>
### `Contains(QName, int)`

```
public bool Contains(QName name, int arity);
```

True when a function with this name is registered for the arity.

**Parameters**

- `name`: The expanded name of the function.
- `arity`: The number of arguments.

**Returns**

`true` when a registered function covers the name and arity.

<a id="m-describe"></a>
### `Describe()`

```
public string Describe();
```

A deterministic text listing of the set for audit and golden tests: one line per function, sorted.

<a id="m-isnamespaceallowed-string"></a>
### `IsNamespaceAllowed(string)`

```
public bool IsNamespaceAllowed(string namespaceUri);
```

True when the host registered the namespace (the allow-list test).

**Parameters**

- `namespaceUri`: The namespace URI.

**Returns**

`true` when functions are registered in the namespace.

<a id="m-trygetdescriptor-qname-int-extensionfunctiondescriptor"></a>
### `TryGetDescriptor(QName, int, ExtensionFunctionDescriptor)`

```
public bool TryGetDescriptor(QName name, int arity, out ExtensionFunctionDescriptor descriptor);
```

The descriptor covering the name and arity.

**Parameters**

- `name`: The expanded name of the function.
- `arity`: The number of arguments.
- `descriptor`: Receives the descriptor, or `null` when none covers the name and arity.

**Returns**

`true` when a descriptor was found.

<a id="m-warmup"></a>
### `Warmup()`

```
public void Warmup();
```

Builds every invoker now (otherwise each is built on its first call), so the first call pays no expression-tree compile or JIT. Large sets are compiled on several threads (each function compiles independently and exactly once); the call returns when all are ready. Safe to call repeatedly and concurrently.
