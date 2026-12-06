# `StaticNamespaces` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class StaticNamespaces
```

Static namespace context used by the parser to resolve prefixes.

## Constructors

<a id="m-staticnamespaces"></a>
### `StaticNamespaces()`

```
public StaticNamespaces();
```

## Properties

<a id="m-defaultelementnamespace"></a>
### `DefaultElementNamespace`

```
public string DefaultElementNamespace { get; set; }
```

Namespace for unprefixed element name tests (and type names). "" = none.

<a id="m-defaultfunctionnamespace"></a>
### `DefaultFunctionNamespace`

```
public string DefaultFunctionNamespace { get; set; }
```

Namespace for unprefixed function names.

## Methods

<a id="m-add-string-string"></a>
### `Add(string, string)`

```
public StaticNamespaces Add(string prefix, string uri);
```

Binds (or rebinds) a prefix.

<a id="m-clone"></a>
### `Clone()`

```
public StaticNamespaces Clone();
```

Independent copy of this namespace context.

<a id="m-remove-string"></a>
### `Remove(string)`

```
public StaticNamespaces Remove(string prefix);
```

Removes the binding of `prefix` (XQuery `declare namespace p = ""`); no effect when it is not bound.

<a id="m-removepredeclared-string"></a>
### `RemovePredeclared(string)`

```
public StaticNamespaces RemovePredeclared(string prefix);
```

Removes the predeclared binding of `prefix` (xs, xsi, fn, local; `xml` can never be removed) unless it has been rebound to another namespace in the meantime (call it before adding the host's own declarations). Used by hosts such as XSLT where only the namespaces declared in the stylesheet are in scope, so that e.g. `fn:foo()` without a declaration for `fn` is XPST0081.

<a id="m-tryresolve-string-string"></a>
### `TryResolve(string, string)`

```
public bool TryResolve(string prefix, out string uri);
```

Resolves a prefix to its namespace URI; returns false when the prefix is not bound.

## Fields

<a id="m-xpathfunctionsnamespace"></a>
### `XPathFunctionsNamespace`

```
public const string XPathFunctionsNamespace = "http://www.w3.org/2005/xpath-functions";
```

The namespace URI of the standard functions, `http://www.w3.org/2005/xpath-functions`.
