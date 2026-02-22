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
| passing | 5102 | 34.9 % |
| failing | 851 | 5.8 % |
| not runnable | 1491 | 10.2 % |
| out of scope | 7157 | 49.0 % |
| **all** | **14601** | |

XSLT 2.0 (bucket A) scope (passing + failing + not runnable) is **7444** tests. Of those, **5102** pass (68.5 %), **851** fail, **1491** are not runnable. Of the tests the engine can actually run, 85.7 % pass.

## By area

Area is the first directory of the test set in the catalog (`insn/sort` is area `insn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| misc | 1436 | 359 | 1469 | 1389 | 4653 |
| strm | 0 | 0 | 0 | 2542 | 2542 |
| insn | 901 | 93 | 0 | 711 | 1705 |
| attr | 509 | 124 | 13 | 871 | 1517 |
| decl | 442 | 60 | 1 | 855 | 1358 |
| fn | 659 | 151 | 7 | 427 | 1244 |
| type | 614 | 24 | 1 | 217 | 856 |
| expr | 541 | 40 | 0 | 145 | 726 |

## Failing tests (run, but wrong result)

851 tests fail. The full list with details is in `results.csv`; the tables below group them by cause.

### Failure buckets by expected versus actual outcome

`expected` is the assertion kind that failed (or `error` for a test that expects an error code), `actual` is `value` (a result was produced), `error:CODE`, `not-implemented` (the engine rejected a construct it does not implement), `crash: ...` or `timeout`.

| # | Tests | Expected | Actual | Examples |
| --: | --: | --- | --- | --- |
| 1 | 163 | assert-xml | value | `accessor/accessor-006`, `accessor/accessor-024`, `accessor/accessor-028` |
| 2 | 122 | assert | not-implemented | `analyze-string/analyze-string-096`, `regex-classes/regex-classes-001`, `regex-classes/regex-classes-002` |
| 3 | 101 | assert-xml | error:XPST0017 | `accessor/accessor-036`, `analyze-string/analyze-string-077`, `analyze-string/analyze-string-080` |
| 4 | 67 | assert-xml | not-implemented | `analyze-string/analyze-string-002`, `analyze-string/analyze-string-005`, `analyze-string/analyze-string-006` |
| 5 | 53 | assert | error:XPST0017 | `as/as-0141`, `axes/axes-057`, `axes/axes-058` |
| 6 | 43 | assert | value | `attribute/attribute-0601`, `base-uri/base-uri-014`, `choose/choose-0107` |
| 7 | 43 | assert-xml | error:XPTY0004 | `backwards/backwards-020`, `backwards/backwards-021`, `backwards/backwards-022` |
| 8 | 39 | error:FORX0002 | value | `regex-syntax-xslt20/regex-syntax-xslt20-0754`, `regex-syntax-xslt20/regex-syntax-xslt20-0766`, `regex-syntax-xslt20/regex-syntax-xslt20-0845` |
| 9 | 27 | error | not-implemented | `analyze-string/analyze-string-001`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-042` |
| 10 | 21 | assert | error:FORX0002 | `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102` |
| 11 | 20 | assert-xml | error:XTSE0010 | `choose/choose-0604`, `collations/collations-0128`, `namespace/namespace-0912` |
| 12 | 15 | error:XTSE0090 | value | `as/as-1601`, `error/error-0090a`, `error/error-0090b` |
| 13 | 9 | all-of | not-implemented | `analyze-string/analyze-string-007`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-064` |
| 14 | 6 | error:XTSE0010 | value | `error/error-0010t`, `error/error-0090h`, `error/error-0090i` |
| 15 | 6 | error:XTSE1660 | value | `validation/validation-0101`, `validation/validation-0102a`, `validation/validation-0103a` |
| 16 | 4 | assert-xml | error:FORG0001 | `backwards/backwards-030`, `bug/bug-6201`, `expression/expression-4302` |
| 17 | 4 | error:XTSE0260 | value | `error/error-0260a`, `error/error-0260b`, `error/error-0260c` |
| 18 | 4 | serialization-matches | error:XTSE0080 | `disable-output-escaping/doe-0409`, `output/output-0724`, `output/output-0725` |
| 19 | 3 | assert-xml | error:XTSE0165 | `use-when/use-when-0113`, `use-when/use-when-0218`, `use-when/use-when-0224` |
| 20 | 3 | error:XTDE1390 | error:XPST0017 | `error/error-1390a`, `error/error-1390b`, `error/error-1390c` |
| 21 | 3 | error:XTDE1400 | error:XPST0017 | `error/error-1400a`, `error/error-1400b`, `error/error-1400c` |
| 22 | 3 | error:XTSE0120 | value | `embedded-stylesheet/embedded-stylesheet-018`, `error/error-0120a`, `error/error-0120b` |
| 23 | 2 | assert | error:XPST0003 | `match/match-248`, `match/match-254` |
| 24 | 2 | assert | error:XTSE0010 | `variable/variable-4802`, `whitespace/whitespace-014` |
| 25 | 2 | assert | error:XTSE0080 | `backwards/backwards-046`, `for-each-group/for-each-group-091` |
| 26 | 2 | assert-string-value | value | `message/message-0304`, `version/version-017` |
| 27 | 2 | assert-xml | error:FOAR0002 | `format-number/format-number-047`, `math/math-3311` |
| 28 | 2 | error:XPDY0002 | value | `strip-space/strip-space-023`, `use-when/use-when-0123` |
| 29 | 2 | error:XPDY0050 | value | `sequence/sequence-0135`, `sequence/sequence-0136` |
| 30 | 2 | error:XPST0003 | value | `error/error-XPST0003o`, `use-when/use-when-0423` |
| 31 | 2 | error:XPST0008 | value | `use-when/use-when-0124`, `use-when/use-when-0131` |
| 32 | 2 | error:XPST0017 | value | `use-when/use-when-0126`, `use-when/use-when-0127a` |
| 33 | 2 | error:XTDE0060 | value | `initial-template/initial-template-002a`, `initial-template/initial-template-003a` |
| 34 | 2 | error:XTDE0440 | value | `error/error-0440a`, `error/error-0440b` |
| 35 | 2 | error:XTDE0610 | error:XTTE0590 | `error/error-0610a`, `error/error-0610c` |
| 36 | 2 | error:XTDE1270 | value | `error/error-1270b`, `error/error-1270c` |
| 37 | 2 | error:XTDE1370 | error:XPST0017 | `error/error-1370a`, `error/error-1370b` |
| 38 | 2 | error:XTDE1380 | error:XPST0017 | `error/error-1380a`, `error/error-1380b` |
| 39 | 2 | error:XTDE1400 | value | `extension-functions/extension-functions-0103`, `extension-functions/extension-functions-0104` |
| 40 | 2 | error:XTDE1440 | error:XPST0017 | `error/error-1440a`, `error/error-1440b` |

52 smaller buckets (56 tests) are not listed.

### Failure buckets by first unimplemented construct

The engine rejects constructs it does not implement yet (`XTSE0010 ... not implemented yet`, `XPST0017` for missing XSLT functions). The first such message of a test is its bucket; a test that fails for another reason is bucketed by expected versus actual outcome. Each bucket is a work item: implement the construct and the whole bucket moves.

| # | Tests | Cause | Main test sets |
| --: | --: | --- | --- |
| 1 | 177 | XTSE0010 xsl:analyze-string not implemented yet | misc/regex-classes (120), insn/analyze-string (43), misc/error (5), misc/regex (4) |
| 2 | 163 | expected assert-xml, actual value | attr/use-when (30), fn/base-uri (28), misc/collations (11), misc/embedded-stylesheet (9) |
| 3 | 61 | XPST0017 unknown function document#1 | fn/document (24), fn/key (6), attr/as (4), attr/select (4) |
| 4 | 43 | expected assert, actual value | misc/regex-syntax-xslt20 (25), expr/math (3), decl/strip-space (3), attr/strip-type-annotations (3) |
| 5 | 43 | expected assert-xml, actual error:XPTY0004 | misc/backwards (11), expr/xpath-compat (10), fn/format-number (6), type/boolean (4) |
| 6 | 39 | expected error:FORX0002, actual value | misc/regex-syntax-xslt20 (39) |
| 7 | 32 | XTSE0010 xsl:namespace-alias not implemented yet | decl/namespace-alias (25), misc/bug (3), misc/error (3), decl/import (1) |
| 8 | 21 | XPST0017 unknown function generate-id#1 | fn/key (4), fn/root (4), expr/axes (3), expr/expression (3) |
| 9 | 21 | expected assert, actual error:FORX0002 | misc/regex-syntax-xslt20 (21) |
| 10 | 20 | expected assert-xml, actual error:XTSE0010 | attr/version (8), misc/whitespace (5), insn/try (3), insn/choose (1) |
| 11 | 19 | XPST0017 unknown function system-property#1 | fn/system-property (12), attr/version (4), fn/core-function (1), fn/format-number (1) |
| 12 | 17 | XPST0017 unknown function document#2 | fn/document (14), fn/resolve-uri (2), misc/bug (1) |
| 13 | 15 | expected error:XTSE0090, actual value | misc/error (9), decl/function (2), decl/param (2), attr/as (1) |
| 14 | 13 | XTSE0010 xsl:fallback not implemented yet | attr/use-when (6), attr/version (4), misc/xslt-compat (3) |
| 15 | 6 | XPST0017 unknown function unparsed-entity-uri#1 | fn/unparsed-entity-uri (6) |
| 16 | 6 | expected error:XTSE0010, actual value | misc/error (3), decl/import (2), attr/use-when (1) |
| 17 | 6 | expected error:XTSE1660, actual value | attr/validation (6) |
| 18 | 5 | XPST0017 unknown function function-available#1 | fn/function-available (4), attr/use-when (1) |
| 19 | 5 | XPST0017 unknown function function-available#2 | fn/function-available (3), decl/function (2) |
| 20 | 4 | XPST0017 unknown function generate-id#0 | fn/key (2), misc/bug (1), type/namespace (1) |
| 21 | 4 | expected assert-xml, actual error:FORG0001 | misc/backwards (1), misc/bug (1), expr/expression (1), expr/xpath-compat (1) |
| 22 | 4 | expected error:XTSE0260, actual value | misc/error (4) |
| 23 | 4 | expected serialization-matches, actual error:XTSE0080 | decl/output (3), attr/disable-output-escaping (1) |
| 24 | 3 | XPST0017 unknown function unparsed-text#1 | fn/unparsed-text (2), insn/message (1) |
| 25 | 3 | XPST0017 unknown function unparsed-text#2 | fn/unparsed-text (2), fn/normalize-unicode (1) |
| 26 | 3 | expected assert-xml, actual error:XTSE0165 | attr/use-when (3) |
| 27 | 3 | expected error:XTDE1390, actual error:XPST0017 | misc/error (3) |
| 28 | 3 | expected error:XTDE1400, actual error:XPST0017 | misc/error (3) |
| 29 | 3 | expected error:XTSE0120, actual value | misc/error (2), misc/embedded-stylesheet (1) |
| 30 | 2 | XPST0017 unknown function element-available#1 | decl/function (1), insn/try (1) |
| 31 | 2 | XPST0017 unknown function regex-group#1 | insn/analyze-string (2) |
| 32 | 2 | XPST0017 unknown function type-available#1 | fn/type-available (2) |
| 33 | 2 | expected assert, actual error:XPST0003 | attr/match (2) |
| 34 | 2 | expected assert, actual error:XTSE0010 | decl/variable (1), misc/whitespace (1) |
| 35 | 2 | expected assert, actual error:XTSE0080 | misc/backwards (1), insn/for-each-group (1) |
| 36 | 2 | expected assert-string-value, actual value | insn/message (1), attr/version (1) |
| 37 | 2 | expected assert-xml, actual error:FOAR0002 | fn/format-number (1), expr/math (1) |
| 38 | 2 | expected error:XPDY0002, actual value | decl/strip-space (1), attr/use-when (1) |
| 39 | 2 | expected error:XPDY0050, actual value | insn/sequence (2) |
| 40 | 2 | expected error:XPST0003, actual value | misc/error (1), attr/use-when (1) |

69 smaller buckets (83 tests) are not listed.

### Failing tests grouped by actual error

Up to 12 test names per group; the complete list is in `results.csv`.

- **value** (318): `accessor/accessor-006`, `accessor/accessor-024`, `accessor/accessor-028`, `as/as-1303`, `as/as-1304`, `as/as-1601`, `attribute/attribute-0004`, `attribute/attribute-0601`, `attribute/attribute-0806`, `attribute-set/attribute-set-0107`, `attribute-set/attribute-set-1508`, `attribute-set/attribute-set-1509`, and 306 more
- **not-implemented** (226): `analyze-string/analyze-string-001`, `analyze-string/analyze-string-002`, `analyze-string/analyze-string-003`, `analyze-string/analyze-string-005`, `analyze-string/analyze-string-006`, `analyze-string/analyze-string-007`, `analyze-string/analyze-string-008`, `analyze-string/analyze-string-012`, `analyze-string/analyze-string-033`, `analyze-string/analyze-string-034`, `analyze-string/analyze-string-042`, `analyze-string/analyze-string-045`, and 214 more
- **error:XPST0017** (173): `accessor/accessor-036`, `analyze-string/analyze-string-077`, `analyze-string/analyze-string-080`, `as/as-0136`, `as/as-0137`, `as/as-0138`, `as/as-0141`, `axes/axes-057`, `axes/axes-058`, `axes/axes-064`, `backwards/backwards-014`, `bug/bug-2501`, and 161 more
- **error:XPTY0004** (44): `backwards/backwards-020`, `backwards/backwards-021`, `backwards/backwards-022`, `backwards/backwards-024`, `backwards/backwards-025`, `backwards/backwards-026`, `backwards/backwards-028`, `backwards/backwards-029`, `backwards/backwards-033`, `backwards/backwards-041`, `backwards/backwards-042`, `boolean/boolean-069`, and 32 more
- **error:XTSE0010** (31): `choose/choose-0604`, `collations/collations-0128`, `error/error-0047a`, `error/error-0170b`, `error/error-0190b`, `error/error-0880a`, `error/error-0940a`, `namespace/namespace-0912`, `number/number-1004`, `param/param-0110`, `sequence/sequence-0132`, `system-property/system-property-022`, and 19 more
- **error:FORX0002** (21): `regex-syntax-xslt20/regex-syntax-xslt20-0056`, `regex-syntax-xslt20/regex-syntax-xslt20-0086`, `regex-syntax-xslt20/regex-syntax-xslt20-0102`, `regex-syntax-xslt20/regex-syntax-xslt20-0379`, `regex-syntax-xslt20/regex-syntax-xslt20-0380`, `regex-syntax-xslt20/regex-syntax-xslt20-0381`, `regex-syntax-xslt20/regex-syntax-xslt20-0382`, `regex-syntax-xslt20/regex-syntax-xslt20-0383`, `regex-syntax-xslt20/regex-syntax-xslt20-0384`, `regex-syntax-xslt20/regex-syntax-xslt20-0385`, `regex-syntax-xslt20/regex-syntax-xslt20-0386`, `regex-syntax-xslt20/regex-syntax-xslt20-0387`, and 9 more
- **error:XTSE0080** (7): `backwards/backwards-046`, `choose/choose-0202`, `disable-output-escaping/doe-0409`, `for-each-group/for-each-group-091`, `output/output-0724`, `output/output-0725`, `output/output-0726`
- **error:FORG0001** (4): `backwards/backwards-030`, `bug/bug-6201`, `expression/expression-4302`, `xpath-compat/xpath-compat-0601`
- **error:XTSE0165** (4): `include/include-0101`, `use-when/use-when-0113`, `use-when/use-when-0218`, `use-when/use-when-0224`
- **error:FOAR0002** (3): `format-number/format-number-047`, `math/math-3311`, `math/math-3315`
- **error:XPST0003** (3): `id/id-041`, `match/match-248`, `match/match-254`
- **error:XTTE0590** (3): `error/error-0600a`, `error/error-0610a`, `error/error-0610c`
- **error:XTSE0350** (2): `avt/avt-1202`, `error/error-0370a`
- **error:FOAR0001** (1): `xpath-compat/xpath-compat-0104`
- **error:FODC0002** (1): `collection/collection-002`
- **error:FONS0004** (1): `choose/choose-0106`
- **error:XPDY0002** (1): `error/error-1270a`
- **error:XPST0008** (1): `use-when/use-when-0221`
- **error:XTDE0040** (1): `param/param-0701`
- **error:XTDE0420** (1): `namespace/namespace-3005`
- **error:XTSE0020** (1): `strip-space/strip-space-025`
- **error:XTSE0808** (1): `error/error-1430a`
- **error:XTSE0870** (1): `use-when/use-when-0205`
- **error:XTSE1570** (1): `character-map/character-map-026`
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
| misc/error | 323 | 70 | 3 | 183 | 81.6 % |
| attr/use-when | 24 | 56 | 0 | 22 | 30.0 % |
| insn/analyze-string | 0 | 45 | 0 | 13 | 0.0 % |
| fn/document | 22 | 39 | 0 | 3 | 36.1 % |
| fn/base-uri | 19 | 29 | 0 | 7 | 39.6 % |
| decl/namespace-alias | 1 | 25 | 0 | 0 | 3.8 % |
| attr/version | 13 | 20 | 1 | 1 | 38.2 % |
| misc/backwards | 26 | 20 | 0 | 1 | 56.5 % |
| expr/xpath-compat | 2 | 16 | 0 | 0 | 11.1 % |
| misc/embedded-stylesheet | 3 | 11 | 4 | 0 | 16.7 % |
| fn/system-property | 1 | 13 | 2 | 11 | 6.2 % |
| attr/as | 97 | 7 | 7 | 93 | 87.4 % |
| fn/key | 76 | 13 | 0 | 10 | 85.4 % |
| misc/bug | 74 | 12 | 0 | 0 | 86.0 % |
| misc/collations | 30 | 12 | 0 | 1 | 71.4 % |
| type/namespace | 195 | 10 | 0 | 19 | 95.1 % |
| attr/select | 143 | 10 | 0 | 5 | 93.5 % |
| insn/sequence | 78 | 10 | 0 | 4 | 88.6 % |
| misc/whitespace | 19 | 9 | 0 | 0 | 67.9 % |
| expr/axes | 194 | 8 | 0 | 0 | 96.0 % |
| fn/format-number | 62 | 8 | 0 | 4 | 88.6 % |
| decl/function | 42 | 8 | 0 | 60 | 84.0 % |
| misc/xslt-compat | 5 | 8 | 0 | 0 | 38.5 % |
| insn/for-each-group | 49 | 7 | 0 | 29 | 87.5 % |
| fn/function-available | 0 | 7 | 0 | 3 | 0.0 % |
| attr/match | 103 | 7 | 0 | 184 | 93.6 % |
| attr/xpath-default-namespace | 14 | 5 | 2 | 5 | 66.7 % |
| attr/avt | 26 | 5 | 1 | 3 | 81.2 % |
| expr/expression | 98 | 6 | 0 | 1 | 94.2 % |
| expr/math | 147 | 6 | 0 | 6 | 96.1 % |
| insn/message | 20 | 6 | 0 | 19 | 76.9 % |
| misc/regex | 43 | 6 | 0 | 16 | 87.8 % |
| fn/resolve-uri | 15 | 6 | 0 | 3 | 71.4 % |
| fn/unparsed-entity-uri | 0 | 6 | 0 | 6 | 0.0 % |
| fn/unparsed-text | 0 | 6 | 0 | 0 | 0.0 % |
| attr/validation | 0 | 6 | 0 | 61 | 0.0 % |
| type/boolean | 107 | 5 | 0 | 0 | 95.5 % |
| fn/extension-functions | 0 | 5 | 0 | 2 | 0.0 % |
| fn/id | 38 | 4 | 1 | 0 | 88.4 % |
| insn/number | 255 | 5 | 0 | 11 | 98.1 % |
| decl/strip-space | 17 | 5 | 0 | 8 | 77.3 % |
| type/type | 54 | 4 | 1 | 20 | 91.5 % |
| decl/variable | 97 | 5 | 0 | 6 | 95.1 % |
| fn/accessor | 33 | 4 | 0 | 16 | 89.2 % |
| decl/attribute-set | 42 | 4 | 0 | 4 | 91.3 % |
| insn/choose | 50 | 4 | 0 | 1 | 92.6 % |
| fn/collection | 2 | 1 | 3 | 0 | 33.3 % |
| insn/construct-node | 29 | 4 | 0 | 1 | 87.9 % |
| misc/initial-template | 3 | 2 | 2 | 4 | 42.9 % |
| decl/param | 22 | 4 | 0 | 5 | 84.6 % |
| expr/predicate | 51 | 4 | 0 | 2 | 92.7 % |
| fn/root | 6 | 4 | 0 | 0 | 60.0 % |
| type/string | 129 | 4 | 0 | 3 | 97.0 % |
| insn/try | 1 | 4 | 0 | 37 | 20.0 % |
| attr/tunnel | 50 | 4 | 0 | 4 | 92.6 % |
| insn/attribute | 20 | 3 | 0 | 7 | 87.0 % |
| insn/copy | 72 | 3 | 0 | 73 | 96.0 % |
| attr/disable-output-escaping | 6 | 1 | 2 | 23 | 66.7 % |
| decl/import | 36 | 3 | 0 | 3 | 92.3 % |
| decl/output | 138 | 3 | 0 | 91 | 97.9 % |
| attr/strip-type-annotations | 0 | 3 | 0 | 24 | 0.0 % |
| misc/catalog | 0 | 2 | 0 | 11 | 0.0 % |
| decl/character-map | 27 | 2 | 0 | 0 | 93.1 % |
| misc/docbook | 0 | 2 | 0 | 2 | 0.0 % |
| fn/type-available | 0 | 2 | 0 | 5 | 0.0 % |
| fn/core-function | 89 | 1 | 0 | 0 | 98.9 % |
| type/date | 97 | 1 | 0 | 40 | 99.0 % |
| fn/format-date | 36 | 1 | 0 | 3 | 97.3 % |
| fn/format-date-en | 32 | 0 | 1 | 0 | 97.0 % |
| decl/import-schema | 0 | 0 | 1 | 204 | 0.0 % |
| decl/include | 14 | 1 | 0 | 1 | 93.3 % |
| fn/normalize-unicode | 17 | 1 | 0 | 0 | 94.4 % |
| fn/position | 208 | 1 | 0 | 2 | 99.5 % |
| insn/result-document | 79 | 1 | 0 | 74 | 98.8 % |
| insn/xsl-document | 24 | 1 | 0 | 0 | 96.0 % |
| insn/apply-templates | 42 | 0 | 0 | 8 | 100.0 % |
| misc/built-in-templates | 4 | 0 | 0 | 2 | 100.0 % |
| insn/call-template | 35 | 0 | 0 | 7 | 100.0 % |
| expr/castable | 4 | 0 | 0 | 5 | 100.0 % |
| fn/current | 1 | 0 | 0 | 0 | 100.0 % |
| expr/data-manipulation | 28 | 0 | 0 | 0 | 100.0 % |
| fn/deep-equal | 2 | 0 | 0 | 0 | 100.0 % |
| insn/element | 19 | 0 | 0 | 10 | 100.0 % |
| expr/for | 4 | 0 | 0 | 0 | 100.0 % |
| misc/initial-mode | 4 | 0 | 0 | 1 | 100.0 % |
| insn/lre | 26 | 0 | 0 | 9 | 100.0 % |
| attr/mode | 33 | 0 | 0 | 136 | 100.0 % |
| insn/next-match | 28 | 0 | 0 | 12 | 100.0 % |
| type/node | 32 | 0 | 0 | 0 | 100.0 % |
| expr/nodetest | 3 | 0 | 0 | 35 | 100.0 % |
| expr/path | 10 | 0 | 0 | 0 | 100.0 % |
| insn/sort | 74 | 0 | 0 | 6 | 100.0 % |
| decl/template | 6 | 0 | 0 | 0 | 100.0 % |

137 further test sets contain only out-of-scope tests and are not listed (for example: attr/declared-modes, attr/expand-text, attr/package-version, attr/shadow, attr/static, attr/streamable, decl/accept, decl/accumulator).
