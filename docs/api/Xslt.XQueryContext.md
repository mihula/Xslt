# `XQueryContext` class

Namespace: `Xslt` | Package: `Xslt.XQuery` | [API reference](README.md)

```
public sealed class XQueryContext
```

The run-time inputs of a query: the context item, external variable values and the document and collection resolvers.

## Constructors

<a id="m-xquerycontext"></a>
### `XQueryContext()`

```
public XQueryContext();
```

## Properties

<a id="m-collectionresolver"></a>
### `CollectionResolver`

```
public Func<string?, ISequence?>? CollectionResolver { get; set; }
```

Resolver of `fn:collection` (see [`DynamicContext.CollectionResolver`](Xslt.DynamicContext.md#m-collectionresolver)).

<a id="m-contextitem"></a>
### `ContextItem`

```
public IItem? ContextItem { get; set; }
```

The initial context item; null when the query has none.

<a id="m-documentresolver"></a>
### `DocumentResolver`

```
public Func<string, INode?>? DocumentResolver { get; set; }
```

Resolver of `fn:doc` (see [`DynamicContext.DocumentResolver`](Xslt.DynamicContext.md#m-documentresolver)).

<a id="m-security"></a>
### `Security`

```
public SecurityPolicy? Security { get; set; }
```

The security policy of this run (overrides that of the compiler); null: the compiler's, if any. See [`XQueryCompiler.Security`](Xslt.XQueryCompiler.md#m-security).

<a id="m-variables"></a>
### `Variables`

```
public IReadOnlyDictionary<QName, ISequence>? Variables { get; set; }
```

Values of external variables by expanded name.

## Methods

<a id="m-createdynamiccontext"></a>
### `CreateDynamicContext()`

```
public DynamicContext CreateDynamicContext();
```

The dynamic context this wrapper stands for.
