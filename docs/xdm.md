# XDM data model guide

Namespace: `Xslt.Xdm` (sequences, items, atomics, QName, the tree types `XdmDocument`, `XdmNode`, `XdmTreeBuilder`, and the streaming cursor, see [streaming.md](streaming.md)). All samples below were compiled and run; the output shown is real.

API reference of the types used here: [IItem](api/Xslt.Xdm.IItem.md), [INode](api/Xslt.Xdm.INode.md), [ISequence](api/Xslt.Xdm.ISequence.md), [XdmSequence](api/Xslt.Xdm.XdmSequence.md), [XdmMap](api/Xslt.Xdm.XdmMap.md), [XdmArray](api/Xslt.Xdm.XdmArray.md), [QName](api/Xslt.Xdm.QName.md), [XdmDocument](api/Xslt.Xdm.XdmDocument.md), [XdmTreeBuilder](api/Xslt.Xdm.XdmTreeBuilder.md); all of `Xslt.Xdm` is listed in [api/README.md](api/README.md).

## Items and sequences

```mermaid
classDiagram
    class ISequence {
        <<interface>>
    }
    class IItem {
        <<interface>>
    }
    class IAtomicValue {
        <<interface>>
    }
    class INode {
        <<interface>>
    }
    ISequence <|-- IItem
    IItem <|-- IAtomicValue
    IItem <|-- INode
    ISequence <|.. XdmSequence
    IItem <|.. ItemBase
    ItemBase <|-- XsString
    ItemBase <|-- XsInteger
    ItemBase <|-- XsDecimal
    ItemBase <|-- XsDouble
    ItemBase <|-- XsFloat
    ItemBase <|-- XsBoolean
    ItemBase <|-- XsUntypedAtomic
    ItemBase <|-- XsAnyUri
    ItemBase <|-- XsQName
    ItemBase <|-- XsDate
    ItemBase <|-- XdmNode
    ItemBase <|-- StreamNode
    IAtomicValue <|.. XsString : all Xs classes
    INode <|.. XdmNode
    INode <|.. StreamNode
```

`XdmSequence` is a `readonly struct`; the other sequence implementations (range, array, empty) are internal. The data model is **closed**: `ISequence`, `IItem`, `INode` and `IAtomicValue` cannot be implemented outside the library (an `internal` abstract member on `ISequence`, a `private protected` constructor on `ItemBase`, an internal abstract member on `XdmFunctionItem`), so hosts create values with `XdmSequence`, the `Xs*` factories and `XdmTreeBuilder`. All `Xs*` classes implement `IAtomicValue`, `XdmNode` and `StreamNode` implement `INode`, and every concrete item type is a sealed class deriving from the abstract `ItemBase`.

Rules:

- A sequence is **always flat**. There is no nested sequence type; `(1, (2, 3))` is `(1, 2, 3)`.
- **Every item is also a singleton sequence.** `IItem : ISequence` with `Count == 1` and `this[0]` returning itself, so a single value needs no wrapper object.
- The empty sequence is `XdmSequence.Empty` / `default` / `[]`.

### `XdmSequence`

`XdmSequence` is a `readonly struct`: empty, a single item, or a slice of an array (length >= 2). Zero and one item never allocate; `Subsequence` slices in O(1) and shares the array.

```csharp
XdmSequence empty = [];
XdmSequence one = XsInteger.Of(7);                       // implicit from ItemBase
XdmSequence three = [XsInteger.Of(1), XsInteger.Of(2), XsInteger.Of(3)];
XdmSequence flat = [XsString.Of("a"), ..three, XsBoolean.True];   // spread flattens
Console.WriteLine($"{empty.Count} {one.Count} {three.Count} {flat.Count}");
Console.WriteLine(string.Join(",", flat.Select(i => i.StringValue)));
XdmSequence tail = flat.Subsequence(2);                  // O(1), shares the backing array
Console.WriteLine(tail.Count + " " + tail[0].StringValue);
Console.WriteLine(flat.Concat(tail).Count);
Console.WriteLine(one.TryGetSingle(out var single) ? single.StringValue : "none");
foreach (IItem it in three) Console.Write(it.StringValue + ";");   // struct enumerator, no boxing
```

```
0 1 3 5
a,1,2,3,true
3 2
8
7
1;2;3;
```

Collection expressions work because `XdmSequence` has `[CollectionBuilder]`. The implicit conversion to `XdmSequence` exists from `ItemBase` (all built-in items), not from `IItem`, because C# forbids user-defined conversions from interfaces; for an arbitrary `IItem` use `XdmSequence.Of(item)`.

Members worth knowing: `Count`, `IsEmpty`, indexer (0-based, throws when out of range), `First` (throws on empty), `TryGetFirst`, `TryGetSingle`, `Subsequence(start[, length])` (clamps, 0-based), `Concat`, `CopyTo`, `ToArray`, `ToSequence()` (to the classic `ISequence`), `FromArray(items)` (wraps without copying: do not mutate the array afterwards), `Create(ReadOnlySpan<IItem>)` (copies).

Equality (`==`, `Equals`) is **item-wise reference equality**, not XPath `deep-equal`.

### Building

`XdmSequence.Builder` is a mutable struct that flattens while it adds. Keep it in a local and never copy it. Growth uses `ArrayPool<IItem>`; `ToSequence()` copies into an exact-size array and returns the pooled buffer.

```csharp
var b = new XdmSequence.Builder();
b.Add(XsString.Of("x"));
b.Add(three);              // ISequence overload (boxes the struct); flattens
b.AddRange(flat);          // XdmSequence overload, no boxing
Console.WriteLine(b.Count);        // 9
XdmSequence built = b.ToSequence();
Console.WriteLine(built.Count);    // 9
```

Prefer `AddRange(XdmSequence)` over `Add(ISequence)` when you already hold an `XdmSequence`.

### The classic `ISequence`

Parameters of the public API (variables, `XsltTransformation` parameters) are typed `ISequence`; `XdmSequence` is the result type. The engine behind the interface (items themselves, array and range sequences) is internal. Convert freely:

```csharp
ISequence legacy = three.ToSequence();
Console.WriteLine(legacy.Count + " " + legacy.ToXdm().Count);   // 3 3
IItem item1 = XsInteger.Of(5);
ISequence asSeq = item1;
Console.WriteLine($"{asSeq.Count} {ReferenceEquals(asSeq[0], item1)}");  // 1 True
```

`ToXdm()` is free for `XdmSequence`, single items and the array-backed sequences; other implementations are copied through a builder. Assigning an `XdmSequence` to an `ISequence` variable boxes it.

## Atomic values

Sealed classes, all deriving from `ItemBase` and implementing `IAtomicValue` (`Type` is an `XsType`): `XsString`, `XsUntypedAtomic`, `XsBoolean`, `XsInteger` (`long`; `XsBigInteger` holds an integer beyond 64 bits), `XsDecimal` (`decimal`), `XsDouble`, `XsFloat`, `XsAnyUri`, `XsQName` (wraps a `QName`), `XsDate`, `XsDateTime`, `XsTime`, `XsDuration`, `XsYearMonthDuration`, `XsDayTimeDuration`. Prefer the `Of` factories: `XsInteger.Of` caches -128..1023, `XsBoolean.Of` returns two singletons, `XsString.Of("")` returns a shared empty string.

```csharp
Console.WriteLine(ReferenceEquals(XsInteger.Of(5), XsInteger.Of(5)) + " " + ReferenceEquals(XsInteger.Of(5000), XsInteger.Of(5000)));
Console.WriteLine(new XsDecimal(2.50m).StringValue + " " + new XsDouble(1e21).StringValue + " " + new XsDouble(0.1).StringValue + " " + new XsDouble(double.PositiveInfinity).StringValue + " " + new XsFloat(1.5f).StringValue);
```

```
True False
2.5 1.0E21 0.1 INF 1.5
```

`StringValue` is the canonical lexical form (`XsFormat`).

### Casting, arithmetic, comparison, effective boolean value

The conversion and operator engine (`Atomics`) is internal; hosts reach it through the expression language, which is the specified behaviour anyway. Evaluate an expression to cast, compute or compare values (`XPathExpression.Compile(...).Evaluate(...)`; context items and the variables of a `DynamicContext` carry host values in). Failures are `XPathDynamicException`s with the W3C code: FORG0001 for a bad lexical value, XPTY0004 for a cast or comparison that is never allowed, FOCA0002/FOCA0003 for NaN/INF/out-of-range numeric conversions, FORG0006 for an effective boolean value that is not defined.

```csharp
static string Eval(string xpath) => string.Join(" ", XPathExpression.Compile(xpath).Evaluate(new DynamicContext()).Select(i => i.StringValue));
static string Code(string xpath) { try { Eval(xpath); return "ok"; } catch (XPathDynamicException e) { return e.ErrorCode; } }

Console.WriteLine(Eval("xs:integer(' 42 ')"));                  // 42 (whitespace trimmed)
Console.WriteLine(Eval("xs:integer(3.9e0)"));                    // 3 (truncates)
Console.WriteLine(Eval("'abc' castable as xs:integer"));         // false
Console.WriteLine(Code("xs:integer('abc')"));                    // FORG0001
Console.WriteLine(Code("xs:anyURI(true())"));                    // XPTY0004
Console.WriteLine(Eval("1 div 3"));                              // 0.3333333333333333333333333333
Console.WriteLine(Eval("(1 + 0.5e0) instance of xs:double"));    // true
Console.WriteLine(Eval("1 eq 1e0"));                             // true
Console.WriteLine(Code("1 eq '1'"));                             // XPTY0004
Console.WriteLine(Eval("xs:untypedAtomic('5') = 5"));            // true
Console.WriteLine(Eval("boolean(''), boolean(())"));             // false false
Console.WriteLine(Code("boolean((1, 2, 3))"));                   // FORG0006
```

A cast to `xs:QName` of a prefixed string needs the namespace context of the expression (`xs:QName('p:x')` resolves the prefix through the static context).

Comparison rules:

- **Value comparison** (`eq`, `ne`, `lt`, `le`, `gt`, `ge`): both operands must be in the same category: numeric, string-like (`xs:string`, `xs:anyURI`, `xs:untypedAtomic`, compared by codepoint), boolean, date, or QName (`eq`/`ne` only). Anything else raises XPTY0004. Numerics are promoted to the wider type (integer, decimal, float, double). NaN is unordered: `eq`, `lt`, ... are false and `ne` is true.
- **General comparison** (`=`, `!=`, `<`, ...): existential over both sequences (an empty operand gives false). For each pair an untypedAtomic operand is converted to the other operand's type (to double for numerics); two untypedAtomic values compare as strings.
- **Total order** (`min`/`max`, `order by`): NaN sorts before every other number and equals NaN; strings by Unicode codepoint (correct above U+FFFF).
- **Effective boolean value** (`boolean()`, `if`, `where`): empty is false; a sequence whose first item is a node is true; otherwise a single boolean/string/untyped/anyURI/number is tested; anything else raises FORG0006.

### Dates

`XsDate` has a year (any `long` up to 999 999 999 999, year 0 = 1 BCE), month, day and an optional timezone in minutes (-840..840). The other date, time and duration types are `XsDateTime`, `XsTime`, `XsDuration`, `XsYearMonthDuration` and `XsDayTimeDuration`; all are reachable from XPath expressions (`xs:date('2026-01-31')`, `xs:dayTimeDuration('P1D')`) and from C#.

```csharp
var d = XsDate.Parse("2024-02-29+01:00");
Console.WriteLine($"{d.Year}-{d.Month}-{d.Day} tz={d.TimezoneMinutes} {d.StringValue}");
```

```
2024-2-29 tz=60 2024-02-29+01:00
```

Comparison of timezone-less dates uses `DynamicContext.ImplicitTimezoneMinutes` (default 0; the value that `fn:implicit-timezone()` returns).

### QName

`QName(ns, local, prefix = "")` is a `readonly struct`. Equality and hash use namespace URI and local name only; the prefix is informational. `ToString()` gives `prefix:local` or `local`.

## Nodes

`INode` is the abstraction (`Kind`, `Name`, `Parent`, `Children`, `Attributes`, `StringValue`, `TypedValue`, `CompareDocumentOrder`, `IsSameNode`). `NodeKind` is `Document, Element, Attribute, Text, Comment, ProcessingInstruction, Namespace` (namespace nodes are never created). Two implementations:

- `XdmNode`: handle onto an immutable `XdmDocument` (see below). Equality is by (document, index).
- `StreamNode`: handle onto a streaming cursor; see [streaming.md](streaming.md).

Typed values: elements, attributes, text and the document atomize to `xs:untypedAtomic`; comments and processing instructions to `xs:string`. Trees built without a schema are always untyped; nodes of a tree validated by the schema layer carry a type annotation and a nilled flag, and their typed value is derived from the annotation (list types give several values, nilled elements none; see [schema-design.md](schema-design.md)). The string value of an element or document is the concatenation of its descendant text nodes.

### Parsing and building trees

`XdmTreeBuilder.Parse(string, options)`, `Load(Stream | XmlReader, baseUri, options)`, or the programmatic `StartElement` / `Attribute` / `Namespace` / `Text` / `Comment` / `ProcessingInstruction` / `EndElement` / `Complete()`. Adjacent text is merged. Attributes and namespace declarations must directly follow `StartElement`. DTDs are rejected (`DtdProcessing.Prohibit`) unless `AllowDtd` is set; there is no external entity resolution.

```csharp
var b = new XdmTreeBuilder("urn:base");
b.StartElement(new QName("", "list"));
b.Attribute(new QName("", "n"), "2");
b.StartElement(new QName("", "i")); b.Text("one"); b.EndElement();
b.StartElement(new QName("", "i")); b.Text("two"); b.EndElement();
b.EndElement();
XdmDocument built = b.Complete();
Console.WriteLine(XPathExpression.Compile("string-join(/list/i, '+')").Evaluate(built.Root).First.StringValue + " " + built.BaseUri);
// one+two urn:base

var ws = "<a> <b/> </a>";
Console.WriteLine(XdmTreeBuilder.Parse(ws).NodeCount + " " + XdmTreeBuilder.Parse(ws, new XdmTreeBuilderOptions { StripWhitespace = true }).NodeCount);
// 5 3
```

`XdmDocument` has `Root` (the document node), `NodeCount`, `GetNode(index)`, `BaseUri` and `Id` (creation counter used to order nodes of different trees).

### Navigating

```csharp
XdmDocument doc = XdmTreeBuilder.Parse("<r xmlns:p='urn:p'><a id='1'>x</a><a id='2'>y<!--c--></a><p:b/></r>");
XdmNode root = doc.Root;
Console.WriteLine($"{root.Kind} nodes={doc.NodeCount}");
XdmNode r = (XdmNode)root.Children.First();
Console.WriteLine($"{r.Name} ns-decls={string.Join(",", r.InScopeNamespaces().Select(p => p.prefix))}");
foreach (INode a in r.Children) Console.WriteLine($"{a.Kind} {a.Name} '{a.StringValue}' attrs={a.Attributes.Count()}");
var second = (XdmNode)r.Children.ElementAt(1);
Console.WriteLine(string.Join(",", second.PrecedingSiblings().Select(n => n.Name.Local)));
Console.WriteLine(string.Join(",", second.Following().Select(n => n.Kind + ":" + n.Name.Local)));
Console.WriteLine(string.Join(",", second.AncestorsOrSelf().Select(n => n.Kind + ":" + n.Name.Local)));
Console.WriteLine(second.TypedValue.Type + " " + second.TypedValue.StringValue);
Console.WriteLine(second.Equals(doc.GetNode(second.Index)) + " " + second.CompareDocumentOrder(r));
```

```
Document nodes=10
r ns-decls=p,xml
Element a 'x' attrs=1
Element a 'y' attrs=1
Element p:b '' attrs=0
a
Element:b
Element:a,Element:r,Document:
True
UntypedAtomic y
True 1
```

`XdmNode` exposes the axes directly, in axis order (reverse axes nearest-first): `Descendants()`, `DescendantsOrSelf()`, `Ancestors()`, `AncestorsOrSelf()`, `FollowingSiblings()`, `PrecedingSiblings()`, `Following()`, `Preceding()`. `Children` excludes attributes; `Attributes` excludes namespace declarations (they are recorded separately and exposed by `InScopeNamespaces()`, which also yields the implicit `xml` prefix).

### Storage model

`XdmDocument` stores the tree as parallel arrays indexed by node number (struct-of-arrays): kind, name index, parent, end-of-subtree, value start/length, attribute count; text lives in two shared `char[]` buffers. Nodes are numbered in document order with an element's attributes directly after it, so document order is index order, a subtree is the range `(i, End[i])`, and an element's string value is a slice of the text buffer. `XdmNode` is a small class (document reference + index): creating one allocates, comparing is by index. See [architecture.md](architecture.md#struct-of-arrays-node-tree).

## Mapping to .NET types (host extension functions)

Host extension functions ([extension-functions.md](extension-functions.md#type-mapping)) convert between these XDM items and .NET values by the function conversion rules. In short: `xs:string` is `string`, `xs:boolean` `bool`, `xs:integer` `long`/`int`/`short`/`byte`/`sbyte`/`uint`/`ushort` (a value that does not fit is `FORG0001`; `ulong` and `BigInteger` are not mapped), `xs:decimal`/`xs:double`/`xs:float` `decimal`/`double`/`float`, `xs:anyURI` `Uri`, `xs:QName` `QName`, `xs:dateTime`/`xs:date`/`xs:time` `DateTimeOffset`/`DateOnly`/`TimeOnly` (a `DateOnly` drops the timezone), `xs:dayTimeDuration` `TimeSpan`, binary types `byte[]`, nodes `INode`/`XdmNode`/`XdmDocument`, `map(*)` and `array(*)` `XdmMap`/`XdmArray`, `map(xs:string, T)` `Dictionary<string, T>`, an occurrence of `?` `Nullable<T>` or a nullable reference type (the empty sequence is `null`), `*` arrays and `IEnumerable<T>`. The XDM classes themselves (`IItem`, `XdmSequence`, `XsDate`, ...) can be used as parameter and result types when the host wants the raw values.
