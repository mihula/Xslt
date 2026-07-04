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
| Schema-aware XPath (typed nodes, `schema-element`, user-defined types) | open, planned | [Schema awareness](#schema-awareness-and-xsd-validation) |
| Static typing feature | open, not planned for now | [spec-coverage.md](spec-coverage.md#out-of-scope-today) |

## XSLT

| Feature | Status | Reference |
| --- | --- | --- |
| XSLT 2.0 processor: templates, grouping, keys, regex, `xsl:function`, `xsl:number`, formatting, `xsl:result-document`, static errors, `use-when` | done | [xslt-architecture.md](xslt-architecture.md), [xslt-support.md](xslt-support.md) |
| XSLT 3.0 without streaming execution: modes, iterate, try/catch, maps, accumulators, merge, fork, evaluate, packages, text value templates, source-document, assert | done | [spec-coverage.md](spec-coverage.md) |
| Security defaults (DTD, entity limits, file and network policy, dynamic evaluation switch) | done | [security.md](security.md) |
| Conformance gates (QT3 2.0 and 3.1, XSLT 2.0 and 3.0) with baselines and generated reports | done | [testing.md](testing.md) |
| Schema-aware XSLT (`xsl:import-schema`, `xsl:validate`, `validation` and `type` attributes) | open, planned | [Schema awareness](#schema-awareness-and-xsd-validation) |
| **Host extension functions:** well-controlled C# functions registered by the host (XPath and XSLT), callable from existing stylesheets without rewriting them; typed conversion between XDM and .NET, namespace binding, `function-available`, security allow-list | open, planned (design first) | [features.md](features.md) |
| XML 1.1 | open, not planned | [xslt-support.md](xslt-support.md#known-limits) |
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
| Streaming cursor (pull tokenizer, `StreamSelect`, bounded `Materialize()`, bounded windows with an ancestor skeleton, streaming copy to a sink) | done | [streaming.md](streaming.md) |
| XSLT streaming constructs through the in-memory fallback | done | [spec-coverage.md](spec-coverage.md#xslt-30) |
| Static streamability analysis (posture and sweep, XTSE3430), optional and off by default | done | [streaming-analysis.md](streaming-analysis.md) |
| Streaming execution, opt-in (`StreamingExecution`): `xsl:source-document` with a consuming body and `xsl:for-each` over a striding select run on the cursor with an in-memory fallback per construct; differential gate against in-memory results and a memory harness exist | partial | [streaming-execution.md](streaming-execution.md) |
| **Streaming result sink first:** the principal result and `xsl:result-document` outputs are serialized incrementally, so that total memory (input plus output) is bounded, not only input memory; this comes before more streamed constructs | in progress | [streaming-execution.md](streaming-execution.md) |
| Streaming execution of streamable-mode templates (`apply-templates`), `xsl:iterate`, `xsl:fork`, streamable accumulators and the most common value-of/copy-of expression forms, after the result sink | open | [streaming-execution.md](streaming-execution.md) |
| **End-to-end streaming capability:** bounded total memory for the streamable stylesheets of the W3C streaming tests, verified by the memory harness, then the default decision below; today streaming is partial and opt-in | open | [streaming-execution.md](streaming-execution.md) |
| **Decision on enabling the analysis and streaming execution by default** (and `supports-streaming`), taken with the sweep-and-posture, false-rejection and memory data | open | [streaming-analysis.md](streaming-analysis.md) |

## Performance (Phase 7)

Measure first, then optimize in independent streams, each justified by a measured baseline and protected by the conformance gates (they must not regress). A stream is dropped if the gain does not justify the complexity.

| Feature | Status |
| --- | --- |
| Benchmark project with realistic stylesheets and inputs, a deterministic large-document generator, memory and GC measurement, JSON baseline with compare command ([benchmarking.md](benchmarking.md), `tools/Benchmarks`) and a streaming memory harness (`tools/StreamBench`) | done |
| Stress tests, run on demand: deep recursion, 500,000-item grouping/keys/sort, document batches, wide documents, concurrency (one executable shared across threads) | partial: scenarios exist; leak check and a statement of enforced limits open |
| Edge-case catalogue with explicit limits or error codes (pathological regexes, huge `xsl:number` ranges, deep include/import chains, very large sorts) | open |
| `xsl:number level="any"` made near-linear | done |
| Sorting, key index and grouping allocation reduction | partial: allocation reduced, time gain limited by per-item node access |
| Node access allocation: relative steps such as `@name` allocate node wrappers and iterators per access; atomic map sizing | open |
| Function-call and template-application hot path (allocation per call and per `apply-templates`); name interning and template-rule indexing | open |
| Memory of large documents: tree build cost, span-based tokenizing and parsing (including the UTF-8 token source of the cursor), node-tree memory model (namespace storage, string sharing) | open |
| Remaining streams: compiled evaluation of hot paths; regex caching; allocation-free serialization; arbitrary-precision numerics with a small-value fast path; persistent map and array structures | open |
| Exit: published baseline and final numbers, no known O(N^2) hot path, documented memory and throughput characteristics, a clear statement of the enforced limits | open |

## Release

| Feature | Status |
| --- | --- |
| Public API review and freeze: internalise accidental public surface (AST, parser internals, function modules, measurement helpers), settle entry points and naming (static vs instance compile, result sequence vs items, security options in one place, parameter bags, error type hierarchy), remove sprint tags from file names | open |
| XML documentation of the public API | open |
| NuGet packaging ([packaging.md](packaging.md)): two packages with metadata, license file, notices and a CI workflow | partial: SourceLink needs packages that are not available offline, repository URL waits for a remote |
| License: source-available commercial EULA ([EULA.md](EULA.md)), shipped in the packages | done |
| Third-party notices for the bundled Unicode and W3C-derived data ([THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md), draft) | partial: the owner reviews the legal wording; the Unicode generator script and the SpecialCasing version are not recorded |
| Zero build warnings (CI builds with warnings-as-errors) | done |

## Schema awareness and XSD validation

Today nodes atomize to `xs:untypedAtomic` and `xsl:import-schema` raises XTSE1650; the schema-aware parts of XSLT, XPath, F&O and XQuery are skipped by the runners. The package is large, independent of XQuery and a prerequisite for the schema-dependent part of every conformance gate. Design and task breakdown: [schema-design.md](schema-design.md). Decisions: XSD 1.0 first, XSD 1.1 after the core; schema awareness is opt-in (an option and `xsl:import-schema`), untyped processing stays the zero-cost default; schema location hints may be loaded when the security options permit it; the W3C XSD test suite is used as the validator gate; the static typing feature stays out for now.

| Step | Scope | Status |
| --- | --- | --- |
| 1. Analysis and task plan | Scope, architecture, measured test counts, breakdown into tasks and waves | done |
| 2. Foundation | Component model classes, schema project and interfaces, annotation storage on the XDM that stays empty for untyped documents, runner columns, type-label design for atomic values | open |
| 3. XSD core | Simple types (facets, list/union, built-ins), XSD loader (imports, includes), complex types and content models, typed XDM and schema-aware XPath | open |
| 4. Validation | Validator over XDM trees, identity constraints, ID/IDREF | open |
| 5. XSLT integration | `xsl:import-schema`, `xsl:validate`, `validation`/`type` attributes, `default-validation`, typed atomization, `schema-element`/`schema-attribute`, validation of result trees | open |
| 6. Streaming validation and long tail | Validation over the streaming cursor, remaining conformance clusters | open |
| 7. XSD 1.1 | Assertions, conditional type assignment, open content, `xs:error` | open |

## XQuery

Acceptance bar: 95% of the in-scope QT3 XQuery tests (schema import, static typing and XQuery 1.0-only tests are out of scope). Architecture: extend the XPath parser and evaluator and add an `Xslt.XQuery` project for prolog, modules, compiler API and output. The work is split into waves XQ0 to XQ10, see [xquery-design.md](xquery-design.md). The specifications touch XQuery at the edges (`fn:load-xquery-module` and the `xquery_invocation` feature of XSLT 3.0 and F&O 3.1); the XSLT hook starts with `fn:load-xquery-module` only, a broader invocation API for hosts stays a possible later enrichment.

| Step | Scope | Status |
| --- | --- | --- |
| XQ0. Foundation | Query-engine seam, `Xslt.XQuery` project shell, XQuery AST and parser extension points, `--xquery 31` test level, serialization assertions in the runner | done |
| XQ1 to XQ4. Core language | Prolog and compiler API, FLWOR (including `order by`, `group by`, `count`, `window`), construction runtime and computed constructors, `typeswitch`, `try`/`catch`, string constructors, pragmas | open |
| XQ5 to XQ7. Constructors, modules, output | Direct constructors, module system, query serialization | open |
| XQ8. `fn:load-xquery-module` and the XSLT hook | A module loader seam and the function (today a stub raising FOQM0006) | open |
| XQ9 to XQ10. Long tail and baselines | Sweeps over the remaining conformance clusters, baselines and docs | open |
