# Roadmap

Status legend: **Done** (in the repository, covered by tests), **In progress**, **Planned** (not started), **Open** (known gap inside a finished phase). Phase boundaries are intentions, not commitments, and will change as the work teaches us things.

Long-term goal: a universal XSLT library: complete XSLT 2.0 first (stylesheet parsing, static analysis, transformation, serialization), measured by the W3C XSLT test suite and QT3; then XSLT 3.0.

Where we stand (2026-11-10): XPath 2.0 / F&O is conformant against QT3 (15 212 of 15 369 in-scope tests pass, none fail, 157 are not runnable for optional features; see [qt3-status.md](qt3-status.md)). XSLT work is under way (Phase 3): the compiler skeleton and the runner are wired together, and the first measurement of the W3C XSLT suite is in [xslt-status.md](xslt-status.md): 3 539 of the 7 444 XSLT 2.0-applicable tests pass (47.5 %; the 1 460 `misc/unicode-90` tests are not part of that run), 2 414 fail, mostly because instructions are not implemented yet.

Related documents: [xslt-status.md](xslt-status.md) (generated XSLT conformance report), [xslt-plan.md](xslt-plan.md) (work packages and execution order for Phase 3), [qt3-status.md](qt3-status.md) (generated conformance report), [xpath-support.md](xpath-support.md), [testing.md](testing.md).

## Phase 1: XPath 2.0 / XDM library (Done)

Lexer, parser, immutable AST; evaluator (paths, predicates, `for`/`some`/`every`/`if`, set operators, `instance of`/`cast`/`castable`/`treat`, all axes including `namespace`); XDM (flat sequences, atomics, struct-of-arrays node tree, tree builder); compile-once API (`StaticContext`, `XPathExpression`, `DynamicContext`, user functions); streaming cursor, `StreamSelect`, bounded `Materialize()`; unit and allocation tests; documentation set.

## Phase 2: complete XPath 2.0 type system, functions and conformance (Done)

Done and verified against QT3: date/time/duration and Gregorian types; the derived integer, string and binary types; collations (registry, FOCH0002, codepoint plus culture collations); `fn:doc`, `fn:doc-available`, `fn:collection` (resolver hooks), `fn:document-uri`, `fn:idref`, `fn:id`, DTD ID/IDREF typing, URI resolution; QName/namespace functions, `fn:normalize-unicode`, URI encoding functions, `fn:nilled`; static typing fixes (XPST0051, XPST0080, undeclared variables raised statically; shared `XPathErrorException` base; static context adoption); grammar-validating XPath-to-.NET regex translator; full SpecialCasing case mapping; huge decimal literals; XPath 1.0 compatibility mode (`StaticContext.XPath10Compatibility`).

QT3 runner (`tools/Qt3Runner`) with baseline gate and the generated report `qt3-status.md` (`tools/qt3-status.py`).

Open items that stay in scope for XPath 2.0 but are not exercised by a failing QT3 test:

| Item | Status |
| --- | --- |
| `xs:integer` is 64-bit and `xs:decimal` is `System.Decimal` (about 28 digits); arbitrary precision per the spec is not implemented | Open (hardening, Phase 5) |
| Compatibility-mode rules were written from memory of the spec and have no QT3 gate (QT3 has no XP10-tagged tests); date/time, QName and some positional functions keep XPath 2.0 conversions | Open: review against XPath 2.0 section 3.10 before the XSLT conformance run depends on them |
| Namespace axis only for built-in `XdmNode` trees; streaming cursor does not support it | Open |
| QT3 tests that are in XPath 2.0 scope but not runnable: schema-dependent (94), `staticTyping` (15), `advanced-uca-fallback` (28), `non_empty_sequence_collection` (7), a few Unicode-version and normalization-form cases | Open, listed per reason in [qt3-status.md](qt3-status.md); the schema-dependent ones stay out unless schema awareness is decided |

## Phase 3: XSLT 2.0 (In progress)

Detailed work packages, API contract, ownership rules and exit criteria are in [xslt-plan.md](xslt-plan.md). Target: at least 98 % of the 7 444 XSLT 2.0-applicable tests of the W3C `xslt30-test` suite ("bucket A"), every other failure documented. Phase 3 now includes everything that used to be listed under the old Phase 4 apart from streaming: grouping, keys, regex instructions, `xsl:function`, `xsl:number`, decimal formats and date formatting.

| Step | Content | Status |
| --- | --- | --- |
| 3.0 Plan and measurement | Survey of the XSLT test suite (bucket counts, assertion mix), plan, decisions on architecture and ownership | Done |
| 3.1 Foundation (A0 + A1) | `src/Xslt.Transform` compiler skeleton and core instructions, minimal serializer; `tools/XsltRunner` with stub engine (reports bucket counts 7 444 / 630 / 6 525) | Done |
| 3.2 Wire runner to engine | `EngineBinding.cs` drives `Xslt.Transform` (`--stub` keeps the stub), minimal engine support for the runner's request fields (initial match selection, template parameters, collection resolver, XTDE0045), first `baseline.json` (3 539 passing tests) and the generated [xslt-status.md](xslt-status.md) | Done |
| 3.3 Feature packages (B1 to B6, B8) | Template rules and modes; variables, typing, `xsl:function`; sorting, grouping, keys; `xsl:number` and formatting; text and IO functions (`analyze-string`, `document()`, `generate-id()`, ...); output and serialization; static errors (`XTSE*`). B7 (XPath 1.0 compatibility mode) is Done | Planned |
| 3.4 Conformance drive | Merge everything, bucket failures by cause, one agent per cluster, including the two heavy Unicode/regex sets (2 447 tests) | Planned |
| 3.5 Hardening for 2.0 | Security-conscious defaults (entity/DTD, resolvers, `unparsed-text`/`result-document` path policy), arbitrary-precision numerics, performance benchmarks and allocation tests, public API review, NuGet packaging, license decision, `xslt-support.md` | Planned |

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

## Phase 6: streaming (Planned)

Gate: `strm/*` (2 542 tests) and the streaming-capable subset of the rest. Static streamability analysis (posture and sweep), execution through `StreamingCursor` (see [streaming.md](streaming.md)), bounded `Materialize()` as the fallback, the span-based UTF-8 token source. The largest single design item; decided with the data from Phase 5.

## Cross-cutting, ongoing

- **Conformance reporting.** After every merge that changes behaviour: run the runner, check the baseline, regenerate the status report. QT3: `dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results` then `python -I tools/qt3-status.py`. The XSLT runner has the same treatment: `dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90" --update-baseline` then `python -I tools/qt3-status.py --suite xslt` (writes `docs/xslt-status.md`); see [testing.md](testing.md).
- **Baselines.** One agent, the orchestrator, regenerates and commits `baseline.json` files after merges; work packages do not commit them (avoids conflicts).
- **Performance.** Number allocation, the tree-walking evaluator (a compiled/delegate form of the AST), path evaluation and document-order sorting, regex translation, the UTF-8 span tokenizer; BenchmarkDotNet benchmarks and regression tracking, allocation tests kept.
- **Packaging.** NuGet package, public API review (exception types, `InternalsVisibleTo` surface), license decision (none chosen yet).

## Changes to the previous roadmap

- Phase 1 "QT3 runner planned elsewhere" is closed: the runner lives in `tools/Qt3Runner`.
- Old Phase 2 (XPath type system and functions) is Done.
- Old Phase 4 (grouping, keys, regex, `xsl:function`, `xsl:number`, decimal formats) moved into Phase 3, because they are XSLT 2.0 features required by the bucket A exit criterion; only streaming stayed separate (now Phase 6).
- Old Phase 5 (conformance drive and performance) became step 3.4 / 3.5 and the cross-cutting list; conformance is no longer a final phase but runs continuously.
- New: Phase 4 (XPath 3.1), Phase 5 (XSLT 3.0 non-streaming), Phase 6 (streaming), reflecting the stated goal of XSLT 3.0 after XSLT 2.0.
