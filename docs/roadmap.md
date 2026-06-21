# Roadmap

The single plan of the project: a feature list, big picture only. Goal: a universal, fully managed C# (.NET 10) XSLT 3.0 / XPath 3.1 library without a native or Java dependency, then the best available processor in memory, throughput and robustness under extreme inputs. Status values: **done**, **partial**, **open**. What is available per specification is in [spec-coverage.md](spec-coverage.md); measured conformance is in the generated reports ([qt3-status.md](qt3-status.md), [xslt-status.md](xslt-status.md)) and is described in [testing.md](testing.md). Source notes for the performance work: [!instrukce-optimalizace-benchmark.md](!instrukce-optimalizace-benchmark.md) (Czech).

## XPath, XDM and F&O

| Feature | Status | Reference |
| --- | --- | --- |
| XPath 2.0 language, XDM, compile-once API, streaming cursor | done | [architecture.md](architecture.md), [xdm.md](xdm.md), [streaming.md](streaming.md) |
| F&O 2.0: all functions, date/time types, collations, QNames/URIs, regex translator, `fn:doc`/`collection` hooks | done | [xpath-support.md](xpath-support.md) |
| XPath 1.0 compatibility mode | done | [xpath-support.md](xpath-support.md#xpath-10-compatibility-mode) |
| XPath 3.1 language: function items, maps, arrays, `let`, `!`, `\|\|`, `=>`, lookup | done | [architecture.md](architecture.md#language-versions-and-function-modules) |
| F&O 3.1: higher-order, map/array, math, JSON, `format-integer`, `parse-xml`, `serialize`, `random-number-generator`, `fn:transform` | done | [spec-coverage.md](spec-coverage.md) |
| Arbitrary-precision `xs:decimal` (`div` and double casts are limited to `System.Decimal` precision) | partial | [xpath-support.md](xpath-support.md#types) |
| Static typing feature, schema awareness | open, not planned | [spec-coverage.md](spec-coverage.md#out-of-scope-today) |

## XSLT

| Feature | Status | Reference |
| --- | --- | --- |
| XSLT 2.0 processor: templates, grouping, keys, regex, `xsl:function`, `xsl:number`, formatting, `xsl:result-document`, static errors, `use-when` | done | [xslt-architecture.md](xslt-architecture.md), [xslt-support.md](xslt-support.md) |
| XSLT 3.0 without streaming execution: modes, iterate, try/catch, maps, accumulators, merge, fork, evaluate, packages, text value templates, source-document, assert | done | [spec-coverage.md](spec-coverage.md) |
| Security defaults (DTD, entity limits, file and network policy, dynamic evaluation switch) | done | [security.md](security.md) |
| Conformance gates (QT3 2.0 and 3.1, XSLT 2.0 and 3.0) with baselines and generated reports | done | [testing.md](testing.md) |
| Schema-aware processing, XML 1.1, extension functions | open, not planned | [xslt-support.md](xslt-support.md#known-limits) |
| Library default `ProcessorVersion` is `Xslt30` while older text assumed `Xslt20`: decide and document the default (and the public API consequence) | open | [xslt-architecture.md](xslt-architecture.md#xslt-20-versus-30-behaviour) |
| Cleanup of `known-failures.csv` and the documented failure reasons | open | [xslt-support.md](xslt-support.md#documented-failures) |

## Serialization

| Feature | Status | Reference |
| --- | --- | --- |
| xml, xhtml, html 4.01, text; character maps, normalization, indentation | done | [xslt-architecture.md](xslt-architecture.md#output-and-serialization) |
| json and adaptive methods, parameter documents | done | [spec-coverage.md](spec-coverage.md#serialization-31) |
| HTML5 serialization rules | partial (DOCTYPE and version check only) | [xslt-support.md](xslt-support.md) |

## Streaming

| Feature | Status | Reference |
| --- | --- | --- |
| Streaming cursor (pull tokenizer, `StreamSelect`, bounded `Materialize()`) | done | [streaming.md](streaming.md) |
| XSLT streaming constructs through the in-memory fallback | done | [spec-coverage.md](spec-coverage.md#xslt-30) |
| Static streamability analysis (posture and sweep, XTSE3430), optional and off by default | done | [streaming-analysis.md](streaming-analysis.md) |
| **Execution through `StreamingCursor` with bounded memory (P6.5):** run streamable templates, `xsl:source-document streamable="yes"`, `xsl:stream` and streamable accumulators over the cursor instead of materializing, with `Materialize()` as the fallback; measure peak memory on a large input; would allow claiming `supports-streaming` | open | [streaming.md](streaming.md) |
| **Decision on enabling the analysis by default:** decide with the data of the sweep-and-posture measurement and the false-rejection runs whether `StreamabilityAnalysis` becomes the default (and `supports-streaming` changes) | open | [streaming-analysis.md](streaming-analysis.md#5-measurement-against-the-w3c-sweep-and-posture-tests-bucket-s) |

## Performance (Phase 7)

Starts after the functional scope is decided; measure first, then optimize in independent streams, each justified by a measured baseline and protected by the conformance gates (they must not regress). A stream is dropped if the gain does not justify the complexity.

| Feature | Status |
| --- | --- |
| Benchmark project with realistic stylesheets and inputs and a deterministic large-document generator, memory and GC measurement, JSON baseline with compare command (own harness, BenchmarkDotNet is not available offline); first measurement and hotspot list in [benchmarking.md](benchmarking.md) (Phase 7a, `tools/Benchmarks`) | done |
| Stress tests, run on demand: deep recursion (more than 1,000 levels), massive grouping and keys (500,000+ items, near-linear scaling), allocation and GC pressure (batch of 10,000 documents, leak check), wide and large inputs, concurrency (one executable shared across threads) | partial: deep recursion, 500,000-item grouping/keys/sort, 2,000-document batch, wide documents and 4-thread sharing are scenarios in [benchmarking.md](benchmarking.md); leak check and limits statement open |
| Edge-case catalogue with explicit limits or error codes (pathological regexes, huge `xsl:number` ranges, deep include/import chains, very large sorts) | open |
| Optimization streams, ordered by expected payoff and re-ordered by the baseline: name interning and template-rule indexing; span-based tokenizing and parsing (including the UTF-8 token source of the cursor); evaluator allocation reduction (pooling, struct enumerators, no `DynamicContext` clone per evaluation); compiled evaluation of hot paths; node-tree memory model (namespace storage, string sharing); streaming and bounded memory; hash-based grouping, sorting and key structures; regex caching; allocation-free serialization; arbitrary-precision numerics with a small-value fast path; persistent map and array structures | open |
| Exit: published baseline and final numbers, no known O(N^2) hot path, documented memory and throughput characteristics, a clear statement of the enforced limits | open |

## Release

| Feature | Status |
| --- | --- |
| Public API review (exception types, `InternalsVisibleTo` surface, options classes, packaging of `Xslt.Transform` and `Xslt.XPath`) | open |
| NuGet packaging ([packaging.md](packaging.md)) | partial: metadata done, API freeze open |
| License: source-available commercial EULA chosen ([EULA.md](EULA.md)); remaining: ship it in the NuGet packages (`PackageLicenseFile`), third-party notices for the bundled Unicode and W3C-derived data, fix the EULA file encoding (it is not UTF-8) and title typo | partial |

## Schema awareness and XSD validation

Not supported today: nodes atomize to `xs:untypedAtomic`, `xsl:import-schema` raises XTSE1650, `xsl:validation`/`type` and the `schema-element`/`schema-attribute` tests are skipped, and XSD 1.1 is out. The XSLT 2.0, XSLT 3.0, XPath 3.1 and XQuery specifications all define optional schema-aware behaviour, and the W3C suites contain a large schema-dependent test population (counted in the design step). The package is large and independent of XQuery; it is a prerequisite for the schema-dependent part of every conformance gate.

| Step | Scope | Status |
| --- | --- | --- |
| 1. Analysis and task plan | Scope (XSD 1.0 required, XSD 1.1 optional), architecture (schema component model, XSD parser, validator, type annotations in the XDM, schema-aware XPath/XSLT hooks), test counts per feature class measured from the suites, breakdown into subagent tasks and waves; written to `docs/schema-design.md` | open |
| 2. XSD schema component model and parser | Simple and complex types, derivation, facets, built-in and list/union types, element/attribute declarations, groups, identity constraints, imports | open |
| 3. Validation and type annotation | Validator over XDM and streaming input, PSVI-style type annotations, `xs:untypedAtomic` vs typed atomization, `xsl:validate`, `validation`/`type` attributes, `xsl:import-schema`, `schema-element`/`schema-attribute` tests | open |
| 4. XSD 1.1 and static typing | Assertions, conditional type assignment, open content, `xs:error`; XPath/XQuery static typing feature | open |

## XQuery (optional, last priority)

A large package that is only worth starting when everything above is decided. Acceptance bar: 95% of the 8,292 in-scope QT3 XQuery tests (schema import, static typing and XQuery 1.0-only tests are out of scope). The work is split into waves XQ0 to XQ10, see [xquery-design.md](xquery-design.md).

The specifications touch XQuery at the edges: `fn:load-xquery-module` and the `xquery_invocation` feature of XSLT 3.0 and F&O 3.1, and the QT3 suite contains further XQuery-dependent tests that stay skipped. No decision against XQuery is recorded in the repository; XQuery was first written down as out of scope in the early planning and has simply not been scheduled.

| Step | Scope | Status |
| --- | --- | --- |
| 1. `fn:load-xquery-module` and `xquery_invocation` | Small: a module loader seam and the function, which today is only a stub raising FOQM0006; unlocks the `fn-load-xquery-module` QT3 tests; the XSLT tests of this function already pass through the stub. | open |
| 2. XQuery 3.1 engine on the existing XPath 3.1 core | Large: query prolog (declarations, modules, imports), full FLWOR (`order by`, `group by`, `count`, `window`), `try`/`catch`, direct and computed constructors, `typeswitch`, update and full-text excluded; aims at the 95% acceptance bar. Reuses the parser, evaluator, XDM and function library. | open |
