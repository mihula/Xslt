# Xslt

A lightweight, high-performance XSLT 2.0 engine for .NET, written from scratch in C#.

The long-term goal is a general-purpose library that passes the W3C XSLT 2.0 and XPath 2.0 conformance suites (QT3 and the XSLT test suite). Performance is a design constraint from the start: flat value-type sequences, a struct-of-arrays node tree, pooled buffers and a streaming cursor that never builds a tree.

## Status

Only **Phase 1** exists: an XPath 2.0 / XDM library in `src/Xslt.XPath`. There is **no XSLT processor yet** (no stylesheet compiler, no templates, no serializer). See [docs/roadmap.md](docs/roadmap.md).

What works today:

- XPath 2.0 parser and tree-walking evaluator with a compile-once API (`XPathExpression`, `StaticContext`, `DynamicContext`).
- XDM: flat sequences, atomic values (string, boolean, integer, decimal, float, double, untypedAtomic, anyURI, QName), nodes, 12 of the 13 axes.
- 61 `fn:` functions and 9 `xs:` constructors.
- A forward-only streaming cursor (`StreamingCursor`, `StreamSelect`) for large documents.
- 1948 xunit tests.

Honest limitations (details in [docs/xpath-support.md](docs/xpath-support.md)):

- XPath 2.0 only. XPath 3.x syntax (`let`, `!`, `||`, inline functions, maps) is rejected with XPST0003.
- No date/time/duration types in expressions. `XsDate` exists in the data model but is not reachable from XPath (no `xs:date` constructor or cast).
- No derived types (`xs:long`, `xs:token`, ...), no schema awareness, namespace axis supported for built-in trees (namespace nodes are created on demand).
- Only the Unicode codepoint collation. Collation arguments to functions are accepted and ignored.
- No `fn:doc`, `fn:collection`, `fn:current-date` and friends.
- `xs:integer` is a 64-bit `long`, `xs:decimal` is a .NET `decimal` (28-29 digits).
- Streaming uses `System.Xml.XmlReader`, which hands out strings, not spans. A UTF-8 span tokenizer is an extension point, not implemented.
- Not published to NuGet. No license has been chosen yet (see [License](#license)).

## Quick start

Requirements: .NET SDK 10 (the projects target `net10.0`).

```
dotnet build Xslt.slnx
dotnet test Xslt.slnx
```

Evaluate XPath against an XML string. The library is not packaged yet, so reference the project:

```
dotnet add reference path/to/src/Xslt.XPath/Xslt.XPath.csproj
```

```csharp
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

const string xml = """
    <library>
      <book id="b1" year="1999"><title>Sequences</title><price>12.50</price></book>
      <book id="b2" year="2008"><title>Streams</title><price>30</price></book>
      <book id="b3" year="2015"><title>Trees</title><price>7.25</price></book>
    </library>
    """;

XdmDocument doc = XdmTreeBuilder.Parse(xml);

// Compile and evaluate with the document node as context item.
XdmSequence titles = XPathExpression.Compile("/library/book/title/string()").Evaluate(doc.Root);
foreach (IItem item in titles)
    Console.WriteLine(item.StringValue);
```

Output:

```
Sequences
Streams
Trees
```

### Compile once, evaluate many times

`XPathExpression` is immutable and can be shared between threads. Compile it once and evaluate it against any number of context items:

```csharp
var total = XPathExpression.Compile("sum(/library/book/price)");
Console.WriteLine(total.Evaluate(doc.Root).First.StringValue);   // 49.75
```

### Variables

Declare variable names in the `StaticContext` (this enables the XPST0008 check at compile time) and bind values per evaluation in a `DynamicContext`:

```csharp
var sc = StaticContext.Default.WithVariableNames("minYear");
var recent = XPathExpression.Compile("/library/book[@year >= $minYear]/@id", sc);

var ctx = new DynamicContext(doc.Root).SetVariable(new QName("", "minYear"), XsInteger.Of(2000));
XdmSequence ids = recent.Evaluate(ctx);
Console.WriteLine($"{ids.Count} ids: " + string.Join(", ", ids.Select(i => i.StringValue)));
// 2 ids: b2, b3
```

### Reading results

A result is an `XdmSequence`: a flat, value-type sequence of `IItem`. Each item is an atomic value (`IAtomicValue`, with `Type`) or a node (`INode`, with `Kind` and `Name`):

```csharp
XdmSequence r = XPathExpression.Compile("(1, 2.5, 'x', //book[1])").Evaluate(doc.Root);
foreach (IItem i in r)
    Console.WriteLine(i switch
    {
        IAtomicValue a => $"atomic {a.Type}: {a.StringValue}",
        INode n => $"node {n.Kind}: {n.Name}",
        _ => "?"
    });
if (r[0] is XsInteger xi) Console.WriteLine(xi.Value + 1);
```

```
atomic Integer: 1
atomic Decimal: 2.5
atomic String: x
node Element: book
2
```

### Errors

Two exception types carry W3C error codes in `ErrorCode`, and neither derives from the other:

- `XPathStaticException` (`Xslt.XPath.Parsing`): raised by `XPathExpression.Compile` (XPST0003 syntax, XPST0017 unknown function, XPST0081 unknown prefix, XPST0008 undeclared variable).
- `XPathException` (`Xslt.XPath.Xdm`): raised while evaluating (XPTY0004, FORG0001, FOAR0001, ...).

See [docs/architecture.md](docs/architecture.md#error-model).

## Feature overview

| Area | Summary |
| --- | --- |
| Syntax | XPath 2.0: paths, predicates, `for`/`some`/`every`, `if`, `to`, set operators, `instance of`/`cast`/`castable`/`treat`, kind tests |
| Data model | Flat sequences, atomics, struct-of-arrays node tree, `XdmTreeBuilder` (from XML or programmatic) |
| Compile-once API | `StaticContext` (namespaces, functions, variable names, base URI), `XPathExpression`, `DynamicContext` |
| Functions | 61 `fn:` functions, 9 `xs:` constructors, user-defined functions via `StaticContext.WithFunction` |
| Regex | XPath regex flavour translated to .NET regex (`matches`, `replace`, `tokenize`) |
| Streaming | Pull cursor with handle validity tracking, `StreamSelect` for simple paths, bounded `Materialize()` |

Full matrix: [docs/xpath-support.md](docs/xpath-support.md).

## Project layout

```
Xslt.slnx
src/Xslt.XPath/
  Ast/          Expr.cs                       sealed-record AST
  Parsing/      XPathLexer, XPathParser, StaticNamespaces, XPathStaticException, Token, Literals
  Evaluation/   XPathExpression, StaticContext, DynamicContext, XPathEvaluator, AtomicTypes
  Functions/    FunctionLibrary, CoreFunctions, StringFunctions, ConstructorFunctions,
                FunctionConversion, RegexTranslator
  Xdm/          XdmSequence, Sequences, Items, QName, XPathException
    Atomics/    Atomics (cast, compare, arithmetic), Xs* value classes, XsDate, XsFormat
    Nodes/      XdmDocument, XdmNode, XdmTreeBuilder, NodeAxes
    Streaming/  StreamingCursor, StreamNode, StreamAxes, StreamSelect, NameMatcher, IStreamTokenSource
tests/Xslt.XPath.Tests/
  Evaluation/  Parsing/  Streaming/  Xdm/
docs/           architecture, xdm, xpath-support, streaming, testing, roadmap
```

## Documentation

- [docs/architecture.md](docs/architecture.md): pipeline, layering, design decisions and their reasons, thread-safety rules.
- [docs/xdm.md](docs/xdm.md): data model API guide with examples.
- [docs/xpath-support.md](docs/xpath-support.md): conformance matrix, every function, known gaps and deviations.
- [docs/streaming.md](docs/streaming.md): streaming cursor design, supported axes, memory characteristics, limits.
- [docs/testing.md](docs/testing.md): how tests are organised and how to add them.
- [docs/roadmap.md](docs/roadmap.md): phases, done versus planned.

## Running the tests

```
dotnet test Xslt.slnx
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamSelectTests"
```

More options in [docs/testing.md](docs/testing.md).

## Contributing

There is no separate contribution guide yet. Conventions for adding tests and the checks to run before committing are in [docs/testing.md](docs/testing.md); design constraints are in [docs/architecture.md](docs/architecture.md). Keep the build at zero warnings and the test suite green.

## License

No license has been chosen yet. Until one is added to the repository, all rights are reserved by the authors.
