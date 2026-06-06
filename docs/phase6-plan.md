# Phase 6 plan: streaming

Starting point (main e7b1494, 2026-11-12): streaming tests (`strm/*`, bucket G, 2 518 tests) already run **in memory** with the fallback (xsl:stream / xsl:source-document materialise, xsl:fork runs in order). Bucket H (135 tests) expects a streamability error (XTSE3430 and friends) and is classified but **not run**, because the engine has no streamability analysis. `system-property('xsl:supports-streaming')` is `no`.

Two independent goals, in this order:

1. **P6a, static streamability analysis (conformance gain).** Posture and sweep rules per XSLT 3.0 chapter 19. Detects the errors bucket H expects (XTSE3430, XTSE3440, XTSE3450, XTSE3460, XTSE3470, XTSE3480, XTSE3410, XTSE3420, ...). Only when the analysis rejects exactly what the spec rejects, can the engine also claim streaming (`supports-streaming = yes`), which in turn lets the `streaming`-dependent tests move out of the skip list. Risk: false rejections would turn today's G passes into failures, so the analysis runs behind an option and bucket G is the regression gate.
2. **P6b, streaming execution (memory benefit, no test gain).** Run streamable templates/`xsl:source-document streamable="yes"`/`xsl:stream`/streamable accumulators through `StreamingCursor` instead of materialising, with bounded `Materialize()` fallback. Gate: the same bucket G results, plus measured peak memory on a large input (feeds Phase 7).

## Packages

| Id | Content | Owner / mode | Depends on | Gate |
| --- | --- | --- | --- | --- |
| **P6.0** | Survey (read-only): classify the 135 bucket H tests by error code and rule (posture, sweep, grounded/motionless, mode/template/function categories); list the G tests that currently fail and why; check how `xsl:mode streamable`, `xsl:accumulator streamable`, `xsl:function streamability`, `xsl:source-document`, `xsl:stream` are represented in the compiled model; write findings to `docs/phase6-survey.md` | haiku | none | document only |
| **P6.1** | Design: posture/sweep data model and where it hangs in the compiler (static pass after expression compilation, before execution); expression walker over XPath 3.1 AST for postures of every node kind and the function-streamability table (`sf-*` sets); design note in `docs/streaming-analysis.md`, with an option `XsltCompilerOptions.StreamabilityAnalysis` (off by default) | sonnet (design), reviewed by me | P6.0 | design reviewed |
| **P6.2** | Implement the analysis for templates in streamable modes (the bulk of bucket H and `strm/*`); report the error codes; runner enables the option for H tests only | sonnet, own worktree | P6.1 | H pass rate; G no regression; 2.0/3.0 gates and QT3 unchanged |
| **P6.3** | Remaining constructs: `xsl:source-document`/`xsl:stream` bodies, `xsl:fork`, `xsl:iterate`, `xsl:merge`, streamable accumulators, streamable functions; accumulate false-rejection fixes against G | sonnet, own worktree | P6.2 | same |
| **P6.4** | Decide the claim: if H and G both pass, flip `supports-streaming` and the `sweep_and_posture` dependency in `SupportTable`; enable the analysis by default for Xslt30 | me | P6.3 | baseline update |
| **P6.5** | Execution through `StreamingCursor` for the simplest streamable shapes (motionless/consuming templates over a source-document), fallback elsewhere; memory measurement | sonnet, own worktree | P6.4 | G unchanged, memory bounded |
| **P6.6** | Docs, baselines, Slack | me | all | docs updated |

## Rules

- Each implementation package works in its own worktree, merges main into its branch before reporting, and does not touch baselines or docs; only the orchestrator (me) merges and updates baselines.
- Gates on every merge: `dotnet test Xslt.slnx -c Release`; XsltRunner level 20 and 30 with `--check-baseline` (unicode-90 excluded); `Qt3Runner --xpath 20` and `--xpath 31`. No regression allowed.
- The analysis must be conservative in one direction: a doubtful case is **accepted** (fallback runs it in memory), never rejected, unless a test in H or the spec text demands rejection.
- P6.2 and P6.3 may be split further after the survey if the H error codes cluster into independent groups (then two agents in parallel on different rule families, with the shared posture model landing first).

## Adjustments after the P6.0 survey (docs/phase6-survey.md)

- All 135 bucket H tests expect XTSE3430, so P6a's direct test gain is at most 135 (about 1 %). The posture/sweep model is still needed to claim streaming; the 919 `sandp/*` cases (`sweep_and_posture`, commented out in the W3C `catalog.xml`) are the real conformance test of the analysis and would be enabled in P6.4.
- Of the 53 bucket G failures, 24 are `XTSE1650` (`xsl:import-schema` in the stylesheet, no schema dependency declared in the test set): a runner classification fix (move to B), not an engine problem. 22 are result mismatches, 6 error-code mismatches, 1 missing error.
- `xsl:stream` has no instruction registration at all (no suite test uses it); mode/accumulator `Streamable` is stored but never read; function `streamability` is not stored.
- No expression AST walker exists; a posture walker needs its own switch over `src/Xslt.XPath/Ast/Expr.cs`.
- New package **P6.0b** (parallel to P6.1): fix the cheap G failures (classification of the 24 XTSE1650 tests, diagnose and fix the 22+6+1 others where the cause is a plain engine bug, register `xsl:stream` with the fallback).

## Status 2026-11-12 (P6.0 to P6.3 done and merged)

| Package | Status |
| --- | --- |
| P6.0 (survey) and P6.0b (cheap G fixes, `xsl:stream` registration) | done; `xsl:stream` is registered with the in-memory fallback |
| P6.1 (design) | done, see [streaming-analysis.md](streaming-analysis.md); option `XsltCompilerOptions.StreamabilityAnalysis`, off by default |
| P6.2 (templates in streamable modes) | done |
| P6.3 (remaining constructs) | done |
| P6.4 (claim `supports-streaming`, analysis on by default) | **not done, deliberately**: the analysis stays optional and off by default, `supports-streaming` stays `no`; to be revisited after the `sandp/*` measurement (919 cases, pending) |
| P6.5 (execution through `StreamingCursor`) | open |
| P6.6 (docs, baselines) | this update |

Results:

- Bucket H: 130 of 131 pass; `si-fork-953` is open (recorded as an expected failure in the runner).
- Bucket G false rejections with `--streamability-all`: only `streaming-fallback-001` to `004`, which are non-streamable by design.
- `fn:error()` implicit operand is deliberately not applied.
- Level 30 baseline (`tools/XsltRunner/baseline-30.json`, `misc/unicode-90` excluded): 10 876 pass, 80 fail, 1 expected failure, 3 644 skipped; level 20: 5 904 pass, 59 fail; QT3 `--xpath 31`: 22 049 pass, 1 fail; `--xpath 20`: 15 212 pass, 0 fail.

The "Starting point" figures at the top of this document (main e7b1494) are the state before Phase 6.
