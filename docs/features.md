# Features

What you can do with the library, for a developer deciding whether to use it. This page describes capabilities; it contains no test numbers. The per-specification status matrix is [spec-coverage.md](spec-coverage.md), measured conformance is in the generated reports [conformance.md](conformance.md), [qt3-status.md](qt3-status.md) and [xslt-status.md](xslt-status.md), and planned work is in [roadmap.md](roadmap.md). The examples below are compiled and run by the test suite.

## 1. What it is

A fully managed .NET 10 implementation of XSLT 2.0 / 3.0, XPath 2.0 / 3.1, XQuery 3.1 and XSD 1.0 validation, written in C# with no native library and no Java dependency. Four packages in lockstep versions (see [packaging.md](packaging.md)):

| Package | Role | Main entry points |
| --- | --- | --- |
| `Xslt.XPath` | XPath 2.0/3.1, Functions and Operators, data model, serializer, streaming cursor, security policy, host extension functions | `XPathExpression.Compile`, `StaticContext`, `DynamicContext`, `XdmTreeBuilder`, `XdmSequence`, `SecurityPolicy` |
| `Xslt.Schema` | XSD 1.0 schema compiler and validator | `XsdSchemaCompiler`, `XsdSchemaSet`, `XsdValidator` |
| `Xslt.XQuery` | XQuery 3.1 compiler and evaluator | `XQueryCompiler`, `XQueryExecutable`, `XQueryContext` |
| `Xslt.Transform` | XSLT compiler and transformer | `XsltCompiler`, `XsltCompilerOptions`, `XsltExecutable`, `XsltTransformation`, `XdmResult`, `SecurityPolicyBuilder` |

Shape of the API: compile once, run many times. `XPathExpression`, `XQueryExecutable` and `XsltExecutable` are immutable and thread-safe; per-run state (context item, parameters, resolvers, handlers) lives in a `DynamicContext`, an `XQueryContext` or an `XsltTransformation` created with `executable.CreateTransformation()`. Errors carry W3C codes (`XPathStaticException`, `XPathDynamicException`, `XsltStaticException`, `XsltDynamicException`; see [architecture.md](architecture.md#error-model)). Design: [architecture.md](architecture.md), [xslt-architecture.md](xslt-architecture.md); public API: [api-design.md](api-design.md).

## 2. Feature areas

### 2.1 XPath 2.0 / 3.1 and the compile-once API

The language level is chosen per `StaticContext` (`XPath20`, `XPath30`, `XPath31`; the default is strictly 2.0, and 3.x syntax is rejected with XPST0003 there). Supported: all axes, kind tests, `for`/`some`/`every`/`if`, set operators, `instance of`/`cast`/`castable`/`treat`; at 3.x also `let`, `!`, `||`, `=>`, `switch`, `Q{uri}name`, inline and named function items, partial application, maps, arrays and the lookup operator; an XPath 1.0 compatibility mode. Variable names can be declared at compile time (XPST0008) and bound per evaluation; user functions can be registered with `StaticContext.WithFunction`.

```csharp
var sc = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath31);
var expr = XPathExpression.Compile(
    "let $m := map{'a': 1, 'b': [2, 3]} return ($m?b?2, array:size($m?b))", sc);   // compile once
XdmSequence r = expr.Evaluate(XdmTreeBuilder.Parse("<a/>").Root);                  // 3, 2
```

More examples (variables, reading results, errors) are in the [README](../README.md). Detail: [xpath-support.md](xpath-support.md), [architecture.md](architecture.md#language-versions-and-function-modules).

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

Templates, modes, priorities, `xsl:apply-imports`, `xsl:next-match`, named templates, tunnel parameters, `xsl:include` / `xsl:import` with import precedence, simplified and embedded stylesheets, `xsl:function` (typed, overloaded by arity), all four `xsl:for-each-group` modes, `xsl:sort` / `xsl:perform-sort`, `xsl:key`, `document()`, `generate-id()`, `xsl:number` and `format-number` with `xsl:decimal-format`, `xsl:analyze-string`, `xsl:result-document`, `xsl:character-map`, `xsl:namespace-alias`, `use-when`, and the static error checks (XTSE codes). Host extension functions are in section 2.10; extension instructions are not supported.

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

Safe by default for untrusted stylesheets and documents. The default policy of an XSLT run is the `Restricted` preset: only the internal DTD subset is parsed (no external entities), entity expansion is capped, file reads are limited to the stylesheet directory, the context document directory and `AllowedDirectories`, there is no network access, `xsl:result-document` writes no files, `xsl:evaluate`, `fn:transform` and `fn:load-xquery-module` are off, resource limits (steps, wall clock, recursion depth, nodes, output size, sequence length and more) bound the run, and host paths are removed from error texts. Options are in `SecurityPolicyBuilder` (`XsltCompilerOptions.Security`, overridable per run with `XsltTransformation.Security`); trusted input opts out with the `Legacy` or `Permissive` presets. XPath-only and XQuery hosts without a policy read files below the base URI directory only, have no network and no `fn:transform`; set `SecurityPolicy.Restricted` to also get limits and a budget. Violations raise XSEC codes (XSEC0001 access, XSEC0002 size or depth limit, XSEC0003 time or step budget, XSEC0004 cancellation). An empty `new SecurityPolicyBuilder()` is `Legacy`, not `Restricted`: start from `SecurityPolicyBuilder.Restricted` or edit `new XsltCompilerOptions().Security` in place.

```csharp
var options = new XsltCompilerOptions { AllowDynamicEvaluation = false };
options.Security.FileAccess = FileAccessMode.Deny;
options.Security.Dtd = DtdMode.Prohibit;
// doc('x.xml') in a stylesheet compiled with these options fails with XSEC0001
```

`DtdMode` and `FileAccessMode` are in the namespace `Xslt.XPath`.

Threat model, presets, limits and defaults: [security.md](security.md).

### 2.8 Streaming

- **Cursor** (`Xslt.XPath.Xdm.Streaming`, a library component): a pull tokenizer over a stream with handle validity tracking, `StreamingCursor.Select` for simple paths, bounded `Materialize()` of one subtree and streaming copy to a sink. See [streaming.md](streaming.md).
- **Analysis**: static streamability analysis (posture and sweep, XTSE3430), opt-in with `XsltCompilerOptions.EnableStreamabilityAnalysis`, off by default. The per-construct verdicts are on `XsltExecutable.Streamability` (a `StreamabilityReport`; with `EnableStreaming` alone they are recorded without raising XTSE3430). Each entry also says whether the construct runs on the streaming cursor or in memory and why (`Execution`, `FallbackReason`); `XsltCompilerOptions.RequireStreamedExecution` rejects a stylesheet with a streamable construct that would run in memory (`XSTR0001`), see [streaming-execution.md](streaming-execution.md#must-stream-or-fail). See [streaming-analysis.md](streaming-analysis.md).
- **Execution**: opt-in and partial. With `XsltCompilerOptions.EnableStreaming = true`, `xsl:source-document` with a consuming body and `xsl:for-each` over a striding select run on the cursor, with an in-memory fallback per construct; `XsltTransformation.StreamingStatistics` reports what was streamed or refused. Template rules of streamable modes, `xsl:iterate`, `xsl:fork` and streamable accumulators still run in memory, and the result tree is held in memory. Without the option all streamable constructs run in memory (which the specification permits) and `system-property('xsl:supports-streaming')` is `no`. See [streaming-execution.md](streaming-execution.md).

### 2.9 Tooling

- Conformance runners for the W3C QT3 suite and the `xslt30-test` suite (`tools/Qt3Runner`, `tools/XsltRunner`) with baselines and generated reports: [testing.md](testing.md).
- Benchmark and stress harness (`tools/Benchmarks`): [benchmarking.md](benchmarking.md). Streaming memory harness (`tools/StreamBench`): [streaming-execution.md](streaming-execution.md).

### 2.10 Host extension functions

The host registers C# functions (`ExtensionFunctionSetBuilder` in `Xslt.XPath`: typed delegates, `[XPathFunction]` types, `AddAssembly`, `XdmSequence` parameters for raw access) and passes the immutable set in `XsltCompilerOptions.ExtensionFunctions` or `StaticContext.AddExtensionFunctions`; stylesheets and XPath expressions then call them as `acme:slug($s)`. Typed conversion between XDM and .NET (scalars, nullable, sequences, maps, arrays, nodes, function items, host types through mappers), optional and `params` arities, `function-available` and `use-when` (deterministic functions only), `xsl:evaluate` visibility (hidden by default), trusted reads through the security policy, cancellation and per-call time limits, per-transformation services, streamability metadata and `XEXT*` error codes. Opt-in: without a set nothing changes. XQuery binds the same set through `XQueryCompiler.ExtensionFunctions` (`declare function ... external`). Registration reflects over host types, so it is not trim-safe or AOT-compatible ([packaging.md](packaging.md)). Guide with tested examples: [extension-functions.md](extension-functions.md); design: [extension-functions-design.md](extension-functions-design.md). Not provided: extension instructions, async functions.

### 2.11 XQuery 3.1

`XQueryCompiler` compiles a query or a library module once into an immutable `XQueryExecutable`: prolog, modules (`IModuleResolver`, in-memory and file resolvers under the security policy), FLWOR, direct and computed constructors, `try`/`catch`, serialization (`declare option output:*`, `XQueryExecutable.Serialize`) and `fn:load-xquery-module` (`XQueryEngine.Install()` makes it available to XSLT runs). XQuery Update, Full Text, Scripting and static typing are not supported. Details: [xquery-support.md](xquery-support.md).

### 2.12 Schema awareness and XSD 1.0

`Xslt.Schema` loads schema documents (`XsdSchemaCompiler`, with imports and includes, under the security policy) into an immutable `XsdSchemaSet` and validates instances (`XsdValidator`, `ValidationResult` with `Validity`). Schema-aware processing is opt-in (`XsltCompilerOptions.EnableSchemaAwareness` and `SchemaSet`, or `xsl:import-schema`): nodes carry type annotations, `xsl:validate` and the `validation` and `type` attributes work, and `schema-element`, typed atomization and casts to user-defined types are available in XPath and XQuery; untyped processing stays the zero-cost default. XSD 1.1 is not supported. Details: [schema-design.md](schema-design.md).

### 2.13 Packaging and license

Four NuGet packages in lockstep versions (`Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery`, `Xslt.Transform`) are produced with `dotnet pack`: [packaging.md](packaging.md). The library is source-available under a commercial EULA: you may link and ship the unmodified binaries inside your product; modification, forks, hosting it as a network service and use as AI training data are prohibited. [EULA.md](EULA.md) is authoritative.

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

## 4. Not supported and known limitations

Planned work is in [roadmap.md](roadmap.md); the per-specification matrix is [spec-coverage.md](spec-coverage.md).

- XSD 1.1 (planned, [xsd11-plan.md](xsd11-plan.md)), XML 1.1 and the static typing feature (not planned).
- Extension instructions and vendor namespaces (EXSLT, `saxon:`) are not planned; XQuery Update, Full Text and Scripting are not supported.
- HTML5 serialization rules beyond the DOCTYPE and version check.
- Arbitrary-precision `xs:decimal` (`div` and double casts are limited to `System.Decimal` precision).
- Streaming execution is partial and opt-in; the remaining constructs run in memory, the result is held in memory, and streaming is off by default.
- Unicode category data in regular expressions is pinned to Unicode 9.0.
