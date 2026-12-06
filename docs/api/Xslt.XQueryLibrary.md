# `XQueryLibrary` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class XQueryLibrary
```

A library module compiled on its own ([`XQueryCompiler.CompileLibrary(String, String, CancellationToken)`](Xslt.XQueryCompiler.md#m-compilelibrary-string-string-cancellationtoken)): the compile step of `fn:load-xquery-module`. Immutable and reusable; every [`XQueryLibrary.Load(DynamicContext, IItem, IReadOnlyDictionary<QName, ISequence>)`](#m-load-dynamiccontext-iitem-ireadonlydictionary-qname-isequence) creates an independent instance with its own variable values.

## Properties

<a id="m-targetnamespace"></a>
### `TargetNamespace`

```
public string TargetNamespace { get; }
```

The target namespace of the module.

## Methods

<a id="m-load-dynamiccontext-iitem-ireadonlydictionary-qname-isequence"></a>
### `Load(DynamicContext, IItem, IReadOnlyDictionary<QName, ISequence>)`

```
public XdmMap Load(DynamicContext context, IItem? contextItem = null, IReadOnlyDictionary<QName, ISequence>? variables = null);
```

Instantiates the module (F&O 3.1 section 14.7.2): checks the supplied context item and variable values against the declared types (FOQM0005), initializes every global variable of the module (a dynamic error of an initializer is returned as is) and returns the map `{"variables": map(xs:QName, item()*), "functions": map(xs:QName, map(xs:integer, function(*)))}` of the module's public variables and functions. Private declarations and those of imported modules are not included. The functions keep the instance alive: they see its variable values.

**Parameters**

- `context`: The calling context (its resolvers, security state and budget are inherited by the module).
- `contextItem`: The context item for the initializers of the variables, or null.
- `variables`: Values of external variables by name; names that are not declared external variables are ignored.
