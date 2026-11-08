# Features

What you can do with the library today, for a developer deciding whether to use it. This page describes capabilities; it contains no test numbers. The per-specification status matrix is [spec-coverage.md](spec-coverage.md), measured conformance is in the generated reports [qt3-status.md](qt3-status.md) and [xslt-status.md](xslt-status.md), and future work is in [roadmap.md](roadmap.md). The examples below were compiled and run against the current code.

## 1. What it is

A fully managed .NET 10 implementation of XSLT 2.0 / 3.0 and XPath 2.0 / 3.1, written in C# with no native library and no Java dependency. Two assemblies (see [packaging.md](packaging.md)):

| Assembly | Role | Main entry points |
| --- | --- | --- |
| `Xslt.XPath` | XPath 2.0/3.1, Functions and Operators, data model, serializer, streaming cursor | `XPathExpression.Compile`, `StaticContext`, `DynamicContext`, `XdmTreeBuilder`, `XdmSequence` |
| `Xslt.Transform` | XSLT compiler and transformer on top of it | `XsltCompiler`, `XsltCompilerOptions`, `XsltExecutable`, `XsltTransformation`, `XdmResult`, `SecurityPolicyBuilder` |

Shape of the API: compile once, run many times. `XPathExpression` and `XsltExecutable` are immutable and thread-safe; per-run state (context item, parameters, resolvers, handlers) lives in a `DynamicContext` or in an `XsltTransformation` created with `executable.CreateTransformation()`. Errors carry W3C codes (`XPathStaticException`, `XPathDynamicException`, `XsltStaticException`, `XsltDynamicException`; see [architecture.md](architecture.md#error-model)). The library is not on NuGet yet; reference the projects (README, Quick start). Design: [architecture.md](architecture.md), [xslt-architecture.md](xslt-architecture.md).

## 2. Feature areas

### 2.1 XPath 2.0 / 3.1 and the compile-once API

The language level is chosen per `StaticContext` (`XPath20`, `XPath30`, `XPath31`; the default is strictly 2.0, and 3.x syntax is rejected with XPST0003 there). Supported: all axes, kind tests, `for`/`some`/`every`/`if`, set operators, `instance of`/`cast`/`castable`/`treat`; at 3.x also `let`, `!`, `||`, `=>`, `switch`, `Q{uri}name`, inline and named function items, partial application, maps, arrays and the lookup operator; an XPath 1.0 compatibility mode. Variable names can be declared at compile time (XPST0008) and bound per evaluation; user functions can be registered with `StaticContext.WithFunction`.

```csharp
var sc = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31);
var expr = XPathExpression.Compile(
    "let $m := map{'a': 1, 'b': [2, 3]} return ($m?b?2, array:size($m?b))", sc);   // compile once
XdmSequence r = expr.Evaluate(XdmTreeBuilder.Parse("<a/>").Root);                  // 3, 2
```

More examples (variables, reading results, errors) are in the README. Detail: [xpath-support.md](xpath-support.md), [architecture.md](architecture.md#language-versions-and-function-modules).

### 2.2 Data model

XDM sequences (`XdmSequence`, a flat value-type sequence of `IItem`), atomic values (`IAtomicValue`: the primitive, derived integer, string, binary, date/time and duration types; `xs:integer` is unbounded), nodes (`INode`: document, element, attribute, text, comment, processing instruction, namespace), maps, arrays and function items. Trees are built from XML text, streams or readers (`XdmTreeBuilder.Parse` / `Load`) or programmatically (`StartElement`, `Attribute`, `Text`, ... then `Complete()`). Without schema awareness, nodes atomize to `xs:untypedAtomic`. Guide with examples: [xdm.md](xdm.md).

### 2.3 Function library (F&O 2.0 and 3.1)

- Strings, numbers, booleans, sequences, nodes, accessors, QNames and URIs (`resolve-uri`, `resolve-QName`, ...).
- Regular expressions: `matches`, `replace`, `tokenize`, `analyze-string`. The XSD/XPath regex grammar is validated and translated to .NET; Unicode categories are pinned to Unicode 9.0 ([xpath-support.md](xpath-support.md#regular-expressions)).
- Dates, times and durations with timezone handling, `format-date` / `format-time` / `format-dateTime` (English, German and partial Italian names; calendars AD and ISO), `format-integer`, `format-number`, `parse-ietf-date`.
- Collations: codepoint, `html-ascii-case-insensitive` and UCA URIs mapped onto .NET culture comparison (partial: some UCA parameters are accepted and ignored).
- Higher-order: `for-each`, `filter`, `fold-left`, `fold-right`, `for-each-pair`, `sort`, `apply`, `function-lookup`.
- Maps (`map:*`), arrays (`array:*`), `math:*`, `random-number-generator`, `collation-key`.
- JSON: `parse-json`, `json-doc`, `json-to-xml`, `xml-to-json`. Also `parse-xml`, `parse-xml-fragment`, `serialize`, `unparsed-text*`, `doc`, `collection` (through a host resolver) and `fn:transform`.

```csharp
// both at XPath31, evaluated with any context node
"format-date(xs:date('2024-03-05'), '[D1] [MNn] [Y]')"   // 5 March 2024
"adjust-dateTime-to-timezone(xs:dateTime('2024-03-05T10:00:00Z'), xs:dayTimeDuration('PT2H'))"   // 2024-03-05T12:00:00+02:00
```

Function areas and their status: [spec-coverage.md](spec-coverage.md#functions-and-operators-fo-20-and-31).

### 2.4 XSLT 2.0

Templates, modes, priorities, `xsl:apply-imports`, `xsl:next-match`, named templates, tunnel parameters, `xsl:include` / `xsl:import` with import precedence, simplified and embedded stylesheets, `xsl:function` (typed, overloaded by arity), all four `xsl:for-each-group` modes, `xsl:sort` / `xsl:perform-sort`, `xsl:key`, `document()`, `generate-id()`, `xsl:number` and `format-number` with `xsl:decimal-format`, `xsl:analyze-string`, `xsl:result-document`, `xsl:character-map`, `xsl:namespace-alias`, `use-when`, and the static error checks (XTSE codes). Extension functions and instructions are not supported.

```xml
<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform"
                xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:f="urn:f" expand-text="yes">
  <xsl:output method="text"/>
  <xsl:param name="min" as="xs:integer" select="0"/>
  <xsl:function name="f:total" as="xs:integer">
    <xsl:param name="g" as="element()*"/>
    <xsl:sequence select="sum($g/@v ! xs:integer(.))"/>
  </xsl:function>
  <xsl:template match="/">
    <xsl:for-each-group select="orders/o" group-by="@c">
      <xsl:sort select="f:total(current-group())" order="descending"/>
      <xsl:if test="f:total(current-group()) ge $min">{current-grouping-key()}: {f:total(current-group())}&#10;</xsl:if>
    </xsl:for-each-group>
  </xsl:template>
</xsl:stylesheet>
```

With `<orders><o c='A' v='10'/><o c='B' v='5'/><o c='A' v='7'/></orders>` as the context item and `min` = 8 it prints `A: 17`:

```csharp
var executable = new XsltCompiler().Compile(new Uri("file:///s.xsl"), stylesheetStream);   // once
var run = executable.CreateTransformation();                                               // per run
run.InitialContextItem = XdmTreeBuilder.Parse(xml).Root;
run.Parameters[new QName("", "min")] = XsInteger.Of(8);                                    // stylesheet parameter
string text = run.Transform().Serialize();
```

Other entry points on `XsltTransformation`: `InitialMode`, `InitialTemplate`, `InitialFunction` with `InitialFunctionArguments`, `InitialMatchSelection`, `TemplateParameters`, `TunnelParameters`, `DocumentResolver`, `UnparsedTextResolver`, `CollectionResolver`, `ResultDocumentHandler`, `MessageHandler`, `WarningHandler`. The level is set with `XsltCompilerOptions.ProcessorVersion` (`Xslt20` or `Xslt30`; the library default is `Xslt30`). Inventory and implementation-defined choices: [xslt-support.md](xslt-support.md); processor design: [xslt-architecture.md](xslt-architecture.md).

### 2.5 XSLT 3.0

`xsl:iterate` (`xsl:next-iteration`, `xsl:break`, `xsl:on-completion`), `xsl:try` / `xsl:catch`, `xsl:map` / `xsl:map-entry`, `xsl:accumulator` (`accumulator-before` / `accumulator-after`), `xsl:merge`, `xsl:fork`, `xsl:evaluate`, packages (`xsl:use-package`, `xsl:expose`, `xsl:accept`, `xsl:override`, resolved through `XsltCompilerOptions.PackageResolver`), text value templates (`expand-text`), shadow attributes and static parameters, `xsl:source-document`, `xsl:assert` (enabled with `XsltCompilerOptions.EnableAssertions`), `xsl:on-empty`, `xsl:on-non-empty`, `xsl:where-populated`, `xsl:global-context-item`, `xsl:context-item`, `xsl:initial-template`, `xsl:mode` options, stylesheet and tunnel parameters, `fn:transform`, and `xsl:function` as function items (`cache`, `new-each-time`).

```xml
<xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema">
  <xsl:output method="json"/>
  <xsl:template match="/">
    <xsl:iterate select="orders/o">
      <xsl:param name="sum" select="0"/>
      <xsl:param name="n" select="0"/>
      <xsl:on-completion><xsl:sequence select="map{'total': $sum, 'count': $n}"/></xsl:on-completion>
      <xsl:next-iteration>
        <xsl:with-param name="n" select="$n + 1"/>
        <xsl:with-param name="sum" select="$sum + xs:integer(@v)"/>
      </xsl:next-iteration>
    </xsl:iterate>
  </xsl:template>
</xsl:stylesheet>
```

On the orders document above this prints `{"total":22,"count":3}`. Dynamic errors are catchable: an `xsl:try` around `1 div 0` with `<xsl:catch errors="*">` recovers (FOAR0001). Compiling an XSLT 3.0 instruction with `ProcessorVersion = Xslt20` raises the 2.0 static error (XTSE0010 for `xsl:iterate`). Status of each construct: [spec-coverage.md](spec-coverage.md#xslt-30).

### 2.6 Serialization

Methods `xml`, `xhtml`, `html` (4.01), `text`, `json` and `adaptive`, with indentation, `cdata-section-elements`, DOCTYPE, `item-separator`, Unicode normalization and character maps, plus parameter documents (`output:serialization-parameters`) for `fn:serialize` and `xsl:result-document`. `XdmResult.Serialize()` (to a string or a `TextWriter`) applies the stylesheet's `xsl:output`; `Serialize(Xslt.XPath.Serialization31.SerializationParameters)` overrides it (the one serialization parameter type of the library; start from `XdmResult.Serialization` or `new SerializationParameters { ... }`), and `XdmResult.Document` gives the result tree without serializing. Encoding is a label plus a representability check, because the result is a .NET string. HTML5 output is only partial (DOCTYPE and version check); XML 1.1 output is not supported. Detail: [xslt-architecture.md](xslt-architecture.md#output-and-serialization), [spec-coverage.md](spec-coverage.md#serialization-31).

### 2.7 Security

Safe by default for untrusted stylesheets and documents; all options are in `SecurityPolicyBuilder` (`XsltCompilerOptions.Security`, overridable per run with `XsltTransformation.Security`). Defaults: only the internal DTD subset is parsed (no external entities), entity expansion is capped, file reads are limited to the stylesheet directory, the context document directory and `AllowedDirectories`, there is no network access, and `xsl:result-document` writes only under the output base. `xsl:evaluate` can be switched off with `AllowDynamicEvaluation = false`. Violations raise XSEC0001.

```csharp
var options = new XsltCompilerOptions { AllowDynamicEvaluation = false };
options.Security.FileAccess = FileAccessMode.Deny;
options.Security.Dtd = DtdMode.Prohibit;
// doc('x.xml') in a stylesheet compiled with these options fails with XSEC0001
```

`DtdMode` and `FileAccessMode` are in the namespace `Xslt.XPath.Security`.

CPU and memory exhaustion by stylesheet logic is out of scope. Full model: [security.md](security.md).

### 2.8 Streaming

- **Cursor** (`Xslt.XPath.Xdm.Streaming`, a library component): a pull tokenizer over a stream with handle validity tracking, `StreamSelect` for simple paths, bounded `Materialize()` of one subtree and streaming copy to a sink. See [streaming.md](streaming.md).
- **Analysis**: static streamability analysis (posture and sweep, XTSE3430), opt-in with `XsltCompilerOptions.StreamabilityAnalysis`, off by default. The per-construct verdicts are on `XsltExecutable.Streamability` (a `StreamabilityReport`; with `StreamingExecution` alone they are recorded without raising XTSE3430). Each entry also says whether the construct runs on the streaming cursor or in memory and why (`Execution`, `FallbackReason`); `XsltCompilerOptions.RequireStreamedExecution` rejects a stylesheet with a streamable construct that would run in memory (`XSTR0001`), see [streaming-execution.md](streaming-execution.md#must-stream-or-fail). See [streaming-analysis.md](streaming-analysis.md).
- **Execution**: opt-in and partial. With `XsltCompilerOptions.StreamingExecution = true`, `xsl:source-document` with a consuming body and `xsl:for-each` over a striding select run on the cursor, with an in-memory fallback per construct; `XsltTransformation.StreamingStats` reports what was streamed or refused. Template rules of streamable modes, `xsl:iterate`, `xsl:fork` and streamable accumulators still run in memory, and the result tree is held in memory. Without the option all streamable constructs run in memory (which the specification permits) and `system-property('xsl:supports-streaming')` is `no`. See [streaming-execution.md](streaming-execution.md).

### 2.9 Tooling

- Conformance runners for the W3C QT3 suite and the `xslt30-test` suite (`tools/Qt3Runner`, `tools/XsltRunner`) with baselines and generated reports: [testing.md](testing.md).
- Benchmark and stress harness (`tools/Benchmarks`): [benchmarking.md](benchmarking.md). Streaming memory harness (`tools/StreamBench`): [streaming-execution.md](streaming-execution.md).

### 2.10 Host extension functions

The host registers C# functions (`ExtensionFunctionSetBuilder` in `Xslt.XPath.Extensions`: typed delegates, `[XPathFunction]` types, `AddAssembly`, `XdmSequence` parameters for raw access) and passes the immutable set in `XsltCompilerOptions.ExtensionFunctions` or `StaticContext.AddExtensionFunctions`; stylesheets and XPath expressions then call them as `acme:slug($s)`. Typed conversion between XDM and .NET (scalars, nullable, sequences, maps, arrays, nodes, function items, host types through mappers), optional and `params` arities, `function-available` and `use-when` (deterministic functions only), `xsl:evaluate` visibility (hidden by default), trusted reads through the security policy, cancellation and per-call time limits, per-transformation services, streamability metadata and `XEXT*` error codes. Opt-in: without a set nothing changes. Guide with tested examples: [extension-functions.md](extension-functions.md); design and decisions: [extension-functions-design.md](extension-functions-design.md). Not provided: extension instructions, async functions, XQuery binding (package EX6).

### 2.11 Packaging and license

Two NuGet packages in lockstep versions (`Xslt.XPath`, `Xslt.Transform`) can be produced with `dotnet pack`; they are not published yet and the public API is not frozen (preview versions): [packaging.md](packaging.md). The library is source-available under a commercial EULA: you may link and ship the unmodified binaries inside your product; modification, forks, hosting it as a network service and use as AI training data are prohibited. [EULA.md](EULA.md) is authoritative.

## 3. How to check each claim

| Claim area | Where to look |
| --- | --- |
| Complete conformance report (all runs, per feature category, optional features separated from defects) | [conformance.md](conformance.md) (generated) |
| XPath and F&O conformance numbers | [qt3-status.md](qt3-status.md) (generated); run `tools/Qt3Runner` as described in [testing.md](testing.md) |
| XSLT 2.0 numbers and documented failures | [xslt-status.md](xslt-status.md) (generated), [xslt-support.md](xslt-support.md#documented-failures) |
| Per-feature status | [spec-coverage.md](spec-coverage.md) |
| XPath behaviour and version gating | `tests/Xslt.XPath.Tests` (`Evaluation/`, `Functions31/`, `VersionModeTests.cs`) |
| XSLT constructs | `tests/Xslt.Transform.Tests` (one folder per area, named for the area: `EntryPointsAndStatics`, `Accumulators`, `PackageFeatures`, `Xslt30ErrorCodes` and so on) |
| Security | `tests/Xslt.Transform.Tests/Security/` |
| Host extension functions | `tests/Xslt.XPath.Tests/Extensions/`, `tests/Xslt.Transform.Tests/Extensions/` (the examples of the guide: `DocumentationExamplesTests`) |
| Streaming | `tests/Xslt.XPath.Tests/Streaming/`, `tests/Xslt.Transform.Tests/Streaming/`, `tools/StreamBench` |
| README examples | `tests/XsltRunner.Tests` (`ReadmeExampleTests`) |

`dotnet test Xslt.slnx` runs the unit tests; the conformance gates need the external W3C suites.

## 4. Not covered yet

Open work and its status are in [roadmap.md](roadmap.md).

- Schema-aware processing and XSD validation (`xsl:import-schema`, typed nodes): planned, foundation in progress; design in [schema-design.md](schema-design.md), plan in [roadmap.md](roadmap.md#schema-awareness-and-xsd-validation).
- XQuery 3.1: done in `Xslt.XQuery` (30,329 QT3 passes, see [xquery-support.md](xquery-support.md)). Design in [xquery-design.md](xquery-design.md), plan in [roadmap.md](roadmap.md#xquery).
- Host extension functions: done for XPath and XSLT ([extension-functions.md](extension-functions.md)); the XQuery binding (EX6) is open. Extension instructions and vendor namespaces (EXSLT, `saxon:`) are not planned.
- XML 1.1 and the static typing feature: not planned for now.
- HTML5 serialization rules beyond the DOCTYPE and version check.
- Arbitrary-precision `xs:decimal` (`div` and double casts are limited to `System.Decimal` precision).
- Streaming execution of the remaining constructs, a streaming result sink, and streaming on by default.
- A frozen public API and NuGet publication.
