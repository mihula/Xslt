# Streaming cursor

Namespace `Xslt.Xdm`. A forward-only, pull-based cursor over XML that never builds a tree, for documents too big to materialize. The authoritative design notes are the header comment of `Xdm/Streaming/StreamingCursor.cs`; this page summarizes them and adds usage and measurements.

API reference: [StreamingCursor](api/Xslt.Xdm.StreamingCursor.md), [StreamingOptions](api/Xslt.Xdm.StreamingOptions.md), [StreamNode](api/Xslt.Xdm.StreamNode.md); streamability analysis of XSLT: [StreamabilityReport](api/Xslt.StreamabilityReport.md).

**Public surface:** `StreamingCursor`, `StreamingOptions` (`StripWhitespace`, `SubtreeBuffering`) and the node handle `StreamNode`. The tokenizer layer (`IStreamTokenSource`, `XmlReaderTokenSource`, `NameMatcher`), the path automaton (`StreamSelect`, reached through `StreamingCursor.Select`), the window and streaming-copy types of the XSLT streaming executor are internal; the parts of this page that describe them are design notes, not API.

This is **not** by itself XSLT 3.0 streaming execution (that is built on top of the cursor in the XSLT processor, see "Relation to XSLT streaming" at the end of this page). It is a building block: a cursor, a restricted path selector (`Select`), and an explicit escape hatch (`Materialize`).

## Design

- **Source.** `IStreamTokenSource` is a pull tokenizer. The shipped `XmlReaderTokenSource` wraps `System.Xml.XmlReader` (DTDs prohibited, no resolver). `StreamingCursor.Create(Stream)`, `Create(XmlReader, ..., ownsReader)` and `FromString(xml)` construct it for you.
- **Window state.** The only thing the cursor remembers is an ancestor stack of pooled frames (element name, sequence number, position among siblings, child counters, and a 64-bit mask scratch used by `StreamSelect`). Frames are reused; after warm-up no frame is allocated.
- **Attributes and namespaces** are not snapshotted. They are read lazily from the reader while the cursor is positioned on the element, and cannot be read after it moves on.
- **Text** of the current text node lives in a pooled `char` buffer; adjacent text, CDATA and whitespace tokens are merged into one text node using one token of look-ahead. `CurrentText` is a `ReadOnlySpan<char>` over that buffer, valid until the next movement.
- **Handles.** `cursor.Current` is a `StreamNode`, a lightweight `INode`. Every movement bumps a *generation*. Text/comment/PI handles are valid while the generation is unchanged. Element and document handles are valid while their pooled frame has not been popped (a serial number detects reuse), that is, while the cursor is still inside that element; this is what makes `parent`, `ancestor` and `ancestor-or-self` work from the stack. Attribute handles carry their value and live while the owning element is open. Using a dead handle throws `XPathDynamicException` **XTDE3365**.
- **Document order.** Each node gets a global sequence number; an element's attributes are numbered right after it, before its children. `StreamNode.CompareDocumentOrder` compares those numbers.
- **Options.** `StreamingOptions.StripWhitespace` drops whitespace-only text nodes; `SubtreeBuffering` enables `Materialize()`. Without `StripWhitespace`, pretty-printed input yields whitespace text nodes between elements (and whitespace outside the root element is always dropped).

## Raw cursor API

```csharp
using Xslt.Xdm;

const string xml = """
    <orders>
      <order id="o1" status="open"><total>10.50</total><note>first</note></order>
      <order id="o2" status="shipped"><total>99</total></order>
      <order id="o3" status="open"><total>5</total></order>
    </orders>
    """;

using (var c = StreamingCursor.FromString(xml))
{
    while (c.MoveNext())
    {
        if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "order"))
            Console.WriteLine($"order {c.GetAttribute("id")} depth={c.Depth} pos={c.ElementPosition}");
    }
}
```

```
order o1 depth=2 pos=1
order o2 depth=2 pos=2
order o3 depth=2 pos=3
```

`MoveNext()` visits nodes in document order: document node, then elements, text, comments and processing instructions (attributes are reached through `GetAttribute`, `AttributeEquals` or the attribute axis). `Skip()` skips the current element's content. Other members: `CurrentKind`, `CurrentName`, `CurrentLocalName`, `CurrentNamespace`, `Depth`, `Position`, `ElementPosition`, `MatchesName(ns, local)` (no allocation on the matching path), `GetAttribute(local, ns = "")`, `AttributeEquals`, `GetInScopeNamespaces()`, `Generation`, `HasCurrent`, `IsFinished`, `Dispose()`.

Always dispose the cursor: it returns pooled buffers and, for `Create(Stream)` / `FromString`, disposes the reader.

### Element string values

`StreamNode.StringValue` on an element or document throws XTSE3430, because producing the string consumes the subtree and would silently invalidate later nodes. This is deliberate. Ask for it explicitly:

```csharp
using (var c = StreamingCursor.FromString(xml))
{
    while (c.MoveNext())
        if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "total"))
            Console.WriteLine(c.ConsumeStringValue());
}
```

```
10.50
99
5
```

`ConsumeText()` returns a `ReadOnlySpan<char>` over the pooled buffer instead (no string allocation); the cursor then has no current node and the next `MoveNext()` continues after the element.

## Selecting by path: `StreamingCursor.Select`

`Select(path)` yields, in document order and lazily, the nodes selected by a simple location path. Internally it is a small NFA (`StreamSelect`, not public): each open element carries a bit mask of the steps already satisfied, so overlapping `//` steps are handled in one pass without duplicates, and subtrees that cannot contribute are skipped with `XmlReader.Skip`.

```csharp
using (var c = StreamingCursor.FromString(xml))
{
    foreach (var n in c.Select("//order[@status='open']/@id"))
        Console.WriteLine(n.StringValue);
}
```

```
o1
o3
```

For an element result the cursor sits on the yielded element, so cursor accessors work inside the loop (here `/orders/order[@status='shipped']`):

```csharp
using (var c = StreamingCursor.FromString(xml))
{
    foreach (var n in c.Select("/orders/order[@status='shipped']"))
        Console.WriteLine("selected " + n.Name + " id=" + c.GetAttribute("id"));
}
```

```
selected order id=o2
```

Rules and limits:

- Axes: `child`, `descendant`, `descendant-or-self`, `self`, `attribute`. `parent`, `ancestor`, `following-sibling` and friends are rejected (XTSE3430) when `Select` is called.
- Predicates: only `[@a]` (existence), `[@a = 'literal']` and `and` of those. Positional or general predicates are rejected with XTSE3430 (`//order[2]`).
- The attribute step must be last and has no predicates. At most 63 steps. Rooted and relative paths behave the same (the path is evaluated from the document node). `descendant-or-self::node()/child::T` is folded into `descendant::T`.
- Results: element/text/comment/PI handles are valid until the next step of the enumeration; attribute results are valid while their element is open. Do not move the cursor yourself while enumerating.
- Something that is not a location path (for example `count(//a)`) is rejected with XTSE3430.

## Axes on StreamNode

| Axis | Support |
| --- | --- |
| `child`, `descendant`, `descendant-or-self`, `following-sibling` | Supported, but they **drive the cursor**: only valid while the node is the current node, and they invalidate what they walk past. After the cursor has left a node, asking for these axes throws XTSE3430. |
| `self`, `attribute` | Supported. `attribute` only while the element is current. |
| `parent`, `ancestor`, `ancestor-or-self` | Supported from the ancestor stack, for as long as the descendant handle is alive. |
| `preceding`, `preceding-sibling`, `following` | XTSE3430. They need nodes already consumed or not yet read. |
| `namespace` | Not supported (xmlns declarations are not nodes). |
| Reverse-document-order sorting | XTSE3430. |

Error codes: **XTSE3430** means "not streamable" (a static-style restriction: unsupported axis, predicate or string-value request, or buffering not enabled); **XTDE3365** means "node no longer available" (a handle used after the cursor moved past it, or no current node).

```csharp
using (var c = StreamingCursor.FromString(xml, new StreamingOptions { StripWhitespace = true }))
{
    c.MoveNext(); c.MoveNext(); // document, orders
    c.MoveNext();               // order o1
    var order = c.Current;
    Console.WriteLine(order.IsAlive);   // True
    c.Skip();
    try { _ = order.Name; } catch (XPathDynamicException e) { Console.WriteLine(e.ErrorCode + " " + e.Message); }
}
```

```
True
XTDE3365 XTDE3365: streaming: node no longer available (the cursor has moved past it)
```

(Without `StripWhitespace` the third `MoveNext()` would land on a whitespace text node, not on `order`.)

## Escape hatch: `Materialize()`

When a subtree genuinely needs random access, enable `StreamingOptions.SubtreeBuffering` and call `StreamNode.Materialize()` on the current element (also text, comment or PI). It builds an ordinary `XdmDocument` of **only that subtree**, consumes it from the stream, and the cursor then has no current node. Inside the fragment every axis works, including `preceding-sibling`; the streamed node's own `preceding` is still unavailable (the fragment has no past). The returned document contains the element as its only child.

```csharp
using (var c = StreamingCursor.FromString(xml, new StreamingOptions { SubtreeBuffering = true }))
{
    while (c.MoveNext())
    {
        if (c.CurrentKind == NodeKind.Element && c.MatchesName("", "order") && c.GetAttribute("id") == "o1")
        {
            XdmDocument frag = c.Current.Materialize();
            var r = Xslt.XPathExpression
                .Compile("order/total * 2, order/note/preceding-sibling::total/string()").Evaluate(frag.Root);
            Console.WriteLine(string.Join(", ", r.Select(i => i.StringValue)));
            break;
        }
    }
}
```

```
21, 10.50
```

Without the option, `Materialize()` throws XTSE3430 ("subtree buffering is not enabled"). Memory is bounded by the largest subtree you materialize, not by the document.

## Windows, streaming copy and consume-once rules (internal)

Internal building blocks of the streaming executor ([streaming-execution.md](streaming-execution.md)), described for contributors; not part of the public API (only the consume-once behaviour of `StreamNode` and the cursor is visible to hosts).

- **`MaterializeWindow(StreamWindowOptions?)`** (cursor, or on the handle): like `Materialize()` but the returned `StreamWindow.Document` also holds a *skeleton of the ancestor chain* (element names, attributes, namespace declarations, no siblings) around the element, so `ancestor::*`, `..` and `ancestor::x/@a` work in the ordinary evaluator. `Element` is the window element, `SequenceNumber` its cursor sequence number. Ancestors need `StreamingOptions.TrackAncestors` (snapshots attributes/namespaces of each element when entered, a few small allocations per element; off by default); the root element and `WithAncestors = false` need nothing. `SubtreeBuffering` is required.
- **Size accounting and limits.** `StreamWindowStats` reports `Nodes` (elements, attributes, text, comment and PI nodes, skeleton included), `Characters` (text, comment, PI data and attribute values) and `AncestorCount`. `StreamWindowOptions.MaxNodes` / `MaxCharacters` are checked while the subtree is read (a huge subtree stops early); exceeding one raises `StreamWindowLimitException` (code `STRM0001`) and finishes the cursor (the plan builder must treat it as "run in memory instead", decided before output starts).
- **Streaming copy.** `IStreamContentSink` (StartElement/Attribute/Namespace/EndElement/Text/Comment/ProcessingInstruction, the shape of the XSLT `IResultSink` without the dependency; Xslt.Transform adapts it). `CopyCurrentTo(sink)` / `StreamNode.CopyTo(sink)` pushes the current element subtree (root with in-scope namespaces, like `xsl:copy-of`) without building a tree; text, comment and PI are copied without moving; a document node is refused (XTSE3430). `ConsumeStringValueTo(sink)` / `ConsumeStringValueTo(StringBuilder)` do the same for the string value (one text event, none if empty).
- **Consume once.** Element handles get `IsConsumed` after any consuming call (`Consume*`, `Materialize*`, `CopyTo`). `StreamNode.RequireCurrent()` / `StreamingCursor.RequireCurrent(node)` and the `StreamNode` overloads (`MaterializeWindow`, `CopyTo`, `ConsumeStringValue[To]`) raise XTDE3365 for a handle that was consumed, moved past, or belongs to another cursor; the cursor-level calls raise it when there is no current node (a second consume). The `Name` of a consumed element stays readable until the cursor moves.
- **What `StreamSelect` can drive.** `StreamSelect.CanDrive(Path, out reason)` and `CanDrive(IReadOnlyList<StreamStep>, out reason)` answer, without a cursor and through the same code as `FromPath`, whether a path is accepted: axes child, descendant, descendant-or-self, self, and attribute as the last step (`IsDrivableAxis`); at most `MaxSteps` = 63 steps; predicates only `[@a]`, `[@a='lit']` (either order) and `and` of those. Parent/ancestor/sibling/preceding/following axes, positional and general predicates and expression steps are refused with the reason. The path is always evaluated from the document node.

## Memory characteristics

Measured with the existing `StreamingMemoryTests` on one run: Debug build, .NET SDK 10.0.402, Windows, a generated file with 200 000 `<item>` elements (1 000 402 nodes; the file is written to a temp path by the test). These are single measurements on a development machine, not a benchmark.

| Measurement | Streaming | Tree (`XdmTreeBuilder.Load`) |
| --- | --- | --- |
| Bytes allocated to find one item by attribute | 63 088 | 139 112 584 (about 2 200x more) |
| Live heap (max sampled while streaming) / after loading the tree | 57 584 | 35 411 576 (about 615x more) |
| Name-matching loop over 78 002 nodes (`MoveNext` + `Matches` + `MatchesName`) | 0 B | |
| Skip loop (`MatchesName` + `Skip`) over a 20 000-block document | 0 B | |
| Select nothing (every group skipped) / full `MoveNext` scan of the 1M-node file | 62 424 B / 60 032 B (one-off `XmlReader` buffers; does not scale with node count) | |

Reproduce:

```
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamingMemoryTests" --logger "console;verbosity=detailed"
```

The tests assert generous bounds (allocation ratio above 20x, streaming live heap under 2 MB, under 4 KB allocated for the name-matching loop) rather than the exact figures above.

## Honest limits

- **Strings, not spans.** `XmlReader` exposes names and values as `string`. Zero allocation on the matching path therefore depends on `NameTable` atomization (each distinct name becomes one string, then is reused) and pooled buffers. Not allocation-free: creating a `StreamNode` handle (`Current`), reading a comment/PI/attribute value (`GetAttribute` allocates the value), and whatever `XmlReader` allocates internally.
- **No UTF-8 tokenizer.** `IStreamTokenSource` documents the extension point for a `ReadOnlySpan<byte>`/`PipeReader` tokenizer that exposes names as spans so that nothing is created for non-matching nodes. It is **not implemented**; the span members on the interface only wrap the string ones.
- **Namespace axis unsupported;** `xmlns` declarations are not nodes. `GetInScopeNamespaces()` allocates and works on the current element only.
- **DTDs and entities are rejected** by the reader (`DtdProcessing.Prohibit`) when the cursor creates the reader itself. If you pass your own `XmlReader` to `Create(XmlReader, ...)`, its settings apply.
- **Single consumer, not thread-safe.**
- **No XPath expression evaluation over the stream.** `Select` handles simple paths only. `StreamNode` implements `INode`, but the general evaluator (`XPathExpression`) is developed and tested against `XdmNode` trees only; no test runs it over `StreamNode`. Evaluate arbitrary XPath on a streamed subtree via `Materialize()`.

## Relation to XSLT streaming

The cursor is the building block of the opt-in streaming execution of the XSLT processor (`XsltCompilerOptions.EnableStreaming`): `xsl:source-document streamable="yes"` bodies with consuming expressions, `xsl:for-each` over a striding select and `apply-templates` into streamable modes run on the cursor with memory bounded by the largest selected window, and everything else runs through the in-memory fallback with identical results. The design, the supported shapes, the fallback rule, the incremental result sink and the "must stream or fail" option are in [streaming-execution.md](streaming-execution.md). The optional static streamability analysis (posture and sweep, XSLT 3.0 chapter 19) is described in [streaming-analysis.md](streaming-analysis.md); it is off by default and `system-property('xsl:supports-streaming')` is `no`.

## Known limitations and planned work

The limits of the cursor itself are listed under "Honest limits". Further streaming shapes (`xsl:iterate`, `xsl:fork`, streamable accumulators, more expression forms), validation over the cursor and the decision to enable the analysis and streaming execution by default are planned work, see [roadmap.md](roadmap.md) and [streaming-execution.md](streaming-execution.md#8-known-limitations-and-planned-work).
