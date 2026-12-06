# `XsdSchemaSet` class

Namespace: `Xslt` | Package: `Xslt.Schema` | [API reference](README.md)

```
public sealed class XsdSchemaSet : ISchemaContext, ISchemaNodeValidator
```

The compiled components of a set of schema documents: global types, element and attribute declarations, groups, attribute groups, notations and identity constraints. Read-only once built (see `XsdSchemaSetBuilder`), so it can be shared between threads like a compiled stylesheet. It is the `ISchemaContext` handed to the XPath static context; names that are not found fall back to the built-in types. The loader and the component compilers fill it through the builder.

Implements `ISchemaContext`, `ISchemaNodeValidator`

## Properties

<a id="m-empty"></a>
### `Empty`

```
public static XsdSchemaSet Empty { get; }
```

A set without any user component: behaves like the built-in context but reports schema awareness.

<a id="m-isschemaaware"></a>
### `IsSchemaAware`

```
public bool IsSchemaAware { get; }
```

Always true: a compiled schema set makes the evaluation schema-aware.

## Methods

<a id="m-containsnamespace-string"></a>
### `ContainsNamespace(string)`

```
public bool ContainsNamespace(string namespaceUri);
```

True when the set defines at least one global component in `namespaceUri` (the empty string is no namespace).

<a id="m-merge-xsdschemaset-xsdschemaset"></a>
### `Merge(XsdSchemaSet, XsdSchemaSet)`

```
public static XsdSchemaSet Merge(XsdSchemaSet first, XsdSchemaSet second);
```

A set with the components of `first` and, for names it does not define, those of `second` (the schemas of a host-supplied set plus the ones `xsl:import-schema` adds). The components are shared, not copied; a component of `second` that refers to one of `first` was resolved when `second` was compiled.
