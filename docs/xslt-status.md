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
| passing | 5800 | 39.7 % |
| failing | 152 | 1.0 % |
| not runnable | 1492 | 10.2 % |
| out of scope | 7157 | 49.0 % |
| **all** | **14601** | |

XSLT 2.0 (bucket A) scope (passing + failing + not runnable) is **7444** tests. Of those, **5800** pass (77.9 %), **152** fail, **1492** are not runnable. Of the tests the engine can actually run, 97.4 % pass.

## By area

Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| misc | 1725 | 69 | 1470 | 1389 | 4653 |
| strm | 0 | 0 | 0 | 2542 | 2542 |
| insn | 973 | 21 | 0 | 711 | 1705 |
| attr | 615 | 18 | 13 | 871 | 1517 |
| decl | 486 | 16 | 1 | 855 | 1358 |
| fn | 794 | 16 | 7 | 427 | 1244 |
| type | 633 | 5 | 1 | 217 | 856 |
| expr | 574 | 7 | 0 | 145 | 726 |

## Failing tests (run, but wrong result)

152 tests fail. The full list with details is in `results.csv`; the tables below group them by cause.

### Failure buckets by expected versus actual outcome

`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), `error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.

| # | Tests | Expected | Actual | Examples |
| --: | --: | --- | --- | --- |
| 1 | 50 | assert | value | `attribute/attribute-0601`, `docbook/docbook-002`, `embedded-stylesheet/embedded-stylesheet-013` |
| 2 | 46 | assert-xml | value | `as/as-1303`, `as/as-1304`, `attribute/attribute-0004` |
| 3 | 4 | assert | error:XPST0003 | `for-each-group/for-each-group-084`, `function/function-0302`, `match/match-248` |
| 4 | 3 | serialization-matches | error:XTSE0090 | `output/output-0724`, `output/output-0725`, `output/output-0726` |
| 5 | 2 | assert | error:XTSE0080 | `backwards/backwards-046`, `for-each-group/for-each-group-091` |
| 6 | 2 | assert-string-value | value | `message/message-0304`, `version/version-017` |
| 7 | 2 | assert-xml | error:FOAR0002 | `format-number/format-number-047`, `math/math-3311` |
| 8 | 2 | error:XTDE0060 | value | `initial-template/initial-template-002a`, `initial-template/initial-template-003a` |
| 9 | 2 | error:XTDE0440 | value | `error/error-0440a`, `error/error-0440b` |
| 10 | 2 | error:XTDE0610 | error:XTTE0590 | `error/error-0610a`, `error/error-0610c` |
| 11 | 2 | error:XTSE0090 | value | `function/function-0119a`, `function/function-0120a` |
| 12 | 1 | assert | error:FOAR0002 | `math/math-3315` |
| 13 | 1 | assert | error:FODC0002 | `collection/collection-002` |
| 14 | 1 | assert | error:FONS0004 | `choose/choose-0106` |
| 15 | 1 | assert | error:XPTY0004 | `xpath-compat/xpath-compat-0102` |
| 16 | 1 | assert | error:XTDE0040 | `format-number/format-number-070` |
| 17 | 1 | assert | error:XTDE1425 | `docbook/docbook-001` |
| 18 | 1 | assert-serialization | value | `select/select-6101` |
| 19 | 1 | assert-xml | error:FOUT1170 | `unparsed-text/unparsed-text-2002` |
| 20 | 1 | assert-xml | error:XPST0003 | `id/id-041` |
| 21 | 1 | assert-xml | error:XPTY0004 | `backwards/backwards-042` |
| 22 | 1 | assert-xml | error:XTDE0420 | `namespace/namespace-3005` |
| 23 | 1 | assert-xml | error:XTSE0010 | `collations/collations-0128` |
| 24 | 1 | assert-xml | error:XTSE0080 | `choose/choose-0202` |
| 25 | 1 | assert-xml | error:XTSE0090 | `function/function-1902` |
| 26 | 1 | assert-xml | error:XTTE0570 | `namespace/namespace-0912` |
| 27 | 1 | assert-xml | error:XTTE1020 | `backwards/backwards-012` |
| 28 | 1 | error:FORG0002 | value | `resolve-uri/resolve-uri-018` |
| 29 | 1 | error:XPDY0002 | value | `strip-space/strip-space-023` |
| 30 | 1 | error:XPST0003 | value | `error/error-XPST0003o` |
| 31 | 1 | error:XPTY0004 | value | `type/type-0168a` |
| 32 | 1 | error:XTDE0047 | value | `error/error-0047a` |
| 33 | 1 | error:XTDE0420 | value | `error/error-0420a` |
| 34 | 1 | error:XTDE1270 | error:XPDY0002 | `error/error-1270a` |
| 35 | 1 | error:XTDE1270 | value | `error/error-1270c` |
| 36 | 1 | error:XTDE1370 | error:XPDY0002 | `error/error-1370a` |
| 37 | 1 | error:XTDE1370 | value | `error/error-1370b` |
| 38 | 1 | error:XTDE1380 | error:XPDY0002 | `error/error-1380a` |
| 39 | 1 | error:XTDE1380 | value | `error/error-1380b` |
| 40 | 1 | error:XTDE3160 | error:XTSE0010 | `system-property/system-property-022` |

6 smaller buckets (6 tests) are not listed.

### Failure buckets by first unimplemented construct

The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. Each bucket is a work item: implement the construct and the whole bucket moves.

| # | Tests | Cause | Main test sets |
| --: | --: | --- | --- |
| 1 | 50 | expected assert, actual value | misc/regex-classes (28), misc/regex-syntax-xslt20 (4), expr/math (3), decl/strip-space (3) |
| 2 | 46 | expected assert-xml, actual value | misc/embedded-stylesheet (9), attr/match (5), decl/attribute-set (3), insn/construct-node (3) |
| 3 | 4 | expected assert, actual error:XPST0003 | attr/match (2), insn/for-each-group (1), decl/function (1) |
| 4 | 3 | expected serialization-matches, actual error:XTSE0090 | decl/output (3) |
| 5 | 2 | expected assert, actual error:XTSE0080 | misc/backwards (1), insn/for-each-group (1) |
| 6 | 2 | expected assert-string-value, actual value | insn/message (1), attr/version (1) |
| 7 | 2 | expected assert-xml, actual error:FOAR0002 | fn/format-number (1), expr/math (1) |
| 8 | 2 | expected error:XTDE0060, actual value | misc/initial-template (2) |
| 9 | 2 | expected error:XTDE0440, actual value | misc/error (2) |
| 10 | 2 | expected error:XTDE0610, actual error:XTTE0590 | misc/error (2) |
| 11 | 2 | expected error:XTSE0090, actual value | decl/function (2) |
| 12 | 1 | expected assert, actual error:FOAR0002 | expr/math (1) |
| 13 | 1 | expected assert, actual error:FODC0002 | fn/collection (1) |
| 14 | 1 | expected assert, actual error:FONS0004 | insn/choose (1) |
| 15 | 1 | expected assert, actual error:XPTY0004 | expr/xpath-compat (1) |
| 16 | 1 | expected assert, actual error:XTDE0040 | fn/format-number (1) |
| 17 | 1 | expected assert, actual error:XTDE1425 | misc/docbook (1) |
| 18 | 1 | expected assert-serialization, actual value | attr/select (1) |
| 19 | 1 | expected assert-xml, actual error:FOUT1170 | fn/unparsed-text (1) |
| 20 | 1 | expected assert-xml, actual error:XPST0003 | fn/id (1) |
| 21 | 1 | expected assert-xml, actual error:XPTY0004 | misc/backwards (1) |
| 22 | 1 | expected assert-xml, actual error:XTDE0420 | type/namespace (1) |
| 23 | 1 | expected assert-xml, actual error:XTSE0010 | misc/collations (1) |
| 24 | 1 | expected assert-xml, actual error:XTSE0080 | insn/choose (1) |
| 25 | 1 | expected assert-xml, actual error:XTSE0090 | decl/function (1) |
| 26 | 1 | expected assert-xml, actual error:XTTE0570 | type/namespace (1) |
| 27 | 1 | expected assert-xml, actual error:XTTE1020 | misc/backwards (1) |
| 28 | 1 | expected error:FORG0002, actual value | fn/resolve-uri (1) |
| 29 | 1 | expected error:XPDY0002, actual value | decl/strip-space (1) |
| 30 | 1 | expected error:XPST0003, actual value | misc/error (1) |
| 31 | 1 | expected error:XPTY0004, actual value | type/type (1) |
| 32 | 1 | expected error:XTDE0047, actual value | misc/error (1) |
| 33 | 1 | expected error:XTDE0420, actual value | misc/error (1) |
| 34 | 1 | expected error:XTDE1270, actual error:XPDY0002 | misc/error (1) |
| 35 | 1 | expected error:XTDE1270, actual value | misc/error (1) |
| 36 | 1 | expected error:XTDE1370, actual error:XPDY0002 | misc/error (1) |
| 37 | 1 | expected error:XTDE1370, actual value | misc/error (1) |
| 38 | 1 | expected error:XTDE1380, actual error:XPDY0002 | misc/error (1) |
| 39 | 1 | expected error:XTDE1380, actual value | misc/error (1) |
| 40 | 1 | expected error:XTDE3160, actual error:XTSE0010 | fn/system-property (1) |

6 smaller buckets (6 tests) are not listed.

### Failing tests grouped by actual error

Up to 12 test names per group; the complete list is in `results.csv`.

- **value** (115): `as/as-1303`, `as/as-1304`, `attribute/attribute-0004`, `attribute/attribute-0601`, `attribute-set/attribute-set-1508`, `attribute-set/attribute-set-1509`, `attribute-set/attribute-set-1802`, `avt/avt-1205`, `backwards/backwards-038`, `backwards/backwards-041`, `base-uri/base-uri-024`, `base-uri/base-uri-046`, and 103 more
- **error:XPST0003** (5): `for-each-group/for-each-group-084`, `function/function-0302`, `id/id-041`, `match/match-248`, `match/match-254`
- **error:XTSE0010** (4): `collations/collations-0128`, `number/number-1004`, `sequence/sequence-0132`, `system-property/system-property-022`
- **error:XTSE0080** (4): `backwards/backwards-046`, `choose/choose-0202`, `disable-output-escaping/doe-0409`, `for-each-group/for-each-group-091`
- **error:XTSE0090** (4): `function/function-1902`, `output/output-0724`, `output/output-0725`, `output/output-0726`
- **error:FOAR0002** (3): `format-number/format-number-047`, `math/math-3311`, `math/math-3315`
- **error:XPDY0002** (3): `error/error-1270a`, `error/error-1370a`, `error/error-1380a`
- **error:XTTE0590** (3): `error/error-0600a`, `error/error-0610a`, `error/error-0610c`
- **error:XPTY0004** (2): `backwards/backwards-042`, `xpath-compat/xpath-compat-0102`
- **error:FODC0002** (1): `collection/collection-002`
- **error:FONS0004** (1): `choose/choose-0106`
- **error:FOUT1170** (1): `unparsed-text/unparsed-text-2002`
- **error:XTDE0040** (1): `format-number/format-number-070`
- **error:XTDE0420** (1): `namespace/namespace-3005`
- **error:XTDE1425** (1): `docbook/docbook-001`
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
| 1 | `skip-list: exceeds the per-test timeout; slow regex over a huge Unicode` | misc/regex-classes (1) |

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
| misc/regex-classes | 91 | 28 | 1 | 0 | 75.8 % |
| misc/error | 378 | 15 | 3 | 183 | 95.5 % |
| misc/embedded-stylesheet | 4 | 10 | 4 | 0 | 22.2 % |
| attr/as | 102 | 2 | 7 | 93 | 91.9 % |
| attr/match | 103 | 7 | 0 | 184 | 93.6 % |
| misc/backwards | 41 | 5 | 0 | 1 | 89.1 % |
| expr/math | 148 | 5 | 0 | 6 | 96.7 % |
| fn/collection | 2 | 1 | 3 | 0 | 33.3 % |
| insn/for-each-group | 52 | 4 | 0 | 29 | 92.9 % |
| decl/function | 46 | 4 | 0 | 60 | 92.0 % |
| fn/id | 39 | 3 | 1 | 0 | 90.7 % |
| misc/initial-template | 3 | 2 | 2 | 4 | 42.9 % |
| insn/message | 22 | 4 | 0 | 19 | 84.6 % |
| misc/regex-syntax-xslt20 | 983 | 4 | 0 | 0 | 99.6 % |
| decl/strip-space | 18 | 4 | 0 | 8 | 81.8 % |
| decl/attribute-set | 43 | 3 | 0 | 4 | 93.5 % |
| insn/construct-node | 30 | 3 | 0 | 1 | 90.9 % |
| attr/disable-output-escaping | 6 | 1 | 2 | 23 | 66.7 % |
| type/namespace | 202 | 3 | 0 | 19 | 98.5 % |
| decl/output | 138 | 3 | 0 | 91 | 97.9 % |
| fn/system-property | 13 | 1 | 2 | 11 | 81.2 % |
| fn/unparsed-text | 3 | 3 | 0 | 0 | 50.0 % |
| attr/version | 31 | 2 | 1 | 1 | 91.2 % |
| attr/xpath-default-namespace | 18 | 1 | 2 | 5 | 85.7 % |
| insn/attribute | 21 | 2 | 0 | 7 | 91.3 % |
| attr/avt | 30 | 1 | 1 | 3 | 93.8 % |
| fn/base-uri | 46 | 2 | 0 | 7 | 95.8 % |
| insn/choose | 52 | 2 | 0 | 1 | 96.3 % |
| insn/copy | 73 | 2 | 0 | 73 | 97.3 % |
| misc/docbook | 0 | 2 | 0 | 2 | 0.0 % |
| fn/format-number | 68 | 2 | 0 | 4 | 97.1 % |
| insn/number | 258 | 2 | 0 | 11 | 99.2 % |
| fn/resolve-uri | 19 | 2 | 0 | 3 | 90.5 % |
| attr/select | 151 | 2 | 0 | 5 | 98.7 % |
| type/type | 57 | 1 | 1 | 20 | 96.6 % |
| fn/unparsed-entity-uri | 4 | 2 | 0 | 6 | 66.7 % |
| attr/use-when | 78 | 2 | 0 | 22 | 97.5 % |
| expr/xpath-compat | 16 | 2 | 0 | 0 | 88.9 % |
| misc/bug | 85 | 1 | 0 | 0 | 98.8 % |
| decl/character-map | 28 | 1 | 0 | 0 | 96.6 % |
| misc/collations | 41 | 1 | 0 | 1 | 97.6 % |
| type/date | 97 | 1 | 0 | 40 | 99.0 % |
| fn/format-date-en | 32 | 0 | 1 | 0 | 97.0 % |
| decl/import-schema | 0 | 0 | 1 | 204 | 0.0 % |
| insn/result-document | 79 | 1 | 0 | 74 | 98.8 % |
| insn/sequence | 87 | 1 | 0 | 4 | 98.9 % |
| decl/variable | 101 | 1 | 0 | 6 | 99.0 % |
| misc/whitespace | 27 | 1 | 0 | 0 | 96.4 % |
| fn/accessor | 37 | 0 | 0 | 16 | 100.0 % |
| insn/analyze-string | 45 | 0 | 0 | 13 | 100.0 % |
| insn/apply-templates | 42 | 0 | 0 | 8 | 100.0 % |
| expr/axes | 202 | 0 | 0 | 0 | 100.0 % |
| type/boolean | 112 | 0 | 0 | 0 | 100.0 % |
| misc/built-in-templates | 4 | 0 | 0 | 2 | 100.0 % |
| insn/call-template | 35 | 0 | 0 | 7 | 100.0 % |
| expr/castable | 4 | 0 | 0 | 5 | 100.0 % |
| misc/catalog | 2 | 0 | 0 | 11 | 100.0 % |
| fn/core-function | 90 | 0 | 0 | 0 | 100.0 % |
| fn/current | 1 | 0 | 0 | 0 | 100.0 % |
| expr/data-manipulation | 28 | 0 | 0 | 0 | 100.0 % |
| fn/deep-equal | 2 | 0 | 0 | 0 | 100.0 % |
| fn/document | 61 | 0 | 0 | 3 | 100.0 % |
| insn/element | 19 | 0 | 0 | 10 | 100.0 % |
| expr/expression | 104 | 0 | 0 | 1 | 100.0 % |
| fn/extension-functions | 5 | 0 | 0 | 2 | 100.0 % |
| expr/for | 4 | 0 | 0 | 0 | 100.0 % |
| fn/format-date | 37 | 0 | 0 | 3 | 100.0 % |
| fn/function-available | 7 | 0 | 0 | 3 | 100.0 % |
| decl/import | 39 | 0 | 0 | 3 | 100.0 % |
| decl/include | 15 | 0 | 0 | 1 | 100.0 % |
| misc/initial-mode | 4 | 0 | 0 | 1 | 100.0 % |
| fn/key | 89 | 0 | 0 | 10 | 100.0 % |
| insn/lre | 26 | 0 | 0 | 9 | 100.0 % |
| attr/mode | 33 | 0 | 0 | 136 | 100.0 % |
| decl/namespace-alias | 26 | 0 | 0 | 0 | 100.0 % |
| insn/next-match | 28 | 0 | 0 | 12 | 100.0 % |
| type/node | 32 | 0 | 0 | 0 | 100.0 % |
| expr/nodetest | 3 | 0 | 0 | 35 | 100.0 % |
| fn/normalize-unicode | 18 | 0 | 0 | 0 | 100.0 % |
| decl/param | 26 | 0 | 0 | 5 | 100.0 % |
| expr/path | 10 | 0 | 0 | 0 | 100.0 % |
| fn/position | 209 | 0 | 0 | 2 | 100.0 % |
| expr/predicate | 55 | 0 | 0 | 2 | 100.0 % |
| misc/regex | 49 | 0 | 0 | 16 | 100.0 % |
| fn/root | 10 | 0 | 0 | 0 | 100.0 % |
| insn/sort | 74 | 0 | 0 | 6 | 100.0 % |
| type/string | 133 | 0 | 0 | 3 | 100.0 % |
| attr/strip-type-annotations | 3 | 0 | 0 | 24 | 100.0 % |
| decl/template | 6 | 0 | 0 | 0 | 100.0 % |
| insn/try | 5 | 0 | 0 | 37 | 100.0 % |
| attr/tunnel | 54 | 0 | 0 | 4 | 100.0 % |
| fn/type-available | 2 | 0 | 0 | 5 | 100.0 % |
| attr/validation | 6 | 0 | 0 | 61 | 100.0 % |
| insn/xsl-document | 25 | 0 | 0 | 0 | 100.0 % |
| misc/xslt-compat | 13 | 0 | 0 | 0 | 100.0 % |

137 further test sets contain only out-of-scope tests and are not listed (for example: attr/declared-modes, attr/expand-text, attr/package-version, attr/shadow, attr/static, attr/streamable, decl/accept, decl/accumulator).
