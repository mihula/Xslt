# Phase 6: the W3C sweep-and-posture (sandp) tests (P6.4b)

Measurement of the streamability analysis against the 25 test sets (919 test cases) of `tests/sandp/*` in the W3C XSLT 3.0 suite (feature `sweep_and_posture`, commented out in `catalog.xml`). The suite checkout is not edited.

## What the tests are

They are **not** stylesheet tests and none expects XTSE3430. Each test case gives a context posture (always `striding`), one to about 200 XPath expressions (`<posture-and-sweep context-posture="striding"><xpath part="n">`) and asserts one `result-posture` / `result-sweep` pair that every expression must have (`<assert-posture-and-sweep>`). The assertion values: grounded/motionless 261, climbing/motionless 187, roaming/free-ranging 160, grounded/consuming 129, crawling/consuming 66, climbing/consuming 58, striding/consuming 44, striding/motionless 14 (test names `xp-<context posture>-<result posture>-<result sweep>`). The tests do not state the context item type; the runner uses `node()` (the type the tests plainly assume: `self::attribute()/ancestor::x` is expected to be non-empty).

## How to run

`XsltRunner --xslt 30 --include-sandp [--set "sandp/*"]` (level 30 only; off by default, default runs are unchanged). `tools/XsltRunner/Sandp.cs` scans `tests/sandp` for the sets, runs each expression through `PostureProbe.Assess` (public wrapper of `PostureSweepAnalyzer`, `src/Xslt.Transform/Streaming/Analysis/PostureProbe.cs`) and reports bucket **S**: a test passes when all its expressions give the asserted pair; a failure is `ExpectedFail` ("expected-fail until P6 (sandp)"), so it is never a failure or a baseline regression. Full per-expression mismatches are in `results.json` (`detail`).

## Totals

Before the fix of this package: 705 / 919 with an `element()` context type, 760 with `node()`. Final: **797 pass, 122 fail (expected-fail)**.

| Test set group | Pass |
| --- | --- |
| grounded-motionless A to H | 261 / 261 |
| grounded-consuming A to C | 128 / 129 |
| roaming-free-ranging A, B, C | 139 / 160 |
| crawling-consuming A to C | 66 / 66 |
| striding-consuming A, B; striding-motionless A | 58 / 58 |
| climbing-consuming A, B | 23 / 58 (A 0/35, B 23/23) |
| climbing-motionless A, B, C | 122 / 187 (A 85/85, B 37/70, C 0/32) |

## Failure classes

- **(a) Missed rejections** (expected roaming/free-ranging, we accept): **21 tests**, all `roaming-free-rangingC001..025` (`parent::foo/descendant-or-self::document-node()`, `ancestor::*/descendant-or-self::document-node()`). The test treats the step as reaching a document node; the spec (19.1.1 table: K(descendant-or-self, element) is element, text, comment, PI; intersected with `document-node()` is empty; axis step rule 3) says the step statically selects nothing, so the result is grounded/motionless. This is the analysis following the normative text.
- **(b) False rejections** (expected a streamable pair, we return roaming/free-ranging): **0 tests**. One cluster existed before this package, see Fixed.
- **(c) Other** (both sides streamable but different): **101 tests**, all involving the attribute or namespace axis:
  - `climbing-consumingA` (35), `climbing-motionlessB` (33), `climbing-motionlessC` (32): the tests expect **climbing** for a step on the attribute axis (`foo/@x`, `foo/attribute::*`). The final text of 19.8.8.9 (axis table) says attribute and namespace from striding, climbing or crawling context give **striding**, motionless (the text of the example, `current-group()/@value`, says "climbing" in its prose, but the normative table says striding). 2 319 of the 2 730 mismatching expressions are this single disagreement.
  - the remaining ones expect climbing where the step is statically empty by the same spec rule (`foo/ancestor-or-self::comment()` is grounded/consuming, the tests say climbing/consuming), and `grounded-consumingC047` (`descendant-or-self::node()/document-node()`).
  These suites are 2014 drafts that predate the final table; the analysis follows the REC. We did not change it to match them (a posture of climbing for attributes would also be unsound for the stylesheet rules, which are tested by bucket G/H).

## Fixed (root-cause notes)

**Namespace axis with a namespaced name test** (was 208 + 112 + 136 mismatching expressions, tests `grounded-motionlessA022..025` and `grounded-consumingC006..`): the expanded name of a namespace node is its prefix in **no namespace**, so `namespace::ex:foo`, `namespace::Q{uri}*` and `namespace::ex:*` can never select anything. The analysis typed them as namespace nodes (striding), so `namespace::ex:foo/following::foo` was roaming (a false rejection) and `child::ex:foo/namespace::ex:foo` striding. `AxisPostures.TestKinds` and `StaticTypes.TestKinds` now give the empty type (grounded, motionless by axis step rule 3). The change only makes the analysis accept more; unqualified names, `*` and `*:local` on the namespace axis are unchanged. Unit tests: `StreamabilityPathTests.NamespaceAxis_*`. The probe now uses a `node()` context type (+55 passes), the namespace fix gave +37: 705 to 797.

Rejected idea: treating `following-sibling`/`preceding-sibling` from an attribute or namespace node as empty (true in XDM, but the spec's K table says otherwise and no test depends on it alone).

## Gates

Normal suite (after merging main): level 20 5,904 passes, 0 regressions; level 30 10,876 baseline passes, 0 regressions; `--streamability-all` newly rejects only `streaming-fallback-001..006` (see below).

## P6.4c: re-check of the attribute/namespace axis row (no change)

The axis table was re-read in the REC (https://www.w3.org/TR/xslt-30/#streamability-of-axis-steps) and in the editor's draft at `w3.org/XML/Group/qtspecs/.../xslt-30/html/Overview.html` (same text): rows "Climbing: attribute, namespace -> Striding, Motionless", "Striding: self, attribute, namespace -> Striding, Motionless", "Crawling: attribute, namespace -> Striding, Motionless". Rule 3 (statically empty selection is grounded/motionless) also covers `parent::foo/descendant-or-self::document-node()` (roaming-free-rangingC). Both normative texts agree with `AxisPostures`, so the 101 + 21 test disagreements are test-suite expectations that predate the final text; nothing was changed. The sandp count stays 797 / 919.

The only allowed set of newly rejected tests under `--streamability-all` is `streaming-fallback-001..006` (non-streamable by design: non-motionless patterns, crawling child axis, merge-source rules).
