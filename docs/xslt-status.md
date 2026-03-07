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
| passing | 5875 | 40.2 % |
| failing | 82 | 0.6 % |
| not runnable | 1487 | 10.2 % |
| out of scope | 7157 | 49.0 % |
| **all** | **14601** | |

XSLT 2.0 (bucket A) scope (passing + failing + not runnable) is **7444** tests. Of those, **5875** pass (78.9 %), **82** fail, **1487** are not runnable. Of the tests the engine can actually run, 98.6 % pass.

## By area

Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| misc | 1757 | 41 | 1466 | 1389 | 4653 |
| strm | 0 | 0 | 0 | 2542 | 2542 |
| insn | 982 | 11 | 1 | 711 | 1705 |
| attr | 628 | 8 | 10 | 871 | 1517 |
| decl | 494 | 9 | 0 | 855 | 1358 |
| fn | 804 | 6 | 7 | 427 | 1244 |
| type | 634 | 5 | 0 | 217 | 856 |
| expr | 576 | 2 | 3 | 145 | 726 |

## Failing tests (run, but wrong result)

82 tests fail. The full list with details is in `results.csv`; the tables below group them by cause.

### Failure buckets by expected versus actual outcome

`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), `error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.

| # | Tests | Expected | Actual | Examples |
| --: | --: | --- | --- | --- |
| 1 | 42 | assert | value | `attribute/attribute-0601`, `docbook/docbook-002`, `math/math-3303` |
| 2 | 16 | assert-xml | value | `as/as-1303`, `as/as-1304`, `attribute-set/attribute-set-1508` |
| 3 | 4 | assert | error:XPST0003 | `for-each-group/for-each-group-084`, `function/function-0302`, `match/match-248` |
| 4 | 2 | error:XTDE0060 | value | `initial-template/initial-template-002a`, `initial-template/initial-template-003a` |
| 5 | 1 | assert | error:FONS0004 | `choose/choose-0106` |
| 6 | 1 | assert | error:XTDE0040 | `format-number/format-number-070` |
| 7 | 1 | assert | error:XTDE1425 | `docbook/docbook-001` |
| 8 | 1 | assert | error:XTSE0010 | `collection/collection-005` |
| 9 | 1 | assert-string-value | value | `version/version-017` |
| 10 | 1 | assert-xml | error:XPST0003 | `id/id-041` |
| 11 | 1 | assert-xml | error:XTSE0010 | `collations/collations-0128` |
| 12 | 1 | assert-xml | error:XTSE0090 | `function/function-1902` |
| 13 | 1 | assert-xml | error:XTTE0570 | `namespace/namespace-0912` |
| 14 | 1 | error:XPTY0004 | value | `type/type-0168a` |
| 15 | 1 | error:XTDE0047 | value | `error/error-0047a` |
| 16 | 1 | error:XTDE3160 | error:XTSE0010 | `system-property/system-property-022` |
| 17 | 1 | error:XTRE1160 | value | `error/error-1160a` |
| 18 | 1 | error:XTSE0090 | value | `function/function-0119a` |
| 19 | 1 | error:XTTE0570 | error:XTSE0010 | `sequence/sequence-0132` |
| 20 | 1 | error:XTTE0990 | error:XTSE0010 | `number/number-1004` |
| 21 | 1 | serialization-matches | error:XPST0003 | `disable-output-escaping/doe-0409` |
| 22 | 1 | serialization-matches | error:XTSE1570 | `character-map/character-map-026` |

### Failure buckets by first unimplemented construct

The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. Each bucket is a work item: implement the construct and the whole bucket moves.

| # | Tests | Cause | Main test sets |
| --: | --: | --- | --- |
| 1 | 42 | expected assert, actual value | misc/regex-classes (28), expr/math (2), misc/regex-syntax-xslt20 (2), decl/strip-space (2) |
| 2 | 16 | expected assert-xml, actual value | attr/as (2), decl/attribute-set (2), misc/embedded-stylesheet (2), insn/for-each-group (2) |
| 3 | 4 | expected assert, actual error:XPST0003 | attr/match (2), insn/for-each-group (1), decl/function (1) |
| 4 | 2 | expected error:XTDE0060, actual value | misc/initial-template (2) |
| 5 | 1 | expected assert, actual error:FONS0004 | insn/choose (1) |
| 6 | 1 | expected assert, actual error:XTDE0040 | fn/format-number (1) |
| 7 | 1 | expected assert, actual error:XTDE1425 | misc/docbook (1) |
| 8 | 1 | expected assert, actual error:XTSE0010 | fn/collection (1) |
| 9 | 1 | expected assert-string-value, actual value | attr/version (1) |
| 10 | 1 | expected assert-xml, actual error:XPST0003 | fn/id (1) |
| 11 | 1 | expected assert-xml, actual error:XTSE0010 | misc/collations (1) |
| 12 | 1 | expected assert-xml, actual error:XTSE0090 | decl/function (1) |
| 13 | 1 | expected assert-xml, actual error:XTTE0570 | type/namespace (1) |
| 14 | 1 | expected error:XPTY0004, actual value | type/type (1) |
| 15 | 1 | expected error:XTDE0047, actual value | misc/error (1) |
| 16 | 1 | expected error:XTDE3160, actual error:XTSE0010 | fn/system-property (1) |
| 17 | 1 | expected error:XTRE1160, actual value | misc/error (1) |
| 18 | 1 | expected error:XTSE0090, actual value | decl/function (1) |
| 19 | 1 | expected error:XTTE0570, actual error:XTSE0010 | insn/sequence (1) |
| 20 | 1 | expected error:XTTE0990, actual error:XTSE0010 | insn/number (1) |
| 21 | 1 | expected serialization-matches, actual error:XPST0003 | attr/disable-output-escaping (1) |
| 22 | 1 | expected serialization-matches, actual error:XTSE1570 | decl/character-map (1) |

### Failing tests grouped by actual error

Up to 12 test names per group; the complete list is in `results.csv`.

- **value** (65): `as/as-1303`, `as/as-1304`, `attribute/attribute-0601`, `attribute-set/attribute-set-1508`, `attribute-set/attribute-set-1509`, `backwards/backwards-041`, `bug/bug-1402`, `date/date-064`, `docbook/docbook-002`, `embedded-stylesheet/embedded-stylesheet-001`, `embedded-stylesheet/embedded-stylesheet-004`, `error/error-0047a`, and 53 more
- **error:XPST0003** (6): `disable-output-escaping/doe-0409`, `for-each-group/for-each-group-084`, `function/function-0302`, `id/id-041`, `match/match-248`, `match/match-254`
- **error:XTSE0010** (5): `collations/collations-0128`, `collection/collection-005`, `number/number-1004`, `sequence/sequence-0132`, `system-property/system-property-022`
- **error:FONS0004** (1): `choose/choose-0106`
- **error:XTDE0040** (1): `format-number/format-number-070`
- **error:XTDE1425** (1): `docbook/docbook-001`
- **error:XTSE0090** (1): `function/function-1902`
- **error:XTSE1570** (1): `character-map/character-map-026`
- **error:XTTE0570** (1): `namespace/namespace-0912`

## Not runnable (in scope, skipped)

| Tests | Reason | Test sets (top 5 by count) |
| --: | --- | --- |
| 1460 | `excluded: --exclude-set` | misc/unicode-90 (1460) |
| 5 | `dependency: backwards_compatibility (absent required)` | misc/initial-template (2), fn/system-property (2), attr/version (1) |
| 4 | `dependency: year_component_values=support negative year (absent required)` | attr/as (4) |
| 4 | `dependency: disabling_output_escaping (absent required)` | attr/disable-output-escaping (2), misc/error (2) |
| 3 | `dependency: year_component_values=support year above 9999 (absent required)` | attr/as (3) |
| 3 | `dependency: maximum_number_of_decimal_digits=50` | expr/math (3) |
| 2 | `dependency: maximum_number_of_decimal_digits=60` | fn/format-number (2) |
| 1 | `env: packages are not supported` | fn/collection (1) |
| 1 | `dependency: ignore_doc_failure (absent required)` | misc/error (1) |
| 1 | `env: environment expression 'parse-xml('<root/>')' failed: XPST0017: XPST0017: Unknown function pars` | fn/id (1) |
| 1 | `dependency: maximum_number_of_decimal_digits=101` | insn/number (1) |
| 1 | `skip-list: exceeds the per-test timeout; slow regex over a huge Unicode` | misc/regex-classes (1) |
| 1 | `dependency: available_documents=https://www.w3.org/Consortium/mission.html` | fn/unparsed-text (1) |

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
| attr/as | 102 | 2 | 7 | 93 | 91.9 % |
| misc/error | 391 | 2 | 3 | 183 | 98.7 % |
| expr/math | 148 | 2 | 3 | 6 | 96.7 % |
| misc/initial-template | 3 | 2 | 2 | 4 | 42.9 % |
| attr/disable-output-escaping | 6 | 1 | 2 | 23 | 66.7 % |
| insn/for-each-group | 53 | 3 | 0 | 29 | 94.6 % |
| fn/format-number | 67 | 1 | 2 | 4 | 95.7 % |
| decl/function | 47 | 3 | 0 | 60 | 94.0 % |
| insn/message | 23 | 3 | 0 | 19 | 88.5 % |
| type/namespace | 202 | 3 | 0 | 19 | 98.5 % |
| fn/system-property | 13 | 1 | 2 | 11 | 81.2 % |
| decl/attribute-set | 44 | 2 | 0 | 4 | 95.7 % |
| fn/collection | 4 | 1 | 1 | 0 | 66.7 % |
| misc/docbook | 0 | 2 | 0 | 2 | 0.0 % |
| misc/embedded-stylesheet | 16 | 2 | 0 | 0 | 88.9 % |
| fn/id | 41 | 1 | 1 | 0 | 95.3 % |
| attr/match | 108 | 2 | 0 | 184 | 98.2 % |
| insn/number | 258 | 1 | 1 | 11 | 99.2 % |
| misc/regex-syntax-xslt20 | 985 | 2 | 0 | 0 | 99.8 % |
| decl/strip-space | 20 | 2 | 0 | 8 | 90.9 % |
| fn/unparsed-text | 4 | 1 | 1 | 0 | 66.7 % |
| attr/version | 32 | 1 | 1 | 1 | 94.1 % |
| insn/attribute | 22 | 1 | 0 | 7 | 95.7 % |
| misc/backwards | 45 | 1 | 0 | 1 | 97.8 % |
| misc/bug | 85 | 1 | 0 | 0 | 98.8 % |
| decl/character-map | 28 | 1 | 0 | 0 | 96.6 % |
| insn/choose | 53 | 1 | 0 | 1 | 98.1 % |
| misc/collations | 41 | 1 | 0 | 1 | 97.6 % |
| type/date | 97 | 1 | 0 | 40 | 99.0 % |
| fn/resolve-uri | 20 | 1 | 0 | 3 | 95.2 % |
| insn/result-document | 79 | 1 | 0 | 74 | 98.8 % |
| insn/sequence | 87 | 1 | 0 | 4 | 98.9 % |
| type/type | 58 | 1 | 0 | 20 | 98.3 % |
| attr/use-when | 79 | 1 | 0 | 22 | 98.8 % |
| decl/variable | 101 | 1 | 0 | 6 | 99.0 % |
| attr/xpath-default-namespace | 20 | 1 | 0 | 5 | 95.2 % |
| fn/accessor | 37 | 0 | 0 | 16 | 100.0 % |
| insn/analyze-string | 45 | 0 | 0 | 13 | 100.0 % |
| insn/apply-templates | 42 | 0 | 0 | 8 | 100.0 % |
| attr/avt | 32 | 0 | 0 | 3 | 100.0 % |
| expr/axes | 202 | 0 | 0 | 0 | 100.0 % |
| fn/base-uri | 48 | 0 | 0 | 7 | 100.0 % |
| type/boolean | 112 | 0 | 0 | 0 | 100.0 % |
| misc/built-in-templates | 4 | 0 | 0 | 2 | 100.0 % |
| insn/call-template | 35 | 0 | 0 | 7 | 100.0 % |
| expr/castable | 4 | 0 | 0 | 5 | 100.0 % |
| misc/catalog | 2 | 0 | 0 | 11 | 100.0 % |
| insn/construct-node | 33 | 0 | 0 | 1 | 100.0 % |
| insn/copy | 75 | 0 | 0 | 73 | 100.0 % |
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
| fn/format-date-en | 33 | 0 | 0 | 0 | 100.0 % |
| fn/function-available | 7 | 0 | 0 | 3 | 100.0 % |
| decl/import | 39 | 0 | 0 | 3 | 100.0 % |
| decl/import-schema | 1 | 0 | 0 | 204 | 100.0 % |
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
| decl/output | 141 | 0 | 0 | 91 | 100.0 % |
| decl/param | 26 | 0 | 0 | 5 | 100.0 % |
| expr/path | 10 | 0 | 0 | 0 | 100.0 % |
| fn/position | 209 | 0 | 0 | 2 | 100.0 % |
| expr/predicate | 55 | 0 | 0 | 2 | 100.0 % |
| misc/regex | 49 | 0 | 0 | 16 | 100.0 % |
| fn/root | 10 | 0 | 0 | 0 | 100.0 % |
| attr/select | 153 | 0 | 0 | 5 | 100.0 % |
| insn/sort | 74 | 0 | 0 | 6 | 100.0 % |
| type/string | 133 | 0 | 0 | 3 | 100.0 % |
| attr/strip-type-annotations | 3 | 0 | 0 | 24 | 100.0 % |
| decl/template | 6 | 0 | 0 | 0 | 100.0 % |
| insn/try | 5 | 0 | 0 | 37 | 100.0 % |
| attr/tunnel | 54 | 0 | 0 | 4 | 100.0 % |
| fn/type-available | 2 | 0 | 0 | 5 | 100.0 % |
| fn/unparsed-entity-uri | 6 | 0 | 0 | 6 | 100.0 % |
| attr/validation | 6 | 0 | 0 | 61 | 100.0 % |
| misc/whitespace | 28 | 0 | 0 | 0 | 100.0 % |
| expr/xpath-compat | 18 | 0 | 0 | 0 | 100.0 % |
| insn/xsl-document | 25 | 0 | 0 | 0 | 100.0 % |
| misc/xslt-compat | 13 | 0 | 0 | 0 | 100.0 % |

137 further test sets contain only out-of-scope tests and are not listed (for example: attr/declared-modes, attr/expand-text, attr/package-version, attr/shadow, attr/static, attr/streamable, decl/accept, decl/accumulator).
