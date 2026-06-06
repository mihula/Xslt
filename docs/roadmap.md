# Roadmap

Status legend: **Done** (in the repository, covered by tests), **In progress**, **Planned** (not started), **Open** (known gap inside a finished phase). Phase boundaries are intentions, not commitments, and will change as the work teaches us things.

Long-term goal: a universal, fully managed C# (.NET 10) XSLT library with no native or Java dependency. Order of work: complete XSLT 2.0 first (stylesheet parsing, static analysis, transformation, serialization), measured by the W3C XSLT test suite and QT3; then XSLT 3.0 (with XPath 3.1); and only when the whole scope is green, a measurement-driven performance phase (Phase 7) that aims to make this the best available XSLT processor: lowest memory, highest throughput, robust under extreme inputs.

Where we stand (2026-11-12): XPath 2.0 / F&O is conformant against QT3 (15 212 of 15 369 in-scope tests pass, none fail, 157 are not runnable for optional features; see [qt3-status.md](qt3-status.md)). XSLT work is under way (Phase 3): compiler and runner are wired together, and the W3C XSLT suite is measured in [xslt-status.md](xslt-status.md): the XSLT 2.0 instruction set is complete and, in the runs after cluster C2 and C3 (without the 1 460 `misc/unicode-90` tests, which wait for the performance work), 5 904 of the 7 444 XSLT 2.0-applicable tests pass (79.3 %), 59 fail and 27 are skipped for a recorded reason; every failure has a reason in [xslt-support.md](xslt-support.md). The generated numbers in xslt-status.md are authoritative.

Related documents: [xslt-status.md](xslt-status.md) (generated XSLT conformance report), [xslt-plan.md](xslt-plan.md) (work packages and execution order for Phase 3), [xslt-support.md](xslt-support.md) (supported XSLT 2.0 features, implementation-defined choices, known limits and the documented failures), [qt3-status.md](qt3-status.md) (generated conformance report), [xpath-support.md](xpath-support.md), [testing.md](testing.md).

## Phase 1: XPath 2.0 / XDM library (Done)

Lexer, parser, immutable AST; evaluator (paths, predicates, `for`/`some`/`every`/`if`, set operators, `instance of`/`cast`/`castable`/`treat`, all axes including `namespace`); XDM (flat sequences, atomics, struct-of-arrays node tree, tree builder); compile-once API (`StaticContext`, `XPathExpression`, `DynamicContext`, user functions); streaming cursor, `StreamSelect`, bounded `Materialize()`; unit and allocation tests; documentation set.

## Phase 2: complete XPath 2.0 type system, functions and conformance (Done)

Done and verified against QT3: date/time/duration and Gregorian types; the derived integer, string and binary types; collations (registry, FOCH0002, codepoint plus culture collations); `fn:doc`, `fn:doc-available`, `fn:collection` (resolver hooks), `fn:document-uri`, `fn:idref`, `fn:id`, DTD ID/IDREF typing, URI resolution; QName/namespace functions, `fn:normalize-unicode`, URI encoding functions, `fn:nilled`; static typing fixes (XPST0051, XPST0080, undeclared variables raised statically; shared `XPathErrorException` base; static context adoption); grammar-validating XPath-to-.NET regex translator; full SpecialCasing case mapping; huge decimal literals; XPath 1.0 compatibility mode (`StaticContext.XPath10Compatibility`, reviewed against the spec).

QT3 runner (`tools/Qt3Runner`) with baseline gate and the generated report `qt3-status.md` (`tools/qt3-status.py`).

Open items that stay in scope for XPath 2.0 but are not exercised by a failing QT3 test:

| Item | Status |
| --- | --- |
| `xs:integer` is 64-bit and `xs:decimal` is `System.Decimal` (about 28 digits); arbitrary precision per the spec is not implemented | Open (hardening, Phase 5) |
| XPath 1.0 compatibility mode: reviewed against XPath 2.0 Appendix I and XSLT 2.0 section 3.8 (25-row checklist in `xpath-support.md`, five deviations fixed); no QT3 gate exists. Date/time and QName functions still need signature-table entries, and the stylesheet compiler must apply the per-element `version` rules and the function-conversion rules to `xsl:function` | Done in the library; the compiler part is tracked in B8 and B2 |
| Namespace axis only for built-in `XdmNode` trees; streaming cursor does not support it | Open |
| QT3 tests that are in XPath 2.0 scope but not runnable: schema-dependent (94), `staticTyping` (15), `advanced-uca-fallback` (28), `non_empty_sequence_collection` (7), a few Unicode-version and normalization-form cases | Open, listed per reason in [qt3-status.md](qt3-status.md); the schema-dependent ones stay out unless schema awareness is decided |

## Phase 3: XSLT 2.0 (In progress)

Detailed work packages, API contract, ownership rules and exit criteria are in [xslt-plan.md](xslt-plan.md). Target: at least 98 % of the 7 444 XSLT 2.0-applicable tests of the W3C `xslt30-test` suite ("bucket A"), every other failure documented. Phase 3 now includes everything that used to be listed under the old Phase 4 apart from streaming: grouping, keys, regex instructions, `xsl:function`, `xsl:number`, decimal formats and date formatting.

| Step | Content | Status |
| --- | --- | --- |
| 3.0 Plan and measurement | Survey of the XSLT test suite (bucket counts, assertion mix), plan, decisions on architecture and ownership | Done |
| 3.1 Foundation (A0 + A1) | `src/Xslt.Transform` compiler skeleton and core instructions, minimal serializer; `tools/XsltRunner` with stub engine (reports bucket counts 7 444 / 630 / 6 525) | Done |
| 3.2 Wire runner to engine | `EngineBinding.cs` drives `Xslt.Transform` (`--stub` keeps the stub), minimal engine support for the runner's request fields (initial match selection, template parameters, collection resolver, XTDE0045), first `baseline.json` (3 539 passing tests) and the generated [xslt-status.md](xslt-status.md) | Done |
| 3.3 Feature packages (B1 to B6, B8) | Template rules and modes; variables, typing, `xsl:function`; sorting, grouping, keys; `xsl:number` and formatting; text and IO functions (`analyze-string`, `document()`, `generate-id()`, ...); output and serialization; static errors (`XTSE*`). B7 (XPath 1.0 compatibility mode) is Done | All packages B1 to B8 merged (5 800 of 7 444 pass, 77.9 %, 152 fail, 1 492 not runnable of which 1 460 are `misc/unicode-90`); next is 3.4 |
| 3.4 Conformance drive | Merge everything, bucket failures by cause, one agent per cluster, including the two heavy Unicode/regex sets (2 447 tests). Result: 5 904 of 7 444 pass (79.4 %), 59 fail, all 59 documented with a reason in [xslt-support.md](xslt-support.md) (needs XSLT 3.0, XPath 3.0 assertion syntax, test data, engine limits, Unicode version of `regex-classes`); none is an open engine bug. Done in 3.4: the 2.0/3.0 processor mode (`XsltProcessorVersion`, the runner runs `Xslt20`), Unicode 9.0 pinned category tables, runner `charclass` shim, `xsl:message` markup. `misc/unicode-90` (1 460, run with a 120 s timeout): 1 287 pass, 173 fail, all 173 documented suite defects (fn-replace3/5 data, `Cs` and `LC` are not XSD categories, `{-1}` quantifiers, 16 tests with XPath 3.0 `!`, a few data-range bugs); the catalog defect (no `charclass`) is worked around in the runner. `misc/regex-syntax-xslt20`: 985 of 987 pass, 2 expect older Unicode data. QT3 unchanged (15 212 pass, 0 fail). Cluster C2 (runner and documentation): runner defects fixed (embedded stylesheets, C14N-conformant `assert-xml`, encoded expected files, LF resources, collection URIs, `assert-eq`, value-aware `SupportTable`), [xslt-support.md](xslt-support.md) with a documented-failures table generated by `tools/xslt-support-report.py` | Done, with follow-ups |
| 3.5 Hardening for 2.0 | Security-conscious defaults (entity/DTD, resolvers, `unparsed-text`/`result-document` path policy; done, see [security.md](security.md)), arbitrary-precision numerics (also needed for 5 not-runnable decimal-digit tests, so a conformance item), `disable-output-escaping`, `backwards_compatibility` and date year ranges (the remaining not-runnable 2.0 tests) (correctness first, fast path in Phase 7), public API review, NuGet packaging, license decision, `xslt-support.md` | Planned |

Out of scope for XSLT 2.0 (kept skipped by the runner, with reasons): the 630 "bucket B" tests that need schema awareness, higher-order functions, XML 1.1 or streaming. Schema-aware processing stays out unless a later decision changes that.

## Phase 4: XPath 3.1 in `Xslt.XPath` (Planned)

Prerequisite for XSLT 3.0. Gate: the QT3 tests currently skipped as XPath 3.0 / 3.1 (about 3 981 `XP30+` and 2 372 `XP31+`, plus `higherOrderFunctions` 247, `map`/`array` sets, `serialization` 143).

- Language: inline and named function items, partial application, dynamic function calls, `let`, simple map `!`, arrow `=>`, string concatenation `||`, union `|`, `try`/`catch` is XQuery only (skipped), updated type system and error codes.
- Data model: maps and arrays; function items in sequences; JSON-related functions (`parse-json`, `json-doc`, `json-to-xml`, `xml-to-json`).
- Functions: higher-order (`for-each`, `filter`, `fold-left`/`fold-right`, `apply`, `sort`), `fn:format-integer`, `fn:parse-xml`, `fn:serialize`, `fn:random-number-generator`, string and sequence additions, `fn:load-xquery-module` stays out.
- Runner: widen `SupportTable` step by step, per spec level, with the same baseline gate.

## Phase 5: XSLT 3.0, non-streaming (Planned)

Gate: bucket C of the XSLT suite minus `strm/*` (about 4 000 tests). Own plan document and work-package table to be written when Phase 3 closes, in the style of [xslt-plan.md](xslt-plan.md).

- `xsl:iterate`, `xsl:next-iteration`, `xsl:break`, `xsl:try`/`xsl:catch`, `xsl:map`/`xsl:map-entry`, `xsl:array`, `xsl:evaluate`, `xsl:merge`, `xsl:accumulator`, `xsl:mode` (`on-no-match`, `on-multiple-match`), `xsl:where-populated`/`xsl:on-empty`/`xsl:on-non-empty`, `xsl:source-document`, `xsl:assert`, `xsl:context-item`/`xsl:global-context-item`, text value templates, shadow attributes, `xsl:fork`.
- Packages: `xsl:package`, `xsl:use-package`, visibility and overrides.
- Serialization 3.1 (`json` and `adaptive` methods) as far as the suite requires.
- `xsl:import-schema` stays out of scope.

## Phase 6: streaming (In progress)

Gate: `strm/*` (2 542 tests) and the streaming-capable subset of the rest. Static streamability analysis (posture and sweep), execution through `StreamingCursor` (see [streaming.md](streaming.md)), bounded `Materialize()` as the fallback, the span-based UTF-8 token source. The largest single design item; decided with the data from Phase 5.

Status 2026-11-12: P6.0 to P6.3 are done and merged (survey, design in [streaming-analysis.md](streaming-analysis.md), analysis for templates and the remaining constructs, `xsl:stream` registered with the fallback). The analysis is **optional and off by default** (`XsltCompilerOptions.StreamabilityAnalysis = false`, `system-property('xsl:supports-streaming')` stays `no`); this is a deliberate decision, to be revisited after the `sandp/*` measurement (919 cases, pending). Still open: execution through `StreamingCursor` (P6.5) and the decision on defaults (P6.4). Details and result numbers: [phase6-plan.md](phase6-plan.md).

## Phase 7: benchmarking, stress testing and optimization (Planned)

Starts when the functional scope is done (XSLT 2.0 and 3.0 conformance green, streaming decided). Source notes for this phase: [!instrukce-optimalizace-benchmark.md](!instrukce-optimalizace-benchmark.md) (Czech; this section is the English working version). The phase has two parts: measure first, then optimize in independent streams, each stream justified by a measured baseline and protected by the conformance gates (QT3 and XSLT baselines must not regress).

### 7.1 Measurement baseline

- **Benchmark project** (BenchmarkDotNet with `[MemoryDiagnoser]`, new `tools/` or `benchmarks/` project): realistic stylesheets and inputs (invoice-like documents, large flat and deeply nested documents, grouping-heavy and key-heavy transforms, regex and string-heavy transforms, serialization-heavy output). Record time, allocated bytes and GC collections (Gen 0/1/2) per scenario, with the baseline numbers committed in a results document and every later change compared against it. A baseline-versus-candidate pattern (current implementation versus optimized variant) is used for each stream.
- **Stress tests** (separate from unit tests, run on demand, not in the default suite):
  - *Deep recursion*: elements nested more than 1 000 levels, recursive `xsl:apply-templates` and `xsl:call-template`, long `descendant`/`ancestor` axis walks; no stack overflow, no per-level context allocation blow-up.
  - *Massive grouping and keys*: 500 000+ item flat documents with `xsl:for-each-group` on a dynamic key, `xsl:key` lookups, `distinct-values`, sorting; verify near-linear scaling rather than O(N^2).
  - *Allocation and GC pressure*: batch processing of 10 000 medium-sized documents in sequence; Gen 0/1/2 counts, peak working set, no growth over time (leak check).
  - *Wide and large inputs*: very wide elements (many attributes and children), long text nodes, large string concatenations, large sequences, big serialized outputs.
  - *Concurrency*: one compiled executable shared across threads, throughput scaling and no shared mutable state.
- **Edge-case catalogue**: pathological regexes, huge `xsl:number` ranges, deep `xsl:include`/`xsl:import` chains, very large `xsl:sort` inputs; each with an explicit expected limit or error code (XPDY0130-style limits are part of the contract, not accidents).
- **Reporting**: a generated or hand-maintained `docs/performance.md` with scenario, input size, time, allocations, peak memory, machine description and commit; regenerated for every optimization stream.

### 7.2 Optimization streams (independent, each measured against the baseline)

Candidate streams, ordered by expected payoff; the baseline decides the real order and which ones are worth doing.

1. **Name interning (QName table)**: map element, attribute and namespace names to integer ids so name tests, key lookups and template matching compare integers; pattern-match indexing by node name for template rules.
2. **Span-based tokenizing and parsing**: `ReadOnlySpan<char>`/`ReadOnlyMemory<char>` in the XPath lexer and in XML input paths, no substrings; the UTF-8 span token source that is only an interface today.
3. **Allocation reduction in the evaluator**: pooling of temporary buffers (`ArrayPool<T>`), struct enumerators and lazy sequences instead of materialized `List<T>`, avoiding `DynamicContext` cloning per evaluation (a known cost noted by the compiler-skeleton work), cached atomic values.
4. **Compiled evaluation**: replace the tree-walking evaluator for hot paths with delegate/compiled forms of the AST (expression compilation, constant folding, static type-driven fast paths); evaluate cost against maintainability before committing.
5. **Memory model of the node tree**: the struct-of-arrays tree is already compact; look at namespace storage (copying is O(depth) per element today), string storage and sharing, optional lazy materialization for large inputs.
6. **Streaming and bounded memory**: use the Phase 6 streaming machinery to cap memory for large inputs on streamable stylesheets; bounded `Materialize()` as the fallback; measure peak memory instead of time here.
7. **Grouping, sorting and key structures**: hash-based grouping and key indexes, stable sort with minimal comparisons and cached sort keys, avoiding repeated atomization.
8. **Regex and string functions**: caching translated regexes, avoiding repeated translation per call, full-case-mapping fast paths.
9. **Serialization**: buffered, allocation-free writers, avoiding intermediate strings.
10. **Numerics**: arbitrary-precision `xs:integer`/`xs:decimal` (the correctness item from Phase 2) implemented with a small-value fast path so common cases do not pay for it.

Each stream: write the benchmark and stress scenario first, record the baseline, implement, show the delta, keep conformance green, document the change and the trade-offs. A stream is dropped if the measured gain does not justify the complexity.

Phase 7 exit: published baseline and final numbers, no known O(N^2) hot path, documented memory and throughput characteristics, and a clear statement of the limits the library enforces.

## Cross-cutting, ongoing

- **Conformance reporting.** After every merge that changes behaviour: run the runner, check the baseline, regenerate the status report. QT3: `dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results` then `python -I tools/qt3-status.py`. The XSLT runner has the same treatment: `dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90" --update-baseline` then `python -I tools/qt3-status.py --suite xslt` (writes `docs/xslt-status.md`); see [testing.md](testing.md).
- **Baselines.** One agent, the orchestrator, regenerates and commits `baseline.json` files after merges; work packages do not commit them (avoids conflicts).
- **Performance discipline until Phase 7.** Do not optimize speculatively; keep the existing allocation and memory tests green, keep recursion depth safe (the processor already runs `Transform()` on a large-stack thread), and note performance observations in the work-package reports so Phase 7 starts with a list. Cheap guards may be added earlier (for example a deep-recursion test) but the benchmark baseline and optimization streams belong to Phase 7.
- **Packaging.** NuGet package, public API review (exception types, `InternalsVisibleTo` surface), license decision (none chosen yet).

## Changes to the previous roadmap

- Phase 1 "QT3 runner planned elsewhere" is closed: the runner lives in `tools/Qt3Runner`.
- Old Phase 2 (XPath type system and functions) is Done.
- Old Phase 4 (grouping, keys, regex, `xsl:function`, `xsl:number`, decimal formats) moved into Phase 3, because they are XSLT 2.0 features required by the bucket A exit criterion; only streaming stayed separate (now Phase 6).
- Old Phase 5 (conformance drive and performance) became step 3.4 / 3.5 and the cross-cutting list; conformance is no longer a final phase but runs continuously.
- New: Phase 4 (XPath 3.1), Phase 5 (XSLT 3.0 non-streaming), Phase 6 (streaming), reflecting the stated goal of XSLT 3.0 after XSLT 2.0.
- New: Phase 7 (benchmarking, stress testing, optimization) as the last phase, from the notes in `!instrukce-optimalizace-benchmark.md`; the performance item of the old roadmap moved there.

## Status 2026-11-12 (after S9a and S9b)

- XPath 3.1 at `--xpath 31`: 22 049 QT3 tests pass, 1 fails (baseline `tools/Qt3Runner/baseline-31.json`); XPath 2.0 gate unchanged at 15 212 pass, 0 fail.
- XSLT 3.0 at `--xslt 30` (without `misc/unicode-90`): 10 742 pass, 108 fail, 3 751 skipped (S9; after Phase 6 P6.0 to P6.3 see the next entry). S9a runs the streaming tests in memory (bucket G, 2 518 tests); bucket H (135 streamability-analysis tests that expect a streamability error) is classified but not run. S9b added the `xsl:evaluate` switch (`AllowDynamicEvaluation`), a package version policy (`PackageVersionPolicy`), whitespace stripping of the initial match selection and runner dependency toggles.
- XSLT 2.0 gate (`--xslt 20`): 5 904 pass, 59 fail, all documented.

## Status 2026-11-12 (after Phase 6 P6.0 to P6.3)

- XSLT 3.0 at `--xslt 30` (without `misc/unicode-90`): 10 876 pass, 80 fail, 1 expected failure (`si-fork-953`), 3 644 skipped. Bucket H now runs (133 tests in H at this level, bucket G 2 494 after the classification fix).
- XSLT 2.0 gate (`--xslt 20`): 5 904 pass, 59 fail, unchanged. XPath 3.1: 22 049 pass, 1 fail; XPath 2.0: 15 212 pass, 0 fail, unchanged.
- The streamability analysis is optional and off by default; execution through `StreamingCursor` (P6.5) and the decision on defaults are open.
