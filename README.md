# Xslt

A managed XSLT 3.0 / XSLT 2.0 processor for .NET 10, written from scratch in C# with no native or Java dependency: an XPath 3.1 / F&O / XDM library (`src/Xslt.XPath`) and an XSLT compiler and transformer on top of it (`src/Xslt.Transform`). Conformance is measured against the W3C QT3 and `xslt30-test` suites; performance work comes after the functional scope is decided (see the roadmap).

## Status

- **XPath and F&O** (`src/Xslt.XPath`): XPath 2.0 (strictly 2.0 by default) and XPath 3.1 with maps, arrays, function items, higher-order functions, JSON functions and serialization, selected per `StaticContext`. Measured against QT3; the generated reports are [docs/conformance.md](docs/conformance.md) (every non-passing test classified, pass rates per feature category) and [docs/qt3-status.md](docs/qt3-status.md).
- **XSLT** (`src/Xslt.Transform`): XSLT 2.0 and XSLT 3.0 with streaming execution only partial and opt-in. A stylesheet is compiled once into an immutable, thread-safe executable that can run many times. XSLT 3.0 includes modes, `xsl:iterate`, `xsl:try`, maps, accumulators, `xsl:merge`, `xsl:evaluate`, packages, text value templates and the `json` and `adaptive` serialization methods. Streamable constructs run through the in-memory fallback unless the opt-in `StreamingExecution` option applies; an optional static streamability analysis exists and is off by default. The generated XSLT 2.0 report is [docs/xslt-status.md](docs/xslt-status.md).
- **Not supported today**: schema awareness and XSD validation (planned, foundation in progress: [roadmap](docs/roadmap.md#schema-awareness-and-xsd-validation)), host extension functions (planned, in design), XQuery (in progress, a foundation project `src/Xslt.XQuery` exists, prolog-free queries only: [roadmap](docs/roadmap.md#xquery)), complete streaming execution (partial and opt-in through `StreamingExecution`; the default is the in-memory fallback), XML 1.1 and the static typing feature (not planned for now). Details: [docs/spec-coverage.md](docs/spec-coverage.md); plan: [docs/roadmap.md](docs/roadmap.md).
- **Limits worth knowing**: `xs:decimal` division and double-to-decimal casts are limited to `System.Decimal` precision; the message handler receives the string value of `xsl:message`, not its markup; Unicode category data in regexes is pinned to Unicode 9.0. The full list is in [docs/xslt-support.md](docs/xslt-support.md#known-limits).
- Not published to NuGet. Source-available under a commercial EULA (see [License](#license)).

Tests: three xunit projects (`Xslt.XPath.Tests`, `Xslt.Transform.Tests`, `XsltRunner.Tests`) and the two W3C conformance runners described in [docs/testing.md](docs/testing.md).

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
| XPath | XPath 2.0 and 3.1 (`for`, `let`, quantifiers, `!`, `=>`, `\|\|`, inline and named function items, maps, arrays, lookup, kind tests), XPath 1.0 compatibility mode |
| Data model | Flat sequences, atomics, struct-of-arrays node tree, `XdmTreeBuilder` (from XML or programmatic), maps, arrays, function items |
| Compile-once API | `StaticContext` (namespaces, functions, variable names, base URI, language level), `XPathExpression`, `DynamicContext` |
| Functions | F&O 2.0 and 3.1 (higher-order, map/array, math, JSON, formatting, regex), user-defined functions via `StaticContext.WithFunction` and `xsl:function` |
| XSLT | Templates and modes, grouping, keys, sorting, `xsl:number`, formatting, regex instructions, `xsl:result-document`, character maps, packages, accumulators, `xsl:iterate`, `xsl:try`, `xsl:merge`, `xsl:evaluate` |
| Serialization | xml, xhtml, html 4.01, text, json, adaptive |
| Streaming | Pull cursor with handle validity tracking, `StreamSelect` for simple paths, bounded `Materialize()`; optional static streamability analysis |
| Safety | Secure defaults for DTDs, entities, file and network access ([docs/security.md](docs/security.md)) |

Per-specification matrix: [docs/spec-coverage.md](docs/spec-coverage.md).

## Project layout

```
Xslt.slnx
src/Xslt.XPath/          XPath 3.1 / F&O / XDM
  Ast/ Parsing/ Evaluation/ Functions/ Serialization31/
  Xdm/ (Atomics, Nodes, Maps, Functions, Streaming)
src/Xslt.Transform/      XSLT compiler and transformer
  Compilation/ Static/ Templates/ Patterns/ Modes/ Instructions/ Variables/ Sorting/ Grouping/ Keys/
  Accumulators/ Iterate/ Try/ Merge/ Maps/ Evaluate/ Packages/ SourceDocument/ Formatting/ Functions/
  Output/ Serialization/ Security/ Runtime/ Whitespace/ Streaming/Analysis/
tests/Xslt.XPath.Tests/  tests/Xslt.Transform.Tests/  tests/XsltRunner.Tests/
tools/
  Qt3Runner/  XsltRunner/  the W3C QT3 and xslt30-test runners (see docs/testing.md)
  qt3-status.py            generates docs/qt3-status.md and docs/xslt-status.md
  xslt-support-report.py   generates the documented-failures part of docs/xslt-support.md
  conformance-report.py    generates docs/conformance.md (model in tools/conformance/)
docs/                      documentation (index: docs/README.md)
```

## Documentation

Index with one line per file: [docs/README.md](docs/README.md). Start points:

- [docs/features.md](docs/features.md): what you can do with the library, by feature area.
- [docs/spec-coverage.md](docs/spec-coverage.md): what of each specification is available today.
- [docs/roadmap.md](docs/roadmap.md): the plan (features, status, open work).
- [docs/architecture.md](docs/architecture.md) and [docs/xslt-architecture.md](docs/xslt-architecture.md): how it is built.
- [docs/testing.md](docs/testing.md): tests, runners, baselines.

## Running the tests

```
dotnet test Xslt.slnx -c Release
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamSelectTests"
```

The W3C conformance runners need the suites checked out next to the repository (`qt3tests`, `xslt30-test`):

```
dotnet build tools/Qt3Runner -c Release
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results --check-baseline            # XPath 2.0 gate (--xpath 31 for XPath 3.1)
dotnet build tools/XsltRunner -c Release
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --exclude-set "misc/unicode-90" --check-baseline            # XSLT 2.0 gate (--xslt 30 for XSLT 3.0)
```

Options, baselines and how the reports are regenerated: [docs/testing.md](docs/testing.md).

## Contributing

There is no separate contribution guide yet. Conventions for adding tests and the checks to run before committing are in [docs/testing.md](docs/testing.md); design constraints are in [docs/architecture.md](docs/architecture.md). Keep the build at zero warnings and the test suite green.

## License

The library is source-available under a commercial license, see [docs/EULA.md](docs/EULA.md). In short: you may link and ship the unmodified binaries inside your own product; modification, forks, hosting the library as a network service or microservice, reverse engineering (except internal security audits) and use as AI training data are prohibited. The EULA text is authoritative.
