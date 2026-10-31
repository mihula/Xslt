# Roadmap

The single plan of the project: a feature list, big picture only. Goal: a universal, fully managed C# (.NET 10) XSLT 3.0 / XPath 3.1 library without a native or Java dependency, then, measured against stated release criteria (section "Remaining work, in order"), memory, throughput and robustness under hostile inputs. "Best available processor" is not a criterion until a reference comparison exists. Status values: **done**, **partial**, **open**. What is available per specification is in [spec-coverage.md](spec-coverage.md); measured conformance is in the generated reports ([qt3-status.md](qt3-status.md), [xslt-status.md](xslt-status.md)) and is described in [testing.md](testing.md). **Guiding principle:** the default path stays small, fast and safe; a marginal feature that adds complexity, memory or steps to the common run is opt-in and must prove the default path is unchanged (benchmark allocation compare plus conformance gates on every change; see [architecture.md](architecture.md#goal-and-cost-principle)). The owner's original performance requirements (translated from Czech), with their current status: [performance-optimization-notes.md](performance-optimization-notes.md).

## Remaining work, in order

Order set by the owner's decisions and the independent reviews ([solution-review.md](solution-review.md) 4.5, [security-redteam.md](security-redteam.md), [security-decision-brief.md](security-decision-brief.md), [lim-carrier-design.md](lim-carrier-design.md), [api-review.md](api-review.md) section 6); it replaces any older ordering in the tables below. Working procedure: [process.md](process.md).

| Order | Track | Status |
| --- | --- | --- |
| 1 | **Stop-ship containment**: nested-run roots and the first red-team fixes (RT-01, RT-03, RT-06 are fixed; the rest of the containment work is merging now) | in progress |
| 2 | **Gate hardening and API pin**: GH1 (baseline gate rules: a baseline pass must pass again, reviewed skip allow-list, no update while regressions exist, suite pinning) and API1 (`tests/Xslt.ApiSurface.Tests` baseline, `tests/Xslt.Consumer.Tests` compiling the documented samples without friend access) | done |
| 3 | **Context refactor** (LIM4a and LIM4b done, LIM4c open): LIM4a, the per-run host-services object (O2) that replaces the side tables of `DynamicContext` ([lim-carrier-design.md](lim-carrier-design.md)); LIM1 (the O1z carrier on the transform hook) is optional, the owner's call is pending | open |
| 4 | **Security**: remaining red-team findings RT-02, RT-05 (RT-07, RT-08 done in 4c; RT-09, RT-10, RT-11, RT-12 done with 4d, see security-redteam.md); brief steps 4a to 4e (4c, 4d, 4e done; S1 values set) (`*-available` answers, reserved device names, ticks in the unticked evaluator loops (4c done together with RT-07 and RT-08 under limits), per-run output counter, documentation and tests); S1 (`Restricted` limit values, calibrated; done); SEC10a (XSLT default becomes `Restricted`; done, see [security.md](security.md) "Default policy and migration (SEC10a)"); SEC10b (XPath-only and XQuery defaults, budget and token overloads); LIM5 | open |
| 5 | **API freeze**: steps 4 to 9 of the internalisation plan and all renames (Q2 = A) in ONE serialised pass with nothing else in flight, after items 3 and 4 | open |
| 6 | **Performance with product impact**: thread per `Transform` (reuse large-stack workers, later the caller's thread with an explicit depth limit), early exit for `exists`, `[1]`, `some`, `head`, per-call allocation, variable lookup by slot; guarded by a performance gate that measures time (minimum of N on a quiet machine) and the `Restricted` policy, not only allocation | mostly done (2026-11-17, see Performance, Phase 7): pooled run threads, indexed globals, early exit for `exists`/`empty`/`head`/`[1]` of a path, closure-free namespace fixup, `perf` time gate; open: `some`, `//a[1]`, `DynamicContext` copies per template application, a run on the caller's thread |
| 7 | **Release**: Linux and Windows CI running the scripted gate, a corpus of real-world stylesheets as smoke tests, a truthful README, XML documentation of the public API | open |

**Cut for 1.0:** SC12 (XSD 1.1: assertions, conditional type assignment, open content; large, 8 XSLT and 22 XQuery tests depend on it). **Deferred:** SC10 (streaming validation) and every further streaming shape (templates of streamable modes, `xsl:iterate`, `xsl:fork`, streamable accumulators, the default-on decision), the `unicode-90` timeouts, XML 1.1, HTML5 serialization, the static typing feature and the remaining performance streams (compiled evaluation, persistent maps). **Small package instead of more streaming:** a "must stream or fail" option (a stylesheet whose streamable constructs cannot run on the cursor is rejected at compile time with the static report, instead of silently falling back) plus a compile-time report for the shapes that exist; the feature is described as what it is.

## XPath, XDM and F&O

| Feature | Status | Reference |
| --- | --- | --- |
| XPath 2.0 language, XDM, compile-once API, streaming cursor | done | [architecture.md](architecture.md), [xdm.md](xdm.md), [streaming.md](streaming.md) |
| F&O 2.0: all functions, date/time types, collations, QNames/URIs, regex translator, `fn:doc`/`collection` hooks | done | [xpath-support.md](xpath-support.md) |
| XPath 1.0 compatibility mode | done | [xpath-support.md](xpath-support.md#xpath-10-compatibility-mode) |
| XPath 3.1 language: function items, maps, arrays, `let`, `!`, `\|\|`, `=>`, lookup | done | [architecture.md](architecture.md#language-versions-and-function-modules) |
| F&O 3.1: higher-order, map/array, math, JSON, `format-integer`, `parse-xml`, `serialize`, `random-number-generator`, `fn:transform` | done | [spec-coverage.md](spec-coverage.md) |
| Arbitrary-precision `xs:decimal` (`div` and double casts are limited to `System.Decimal` precision) | partial | [xpath-support.md](xpath-support.md#types) |
| Schema-aware XPath (typed nodes, `schema-element`, user-defined types) | engine side done (SC6: typed atomization, `fn:data`/`fn:nilled`, kind tests, casts and constructors for user types; opt-in); static XSLT side done (SC8); dynamic validation done (SC9); runner wiring done (SC7); schema long tail of the QT3 and XSLT runs swept (SC11a to SC11c) | [Schema awareness](#schema-awareness-and-xsd-validation) |
| Static typing feature | open, not planned for now | [spec-coverage.md](spec-coverage.md#out-of-scope-today) |

## XSLT

| Feature | Status | Reference |
| --- | --- | --- |
| XSLT 2.0 processor: templates, grouping, keys, regex, `xsl:function`, `xsl:number`, formatting, `xsl:result-document`, static errors, `use-when` | done | [xslt-architecture.md](xslt-architecture.md), [xslt-support.md](xslt-support.md) |
| XSLT 3.0 without streaming execution: modes, iterate, try/catch, maps, accumulators, merge, fork, evaluate, packages, text value templates, source-document, assert | done | [spec-coverage.md](spec-coverage.md) |
| Security defaults (DTD, entity limits, file and network policy, dynamic evaluation switch) | done | [security.md](security.md) |
| Conformance gates (QT3 2.0 and 3.1, XSLT 2.0 and 3.0) with baselines and generated reports | done | [testing.md](testing.md) |
| **Complete conformance report:** every non-passing test classified (unsupported optional feature, not applicable to the spec level, tooling or environment limit, test or spec disagreement, incorrect implementation, load flake), detailed pass rates per feature category for XPath, F&O, XSLT, serialization and streaming, optional features kept apart from defects, regenerated by one command and published | done (CR1): generated report with classification model, `python -I tools/conformance-report.py`; the XQuery 3.1 section is filled from `qt3-results-xq31` | [conformance.md](conformance.md), [testing.md](testing.md) |
| Schema-aware XSLT (`xsl:import-schema`, `xsl:validate`, `validation` and `type` attributes) | static side done (SC8: `xsl:import-schema`, schema types in `as` and patterns, `type-available`, `XsltCompilerOptions.SchemaAware`/`SchemaSet`; opt-in); dynamic side done (SC9: `xsl:validate`, `validation`/`type` on every constructing instruction, `default-validation`, preserve/strip/lax/strict annotation rules, XTTE1510..1555, validated source and result documents; opt-in, the default path allocates as before) | [Schema awareness](#schema-awareness-and-xsd-validation) |
| **Host extension functions:** well-controlled C# functions registered by the host (XPath and XSLT), callable from existing stylesheets without rewriting them; typed conversion between XDM and .NET, namespace binding, `function-available`, security allow-list; XPath, XSLT and XQuery done (EX0 to EX9; XQuery: `XQueryCompiler.ExtensionFunctions`, `declare function ... external` binding) | done | [extension-functions.md](extension-functions.md) |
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
| Streaming execution of streamable-mode templates (`apply-templates`), `xsl:iterate`, `xsl:fork`, streamable accumulators and the most common value-of/copy-of expression forms, after the result sink | deferred (not for 1.0) | [streaming-execution.md](streaming-execution.md) |
| **End-to-end streaming capability:** bounded total memory for the streamable stylesheets of the W3C streaming tests, verified by the memory harness, then the default decision below; today streaming is partial and opt-in | deferred (not for 1.0); the "must stream or fail" option below instead | [streaming-execution.md](streaming-execution.md) |
| **"Must stream or fail" option** (small package): a compile-time report of the shapes that stream today and an option that rejects a stylesheet whose streamable constructs would fall back to the in-memory path | open |
| **Decision on enabling the analysis and streaming execution by default** (and `supports-streaming`), taken with the sweep-and-posture, false-rejection and memory data | deferred (not for 1.0) | [streaming-analysis.md](streaming-analysis.md) |

## Performance (Phase 7)

Measure first, then optimize in independent streams, each justified by a measured baseline and protected by the conformance gates (they must not regress). A stream is dropped if the gain does not justify the complexity.

| Feature | Status |
| --- | --- |
| Benchmark project with realistic stylesheets and inputs, a deterministic large-document generator, memory and GC measurement, JSON baseline with compare command ([benchmarking.md](benchmarking.md), `tools/Benchmarks`) and a streaming memory harness (`tools/StreamBench`) | done |
| **Quick benchmark profile:** a short deterministic run (about a minute, allocation-focused plus a few timing scenarios) usable on every change; committed baseline, per-package increments measured against it and reported with every merge (the full suite stays for periodic runs) | in progress |
| Stress tests, run on demand: deep recursion, 500,000-item grouping/keys/sort, document batches, wide documents, concurrency (one executable shared across threads) | partial: scenarios exist; leak check and a statement of enforced limits open |
| Edge-case catalogue with explicit limits or error codes (pathological regexes, huge `xsl:number` ranges, deep include/import chains, very large sorts) | open |
| `xsl:number level="any"` made near-linear | done |
| Sorting, key index and grouping allocation reduction | partial: allocation reduced, time gain limited by per-item node access |
| Node access allocation: relative steps such as `@name` allocate node wrappers and iterators per access; atomic map sizing | open |
| Function-call and template-application hot path (allocation per call and per `apply-templates`); name interning and template-rule indexing | open |
| Memory of large documents: tree build cost, span-based tokenizing and parsing (including the UTF-8 token source of the cursor), node-tree memory model (namespace storage, string sharing) | open |
| Remaining streams: compiled evaluation of hot paths; regex caching; allocation-free serialization; arbitrary-precision numerics with a small-value fast path; persistent map and array structures | open |
| **Cost evaluation of the XQuery front end** (parser and evaluator extensions live in `Xslt.XPath`): measured at the end of the XQuery work against the commit before XQ0 ([xquery-design.md](xquery-design.md#7-xquery-cost-evaluation)). XQuery-specific code is about 41 KB of IL (about 10.6 %, roughly 120 to 150 KB of the 1.12 MB `Xslt.XPath.dll`; `Xslt.XQuery.dll` is 64 KB); steady-state allocation byte-identical or lower (`quick --compare` 0 regressions, total -0.00 %), time within noise (geomean 1.017), `DynamicContext` size unchanged (208 B), `StaticContext` +16 B of XQuery fields; first XPath evaluation in a fresh process about +200 ms (20 %, JIT of larger shared methods, XQuery only a part). Decision: keep in `Xslt.XPath`, no split; ReadyToRun by the consumer covers cold start | done |
| **Performance gate that measures what users run:** time (minimum of N on a quiet machine) next to allocation, the `Restricted` policy (`quick --policy restricted`, `baseline-quick-restricted.json` after the context refactor), a stylesheet with 1,000 globals, bulk small documents, first-item and existence queries; the allocation rule becomes "not higher" | partial, 2026-11-17: the quick profile has scenarios for bulk tiny transformations (`st-tiny-transforms-300`), 1,000 globals (`st-globals-1000`) and existence/first-item queries (`xp-early-exit`); `perf` gates time as the summed minimum over rounds against a same-machine file (noise measured: 4.5 percent between two idle runs of 5 rounds, so it catches 10 percent, not less); it is not part of `quick`, which stays the allocation gate. Open: a committed time baseline (timings do not travel between machines), time gate in the orchestrator procedure |
| Product-impact items in the order of the review: thread per `Transform`, early exit for `exists`/`[1]`/`some`/`head`, per-call allocation, variable lookup by slot (after the context refactor and the security work) | done in part, 2026-11-17: (1) run threads are pooled (`LargeStackWorkers`, 256 MB stack kept, idle exit after 10 s, at most one idle worker per core, a worker is dropped after an exception): `Transform` of a tiny document 340 to 15 us (quick `st-tiny-transforms-300` 101.8 to 4.5 ms), 2,000 small documents 1,480 to about 500 ms; inline execution on the caller's thread was not done (it needs an explicit depth limit and would change which thread-statics a run sees, a semantic change for `fn:transform` and the API). (2) global variables: a chain of 24 or more bindings is replaced by a dictionary after global initialisation (quick `st-globals-1000` 52.7 to 10.0 ms; below 24 bindings nothing changes, allocation byte-identical); full compile-time slots were not done (they would touch the compiler for every variable kind). (3) `exists`/`empty`/`head` of a predicate-free path and `(path)[1]` stop at the first node (quick `xp-early-exit` 2.44 to 0.23 ms, 2,452 to 239 KB); open: `some`, `//a[1]` and paths with predicates or later descendant steps (order and duplicate handling need a lazy path evaluator), `fn:boolean`/`not` of a path. (4) per-call allocation: the sampled profile (`allocprofile`) put a closure display class and a delegate per element start in the top types; removed in `FixupSink` (quick total -4.9 percent, `st-wide-document-apply` -12.6); next in the profile: `DynamicContext` copies per template application (26 to 30 percent of the bytes), tree-builder arrays, `Matcher` objects (4 percent). (5) time gate: `perf` (see [benchmarking.md](benchmarking.md#time-gate-perf)) | open (remaining items above) |
| Exit: published baseline and final numbers, no known O(N^2) hot path, documented memory and throughput characteristics, a clear statement of the enforced limits | open |

## Security

Existing: `SecurityPolicy` with presets, URI and path policy, resource limits, execution budget and the hostile-input suite (SEC2 to SEC13, merged; [security.md](security.md)), and the red-team fixes RT-01, RT-03 and RT-06. Open: the remaining red-team findings, the secure default (SEC10) and the limits cost, in the order of "Remaining work" above. The owner's answers to the brief (D1=B D2=B D3=B D4=A D5=A D6=C S1=C S2=A S3=A S4=B S5=A R1=B R2=B R3=B) are recorded in [security-decision-brief.md](security-decision-brief.md).

| Feature | Status | Reference |
| --- | --- | --- |
| **Security analysis and default-policy review:** every capability that reaches outside the transformation (URI access by `document()`, `doc()`, `collection()`, `unparsed-text`, `xsl:include`/`xsl:import`/`xsl:use-package`, `xsl:result-document`, schema location hints, `fn:transform`, `xsl:evaluate`, `fn:load-xquery-module`, host extension functions, DTD and entity processing) is reviewed for abuse (SSRF, local file disclosure, path traversal, resource exhaustion, XXE, injection through dynamic evaluation); decide per capability whether it is available without an explicit switch, behind a switch, or limited by an allow-list (for example URI access limited to an allow-list of schemes, hosts and base directories wherever the specifications do not forbid it); resource limits (recursion depth, output size, time, memory); documented threat model and tests | analysis and capability matrix done (SEC1) and independent red-team review done ([security-redteam.md](security-redteam.md)); the default-policy decision is taken (brief section 8) and waits for implementation | [security.md](security.md), [security-analysis.md](security-analysis.md) |
| Implementation of the agreed policy (allow-lists, defaults, limits, tests); the owner's task specification is [security-task-suggestion.md](security-task-suggestion.md) | partial: policy, limits, budget, hostile-input suite and RT-01/03/06 done (SEC2 to SEC13); SEC10a (XSLT default is `Restricted`) done; open: RT-02/05, SEC10b (XPath-only and XQuery defaults), LIM4c, LIM5 | [security.md](security.md) |

## Release

| Feature | Status |
| --- | --- |
| Public API review and freeze ([api-review.md](api-review.md)): the surface is pinned by a baseline and consumer tests (API1, done); R2a to R2d done (plumbing, four packages, `Xslt.XPath.Ast` internal); internalisation steps 4 to 9, all renames (Q2 = A), the error model, the compile-API shape and the sprint-tag file renames wait for the context refactor and the security work and run as one serialised pass; raw extension functions need a redesign | partial |
| XML documentation of the public API | open |
| NuGet packaging ([packaging.md](packaging.md)): four packages (XPath, Schema, XQuery, Transform) in lockstep with metadata, license file, notices and a CI workflow | partial: SourceLink needs packages that are not available offline, repository URL waits for a remote; dependencies between the four packages become exact-range; tool `InternalsVisibleTo` must not ship in release builds |
| License: source-available commercial EULA ([EULA.md](EULA.md)), shipped in the packages | done |
| Third-party notices for the bundled Unicode and W3C-derived data ([THIRD-PARTY-NOTICES.md](../THIRD-PARTY-NOTICES.md), draft) | partial: the owner reviews the legal wording; the Unicode generator script and the SpecialCasing version are not recorded |
| Zero build warnings (CI builds with warnings-as-errors) | done |
| Linux and Windows CI running the scripted gate (build, tests, API snapshot, baselines, quick benchmark for both policies); Linux hostile-path tests | open |
| Corpus of real-world stylesheets as smoke tests | open |
| Truthful README and package READMEs (statements checked against the code) | partial: aligned with the reviews in the docs pass, re-check at release |

## Schema awareness and XSD validation

Schema awareness is implemented and opt-in (SC0 to SC9, SC11): untyped processing stays the default; with `SchemaAware`/`SchemaSet` or `xsl:import-schema` nodes carry type annotations, and the runners have a `--schema` level with its own baselines. What remains is streaming validation (deferred) and XSD 1.1 (cut for 1.0). Design and task breakdown: [schema-design.md](schema-design.md). Decisions: XSD 1.0 first, XSD 1.1 after the core; schema awareness is opt-in (an option and `xsl:import-schema`), untyped processing stays the zero-cost default; schema location hints may be loaded when the security options permit it; the W3C XSD test suite is used as the validator gate; the static typing feature stays out for now.

| Step | Scope | Status |
| --- | --- | --- |
| 1. Analysis and task plan | Scope, architecture, measured test counts, breakdown into tasks and waves | done |
| 2. Foundation | Component model classes, schema project and interfaces, annotation storage on the XDM that stays empty for untyped documents, runner columns, type-label design for atomic values (SC0: wrapper `XsAnnotated`, option B, chosen on allocation measurements, see [schema-design.md](schema-design.md) section 3a) | done |
| 3. XSD core | Simple types (facets, list/union, built-ins), XSD loader (imports, includes), complex types and content models, typed XDM and schema-aware XPath | simple types, loader, content models and typed XDM / schema-aware XPath (SC6, see [schema-design.md](schema-design.md) section 3e) done |
| 4. Validation | Validator over XDM trees, identity constraints, ID/IDREF | done (SC5a, SC5b; `XsdTestRunner` gate `baseline-xsd10.json`) |
| 5. XSLT integration | `xsl:import-schema`, `xsl:validate`, `validation`/`type` attributes, `default-validation`, typed atomization, `schema-element`/`schema-attribute`, validation of result trees | static half done (SC8, see [schema-design.md](schema-design.md) section 3f); `xsl:validate`, `validation`/`type`, result tree and source document validation done (SC9, section 3g) |
| 6. Streaming validation and long tail | Validation over the streaming cursor (SC10), remaining conformance clusters | long tail swept (SC11a to SC11c); SC10 deferred |
| 7. XSD 1.1 | Assertions, conditional type assignment, open content, `xs:error` (SC12) | cut for 1.0 |

## XQuery

Acceptance bar: 95% of the in-scope QT3 XQuery tests (schema import, static typing and XQuery 1.0-only tests are out of scope). Architecture: extend the XPath parser and evaluator and add an `Xslt.XQuery` project for prolog, modules, compiler API and output. The work is split into waves XQ0 to XQ10, see [xquery-design.md](xquery-design.md). The specifications touch XQuery at the edges (`fn:load-xquery-module` and the `xquery_invocation` feature of XSLT 3.0 and F&O 3.1); the XSLT hook starts with `fn:load-xquery-module` only, a broader invocation API for hosts stays a possible later enrichment.

| Step | Scope | Status |
| --- | --- | --- |
| XQ0. Foundation | Query-engine seam, `Xslt.XQuery` project shell, XQuery AST and parser extension points, `--xquery 31` test level, serialization assertions in the runner | done |
| XQ1 to XQ4. Core language | Prolog and compiler API, FLWOR (including `order by`, `group by`, `count`, `window`), construction runtime and computed constructors, `typeswitch`, `try`/`catch`, string constructors, pragmas | done |
| XQ5 to XQ7. Constructors, modules, output | Direct constructors (done), module system (XQ6, done: library modules, `import module`, `IModuleResolver` plus policy-checked default file loading, visibility, XQST0034/0048/0049/0059/0093/0113, XQDY0054), query serialization (XQ7, done: `declare option output:*`, `output:parameter-document`, `XQueryExecutable.Serialize`/`EvaluateToWriter`/`EvaluateToStream` over the shared `Serializer31`, XQST0108/0109/0110/0119, SEPM0004/0009/0016, html/xhtml/adaptive/json fixes shared with `fn:serialize`) | done |
| XQ8. `fn:load-xquery-module` and the XSLT hook | `IXQueryModuleLoader` seam (`Xslt.XPath`), `XQueryModuleHost` and `XQueryCompiler.CompileLibrary` (`Xslt.XQuery`), `XQueryEngine.Install()` as the opt-in for hosts and XSLT runs, `Features.LoadXQueryModule` (off in `Restricted`), XsltRunner `--xquery`; all 61 applicable QT3 tests of the set pass (`--xquery 31` 30,195) | done |
| XQ9a. Static-error sweep | Typed `some`/`every` bindings, annotated inline functions (XQST0125), leading lone slash before a direct constructor, pragma-name syntax, `processing-instruction()` target checks, static checking of all XQuery expression forms (undeclared variables, unknown functions and types in FLWOR, typeswitch, try/catch, constructors), XPST0008 for unknown types in `element()`/`attribute()` tests, `$err:additional`, string constructor inside an attribute enclosed expression; `--xquery 31` 30,195 to 30,263 (documented exceptions in [xquery-design.md](xquery-design.md)) | done |
| XQ9b. Dynamic and type error sweep | Switch operand cardinality and NaN, window clauses without end, repeated grouping variables, xmlns of a constructor visible to enclosed expressions, direct children do not inherit namespaces their parent only uses in names, no-inherit survives a second copy, empty namespace prefix, xml:id validity, global initialiser errors not caught by a try around first use (`--xquery 31` 30,195 to 30,234; documented exceptions in xquery-design.md) | done |
| XQ9c. Shared function sets and JSON | `fn:json-doc` characters and encodings (JSON suite 19 to 0), `format-dateTime/time` places, `distinct-values` of QNames, per-module decimal formats, function items keep their creating static context, runner fixes (stack size, role-less sources); `--xquery 31` 30,263 to 30,329 (documented exceptions in xquery-design.md) | done |
| XQ10. Integration | `baseline-xq31.json` (30,329 passes, 8 documented failures), XQuery section of the generated [conformance.md](conformance.md) (new classification rows for the eight failures and the run-specific skips), [xquery-support.md](xquery-support.md) (supported features, implementation-defined choices, deviations), spec-coverage, testing, architecture and README updates | done |

**Measured against the acceptance bar.** The bar was 95 % of the in-scope QT3 XQuery tests (8,292 XQuery-only tests in the design count). Result of `Qt3Runner --xquery 31`: 8,281 of the 8,289 XQuery-only tests the run classifies pass, 99.90 %; over all 30,337 tests that run, 30,329 pass, 99.97 %; 1,484 tests are skipped as out of scope or unsupported optional features. The eight failures are documented exceptions: six need schema validation (`validate`), two expect the namespace axis to be rejected while this library keeps it. The end-of-work cost evaluation of the XQuery front end is done (see Performance and [xquery-design.md](xquery-design.md#7-xquery-cost-evaluation)): keep in `Xslt.XPath`.
