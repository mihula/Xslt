# XSLT conformance status

Generated 2026-11-11 by `tools/qt3-status.py --suite xslt` from `xslt-results/results.csv` (`tools/XsltRunner`). Regenerate after every conformance change (commands at the top of the script and in [testing.md](testing.md)). Do not edit by hand.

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
| passing | 5336 | 36.5 % |
| failing | 617 | 4.2 % |
| not runnable | 1491 | 10.2 % |
| out of scope | 7157 | 49.0 % |
| **all** | **14601** | |

XSLT 2.0 (bucket A) scope (passing + failing + not runnable) is **7444** tests. Of those, **5336** pass (71.7 %), **617** fail, **1491** are not runnable. Of the tests the engine can actually run, 89.6 % pass.

## By area

Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| misc | 1509 | 286 | 1469 | 1389 | 4653 |
| strm | 0 | 0 | 0 | 2542 | 2542 |
| insn | 908 | 86 | 0 | 711 | 1705 |
| attr | 591 | 42 | 13 | 871 | 1517 |
| decl | 476 | 26 | 1 | 855 | 1358 |
| fn | 671 | 139 | 7 | 427 | 1244 |
| type | 621 | 17 | 1 | 217 | 856 |
| expr | 560 | 21 | 0 | 145 | 726 |

## Failing tests (run, but wrong result)

617 tests fail. The full list with details is in `results.csv`; the tables below group them by cause.

### Failure buckets by expected versus actual outcome

`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), `error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.

| # | Tests | Expected | Actual | Examples |
| --: | --: | --- | --- | --- |
| 1 | 124 | assert-xml | value | `accessor/accessor-006`, `accessor/accessor-024`, `accessor/accessor-028` |
| 2 | 121 | assert | not-implemented | `analyze-string/analyze-string-096`, `regex-classes/regex-classes-001`, `regex-classes/regex-classes-002` |
| 3 | 94 | assert-xml | error:XPST0017 | `accessor/accessor-036`, `analyze-string/analyze-string-077`, `analyze-string/analyze-string-080` |
| 4 | 53 | assert | error:XPST0017 | `as/as-0141`, `axes/axes-057`, `axes/axes-058` |
| 5 | 44 | assert | value | `attribute/attribute-0601`, `base-uri/base-uri-014`, `choose/choose-0107` |
| 6 | 39 | error:FORX0002 | value | `regex-syntax-xslt20/regex-syntax-xslt20-0754`, `regex-syntax-xslt20/regex-syntax-xslt20-0766`, `regex-syntax-xslt20/regex-syntax-xslt20-0845` |
| 7 | 34 | assert-xml | not-implemented | `analyze-string/analyze-string-002`, `analyze-string/analyze-string-005`, `analyze-string/analyze-string-006` |
| 8 | 21 | assert | error:FORX0002 | `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102` |
| 9 | 12 | error | not-implemented | `analyze-string/analyze-string-001`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-045` |
| 10 | 8 | all-of | not-implemented | `analyze-string/analyze-string-007`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-064` |
| 11 | 3 | error:XTDE1390 | error:XPST0017 | `error/error-1390a`, `error/error-1390b`, `error/error-1390c` |
| 12 | 3 | error:XTDE1400 | error:XPST0017 | `error/error-1400a`, `error/error-1400b`, `error/error-1400c` |
| 13 | 3 | serialization-matches | error:XTSE0090 | `output/output-0724`, `output/output-0725`, `output/output-0726` |
| 14 | 2 | assert | error:XPST0003 | `match/match-248`, `match/match-254` |
| 15 | 2 | assert | error:XTSE0080 | `backwards/backwards-046`, `for-each-group/for-each-group-091` |
| 16 | 2 | assert-string-value | value | `message/message-0304`, `version/version-017` |
| 17 | 2 | assert-xml | error:FOAR0002 | `format-number/format-number-047`, `math/math-3311` |
| 18 | 2 | error:XPDY0050 | value | `sequence/sequence-0135`, `sequence/sequence-0136` |
| 19 | 2 | error:XTDE0060 | value | `initial-template/initial-template-002a`, `initial-template/initial-template-003a` |
| 20 | 2 | error:XTDE0440 | value | `error/error-0440a`, `error/error-0440b` |
| 21 | 2 | error:XTDE0610 | error:XTTE0590 | `error/error-0610a`, `error/error-0610c` |
| 22 | 2 | error:XTDE1270 | value | `error/error-1270b`, `error/error-1270c` |
| 23 | 2 | error:XTDE1370 | error:XPST0017 | `error/error-1370a`, `error/error-1370b` |
| 24 | 2 | error:XTDE1380 | error:XPST0017 | `error/error-1380a`, `error/error-1380b` |
| 25 | 2 | error:XTDE1440 | error:XPST0017 | `error/error-1440a`, `error/error-1440b` |
| 26 | 2 | error:XTSE0090 | value | `function/function-0119a`, `function/function-0120a` |
| 27 | 1 | assert | error:FOAR0002 | `math/math-3315` |
| 28 | 1 | assert | error:FODC0002 | `collection/collection-002` |
| 29 | 1 | assert | error:FONS0004 | `choose/choose-0106` |
| 30 | 1 | assert | error:XPTY0004 | `xpath-compat/xpath-compat-0102` |
| 31 | 1 | assert-serialization | error:XPST0017 | `expression/expression-2101` |
| 32 | 1 | assert-serialization | value | `select/select-6101` |
| 33 | 1 | assert-xml | error:XPST0003 | `id/id-041` |
| 34 | 1 | assert-xml | error:XPTY0004 | `backwards/backwards-042` |
| 35 | 1 | assert-xml | error:XTDE0420 | `namespace/namespace-3005` |
| 36 | 1 | assert-xml | error:XTSE0010 | `collations/collations-0128` |
| 37 | 1 | assert-xml | error:XTSE0080 | `choose/choose-0202` |
| 38 | 1 | assert-xml | error:XTSE0090 | `function/function-1902` |
| 39 | 1 | assert-xml | error:XTTE0570 | `namespace/namespace-0912` |
| 40 | 1 | assert-xml | error:XTTE1020 | `backwards/backwards-012` |

18 smaller buckets (18 tests) are not listed.

### Failure buckets by first unimplemented construct

The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. Each bucket is a work item: implement the construct and the whole bucket moves.

| # | Tests | Cause | Main test sets |
| --: | --: | --- | --- |
| 1 | 175 | XTSE0010 xsl:analyze-string not implemented yet | misc/regex-classes (120), insn/analyze-string (42), misc/error (4), misc/regex (4) |
| 2 | 124 | expected assert-xml, actual value | fn/base-uri (28), misc/collations (11), misc/embedded-stylesheet (9), expr/axes (5) |
| 3 | 61 | XPST0017 unknown function document#1 | fn/document (24), fn/key (6), attr/as (4), attr/select (4) |
| 4 | 44 | expected assert, actual value | misc/regex-syntax-xslt20 (25), expr/math (3), decl/strip-space (3), attr/strip-type-annotations (3) |
| 5 | 39 | expected error:FORX0002, actual value | misc/regex-syntax-xslt20 (39) |
| 6 | 21 | XPST0017 unknown function generate-id#1 | fn/key (4), fn/root (4), expr/axes (3), expr/expression (3) |
| 7 | 21 | expected assert, actual error:FORX0002 | misc/regex-syntax-xslt20 (21) |
| 8 | 17 | XPST0017 unknown function document#2 | fn/document (14), fn/resolve-uri (2), misc/bug (1) |
| 9 | 17 | XPST0017 unknown function system-property#1 | fn/system-property (12), attr/version (2), fn/core-function (1), fn/format-number (1) |
| 10 | 6 | XPST0017 unknown function unparsed-entity-uri#1 | fn/unparsed-entity-uri (6) |
| 11 | 5 | XPST0017 unknown function function-available#1 | fn/function-available (4), attr/use-when (1) |
| 12 | 4 | XPST0017 unknown function function-available#2 | fn/function-available (3), decl/function (1) |
| 13 | 4 | XPST0017 unknown function generate-id#0 | fn/key (2), misc/bug (1), type/namespace (1) |
| 14 | 3 | XPST0017 unknown function unparsed-text#1 | fn/unparsed-text (2), insn/message (1) |
| 15 | 3 | XPST0017 unknown function unparsed-text#2 | fn/unparsed-text (2), fn/normalize-unicode (1) |
| 16 | 3 | expected error:XTDE1390, actual error:XPST0017 | misc/error (3) |
| 17 | 3 | expected error:XTDE1400, actual error:XPST0017 | misc/error (3) |
| 18 | 3 | expected serialization-matches, actual error:XTSE0090 | decl/output (3) |
| 19 | 2 | XPST0017 unknown function element-available#1 | decl/function (1), insn/try (1) |
| 20 | 2 | XPST0017 unknown function regex-group#1 | insn/analyze-string (2) |
| 21 | 2 | XPST0017 unknown function type-available#1 | fn/type-available (2) |
| 22 | 2 | expected assert, actual error:XPST0003 | attr/match (2) |
| 23 | 2 | expected assert, actual error:XTSE0080 | misc/backwards (1), insn/for-each-group (1) |
| 24 | 2 | expected assert-string-value, actual value | insn/message (1), attr/version (1) |
| 25 | 2 | expected assert-xml, actual error:FOAR0002 | fn/format-number (1), expr/math (1) |
| 26 | 2 | expected error:XPDY0050, actual value | insn/sequence (2) |
| 27 | 2 | expected error:XTDE0060, actual value | misc/initial-template (2) |
| 28 | 2 | expected error:XTDE0440, actual value | misc/error (2) |
| 29 | 2 | expected error:XTDE0610, actual error:XTTE0590 | misc/error (2) |
| 30 | 2 | expected error:XTDE1270, actual value | misc/error (2) |
| 31 | 2 | expected error:XTDE1370, actual error:XPST0017 | misc/error (2) |
| 32 | 2 | expected error:XTDE1380, actual error:XPST0017 | misc/error (2) |
| 33 | 2 | expected error:XTDE1440, actual error:XPST0017 | misc/error (2) |
| 34 | 2 | expected error:XTSE0090, actual value | decl/function (2) |
| 35 | 1 | XPST0017 unknown function unparsed-text-available#1 | fn/unparsed-text (1) |
| 36 | 1 | expected assert, actual error:FOAR0002 | expr/math (1) |
| 37 | 1 | expected assert, actual error:FODC0002 | fn/collection (1) |
| 38 | 1 | expected assert, actual error:FONS0004 | insn/choose (1) |
| 39 | 1 | expected assert, actual error:XPTY0004 | expr/xpath-compat (1) |
| 40 | 1 | expected assert-serialization, actual value | attr/select (1) |

26 smaller buckets (26 tests) are not listed.

### Failing tests grouped by actual error

Up to 12 test names per group; the complete list is in `results.csv`.

- **value** (228): `accessor/accessor-006`, `accessor/accessor-024`, `accessor/accessor-028`, `as/as-1303`, `as/as-1304`, `attribute/attribute-0004`, `attribute/attribute-0601`, `attribute/attribute-0806`, `attribute-set/attribute-set-0107`, `attribute-set/attribute-set-1508`, `attribute-set/attribute-set-1509`, `attribute-set/attribute-set-1802`, and 216 more
- **not-implemented** (175): `analyze-string/analyze-string-001`, `analyze-string/analyze-string-002`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-005`, `analyze-string/analyze-string-006`, `analyze-string/analyze-string-007`, `analyze-string/analyze-string-008`, `analyze-string/analyze-string-012`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-034`, `analyze-string/analyze-string-045`, `analyze-string/analyze-string-046`, and 163 more
- **error:XPST0017** (163): `accessor/accessor-036`, `analyze-string/analyze-string-077`, `analyze-string/analyze-string-080`, `as/as-0136`, `as/as-0137`, `as/as-0138`, `as/as-0141`, `axes/axes-057`, `axes/axes-058`, `axes/axes-064`, `bug/bug-2501`, `bug/bug-2502`, and 151 more
- **error:FORX0002** (21): `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102`, `regex-syntax-xslt20/regex-syntax-xslt20-0379`, `regex-syntax-xslt20/regex-syntax-xslt20-0380`, `regex-syntax-xslt20/regex-syntax-xslt20-0381`, `regex-syntax-xslt20/regex-syntax-xslt20-0382`, `regex-syntax-xslt20/regex-syntax-xslt20-0383`, `regex-syntax-xslt20/regex-syntax-xslt20-0384`, `regex-syntax-xslt20/regex-syntax-xslt20-0385`, `regex-syntax-xslt20/regex-syntax-xslt20-0386`, `regex-syntax-xslt20/regex-syntax-xslt20-0387`, and 9 more
- **error:XTSE0010** (4): `collations/collations-0128`, `number/number-1004`, `sequence/sequence-0132`, `system-property/system-property-022`
- **error:XTSE0080** (4): `backwards/backwards-046`, `choose/choose-0202`, `disable-output-escaping/doe-0409`, `for-each-group/for-each-group-091`
- **error:XTSE0090** (4): `function/function-1902`, `output/output-0724`, `output/output-0725`, `output/output-0726`
- **error:FOAR0002** (3): `format-number/format-number-047`, `math/math-3311`, `math/math-3315`
- **error:XPST0003** (3): `id/id-041`, `match/match-248`, `match/match-254`
- **error:XTTE0590** (3): `error/error-0600a`, `error/error-0610a`, `error/error-0610c`
- **error:XPTY0004** (2): `backwards/backwards-042`, `xpath-compat/xpath-compat-0102`
- **error:FODC0002** (1): `collection/collection-002`
- **error:FONS0004** (1): `choose/choose-0106`
- **error:XPDY0002** (1): `error/error-1270a`
- **error:XTDE0420** (1): `namespace/namespace-3005`
- **error:XTSE1570** (1): `character-map/character-map-026`
- **error:XTTE0570** (1): `namespace/namespace-0912`
- **error:XTTE1020** (1): `backwards/backwards-012`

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
| misc/regex-classes | 0 | 120 | 0 | 0 | 0.0 % |
| misc/regex-syntax-xslt20 | 902 | 85 | 0 | 0 | 91.4 % |
| insn/analyze-string | 1 | 44 | 0 | 13 | 2.2 % |
| fn/document | 23 | 38 | 0 | 3 | 37.7 % |
| misc/error | 363 | 30 | 3 | 183 | 91.7 % |
| fn/base-uri | 19 | 29 | 0 | 7 | 39.6 % |
| fn/system-property | 1 | 13 | 2 | 11 | 6.2 % |
| misc/embedded-stylesheet | 4 | 10 | 4 | 0 | 22.2 % |
| attr/as | 98 | 6 | 7 | 93 | 88.3 % |
| fn/key | 76 | 13 | 0 | 10 | 85.4 % |
| misc/collations | 30 | 12 | 0 | 1 | 71.4 % |
| type/namespace | 195 | 10 | 0 | 19 | 95.1 % |
| insn/sequence | 78 | 10 | 0 | 4 | 88.6 % |
| expr/axes | 194 | 8 | 0 | 0 | 96.0 % |
| misc/bug | 78 | 8 | 0 | 0 | 90.7 % |
| insn/for-each-group | 49 | 7 | 0 | 29 | 87.5 % |
| decl/function | 43 | 7 | 0 | 60 | 86.0 % |
| fn/function-available | 0 | 7 | 0 | 3 | 0.0 % |
| attr/match | 103 | 7 | 0 | 184 | 93.6 % |
| attr/select | 146 | 7 | 0 | 5 | 95.4 % |
| expr/math | 147 | 6 | 0 | 6 | 96.1 % |
| misc/regex | 43 | 6 | 0 | 16 | 87.8 % |
| fn/resolve-uri | 15 | 6 | 0 | 3 | 71.4 % |
| fn/unparsed-entity-uri | 0 | 6 | 0 | 6 | 0.0 % |
| fn/unparsed-text | 0 | 6 | 0 | 0 | 0.0 % |
| attr/xpath-default-namespace | 15 | 4 | 2 | 5 | 71.4 % |
| misc/backwards | 41 | 5 | 0 | 1 | 89.1 % |
| expr/expression | 99 | 5 | 0 | 1 | 95.2 % |
| fn/id | 38 | 4 | 1 | 0 | 88.4 % |
| insn/message | 21 | 5 | 0 | 19 | 80.8 % |
| insn/number | 255 | 5 | 0 | 11 | 98.1 % |
| type/type | 54 | 4 | 1 | 20 | 91.5 % |
| decl/variable | 97 | 5 | 0 | 6 | 95.1 % |
| attr/version | 29 | 4 | 1 | 1 | 85.3 % |
| fn/accessor | 33 | 4 | 0 | 16 | 89.2 % |
| decl/attribute-set | 42 | 4 | 0 | 4 | 91.3 % |
| attr/avt | 28 | 3 | 1 | 3 | 87.5 % |
| fn/collection | 2 | 1 | 3 | 0 | 33.3 % |
| insn/construct-node | 29 | 4 | 0 | 1 | 87.9 % |
| misc/initial-template | 3 | 2 | 2 | 4 | 42.9 % |
| fn/root | 6 | 4 | 0 | 0 | 60.0 % |
| decl/strip-space | 18 | 4 | 0 | 8 | 81.8 % |
| attr/tunnel | 50 | 4 | 0 | 4 | 92.6 % |
| insn/attribute | 20 | 3 | 0 | 7 | 87.0 % |
| insn/choose | 51 | 3 | 0 | 1 | 94.4 % |
| insn/copy | 72 | 3 | 0 | 73 | 96.0 % |
| attr/disable-output-escaping | 6 | 1 | 2 | 23 | 66.7 % |
| decl/output | 138 | 3 | 0 | 91 | 97.9 % |
| attr/strip-type-annotations | 0 | 3 | 0 | 24 | 0.0 % |
| attr/use-when | 77 | 3 | 0 | 22 | 96.2 % |
| misc/catalog | 0 | 2 | 0 | 11 | 0.0 % |
| misc/docbook | 0 | 2 | 0 | 2 | 0.0 % |
| fn/format-number | 68 | 2 | 0 | 4 | 97.1 % |
| decl/namespace-alias | 24 | 2 | 0 | 0 | 92.3 % |
| type/string | 131 | 2 | 0 | 3 | 98.5 % |
| fn/type-available | 0 | 2 | 0 | 5 | 0.0 % |
| misc/whitespace | 26 | 2 | 0 | 0 | 92.9 % |
| expr/xpath-compat | 16 | 2 | 0 | 0 | 88.9 % |
| misc/xslt-compat | 11 | 2 | 0 | 0 | 84.6 % |
| decl/character-map | 28 | 1 | 0 | 0 | 96.6 % |
| fn/core-function | 89 | 1 | 0 | 0 | 98.9 % |
| type/date | 97 | 1 | 0 | 40 | 99.0 % |
| fn/format-date | 36 | 1 | 0 | 3 | 97.3 % |
| fn/format-date-en | 32 | 0 | 1 | 0 | 97.0 % |
| decl/import-schema | 0 | 0 | 1 | 204 | 0.0 % |
| fn/normalize-unicode | 17 | 1 | 0 | 0 | 94.4 % |
| fn/position | 208 | 1 | 0 | 2 | 99.5 % |
| insn/result-document | 79 | 1 | 0 | 74 | 98.8 % |
| insn/try | 4 | 1 | 0 | 37 | 80.0 % |
| insn/apply-templates | 42 | 0 | 0 | 8 | 100.0 % |
| type/boolean | 112 | 0 | 0 | 0 | 100.0 % |
| misc/built-in-templates | 4 | 0 | 0 | 2 | 100.0 % |
| insn/call-template | 35 | 0 | 0 | 7 | 100.0 % |
| expr/castable | 4 | 0 | 0 | 5 | 100.0 % |
| fn/current | 1 | 0 | 0 | 0 | 100.0 % |
| expr/data-manipulation | 28 | 0 | 0 | 0 | 100.0 % |
| fn/deep-equal | 2 | 0 | 0 | 0 | 100.0 % |
| insn/element | 19 | 0 | 0 | 10 | 100.0 % |
| fn/extension-functions | 5 | 0 | 0 | 2 | 100.0 % |
| expr/for | 4 | 0 | 0 | 0 | 100.0 % |
| decl/import | 39 | 0 | 0 | 3 | 100.0 % |
| decl/include | 15 | 0 | 0 | 1 | 100.0 % |
| misc/initial-mode | 4 | 0 | 0 | 1 | 100.0 % |
| insn/lre | 26 | 0 | 0 | 9 | 100.0 % |
| attr/mode | 33 | 0 | 0 | 136 | 100.0 % |
| insn/next-match | 28 | 0 | 0 | 12 | 100.0 % |
| type/node | 32 | 0 | 0 | 0 | 100.0 % |
| expr/nodetest | 3 | 0 | 0 | 35 | 100.0 % |
| decl/param | 26 | 0 | 0 | 5 | 100.0 % |
| expr/path | 10 | 0 | 0 | 0 | 100.0 % |
| expr/predicate | 55 | 0 | 0 | 2 | 100.0 % |
| insn/sort | 74 | 0 | 0 | 6 | 100.0 % |
| decl/template | 6 | 0 | 0 | 0 | 100.0 % |
| attr/validation | 6 | 0 | 0 | 61 | 100.0 % |
| insn/xsl-document | 25 | 0 | 0 | 0 | 100.0 % |

137 further test sets contain only out-of-scope tests and are not listed (for example: attr/declared-modes, attr/expand-text, attr/package-version, attr/shadow, attr/static, attr/streamable, decl/accept, decl/accumulator).
