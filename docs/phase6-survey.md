# Phase 6 survey (P6.0)

Read-only survey, main e7b1494 (2026-11-12). Sources: `xslt-results-30/results.csv`, `failures-summary.md`, `tools/XsltRunner/applicable-sets.csv`, `tools/XsltRunner/Applicability.cs`, `src/Xslt.Transform`, and the W3C suite at `C:\Projects\_github\xslt30-test` (`catalog.xml` plus the test-set files). Counts come from parsing the test-set XML for every row of `results.csv` with a `G-analysis` detail or a fail status.

## 1. Bucket H (135 tests, all skipped, not run)

Every one of the 135 tests expects **XTSE3430** (`<error code="XTSE3430"/>`). No H test expects XTSE3440, XTSE3450, XTSE3460 or XTSE3470. Those codes occur in the suite only in non-streaming sets (`attr/static`, `attr/use-when`, `decl/override`, `insn/merge`, `misc/error`), all of which pass today.

| Expected code | Count | Test sets (count) | Examples |
| --- | --: | --- | --- |
| XTSE3430 | 135 | 47 sets, listed by family below | `accumulator-009s`, `accumulator-019s`, `error-3430a` |

Because the code does not separate the cases, the rule family is taken from the test-set description (the suite does not record a spec rule number per test). Feature dependency: 132 tests need `streaming` only; `sf-filter-001` also needs `higher_order_functions`, `streamable-141` `backwards_compatibility`, `sx-square-array-201` `XPath_3.1`.

| Rule family (set prefix) | Count | Test sets | Examples |
| --- | --: | --- | --- |
| Streaming instructions (`si-*`) | 38 | LRE 3, assert 1, copy 3, element 3, for-each 4, for-each-group 6, fork 10, iterate 4, map 3, value-of 1 | `si-LRE/si-lre-901`, `si-LRE/si-lre-902`, `si-LRE/si-lre-903` |
| Streamable stylesheet functions, categories (`su-*`) | 26 | absorbing 8, ascent 4, filter 4, inspection 4, shallow-descent 6 | `su-absorbing/su-absorbing-205`, `su-absorbing/su-absorbing-901`, `su-absorbing/su-absorbing-903` |
| Posture/sweep of expressions (`sx-*`) | 24 | CommaExpr 1, FunctionCall 2, GeneralComp (eq, ne, lt, le, gt, ge) 2 each, InstanceofExpr 1, MapExpr 2, SquareArrayConstructor 1, TreatExpr 3, UnionExpr 2 | `sx-CommaExpr/sx-comma-201`, `sx-FunctionCall/sx-fcall-026`, `sx-FunctionCall/sx-fcall-027` |
| Streaming functions, function posture (`sf-*`) | 21 | avg 2, boolean 1, count 1, current 5, empty 1, exists 1, filter 1, innermost 1, max 2, min 2, not 1, reverse 1, sum 2 | `sf-avg/sf-avg-901`, `sf-avg/sf-avg-902`, `sf-boolean/sf-boolean-901` |
| Mode/template constraints (streamable mode, apply-templates) | 14 | `streamable` 13, `mode` 1 | `mode/mode-1903`, `streamable/streamable-060`, `streamable/streamable-061` |
| Streamable accumulators | 7 | `accumulator` 7 | `accumulator/accumulator-009s`, `accumulator-019s`, `accumulator-029s` |
| xsl:merge / xsl:source-document | 3 | `merge` 2, `source-document` 1 | `merge/merge-094`, `merge/merge-095`, `source-document/stream-204` |
| Error set | 2 | `error` 2 | `error/error-3420a`, `error/error-3430a` |

Group split: 109 in `strm/*`, 14 in `attr/streamable`, 7 in `decl/accumulator`, 3 in `insn`, 2 in `misc/error`. The rule families sum to 135.

## 2. Bucket G tests that fail today (53 fail, 0 timeout)

G is 2 518 tests run in memory. 53 fail (`results.csv`, status `fail`). No G test times out; `regex-classes-004` (timeout) is bucket F. By group: `strm` 39, `insn` 12, `decl` 1, `fn` 1.

| Failure category | Count | Sets (count) | Examples |
| --- | --: | --- | --- |
| `XTSE1650` (xsl:import-schema not supported) | 24 | si-fork 9, si-map 9, source-document 6 | `si-fork/si-fork-001`, `si-map/si-map-001`, `source-document/stream-107` |
| Result differs, no error (assert or assert-xml false) | 22 | sf-snapshot 9, si-fork 1, sf-unparsed-entity-uri 2, su-absorbing 2, merge 1, si-copy-of 1, si-for-each 1, si-on-non-empty 1, sf-reverse 1, sx-UnionExpr 1, source-document 1, system-property 1 | `sf-snapshot/sf-snapshot-0201`, `si-copy-of/si-copy-of-801`, `system-property/system-property-012` |
| Error code differs from expected | 6 | merge 3 (`merge-097s`, `merge-097sf`: FODC0002 vs assert; `merge-077`: XTDE2220 vs XTDE3490), evaluate 1 (`evaluate-046`: XTDE3400), si-fork 1 (`si-fork-814`: XQDY0137 vs XTDE3365), sx-MapExpr 1 (`sx-MapExpr-007`: XQDY0137 vs XTDE3365) | |
| Expected error, got a value | 1 | accumulator 1 | `accumulator/accumulator-061` (XTDE3350) |

Notes:
- The 24 `XTSE1650` cases are not streaming failures. The stylesheets `si-fork-A.xsl`, `si-fork-901.xsl`, `si-fork-902.xsl`, `si-map-A.xsl` and the `source-document` stylesheets contain `<xsl:import-schema schema-location="../docs/loans.xsd"/>`. The test-level dependencies list only `streaming`, so the classifier does not see a schema requirement and puts them in G. Two of them (`si-map-007`, `si-map-009`) expect XTDE3365 and XTTE3375 respectively.
- The 22 result mismatches have no recorded cause beyond the failing assertion; the survey does not diagnose them.

## 3. Other buckets and skips that depend on the streaming features

Dependency counts are per test (sets and test cases), from the suite XML cross-checked with `results.csv`.

| Feature (satisfied) | Tests | Current state | Effect of claiming `supports-streaming = yes` |
| --- | --: | --- | --- |
| `streaming` (true) + `schema_aware` | 247 (strm 160, attr 75, insn 12) | B (skip) | None: `schema_aware` stays excluded, so they remain B. |
| `streaming` (true), no other exclusion | the rest of G (passing and the 53 failing) | run in memory (G) | Unchanged, they still run. |
| `streaming` (true), H | 135 | skip (G-analysis) | Still skipped until the analysis (P6.2/P6.3) exists. |
| `streaming` (false) | 1: `system-property-013` (asserts `'no'`) | passes today | Would be skipped (absent required). |
| `streaming-fallback` | 7 (`misc/streaming-fallback` 6, plus one in `merge`/`insn`) | run in memory (G) | Needs a decision with the claim; not changed by it alone. |
| `sweep_and_posture` | 0 active tests | none run | 26 set-level entries in 25 test-set files (919 test cases, `tests/sandp/*`), all commented out in `catalog.xml` (lines 165 to 190). Enabling them would need the catalog uncommented; they were not checked for streaming features at test-case level. |

Concrete flips on a claim: `system-property-012` (`streaming` true, asserts `'yes'`) currently fails and would pass. `system-property-013` (`streaming` false, asserts `'no'`) currently passes and would become a skip. Both use `xsl:supports-streaming`. `SupportTable.UnsupportedEntries` (`tools/XsltRunner/Applicability.cs`, `sweep_and_posture` entry) is therefore not exercised by any active test today.

## 4. Where the streamability attributes live (src/Xslt.Transform)

| Attribute | Declared / accepted | Parsed and stored | Used |
| --- | --- | --- | --- |
| `xsl:mode streamable` | `Static/XsltSchema.S2.cs:10`, `Static/Validator.S2.cs:24` | `Modes/ModeDeclarations.cs:34` (known key), `:89` (`Streamable = ...`), `Modes/ModeTable.cs:22` (property) | Not read anywhere (the property is written, never consumed). |
| `xsl:accumulator streamable` | `Static/XsltSchema.S5a.cs:10` | `Accumulators/AccumulatorDefinition.cs:44` (`YesNo`), `:31` (property), `:62` (constructed) | Not read anywhere. |
| `xsl:function streamability` | `Static/XsltSchema.S1.cs:21` (`^streamability`) | Not stored (no model property). | Only the static check `Static/Validator.S9a.cs:16-19` (XTSE3155). |
| `xsl:source-document streamable` | `Static/XsltSchema.S5b.cs:18`; `Static/Validator.S5b.cs:98` (case) | Not stored. | `SourceDocument/SourceDocumentInstruction.cs:13-15` says it is accepted and ignored (non-streaming). |
| `xsl:merge-source streamable` | `Static/XsltSchema.S5b.cs:12` | Not stored. | Not used. |
| `xsl:attribute-set streamable` | `Static/XsltSchema.S7.cs:14` | Not stored. | `Static/Validator.S9a.cs:22-32` (XTSE0730 only). |
| `xsl:stream` | No registration: no `Instruction("stream", ...)` in `Compilation/InstructionRegistry*.cs` and no row in `Static/XsltSchema*.cs`. | n/a | No stylesheet in the suite uses `<xsl:stream>` (grep of `<xsl:stream[ >/]` in `tests/` gives 0). The plan's statement that it is parsed is not borne out by the source. |
| `xsl:fork` | `Static/XsltSchema.S3.cs:19`, `Static/Validator.S3.cs:39` | `Compilation/InstructionRegistry.S3.cs:19` (`Populated.ForkInstruction.Compile`) | Runs its branches in order. |
| `system-property('xsl:supports-streaming')` | n/a | `Functions/Xslt/SystemFunctions.cs:45`, `:68` (returns `"no"`) | Constant. |

## 5. Expression AST walkers (file names only)

- No generic visitor, walker or `Accept` exists over the XPath AST. `src/Xslt.XPath/Ast/Expr.cs` defines the node records (`Expr` and its subclasses, plus `Path`, `Step`, `NodeTest`, `SequenceType`). A posture walker would need its own switch over these records.
- Existing recursive switches to model on: the private `Checker` class in `src/Xslt.XPath/Evaluation/XPathExpression.cs` (static checks with variable scope), and the evaluation switch in `src/Xslt.XPath/Evaluation/XPathEvaluator.cs`.
- Pattern analysis: `src/Xslt.Transform/Patterns/Pattern.cs` and `Pattern.S2.cs`.
- `src/Xslt.XPath/Xdm/Streaming/StreamSelect.cs` is a streaming location-path NFA. It is not an AST walker over expressions.
- There is no instruction-tree walker in `src/Xslt.Transform` for the streamability rules.
