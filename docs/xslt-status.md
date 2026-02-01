# XSLT conformance status

Generated 2026-11-10 by `tools/qt3-status.py --suite xslt` from `xslt-results/results.csv` (`tools/XsltRunner`). Regenerate after every conformance change (commands at the top of the script and in [testing.md](testing.md)). Do not edit by hand.

Every test falls into exactly one class:

| Class | Meaning |
| --- | --- |
| **passing** | the engine ran it and the verdict matched |
| **failing** | the engine ran it and the verdict did not match: a real defect (or a feature that is not implemented yet) |
| **not runnable** | in scope (bucket A) but skipped: an unsupported dependency, an environment or assertion kind the runner cannot handle, a quarantined test (`skiplist.txt`) or a heavy test set excluded from the run |
| **out of scope** | not part of XSLT 2.0 for a plain processor: bucket B (needs schema awareness, streaming, higher-order functions, XML 1.1, ...), bucket C (XSLT 3.0 only), D (XSLT 1.0 only) or E (contradictory dependencies) |

## Summary

| Class | Tests | Share of all |
| --- | --: | --: |
| passing | 3539 | 24.2 % |
| failing | 2414 | 16.5 % |
| not runnable | 1491 | 10.2 % |
| out of scope | 7157 | 49.0 % |
| **all** | **14601** | |

XSLT 2.0 (bucket A) scope (passing + failing + not runnable) is **7444** tests. Of those, **3539** pass (47.5 %), **2414** fail, **1491** are not runnable. Of the tests the engine can actually run, 59.4 % pass.

## By area

Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| misc | 1233 | 562 | 1469 | 1389 | 4653 |
| strm | 0 | 0 | 0 | 2542 | 2542 |
| insn | 316 | 678 | 0 | 711 | 1705 |
| attr | 336 | 297 | 13 | 871 | 1517 |
| decl | 202 | 300 | 1 | 855 | 1358 |
| fn | 394 | 416 | 7 | 427 | 1244 |
| type | 555 | 83 | 1 | 217 | 856 |
| expr | 503 | 78 | 0 | 145 | 726 |

## Failing tests (run, but wrong result)

2414 tests fail. The full list with details is in `results.csv`; the tables below group them by cause.

### Failure buckets by expected versus actual outcome

`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), `error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.

| # | Tests | Expected | Actual | Examples |
| --: | --: | --- | --- | --- |
| 1 | 760 | assert-xml | not-implemented | `accessor/accessor-006`, `accessor/accessor-020`, `analyze-string/analyze-string-002` |
| 2 | 217 | error | not-implemented | `analyze-string/analyze-string-001`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-042` |
| 3 | 200 | assert-xml | error:XPST0017 | `accessor/accessor-036`, `analyze-string/analyze-string-080`, `as/as-0136` |
| 4 | 169 | assert-xml | value | `accessor/accessor-024`, `accessor/accessor-028`, `apply-templates/conflict-resolution-1101` |
| 5 | 163 | assert | not-implemented | `analyze-string/analyze-string-096`, `as/as-0113`, `as/as-0122` |
| 6 | 115 | all-of | not-implemented | `analyze-string/analyze-string-007`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-064` |
| 7 | 73 | assert | value | `as/as-0105`, `as/as-0111`, `as/as-0111b` |
| 8 | 68 | assert-string-value | not-implemented | `number/number-0820`, `number/number-5002`, `number/number-5004` |
| 9 | 63 | any-of | not-implemented | `character-map/character-map-025`, `error/error-0290a`, `error/error-0520c` |
| 10 | 56 | assert | error:XPST0017 | `axes/axes-057`, `axes/axes-058`, `catalog/catalog-002` |
| 11 | 56 | serialization-matches | value | `attribute/attribute-0301`, `attribute/attribute-0701`, `backwards/backwards-018` |
| 12 | 39 | error:FORX0002 | value | `regex-syntax-xslt20/regex-syntax-xslt20-0754`, `regex-syntax-xslt20/regex-syntax-xslt20-0766`, `regex-syntax-xslt20/regex-syntax-xslt20-0845` |
| 13 | 37 | assert-xml | error:XPTY0004 | `backwards/backwards-020`, `backwards/backwards-021`, `backwards/backwards-022` |
| 14 | 29 | serialization-matches | not-implemented | `backwards/backwards-019b`, `character-map/character-map-007`, `character-map/character-map-011` |
| 15 | 28 | assert-serialization | not-implemented | `bug/bug-2201`, `output/output-0174`, `output/output-0175` |
| 16 | 23 | assert-serialization-error | value | `output/output-0182`, `output/output-0183`, `output/output-0184` |
| 17 | 21 | assert | error:FORX0002 | `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102` |
| 18 | 19 | assert-xml | error:XTDE0420 | `as/as-0139`, `as/as-1214`, `as/as-1402` |
| 19 | 19 | assert-xml | error:XTSE0010 | `choose/choose-0604`, `copy/copy-1201`, `copy/copy-1202` |
| 20 | 17 | assert-serialization | value | `bug/bug-0701`, `bug/bug-3801`, `disable-output-escaping/doe-0401` |
| 21 | 14 | error:XTDE1350 | error:XPST0017 | `format-date/format-date-020`, `format-date/format-date-021`, `format-date/format-date-022` |
| 22 | 12 | assert-xml | error:XTSE0165 | `import/import-0203`, `include/include-0102`, `include/include-0103` |
| 23 | 12 | error:XTTE0570 | value | `error/error-0570c`, `error/error-0570d`, `sequence/sequence-0128` |
| 24 | 11 | assert-xml | error:FOCH0002 | `collations/collations-0110`, `collations/collations-0111`, `collations/collations-0112` |
| 25 | 11 | error:XTSE0090 | value | `as/as-1601`, `copy/copy-0105`, `error/error-0090a` |
| 26 | 8 | error:XTRE0540 | value | `apply-templates/conflict-resolution-0102b`, `apply-templates/conflict-resolution-0104b`, `apply-templates/conflict-resolution-0108b` |
| 27 | 8 | error:XTSE0340 | value | `error/error-0340b`, `error/error-0340c`, `match/match-083` |
| 28 | 7 | assert-xml | error:FORG0001 | `backwards/backwards-030`, `bug/bug-6201`, `expression/expression-4302` |
| 29 | 7 | error:XTSE0010 | value | `error/error-0010t`, `error/error-0090h`, `error/error-0090i` |
| 30 | 6 | error:XTSE1660 | value | `validation/validation-0101`, `validation/validation-0102a`, `validation/validation-0103a` |
| 31 | 5 | error:XTSE0260 | value | `copy/copy-0104`, `error/error-0260a`, `error/error-0260b` |
| 32 | 4 | error:XTTE0505 | value | `as/as-1602`, `choose/choose-0104`, `sequence/sequence-0133` |
| 33 | 3 | assert | error:XTSE0010 | `docbook/docbook-002`, `variable/variable-4802`, `whitespace/whitespace-014` |
| 34 | 3 | error:XPDY0002 | error:XPST0017 | `error/error-XPDY0002a`, `error/error-XPDY0002b`, `error/error-XPDY0002d` |
| 35 | 3 | error:XTDE1260 | error:XPST0017 | `error/error-1260a`, `error/error-1260b`, `error/error-1260c` |
| 36 | 3 | error:XTDE1340 | error:XPST0017 | `format-date/format-date-019`, `format-date/format-date-026`, `format-date/format-date-035` |
| 37 | 3 | error:XTDE1390 | error:XPST0017 | `error/error-1390a`, `error/error-1390b`, `error/error-1390c` |
| 38 | 3 | error:XTDE1400 | error:XPST0017 | `error/error-1400a`, `error/error-1400b`, `error/error-1400c` |
| 39 | 3 | error:XTSE0010 | error:XPST0017 | `error/error-0010ar`, `error/error-0010as`, `error/error-0010at` |
| 40 | 3 | error:XTSE0120 | value | `embedded-stylesheet/embedded-stylesheet-018`, `error/error-0120a`, `error/error-0120b` |

85 smaller buckets (113 tests) are not listed.

### Failure buckets by first unimplemented construct

The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. Each bucket is a work item: implement the construct and the whole bucket moves.

| # | Tests | Cause | Main test sets |
| --: | --: | --- | --- |
| 1 | 273 | XTSE0010 xsl:number not implemented yet | insn/number (248), misc/error (11), misc/backwards (3), type/namespace (3) |
| 2 | 176 | XTSE0010 xsl:analyze-string not implemented yet | misc/regex-classes (120), insn/analyze-string (43), misc/error (4), misc/regex (4) |
| 3 | 173 | XTSE0010 xsl:key not implemented yet | fn/key (79), fn/position (28), misc/error (19), misc/collations (14) |
| 4 | 169 | expected assert-xml, actual value | fn/base-uri (28), insn/sequence (22), misc/backwards (15), attr/match (12) |
| 5 | 134 | XTSE0010 xsl:sort not implemented yet | insn/sort (57), expr/axes (11), misc/error (11), type/namespace (8) |
| 6 | 90 | XTSE0010 xsl:result-document not implemented yet | insn/result-document (66), misc/error (10), decl/output (6), fn/unparsed-text (3) |
| 7 | 80 | XTSE0010 xsl:next-match not implemented yet | attr/use-when (32), insn/next-match (25), insn/apply-templates (6), attr/tunnel (5) |
| 8 | 78 | XTSE0010 xsl:function not implemented yet | decl/function (33), attr/as (10), misc/error (8), insn/sort (5) |
| 9 | 76 | XTSE0010 xsl:for-each-group not implemented yet | insn/for-each-group (44), misc/error (8), attr/xpath-default-namespace (6), misc/collations (5) |
| 10 | 73 | expected assert, actual value | attr/as (26), misc/regex-syntax-xslt20 (25), decl/strip-space (5), attr/match (4) |
| 11 | 66 | XTSE0010 xsl:decimal-format not implemented yet | fn/format-number (46), misc/error (20) |
| 12 | 65 | XTSE0010 Tunnel parameters not implemented yet | attr/tunnel (40), decl/variable (9), attr/as (5), misc/initial-template (5) |
| 13 | 56 | expected serialization-matches, actual value | decl/output (42), fn/normalize-unicode (7), misc/bug (3), insn/attribute (2) |
| 14 | 52 | XTSE0010 xsl:character-map not implemented yet | decl/character-map (27), decl/output (19), misc/error (3), insn/result-document (2) |
| 15 | 49 | XTSE0010 xsl:apply-imports not implemented yet | decl/import (21), decl/include (9), misc/error (7), insn/next-match (3) |
| 16 | 48 | XPST0017 unknown function document#1 | fn/document (24), fn/key (3), attr/select (3), misc/bug (2) |
| 17 | 43 | XPST0017 unknown function format-number#2 | fn/format-number (21), expr/data-manipulation (11), type/string (6), expr/for (1) |
| 18 | 39 | expected error:FORX0002, actual value | misc/regex-syntax-xslt20 (39) |
| 19 | 38 | XTSE0010 xsl:namespace not implemented yet | misc/error (11), insn/result-document (11), type/namespace (9), fn/accessor (2) |
| 20 | 37 | XTSE0010 xsl:document not implemented yet | insn/xsl-document (25), attr/as (6), insn/sequence (2), insn/copy (1) |
| 21 | 37 | expected assert-xml, actual error:XPTY0004 | misc/backwards (11), expr/xpath-compat (10), type/boolean (4), expr/predicate (4) |
| 22 | 34 | XPST0017 unknown function format-date#5 | fn/format-date-en (30), fn/format-date (4) |
| 23 | 30 | XTSE0010 xsl:namespace-alias not implemented yet | decl/namespace-alias (24), misc/bug (3), misc/error (3) |
| 24 | 23 | expected assert-serialization-error, actual value | decl/output (23) |
| 25 | 21 | expected assert, actual error:FORX0002 | misc/regex-syntax-xslt20 (21) |
| 26 | 19 | XPST0017 unknown function generate-id#1 | fn/root (4), expr/axes (3), expr/expression (3), fn/key (3) |
| 27 | 19 | expected assert-xml, actual error:XTDE0420 | attr/match (13), attr/as (3), insn/sequence (2), fn/base-uri (1) |
| 28 | 19 | expected assert-xml, actual error:XTSE0010 | attr/version (8), insn/try (3), misc/whitespace (3), insn/copy (2) |
| 29 | 18 | XPST0017 unknown function system-property#1 | fn/system-property (12), attr/version (4), fn/core-function (1), expr/math (1) |
| 30 | 17 | expected assert-serialization, actual value | decl/output (13), misc/bug (2), attr/disable-output-escaping (1), attr/select (1) |
| 31 | 16 | XPST0017 unknown function document#2 | fn/document (13), fn/resolve-uri (2), misc/bug (1) |
| 32 | 15 | XTSE0010 xsl:perform-sort not implemented yet | insn/sort (8), insn/sequence (2), expr/axes (1), misc/backwards (1) |
| 33 | 14 | expected error:XTDE1350, actual error:XPST0017 | fn/format-date (14) |
| 34 | 12 | expected assert-xml, actual error:XTSE0165 | fn/resolve-uri (6), attr/use-when (3), decl/include (2), decl/import (1) |
| 35 | 12 | expected error:XTTE0570, actual value | insn/sequence (4), decl/variable (4), misc/error (2), type/type (2) |
| 36 | 11 | XTSE0010 xsl:fallback not implemented yet | attr/use-when (6), attr/version (4), misc/xslt-compat (1) |
| 37 | 11 | expected assert-xml, actual error:FOCH0002 | misc/collations (11) |
| 38 | 11 | expected error:XTSE0090, actual value | misc/error (6), decl/param (2), attr/as (1), insn/copy (1) |
| 39 | 8 | expected error:XTRE0540, actual value | insn/apply-templates (5), misc/bug (2), attr/mode (1) |
| 40 | 8 | expected error:XTSE0340, actual value | attr/match (4), misc/error (2), attr/version (2) |

143 smaller buckets (244 tests) are not listed.

### Failing tests grouped by actual error

Up to 12 test names per group; the complete list is in `results.csv`.

- **not-implemented** (1445): `accessor/accessor-006`, `accessor/accessor-020`, `analyze-string/analyze-string-001`, `analyze-string/analyze-string-002`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-005`, `analyze-string/analyze-string-006`, `analyze-string/analyze-string-007`, `analyze-string/analyze-string-008`, `analyze-string/analyze-string-012`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-034`, and 1433 more
- **value** (483): `accessor/accessor-024`, `accessor/accessor-028`, `apply-templates/conflict-resolution-0102b`, `apply-templates/conflict-resolution-0104b`, `apply-templates/conflict-resolution-0108b`, `apply-templates/conflict-resolution-0110b`, `apply-templates/conflict-resolution-0401b`, `apply-templates/conflict-resolution-1101`, `apply-templates/conflict-resolution-1601`, `as/as-0105`, `as/as-0111`, `as/as-0111b`, and 471 more
- **error:XPST0017** (317): `accessor/accessor-036`, `analyze-string/analyze-string-080`, `as/as-0136`, `avt/avt-1205`, `axes/axes-057`, `axes/axes-058`, `axes/axes-064`, `axes/axes-132`, `axes/axes-196`, `backwards/backwards-014`, `boolean/boolean-072`, `bug/bug-2502`, and 305 more
- **error:XPTY0004** (38): `backwards/backwards-020`, `backwards/backwards-021`, `backwards/backwards-022`, `backwards/backwards-024`, `backwards/backwards-025`, `backwards/backwards-026`, `backwards/backwards-028`, `backwards/backwards-029`, `backwards/backwards-033`, `backwards/backwards-041`, `backwards/backwards-042`, `boolean/boolean-069`, and 26 more
- **error:XTSE0010** (33): `choose/choose-0604`, `copy/copy-1201`, `copy/copy-1202`, `docbook/docbook-002`, `error/error-0020i`, `error/error-0047a`, `error/error-0170b`, `error/error-0190b`, `error/error-0880a`, `error/error-0940a`, `include/include-0101`, `namespace/namespace-0912`, and 21 more
- **error:FORX0002** (21): `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102`, `regex-syntax-xslt20/regex-syntax-xslt20-0379`, `regex-syntax-xslt20/regex-syntax-xslt20-0380`, `regex-syntax-xslt20/regex-syntax-xslt20-0381`, `regex-syntax-xslt20/regex-syntax-xslt20-0382`, `regex-syntax-xslt20/regex-syntax-xslt20-0383`, `regex-syntax-xslt20/regex-syntax-xslt20-0384`, `regex-syntax-xslt20/regex-syntax-xslt20-0385`, `regex-syntax-xslt20/regex-syntax-xslt20-0386`, `regex-syntax-xslt20/regex-syntax-xslt20-0387`, and 9 more
- **error:XTDE0420** (20): `as/as-0139`, `as/as-1213`, `as/as-1214`, `as/as-1402`, `base-uri/base-uri-015`, `match/match-102`, `match/match-103`, `match/match-106`, `match/match-108`, `match/match-109`, `match/match-110`, `match/match-111`, and 8 more
- **error:XTSE0165** (12): `import/import-0203`, `include/include-0102`, `include/include-0103`, `resolve-uri/resolve-uri-002`, `resolve-uri/resolve-uri-003`, `resolve-uri/resolve-uri-004`, `resolve-uri/resolve-uri-005`, `resolve-uri/resolve-uri-006`, `resolve-uri/resolve-uri-007`, `use-when/use-when-0113`, `use-when/use-when-0218`, `use-when/use-when-0224`
- **error:FOCH0002** (11): `collations/collations-0110`, `collations/collations-0111`, `collations/collations-0112`, `collations/collations-0113`, `collations/collations-0114`, `collations/collations-0115`, `collations/collations-0116`, `collations/collations-0117`, `collations/collations-0118`, `collations/collations-0119`, `collations/collations-0120`
- **error:FORG0001** (7): `backwards/backwards-030`, `bug/bug-6201`, `expression/expression-4302`, `import/import-1201`, `param/param-0104`, `sequence/sequence-1005`, `xpath-compat/xpath-compat-0601`
- **error:XTDE0040** (6): `backwards/backwards-046`, `choose/choose-0202`, `output/output-0724`, `output/output-0725`, `output/output-0726`, `param/param-0701`
- **error:XPST0003** (4): `id/id-041`, `match/match-087`, `match/match-248`, `match/match-254`
- **error:XTDE0700** (4): `call-template/call-template-0401`, `call-template/call-template-2101`, `error/error-0690a`, `param/param-0113`
- **error:XTSE0350** (2): `avt/avt-1202`, `error/error-0370a`
- **error:XTSE0680** (2): `backwards/backwards-013`, `variable/variable-2201`
- **error:FOAR0002** (1): `math/math-3315`
- **error:FODC0002** (1): `collection/collection-002`
- **error:FONS0004** (1): `choose/choose-0106`
- **error:XPST0008** (1): `use-when/use-when-0221`
- **error:XTDE0855** (1): `namespace/namespace-2623`
- **error:XTSE0020** (1): `strip-space/strip-space-025`
- **error:XTSE0550** (1): `error/error-0020g`
- **error:XTSE0808** (1): `error/error-1430a`
- **error:XTSE0870** (1): `use-when/use-when-0205`

## Not runnable (in scope, skipped)

| Tests | Reason | Test sets (top 5 by count) |
| --: | --- | --- |
| 1460 | `excluded: --exclude-set` | misc/unicode-90 (1460) |
| 5 | `dependency: backwards_compatibility (absent required)` | misc/initial-template (2), fn/system-property (2), attr/version (1) |
| 4 | `dependency: year_component_values=support negative year (absent required)` | attr/as (4) |
| 4 | `dependency: disabling_output_escaping (absent required)` | attr/disable-output-escaping (2), misc/error (2) |
| 4 | `env: stylesheet embedded in the source document (unsupported)` | misc/embedded-stylesheet (4) |
| 4 | `env: environment imports a schema (unsupported)` | attr/xpath-default-namespace (2), decl/import-schema (1), type/type (1) |
| 3 | `dependency: year_component_values=support year above 9999 (absent required)` | attr/as (3) |
| 2 | `env: cannot load a source file` | fn/collection (2) |
| 1 | `unsupported-assert: assert-eq (unsupported assertion kind)` | attr/avt (1) |
| 1 | `env: packages are not supported` | fn/collection (1) |
| 1 | `dependency: ignore_doc_failure (absent required)` | misc/error (1) |
| 1 | `dependency: supported_calendars_in_date_formatting_functions=CB (absent required)` | fn/format-date-en (1) |
| 1 | `env: source without file or content` | fn/id (1) |

## Out of scope (buckets B, C, D, E)

| Tests | Reason |
| --: | --- |
| 6525 | `bucket C: XSLT 3.0 only` |
| 581 | `bucket B: needs schema_aware` |
| 44 | `bucket B: needs XML_1.1` |
| 3 | `bucket B: needs XSD_1.1+schema_aware` |
| 2 | `bucket E: contradictory spec dependencies` |
| 1 | `bucket B: needs XSD_1.1` |
| 1 | `bucket B: needs higher_order_functions` |

## By test set

Only sets that have at least one in-scope test (passing, failing or not runnable). Sets with failing or not-runnable tests come first.

| Test set | Passing | Failing | Not runnable | Out of scope | Pass rate (of in-scope) |
| --- | --: | --: | --: | --: | --: |
| misc/unicode-90 | 0 | 0 | 1460 | 0 | 0.0 % |
| insn/number | 0 | 260 | 0 | 11 | 0.0 % |
| misc/error | 192 | 201 | 3 | 183 | 48.5 % |
| misc/regex-classes | 0 | 120 | 0 | 0 | 0.0 % |
| decl/output | 35 | 106 | 0 | 91 | 24.8 % |
| fn/key | 2 | 87 | 0 | 10 | 2.2 % |
| misc/regex-syntax-xslt20 | 902 | 85 | 0 | 0 | 91.4 % |
| insn/result-document | 0 | 80 | 0 | 74 | 0.0 % |
| insn/sort | 3 | 71 | 0 | 6 | 4.1 % |
| fn/format-number | 0 | 70 | 0 | 4 | 0.0 % |
| attr/use-when | 12 | 68 | 0 | 22 | 15.0 % |
| attr/as | 48 | 56 | 7 | 93 | 43.2 % |
| attr/tunnel | 1 | 53 | 0 | 4 | 1.9 % |
| insn/for-each-group | 5 | 51 | 0 | 29 | 8.9 % |
| insn/sequence | 40 | 48 | 0 | 4 | 45.5 % |
| decl/function | 3 | 47 | 0 | 60 | 6.0 % |
| insn/analyze-string | 0 | 45 | 0 | 13 | 0.0 % |
| type/namespace | 163 | 42 | 0 | 19 | 79.5 % |
| attr/match | 69 | 41 | 0 | 184 | 62.7 % |
| fn/document | 21 | 40 | 0 | 3 | 34.4 % |
| misc/backwards | 7 | 39 | 0 | 1 | 15.2 % |
| misc/collations | 5 | 37 | 0 | 1 | 11.9 % |
| fn/format-date | 0 | 37 | 0 | 3 | 0.0 % |
| fn/position | 172 | 37 | 0 | 2 | 82.3 % |
| fn/format-date-en | 0 | 32 | 1 | 0 | 0.0 % |
| fn/base-uri | 18 | 30 | 0 | 7 | 37.5 % |
| misc/bug | 57 | 29 | 0 | 0 | 66.3 % |
| decl/import | 10 | 29 | 0 | 3 | 25.6 % |
| decl/character-map | 1 | 28 | 0 | 0 | 3.4 % |
| insn/next-match | 0 | 28 | 0 | 12 | 0.0 % |
| decl/namespace-alias | 0 | 26 | 0 | 0 | 0.0 % |
| decl/variable | 77 | 25 | 0 | 6 | 75.5 % |
| insn/xsl-document | 0 | 25 | 0 | 0 | 0.0 % |
| expr/axes | 178 | 24 | 0 | 0 | 88.1 % |
| attr/version | 10 | 23 | 1 | 1 | 29.4 % |
| insn/copy | 56 | 19 | 0 | 73 | 74.7 % |
| attr/select | 135 | 18 | 0 | 5 | 88.2 % |
| expr/xpath-compat | 2 | 16 | 0 | 0 | 11.1 % |
| misc/embedded-stylesheet | 3 | 11 | 4 | 0 | 16.7 % |
| decl/param | 11 | 15 | 0 | 5 | 42.3 % |
| fn/system-property | 1 | 13 | 2 | 11 | 6.2 % |
| type/type | 44 | 14 | 1 | 20 | 74.6 % |
| attr/xpath-default-namespace | 6 | 13 | 2 | 5 | 28.6 % |
| insn/apply-templates | 28 | 14 | 0 | 8 | 66.7 % |
| expr/expression | 91 | 13 | 0 | 1 | 87.5 % |
| fn/id | 31 | 11 | 1 | 0 | 72.1 % |
| decl/include | 3 | 12 | 0 | 1 | 20.0 % |
| fn/resolve-uri | 9 | 12 | 0 | 3 | 42.9 % |
| attr/avt | 21 | 10 | 1 | 3 | 65.6 % |
| expr/data-manipulation | 17 | 11 | 0 | 0 | 60.7 % |
| misc/whitespace | 17 | 11 | 0 | 0 | 60.7 % |
| misc/xslt-compat | 2 | 11 | 0 | 0 | 15.4 % |
| fn/normalize-unicode | 8 | 10 | 0 | 0 | 44.4 % |
| type/string | 123 | 10 | 0 | 3 | 92.5 % |
| insn/message | 17 | 9 | 0 | 19 | 65.4 % |
| type/date | 90 | 8 | 0 | 40 | 91.8 % |
| expr/math | 145 | 8 | 0 | 6 | 94.8 % |
| fn/function-available | 0 | 7 | 0 | 3 | 0.0 % |
| misc/initial-template | 0 | 5 | 2 | 4 | 0.0 % |
| decl/strip-space | 15 | 7 | 0 | 8 | 68.2 % |
| insn/attribute | 17 | 6 | 0 | 7 | 73.9 % |
| type/boolean | 106 | 6 | 0 | 0 | 94.6 % |
| misc/regex | 43 | 6 | 0 | 16 | 87.8 % |
| fn/unparsed-entity-uri | 0 | 6 | 0 | 6 | 0.0 % |
| fn/unparsed-text | 0 | 6 | 0 | 0 | 0.0 % |
| attr/validation | 0 | 6 | 0 | 61 | 0.0 % |
| fn/accessor | 32 | 5 | 0 | 16 | 86.5 % |
| decl/attribute-set | 41 | 5 | 0 | 4 | 89.1 % |
| insn/call-template | 30 | 5 | 0 | 7 | 85.7 % |
| insn/choose | 49 | 5 | 0 | 1 | 90.7 % |
| attr/disable-output-escaping | 4 | 3 | 2 | 23 | 44.4 % |
| fn/extension-functions | 0 | 5 | 0 | 2 | 0.0 % |
| expr/predicate | 50 | 5 | 0 | 2 | 90.9 % |
| fn/collection | 2 | 1 | 3 | 0 | 33.3 % |
| insn/construct-node | 29 | 4 | 0 | 1 | 87.9 % |
| insn/element | 15 | 4 | 0 | 10 | 78.9 % |
| fn/root | 6 | 4 | 0 | 0 | 60.0 % |
| insn/try | 1 | 4 | 0 | 37 | 20.0 % |
| attr/mode | 30 | 3 | 0 | 136 | 90.9 % |
| type/node | 29 | 3 | 0 | 0 | 90.6 % |
| attr/strip-type-annotations | 0 | 3 | 0 | 24 | 0.0 % |
| misc/built-in-templates | 2 | 2 | 0 | 2 | 50.0 % |
| misc/catalog | 0 | 2 | 0 | 11 | 0.0 % |
| misc/docbook | 0 | 2 | 0 | 2 | 0.0 % |
| fn/type-available | 0 | 2 | 0 | 5 | 0.0 % |
| fn/core-function | 89 | 1 | 0 | 0 | 98.9 % |
| expr/for | 3 | 1 | 0 | 0 | 75.0 % |
| decl/import-schema | 0 | 0 | 1 | 204 | 0.0 % |
| misc/initial-mode | 3 | 1 | 0 | 1 | 75.0 % |
| expr/castable | 4 | 0 | 0 | 5 | 100.0 % |
| fn/current | 1 | 0 | 0 | 0 | 100.0 % |
| fn/deep-equal | 2 | 0 | 0 | 0 | 100.0 % |
| insn/lre | 26 | 0 | 0 | 9 | 100.0 % |
| expr/nodetest | 3 | 0 | 0 | 35 | 100.0 % |
| expr/path | 10 | 0 | 0 | 0 | 100.0 % |
| decl/template | 6 | 0 | 0 | 0 | 100.0 % |

137 further test sets contain only out-of-scope tests and are not listed (for example: attr/declared-modes, attr/expand-text, attr/package-version, attr/shadow, attr/static, attr/streamable, decl/accept, decl/accumulator).
