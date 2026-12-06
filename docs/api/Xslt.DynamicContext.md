# `DynamicContext` class

Namespace: `Xslt` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class DynamicContext
```

Dynamic evaluation context. The focus (item/position/size) is mutated and restored by the evaluator to avoid per-item allocations, so one instance must not be used from several threads concurrently. Variable bindings are an immutable linked list.

## Constructors

<a id="m-dynamiccontext"></a>
### `DynamicContext()`

```
public DynamicContext();
```

A context with an absent context item, position 1 and size 1.

<a id="m-dynamiccontext-iitem-int-int"></a>
### `DynamicContext(IItem, int, int)`

```
public DynamicContext(IItem? contextItem, int position = 1, int size = 1);
```

A context with the given focus (default position 1, size 1).

## Properties

<a id="m-collectionresolver"></a>
### `CollectionResolver`

```
public Func<string?, ISequence?>? CollectionResolver { get; set; }
```

Resolves fn:collection: the argument is the absolute collection URI, or null for the default collection (fn:collection() or an empty-sequence argument). Return null when the collection is not available (-\> FODC0002). Null by default: no collections are available.

<a id="m-contextitem"></a>
### `ContextItem`

```
public IItem? ContextItem { get; set; }
```

The context item (focus item); null means the context item is absent (XPDY0002 when an expression needs it).

<a id="m-currentdatetime"></a>
### `CurrentDateTime`

```
public DateTimeOffset CurrentDateTime { get; }
```

Current date/time; fixed on first access so it is stable during one evaluation.

<a id="m-defaultcollation"></a>
### `DefaultCollation`

```
public string DefaultCollation { get; }
```

The default collation URI of the static context in force (the codepoint collation when there is none).

<a id="m-documentresolver"></a>
### `DocumentResolver`

```
public Func<string, INode?>? DocumentResolver { get; set; }
```

Resolves an absolute document URI for fn:doc / fn:doc-available (null = not retrievable -\> FODC0002). Null by default: documents are then loaded from the local file system relative to the static base URI.

<a id="m-environmentprovider"></a>
### `EnvironmentProvider`

```
public IEnvironmentProvider EnvironmentProvider { get; set; }
```

Host hook for `fn:environment-variable`; the default has no variables.

<a id="m-globalvariables"></a>
### `GlobalVariables`

```
public Func<QName, DynamicContext, ISequence?>? GlobalVariables { get; set; }
```

Variable resolution fallback of XQuery: consulted when a variable is not in the local scope (global and external variables of a query module, which function bodies see although they run in a fresh local scope). Returns null when the name is not a global variable.

**Remarks**

Held in the host-services holder, so that contexts of the XPath and XSLT paths, which never set it, do not grow and a copy writes nothing.

<a id="m-implicittimezoneminutes"></a>
### `ImplicitTimezoneMinutes`

```
public int ImplicitTimezoneMinutes { get; set; }
```

Implicit timezone in minutes from UTC (default 0 = Z); applied to timezone-less date/time values.

<a id="m-indynamicinvocation"></a>
### `InDynamicInvocation`

```
public bool InDynamicInvocation { get; set; }
```

True while a function item is being invoked dynamically (a dynamic call, function-lookup, higher-order functions): functions that depend on the dynamic call chain, such as current-output-uri, then see no value.

<a id="m-invokedthroughitem"></a>
### `InvokedThroughItem`

```
public QName? InvokedThroughItem { get; set; }
```

The name of the built-in function being invoked through a function item (`f#n` or a dynamic call), else null; XSLT uses it to refuse current-group() and current-grouping-key() there.

<a id="m-namespaces"></a>
### `Namespaces`

```
public StaticNamespaces? Namespaces { get; set; }
```

Static namespaces, used e.g. to resolve prefixes in casts to xs:QName. Null unless set here or via a static context.

<a id="m-position"></a>
### `Position`

```
public int Position { get; set; }
```

1-based context position, as returned by fn:position().

<a id="m-security"></a>
### `Security`

```
public SecurityPolicy? Security { get; set; }
```

The security policy of this evaluation, or null when the host set none (no allocation on the default path). A host that evaluates XPath or XQuery sets it to put `fn:doc`, `fn:doc-available`, `fn:unparsed-text*` and `fn:json-doc` under the access rules and the evaluation limits of the policy. Copies of the context keep it and share one cache of the loaded documents and texts, which lasts as long as the policy stays set: assign a policy again (or use a new context) to start a run with an empty cache.

<a id="m-size"></a>
### `Size`

```
public int Size { get; set; }
```

Context size, as returned by fn:last().

<a id="m-static"></a>
### `Static`

```
public StaticContext Static { get; set; }
```

The static context this evaluation runs under ([`StaticContext.Default`](Xslt.StaticContext.md#m-default) unless set).

<a id="m-tracehandler"></a>
### `TraceHandler`

```
public Action<string, ISequence>? TraceHandler { get; set; }
```

Receives fn:trace output (label, value). Null = discard.

<a id="m-unparsedtextresolver"></a>
### `UnparsedTextResolver`

```
public IUnparsedTextResolver UnparsedTextResolver { get; set; }
```

Host hook for `fn:unparsed-text` and friends; the default raises FOUT1170.

## Methods

<a id="m-clonewithstatic-staticcontext"></a>
### `CloneWithStatic(StaticContext)`

```
public DynamicContext CloneWithStatic(StaticContext sc);
```

Copy that runs under `sc` while keeping explicit Functions/Namespaces overrides.

<a id="m-forbody-staticcontext-ireadonlylist-qname-ireadonlylist-isequence"></a>
### `ForBody(StaticContext, IReadOnlyList<QName>, IReadOnlyList<ISequence>)`

```
public DynamicContext ForBody(StaticContext sc, IReadOnlyList<QName> names, IReadOnlyList<ISequence> values);
```

Copy for running a function body or a global variable initializer: static context `sc`, no focus, a local scope that holds only the given bindings (the caller's local variables are not visible); everything else, including [`DynamicContext.GlobalVariables`](#m-globalvariables), is kept.

<a id="m-setvariable-qname-isequence"></a>
### `SetVariable(QName, ISequence)`

```
public DynamicContext SetVariable(QName name, ISequence value);
```

Binds a variable in this context (shadows earlier bindings of the same name).

<a id="m-trygetvariable-qname-isequence"></a>
### `TryGetVariable(QName, ISequence)`

```
public bool TryGetVariable(QName name, out ISequence value);
```

Looks up a variable binding (most recent first).

<a id="m-withfocus-iitem-int-int"></a>
### `WithFocus(IItem, int, int)`

```
public DynamicContext WithFocus(IItem? item, int position, int size);
```

Returns a copy with another focus (this instance is unchanged).

<a id="m-withvariable-qname-isequence"></a>
### `WithVariable(QName, ISequence)`

```
public DynamicContext WithVariable(QName name, ISequence value);
```

Returns a copy of this context with one more variable binding (this instance is unchanged).

## Fields

<a id="m-codepointcollation"></a>
### `CodepointCollation`

```
public const string CodepointCollation = "http://www.w3.org/2005/xpath-functions/collation/codepoint";
```

The URI of the Unicode codepoint collation.
