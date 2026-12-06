# `StreamingCursor` class

Namespace: `Xslt.Xdm` | Package: `Xslt.XPath` | [API reference](README.md)

```
public sealed class StreamingCursor : IDisposable
```

Forward-only, pull-based cursor over an XML token source that exposes the current node without building a tree. Call [`StreamingCursor.MoveNext()`](#m-movenext) to advance in document order (document node first); inspect the current node through the `Current*` members or the [`StreamingCursor.Current`](#m-current) handle. Dispose it to return pooled buffers (and the source, if owned). Not thread-safe. See the design notes above for handle validity, supported axes and allocation behaviour.

Implements [`IDisposable`](https://learn.microsoft.com/dotnet/api/system.idisposable)

## Properties

<a id="m-childrenseeninparent"></a>
### `ChildrenSeenInParent`

```
public int ChildrenSeenInParent { get; }
```

Number of children of the innermost open element seen so far (preceding-sibling count for the next child).

<a id="m-current"></a>
### `Current`

```
public StreamNode Current { get; }
```

The current node as a handle (allocated lazily, cached per position).

<a id="m-currentkind"></a>
### `CurrentKind`

```
public NodeKind CurrentKind { get; }
```

Kind of the current node. Throws XTDE3365 when there is no current node.

<a id="m-currentlocalname"></a>
### `CurrentLocalName`

```
public string CurrentLocalName { get; }
```

The local name of the current element or the target of the current processing instruction; empty for other kinds.

<a id="m-currentname"></a>
### `CurrentName`

```
public QName CurrentName { get; }
```

Name of the current element/PI; default for other kinds.

<a id="m-currentnamespace"></a>
### `CurrentNamespace`

```
public string CurrentNamespace { get; }
```

The namespace URI of the current element; empty for other kinds. Throws when there is no current node.

<a id="m-currentprefix"></a>
### `CurrentPrefix`

```
public string CurrentPrefix { get; }
```

The prefix of the current element; empty for other kinds.

<a id="m-currenttext"></a>
### `CurrentText`

```
public ReadOnlySpan<char> CurrentText { get; }
```

Text of the current text node (pooled buffer; valid until the next cursor movement).

<a id="m-depth"></a>
### `Depth`

```
public int Depth { get; }
```

Number of ancestors of the current node (document = 0, root element = 1).

<a id="m-elementposition"></a>
### `ElementPosition`

```
public int ElementPosition { get; }
```

1-based position of the current element among its element siblings (0 if the current node is not an element).

<a id="m-generation"></a>
### `Generation`

```
public int Generation { get; }
```

Bumped on every movement; handles of leaf nodes are valid while it is unchanged.

<a id="m-hascurrent"></a>
### `HasCurrent`

```
public bool HasCurrent { get; }
```

True while the cursor is positioned on a node (false before the first move, after Skip/ConsumeText, and at the end).

<a id="m-isfinished"></a>
### `IsFinished`

```
public bool IsFinished { get; }
```

True once the end of the input has been reached or the cursor was disposed.

<a id="m-options"></a>
### `Options`

```
public StreamingOptions Options { get; }
```

The options this cursor was created with.

<a id="m-position"></a>
### `Position`

```
public int Position { get; }
```

1-based position of the current node among all its siblings seen so far (preceding siblings = Position - 1).

## Methods

<a id="m-attributeequals-string-string-string"></a>
### `AttributeEquals(string, string, string)`

```
public bool AttributeEquals(string local, string ns, string value);
```

Compares an attribute of the current element with a value, without allocating when possible.

<a id="m-consumestringvalue"></a>
### `ConsumeStringValue()`

```
public string ConsumeStringValue();
```

Allocating variant of [`StreamingCursor.ConsumeText()`](#m-consumetext).

<a id="m-consumestringvalueto-stringbuilder"></a>
### `ConsumeStringValueTo(StringBuilder)`

```
public void ConsumeStringValueTo(StringBuilder sb);
```

Consumes the current element (or reads the current text node) and appends its string value to `sb`.

<a id="m-consumetext"></a>
### `ConsumeText()`

```
public ReadOnlySpan<char> ConsumeText();
```

Consumes the content of the current element and returns its string value in the pooled buffer. The cursor then has no current node (ancestors stay valid; the next MoveNext continues after the element). Valid until the next cursor operation. For text nodes returns the text without consuming anything.

<a id="m-create-stream-streamingoptions"></a>
### `Create(Stream, StreamingOptions)`

```
public static StreamingCursor Create(Stream stream, StreamingOptions? options = null);
```

Cursor over a stream (UTF-8/UTF-16 detected by XmlReader; DTDs prohibited). The stream is disposed with the cursor.

<a id="m-create-xmlreader-streamingoptions-bool"></a>
### `Create(XmlReader, StreamingOptions, bool)`

```
public static StreamingCursor Create(XmlReader reader, StreamingOptions? options = null, bool ownsReader = false);
```

Cursor over an existing reader. The reader is disposed with the cursor only when `ownsReader` is true.

<a id="m-dispose"></a>
### `Dispose()`

```
public void Dispose();
```

Releases the reader the cursor owns.

<a id="m-fromstring-string-streamingoptions"></a>
### `FromString(string, StreamingOptions)`

```
public static StreamingCursor FromString(string xml, StreamingOptions? options = null);
```

Cursor over an in-memory XML string (mainly for tests and samples).

<a id="m-getattribute-string-string"></a>
### `GetAttribute(string, string)`

```
public string? GetAttribute(string local, string ns = "");
```

Value of attribute (`ns`, `local`) of the current element, or null. Allocates the value string.

<a id="m-getinscopenamespaces"></a>
### `GetInScopeNamespaces()`

```
public IDictionary<string, string> GetInScopeNamespaces();
```

In-scope namespaces of the current element (allocates; current element only).

<a id="m-matchesname-readonlyspan-char-readonlyspan-char"></a>
### `MatchesName(ReadOnlySpan<char>, ReadOnlySpan<char>)`

```
public bool MatchesName(ReadOnlySpan<char> ns, ReadOnlySpan<char> local);
```

True when the current element/PI is named (`ns`, `local`); no allocation.

<a id="m-movenext"></a>
### `MoveNext()`

```
public bool MoveNext();
```

Advances to the next node in document order (document node first; then elements, text, comments, PIs; attributes are reached through the attribute accessors). Returns false at the end of the input.

<a id="m-requirecurrent-streamnode"></a>
### `RequireCurrent(StreamNode)`

```
public void RequireCurrent(StreamNode n);
```

Throws XTDE3365 unless `n` is the current node of this cursor and has not been consumed.

<a id="m-select-string"></a>
### `Select(string)`

```
public IEnumerable<StreamNode> Select(string path);
```

Lazily yields, in document order, the nodes that the simple location path `path` selects (for example `//order[@status='open']/@id`), reading the document once and skipping subtrees that cannot contribute. The cursor sits on each yielded element while it is current, so cursor accessors ([`StreamingCursor.GetAttribute(String, String)`](#m-getattribute-string-string), [`StreamingCursor.Depth`](#m-depth)) work inside the loop. Only the streamable subset is accepted: axes child, descendant, descendant-or-self, self and a final attribute step; predicates `[@a]`, `[@a='literal']` and `and` of those; at most 63 steps. Anything else is rejected with XTSE3430 when this method is called. Do not move the cursor yourself while enumerating.

<a id="m-skip"></a>
### `Skip()`

```
public void Skip();
```

Skips the content of the current element (XmlReader.Skip); the cursor then has no current node and the element handle becomes stale. No-op for non-element nodes.
