# Xslt

A managed XSLT 2.0 processor for .NET 10, written from scratch in C# with no native or Java dependency: an XPath 2.0 / XDM library (`src/Xslt.XPath`) and an XSLT 2.0 compiler and transformer on top of it (`src/Xslt.Transform`).

The goal is a general-purpose library that passes the W3C XSLT and XPath conformance suites (XSLT 2.0 first, then XSLT 3.0 with XPath 3.1) and only then is made fast. Flat value-type sequences, a struct-of-arrays node tree and pooled buffers are design constraints from the start; performance work proper (roadmap Phase 7) comes after conformance.

## Status

- **XPath 2.0 / F&O 2.0** (`src/Xslt.XPath`): conformant against the W3C QT3 suite (15 212 of the 15 369 in-scope tests pass, none fail, the rest need optional features). See [docs/qt3-status.md](docs/qt3-status.md) and [docs/xpath-support.md](docs/xpath-support.md).
- **XSLT 2.0** (`src/Xslt.Transform`): in progress (roadmap Phase 3). A stylesheet is compiled once into an immutable, thread-safe executable that can run many times. Implemented: template rules and modes, variables and parameters, `xsl:function`, sorting, grouping, keys, `xsl:number`, decimal formats, `format-date`/`format-time`/`format-dateTime`, the regular-expression instructions, `document()`, `unparsed-text()`, `xsl:result-document`, character maps, serialization to xml, xhtml, html 4.01 and text, XPath 1.0 backwards-compatible mode, `use-when` and embedded stylesheets. It passes the large majority of the 7 444 XSLT 2.0-applicable tests of the W3C `xslt30-test` suite; the generated numbers are in [docs/xslt-status.md](docs/xslt-status.md) and every test that does not pass is explained in [docs/xslt-support.md](docs/xslt-support.md).
- **Not there yet**: schema awareness, XML 1.1, streaming, and everything new in XSLT 3.0 and XPath 3.x (`xsl:mode`, `xsl:iterate`, `xsl:try`, `xsl:evaluate`, packages, maps, arrays, higher-order functions, `!`, `||`, text value templates). These are planned in [docs/roadmap.md](docs/roadmap.md); XPath 3.x syntax is rejected with XPST0003.
- **Limits worth knowing**: `xs:integer` is 64-bit and `xs:decimal` is `System.Decimal` (28 digits); the message handler receives the string value of `xsl:message`, not its markup; there are no extension functions; Unicode category data follows the .NET version. The full list is in [docs/xslt-support.md](docs/xslt-support.md#known-limits).
- Not published to NuGet. No license has been chosen yet (see [License](#license)).

The test suites (xunit): 132 runner tests, 1 320 `Xslt.Transform` tests and 2 201 `Xslt.XPath` tests, plus the two W3C conformance runners described in [docs/testing.md](docs/testing.md).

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

### Run a stylesheet

```csharp
using Xslt.Transform;

const string xsl = """
    <xsl:stylesheet version="2.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform">
      <xsl:output method="text"/>
      <xsl:template match="/">
        <xsl:for-each select="library/book">
          <xsl:sort select="price" data-type="number"/>
          <xsl:value-of select="concat(title, ': ', format-number(price, '0.00'), '&#10;')"/>
        </xsl:for-each>
      </xsl:template>
    </xsl:stylesheet>
    """;

var executable = new XsltCompiler().Compile(
    new Uri("file:///stylesheet.xsl"), new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xsl)));
var run = executable.CreateTransformation();   // per-run state; the executable is shared and thread-safe
run.InitialContextItem = doc.Root;             // doc: the document from the XPath example above
Console.Write(run.Transform().Serialize());
```

```
Trees: 7.25
Sequences: 12.50
Streams: 30.00
```

Errors carry the W3C code (`XsltStaticException` and `XsltDynamicException`, both derived from `XPathErrorException`). The API and the design are described in [docs/xslt-architecture.md](docs/xslt-architecture.md).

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
src/Xslt.Transform/
  Compilation/  stylesheet loading (modules, include/import), instruction registry, scopes, attribute value templates
  Static/       static checks, use-when, namespace aliases, compatibility modes
  Templates/    Patterns/   template rules, modes, pattern matching
  Instructions/ Variables/  Sorting/  Grouping/  Keys/  Text/  Formatting/   the instruction families
  Functions/    XSLT functions (document, key, format-date, unparsed-text, ...) and xsl:function
  Output/       Serialization/   result sinks, serializer (xml, xhtml, html, text), character maps
  Runtime/      Whitespace/      execution context, source whitespace rules
tests/Xslt.XPath.Tests/
  Evaluation/  Parsing/  Streaming/  Xdm/
tests/Xslt.Transform.Tests/   tests/XsltRunner.Tests/
tools/
  Qt3Runner/  XsltRunner/      the W3C QT3 and xslt30-test runners (see docs/testing.md)
  qt3-status.py                generates docs/qt3-status.md and docs/xslt-status.md
  xslt-support-report.py       generates the documented-failures part of docs/xslt-support.md
docs/           architecture, xdm, xpath-support, streaming, testing, roadmap, xslt-*
```

## Documentation

- [docs/architecture.md](docs/architecture.md): pipeline, layering, design decisions and their reasons, thread-safety rules.
- [docs/xdm.md](docs/xdm.md): data model API guide with examples.
- [docs/xpath-support.md](docs/xpath-support.md): conformance matrix, every function, known gaps and deviations.
- [docs/xslt-support.md](docs/xslt-support.md): supported XSLT 2.0 instructions, declarations and functions, implementation-defined choices, known limits and every documented test failure.
- [docs/xslt-architecture.md](docs/xslt-architecture.md): the XSLT processor: compile once and run many, template rules, result sinks, serialization, static analysis.
- [docs/xslt-status.md](docs/xslt-status.md): generated W3C XSLT conformance report; [docs/xslt-plan.md](docs/xslt-plan.md): work packages of Phase 3.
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
