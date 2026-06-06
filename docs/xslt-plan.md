# XSLT 2.0 plan (and the road to XSLT 3.0)

Goal: a complete XSLT 2.0 processor (stylesheet parsing, static analysis, transformation, serialization) on top of `Xslt.XPath`, measured by the W3C `xslt30-test` suite filtered to XSLT 2.0. When that is done we move to XSLT 3.0 (see the last section).

This document refines Phase 3 and Phase 4 of [roadmap.md](roadmap.md). Numbers come from a survey of `xslt30-test` (cloned to `C:\Projects\_github\xslt30-test`, read-only data, like `qt3tests`).

## Starting point

- XPath 2.0 / F&O is essentially complete: 15 164 of the 15 169 in-scope QT3 tests pass. A subagent is closing the last 5 (full case mapping, one literal) plus a few skipped-but-feasible items.
- Nothing XSLT exists yet: `src/` contains only `Xslt.XPath`.
- Gaps in `Xslt.XPath` that XSLT needs (verified by grep on the source, not assumed): **XPath 1.0 compatibility mode** is absent (52 suite tests need it). Everything else XSLT needs (`current()`, `key()`, `document()`, `generate-id()`, ...) is an XSLT-defined function and is plugged in through the existing `StaticContext.WithFunction` seam and `DynamicContext` resolvers.

## Measuring: the XSLT test suite

| Measure | Count |
| --- | --- |
| Active test cases in catalog | 14 601 |
| **Bucket A: XSLT 2.0-applicable, runnable by a plain engine (the target)** | **7 444** |
| Bucket B: XSLT 2.0 but needs schema-awareness, higher-order functions, XML 1.1, streaming, ... (out of scope) | 630 |
| Bucket C: XSLT 3.0 only (the later goal) | 6 525 |

Bucket A is dominated by two heavy sets: `misc/unicode-90` (1 460) and `misc/regex-syntax-xslt20` (987). The runner must support excluding them for fast inner-loop runs.

Assertions in bucket A (leaf counts): `assert` (XPath) 3 809 over 2 760 tests, `assert-xml` 3 323, expected error code 1 107, `serialization-matches` 405, `assert-string-value` 155, `assert-serialization` 67, `assert-message` 38, `assert-serialization-error` 29, `assert-result-document` 14. Containers: `all-of`, `any-of`, `not`.

Per-set counts are in the survey CSV: `C:\Users\mihula\AppData\Local\Temp\claude\73ce0c7d4012bd2e\3d671c73-fb8f-410d-8aa7-486f393da312\scratchpad\xslt20_counts.csv` (copy it into `tools/XsltRunner/` as `applicable-sets.csv` in WP-A1 so it is not lost with the scratchpad).

Exit criterion for "XSLT 2.0 done": at least 98 % of bucket A passes, and every remaining failure is listed in `docs/xslt-support.md` with a reason (implementation-defined, test bug, deliberately unsupported). Bucket B stays skipped with reasons recorded by the runner.

## Architecture decisions (fixed up front so parallel agents do not diverge)

New projects, mirroring the existing layout:

| Path | Role |
| --- | --- |
| `src/Xslt.Transform` | the processor: stylesheet compiler, executable model, runtime, result tree, serializer |
| `tests/Xslt.Transform.Tests` | unit tests (xunit, same conventions as [testing.md](testing.md)) |
| `tools/XsltRunner` | W3C xslt30-test runner (measures only, same rules as `Qt3Runner`: never changes engine behaviour) |

Public API contract (WP-A0 creates the signatures; everything else codes against them):

```csharp
namespace Xslt.Transform;
public sealed class XsltCompiler {
    public XsltCompiler(XsltCompilerOptions? options = null);
    public XsltExecutable Compile(Uri baseUri, Stream stylesheet);   // static errors -> XsltStaticException (XTSE*)
}
public sealed class XsltExecutable {
    public XsltTransformation CreateTransformation();                // cheap, one per run; executable is thread-safe
}
public sealed class XsltTransformation {
    public INode? InitialContextItem { get; set; }
    public QName? InitialMode { get; set; }
    public QName? InitialTemplate { get; set; }
    public IDictionary<QName, ISequence> Parameters { get; }
    public Func<string, INode?>? DocumentResolver { get; set; }      // doc(), document(), source docs
    public Func<Uri, TextReader>? UnparsedTextResolver { get; set; }
    public Action<Uri, XdmResult>? ResultDocumentHandler { get; set; } // xsl:result-document capture
    public Action<string>? MessageHandler { get; set; }              // xsl:message capture
    public XdmResult Transform();                                    // principal result + serialization parameters; dynamic errors -> XsltDynamicException (XTDE*)
}
```

Rules:

1. **One error model**: `XsltStaticException` / `XsltDynamicException` derive from the existing shared `XPathErrorException`, and carry the W3C code (`XTSE0010`, `XTDE0040`, ...). Tests assert codes, not messages.
2. **Compile once, run many**: the stylesheet is compiled to an immutable executable model (instructions as classes with an `Execute(Context, Output)` method; XPath expressions compiled through `XPathExpression.Compile` with a per-stylesheet `StaticContext`). No re-parsing at run time. Thread-safe executable, per-run transformation state.
3. **Result construction is push-based** into an `IResultSink` (start/end element, attribute, text, comment, PI, namespace, atomic item in sequence-constructor context). Two sinks exist from the start: tree builder (`XdmTreeBuilder`, for variables/temporary trees and `xsl:result-document` capture) and serializer. Never build a string and re-parse it.
4. **Sequence constructors return sequences**; the sink is the adapter for node construction (`xsl:sequence` returns items, element constructors write to the sink).
5. **No schema awareness** (bucket B). Schema-related constructs get the correct static error (XTSE1650 and friends) rather than silent acceptance.
6. **Streaming** (`docs/streaming.md`, `StreamingCursor`) is not used in the XSLT 2.0 pass. Revisit with XSLT 3.0.
7. **File ownership**: each work package below lists the directories it owns. A package must not edit files owned by another; shared files (`XsltCompiler.cs` dispatch table, `InstructionRegistry.cs`) are append-only registration lines so merges are trivial.

## Work packages

Model for coding agents: `sonnet` (writing code). Read-only exploration and bulk Eller/MCP chores: `haiku`. Every agent works in its own git worktree on its own branch, writes unit tests with each feature, keeps the build warning-free, runs the XsltRunner on its test sets before reporting, and does **not** commit `baseline.json` (the orchestrator regenerates it after merging, to avoid merge conflicts on one big file).

### Phase A: foundation (two agents in parallel, then merge)

**WP-A0 compiler skeleton and core runtime** (owns `src/Xslt.Transform`, `tests/Xslt.Transform.Tests`). Creates the projects, the API above, stylesheet loading (including `xsl:stylesheet`/`xsl:transform`, simplified stylesheet `xsl:version` on literal result element, `xml:base`, `xsl:include`), stylesheet whitespace stripping, `xsl:strip-space`/`preserve-space` (source), attribute value templates, literal result elements (including `xsl:use-attribute-sets`, namespace handling and `exclude-result-prefixes`), and the first instructions: `xsl:template` (match + name), `xsl:apply-templates` with built-in rules, `xsl:value-of`, `xsl:text`, `xsl:if`, `xsl:choose`, `xsl:for-each`, `xsl:copy-of`, `xsl:copy`, `xsl:element`, `xsl:attribute`, `xsl:comment`, `xsl:processing-instruction`, `xsl:variable`/`xsl:param`, `xsl:sequence`, `xsl:message`. Includes a minimal XML serializer so output is observable, and the pattern compiler for the common step-pattern forms (full pattern semantics are WP-B1).
Exit: compiles and runs the simple sets with at least 90 % passing once the runner exists. The catalog has no per-instruction sets for `xsl:value-of`, `xsl:if`, `xsl:for-each`, `xsl:text` or `xsl:comment`; those instructions are exercised by `attr/select` (153), `insn/choose` (54), `insn/lre` (26), `insn/element` (19), `insn/attribute` (23), `insn/construct-node` (33), `insn/message` (26), `misc/built-in-templates` (4), `decl/variable` (102) and the `expr/*` sets. (Real set names: the first column of `tools/XsltRunner/applicable-sets.csv`, written `group/set`.)

**WP-A1 XsltRunner** (owns `tools/XsltRunner`; can start at once, codes against the API contract with a stub engine). Catalog walk, set-level plus case-level dependency merge, spec and feature filtering exactly as the survey did (bucket A rule, `satisfied="false"` handled), environment handling (`source role="."`, named sources, `collection`, `resource`, `static-param`, `param`, `initial-mode`, `initial-template`, `output`), per-test timeout and crash isolation (like `Qt3Runner`, plus a `skiplist.txt`), `--set`/`--test` globs, `--exclude-heavy` (unicode-90, regex-syntax-xslt20), `results.csv`/`results.json`/`failures-summary.md`, `--update-baseline`/`--check-baseline`. Assertions in this order of value: error code, `assert-xml` (XML comparison per the catalog schema: canonical-ish compare, `ignore-prefixes`, `file=` relative to the test-set directory), `assert-string-value`, XPath `assert` (evaluated by our own XPath engine, with `$result` bound), `serialization-matches` (regex flags `i s x m`), `assert-serialization`, `assert-message`, `assert-serialization-error`, `assert-result-document`, then `all-of`/`any-of`/`not`. Skips unsupported assertion kinds with a recorded reason instead of failing.
Exit: runner reports bucket A (7 444) / B / C counts matching the survey; a stub engine yields 0 passes without crashing.

Merge A0 then A1 into `main`, regenerate baseline, record first numbers in `docs/xslt-status.md` (generated; `docs/xslt-support.md` stays reserved for the final list of supported constructs and documented failures). This is the one serial checkpoint (step 3.2, done).

As built: the engine's public API differs from the contract above in a few places, and the runner adapts (`tools/XsltRunner/EngineBinding.cs`). `Transform()` returns `XdmResult` (result tree, `SerializationParameters`, `Serialize()`); `ResultDocumentHandler` receives an `XdmResult`; `XsltCompilerOptions` carries `StylesheetResolver` and `StaticParameters`. For the runner step the transformation gained `InitialMatchSelection`, `TemplateParameters`, `TunnelParameters` (held at the initial boundary until tunnel parameters exist), `CollectionResolver` and `BaseOutputUri`, and an undeclared initial mode raises XTDE0045.

### Phase B: feature packages (up to 6 agents in parallel, disjoint ownership)

| WP | Scope | Owns (under `src/Xslt.Transform/`) | Target test sets (bucket A) |
| --- | --- | --- | --- |
| B1 | Template rules: full pattern compilation and default priorities, modes (including `#all`, `#default`), import precedence, `xsl:import`, `apply-imports`, `next-match`, `xsl:call-template`, conflict resolution (XTRE0540) | `Patterns/`, `Templates/` | `attr/match` 110, `attr/mode` 33, `decl/import` 39, `insn/apply-templates` 42, `insn/call-template` 35, `decl/template` 6, `insn/next-match` 28, `misc/initial-mode`, `misc/initial-template` (there is no `insn/apply-imports` set with bucket A tests: 0) |
| B2 | Variables and typing: `as`, sequence-type matching with function conversion rules, tunnel parameters, `xsl:with-param`, `xsl:function` (user functions via `StaticContext.WithFunction`), `xsl:sequence`, `xsl:perform-sort`, temporary trees, `xsl:document`, `xsl:namespace` | `Variables/`, `Functions/User/` | `attr/as` 111, `decl/function` 50, `decl/param` 26, `insn/sequence` 88, `type/*` 639, `insn/xsl-document` 25 |
| B3 | Sorting, grouping, keys: `xsl:sort` (collations, `case-order`, `lang`, data-type), `xsl:for-each-group` (all 4 modes), `current-group()`, `current-grouping-key()`, `xsl:key`, `key()` | `Sorting/`, `Grouping/`, `Keys/` | `insn/sort` 74, `insn/for-each-group` 56 (covers `current-group()`/`current-grouping-key()`), `fn/key` 89 (covers `xsl:key`; there is no `decl/key` set), `misc/collations` 42 |
| B4 | Numbering and formatting: `xsl:number` (single/multiple/any, `level`, `count`, `from`, formats and languages), `xsl:decimal-format`, `format-number()`, `format-date`/`format-time`/`format-dateTime` (picture strings, languages and calendars the suite requires) | `Formatting/` | `insn/number` 260, `fn/format-number` 70, `fn/format-date` 37, `fn/format-date-en` 33 |
| B5 | Text and IO functions: `xsl:analyze-string`, `regex-group()`, `unparsed-text()`, `unparsed-text-available()`, `unparsed-entity-uri/public-id`, `document()` (fragment ids, sequence arguments, base URI rules), `doc()`, `generate-id()`, `system-property()`, `element-available()`, `function-available()`, `type-available()`, `current()`, `current-dateTime` stable per run | `Functions/Xslt/`, `Text/` | `insn/analyze-string` 45, `fn/document` 61, `fn/system-property` 16, `fn/function-available` 7, `fn/type-available` 2, `fn/unparsed-entity-uri` 6, `fn/unparsed-text` 6, `fn/current` 1, `fn/base-uri` 48, `fn/resolve-uri` 21, `fn/id` 43, `misc/regex` 49, `misc/regex-classes` 120 (there are no `fn/generate-id` or `fn/element-available` sets: `generate-id()` is spread over `fn/key`, `fn/root` and others) |
| B6 | Output and serialization: `xsl:output` (named and default, merging across imports), `xsl:character-map`, `xsl:result-document` (including `format`, href resolution, XTDE1490/1500), methods xml / xhtml / html (HTML4 rules) / text, encodings and BOM, `indent`, `cdata-section-elements`, `doctype-*`, `omit-xml-declaration`, `standalone`, `disable-output-escaping`, `normalization-form`, `undeclare-prefixes`, serialization errors (SERE*) | `Serialization/` | `decl/output` 141, `insn/result-document` 80, `decl/character-map` 29, `attr/disable-output-escaping` 9, `insn/copy` 75 (serialization-sensitive parts), all `serialization-matches`/`assert-serialization` tests |

Cross-cutting packages (also Phase B, different owners, small):

| WP | Scope | Owns |
| --- | --- | --- |
| B7 | **XPath 1.0 compatibility mode** inside `Xslt.XPath` (needed for `version="1.0"` stylesheets/XSLT forwards- and backwards-compatible processing: first-item conversions, number/boolean comparison rules, string() on sequences, XTDE/XTSE behaviour for `version` > 2.0 "forwards-compatible mode"): a `StaticContext` flag, evaluator changes behind it, QT3 `XP10` compatibility tests as the gate (add a QT3 applicability switch) | `src/Xslt.XPath/**` (the only package allowed to touch it) |
| B8 | Static analysis and the error catalogue: all `XTSE*` static errors (`misc/error` has 396 applicable tests), duplicate/conflicting declarations, `xsl:param` ordering, reserved namespaces, `use-when` (static evaluation, XPath 2.0 subset), `xsl:version`/`[xsl:]default-collation`/`xpath-default-namespace`/`exclude-result-prefixes` inheritance, attribute-set cycles, namespace-alias | `Static/` |

Conflict policy: B7 is the only package that edits `Xslt.XPath`. If another package needs an XPath change it files a request (a short note in its report) and B7 or the orchestrator applies it. B1 to B6 and B8 touch only their own directory plus append-only registrations.

### Phase C: conformance drive (iterative, orchestrator-led)

1. Merge all Phase B branches, run the full bucket A (with and without the heavy sets), regenerate the baseline.
2. Bucket the failures by (expected assertion, actual outcome, instruction), exactly as `failures-summary.md` does for QT3.
3. One agent per failure bucket cluster (fix by class, not by test), small branches, rebase onto `main` daily. Repeat until the exit criterion.
4. `misc/unicode-90` and `misc/regex-syntax-xslt20` (2 447 tests) get their own cluster: name characters, case/number Unicode data, the regex translator. They may expose `Xslt.XPath` issues, which go through B7-style ownership (one agent at a time in `Xslt.XPath`).
5. Write `docs/xslt-support.md`: supported instructions and functions, implementation-defined choices, documented failures. Update README, `roadmap.md`, `testing.md`.

**Status 2026-11-11 (step 3.4 closed):** 5 904 of 7 444 pass (arbitrary-precision decimal and integer done), 59 fail, all documented in `xslt-support.md`; `misc/unicode-90` 1 287 of 1 460 pass, 173 documented suite defects; `regex-syntax-xslt20` 985 of 987. Security defaults done (`security.md`), 2.0/3.0 processor mode done. Remaining 2.0 work, not-runnable group (about 27 tests): arbitrary-precision decimals, `disable-output-escaping`, `backwards_compatibility`, date year ranges. Then release hardening (public API review, NuGet, license decision). XSLT 3.x follows [xpath31-plan.md](xpath31-plan.md) (X0 version mode first) and [xslt3-plan.md](xslt3-plan.md).

### Phase D: hardening (parallel with the end of C)

- Security-conscious defaults: external entity/DTD handling, document resolvers, `unparsed-text` and `result-document` path policy.
- Performance: BenchmarkDotNet over realistic stylesheets, pattern-match indexing by node name, key indexes, avoiding sequence copies; keep allocation tests for the hot paths.
- Public API review, NuGet packaging (license still undecided).

## Order of execution and parallelism

```
A0 ─┐
    ├─ merge + baseline ─┬─ B1 ─┐
A1 ─┘                    ├─ B2  │
                         ├─ B3  ├─ merge + baseline ─ C (clusters) ─ D
                         ├─ B4  │
                         ├─ B5  │
                         ├─ B6  │
                         ├─ B7 ─┤   (independent of A: may start right now)
                         └─ B8 ─┘
```

B7 does not depend on A: it can start now in its own worktree, but it conflicts with the running XPath-residuals agent (same project), so start it after that agent reports.

## Risks and open questions

- **Merge pressure on shared registries**: mitigated by append-only registration files; if it still hurts, split dispatch per instruction family.
- **Assertion evaluation by our own engine**: `assert` and `assert-xml` run on the engine under test, so an XPath bug can hide or fake a verdict (same caveat as QT3). The runner does error codes, string values and XML comparison itself.
- **Pattern matching and sorting need documented implementation-defined choices** (collation default, `lang`, calendars). Record each choice in `xslt-support.md` as it is made.
- **HTML serialization** (HTML4 output method) is a notable chunk of B6; HTML5 is bucket B/C.
- **Bucket B** (630 tests: schema-aware, higher-order functions in a 2.0 context, XML 1.1) is deliberately skipped; decide later whether any of it is worth pursuing.

## XSLT 3.0 (after bucket A is green)

XSLT 3.0 requires XPath 3.1, which is itself the first big step; QT3 already gives a ready gate (about 3 981 `XP30+` and 2 372 `XP31+` tests are currently skipped by the runner).

1. **XPath 3.0/3.1 in `Xslt.XPath`**: inline/named/higher-order functions and partial application, `let`, `=>`, `!`, `||`, string templates are 4.0 (skip), maps and arrays, JSON functions, `fn:format-integer`, `fn:parse-xml`, `fn:serialize`, `fn:sort`, `fn:for-each`/`filter`/`fold-*`, `fn:apply`, `try/catch` is XQuery (skip), namespace axis, `fn:random-number-generator`, updated casting and error codes. Gate: QT3 `XP30+` then `XP31+` sets.
2. **XSLT 3.0 non-streaming core** (bucket C minus `strm/*`, about 4 000 tests): `xsl:iterate`, `xsl:try`/`xsl:catch`, `xsl:map`/`xsl:map-entry`, `xsl:array`, `xsl:evaluate`, packages (`xsl:package`, `xsl:use-package`, visibility), `xsl:mode` (`on-no-match`, `on-multiple-match`, `use-accumulators`, `typed`), `xsl:accumulator`, `xsl:merge`, `xsl:where-populated`/`xsl:on-empty`/`xsl:on-non-empty`, `xsl:source-document`, `xsl:assert`, `xsl:context-item`, `xsl:global-context-item`, text value templates, shadow attributes, `xsl:fork`, `xsl:next-iteration`, `xsl:break`, `xsl:stream` fallback, JSON/`xml-to-json`, `xsl:import-schema` stays out of scope.
3. **Streaming** (`strm/*`, 2 542 tests): static streamability analysis (implemented as an optional pass, off by default, see [phase6-plan.md](phase6-plan.md)) and execution through `StreamingCursor` (open); the biggest single design item.

Each step gets its own plan document and work-package table in the same style as this one.

**Status 2026-11-12:** A20 baseline 5 904 pass (59 failures, all documented in `xslt-support.md`). The 3.0 work (S9a, S9b) is tracked in [xslt3-plan.md](xslt3-plan.md).
