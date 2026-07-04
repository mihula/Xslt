# XSLT failures summary

`buckets: F=9827 G=2494 H=133 B=1027 D=1118 E=2 total=14601`

`total=14601 passed=10876 failed=81 (assert-fail=78 engine-crash=0 timeout=3) skipped=3644 (outside bucket F=2147, bucket F not run=1497)`

## Top 50 failure buckets (expected -> actual)

| # | count | expected | actual | examples |
|--:|--:|---|---|---|
| 1 | 35 | assert | value | copy/copy-1221, current-output-uri/current-output-uri-008, element/element-0306 |
| 2 | 30 | assert-xml | value | accumulator/accumulator-054, as/as-1303, as/as-1304 |
| 3 | 3 | assert | error:FODC0002 | merge/merge-097, merge/merge-097s, merge/merge-097sf |
| 4 | 2 | assert | timeout | regex-classes/regex-classes-004, regex-classes/regex-classes-006 |
| 5 | 2 | error:XTDE3365 | error:XQDY0137 | si-fork/si-fork-814, sx-MapExpr/sx-MapExpr-007 |
| 6 | 1 | assert | error:XTMM9000 | docbook/docbook-001 |
| 7 | 1 | assert | error:XPTY0004 | evaluate/evaluate-048 |
| 8 | 1 | assert-xml | timeout | number/number-2502 |
| 9 | 1 | error:XPTY0004 | error:XTDE0040 | accumulator/accumulator-038 |
| 10 | 1 | error:XTDE3245 | error:XTSE1650 | json-to-xml/json-to-xml-typed-010 |
| 11 | 1 | error:XTDE3350 | value | accumulator/accumulator-061 |
| 12 | 1 | error:XTDE3490 | error:XTDE2220 | merge/merge-077 |
| 13 | 1 | error:XTSE0800 | error:XTSE0085 | extension-functions/extension-functions-0105 |
| 14 | 1 | error:XTSE3050 | error:XTSE0020 | package/package-022err |

## Worst 30 test sets by failed count

| test-set | failed | run |
|---|--:|--:|
| regex-classes | 28 | 119 |
| sf-snapshot | 9 | 24 |
| merge | 5 | 105 |
| use-package | 4 | 54 |
| accumulator | 3 | 103 |
| as | 2 | 105 |
| attribute-set | 2 | 49 |
| number | 2 | 271 |
| on-non-empty | 2 | 14 |
| regex | 2 | 65 |
| si-fork | 2 | 44 |
| su-absorbing | 2 | 35 |
| copy | 1 | 132 |
| current-output-uri | 1 | 17 |
| docbook | 1 | 4 |
| element | 1 | 29 |
| evaluate | 1 | 43 |
| extension-functions | 1 | 7 |
| for-each-group | 1 | 81 |
| function | 1 | 104 |
| json-to-xml | 1 | 53 |
| package | 1 | 72 |
| sf-reverse | 1 | 2 |
| si-copy-of | 1 | 20 |
| si-for-each | 1 | 20 |
| source-document | 1 | 41 |
| sx-MapExpr | 1 | 15 |
| sx-UnionExpr | 1 | 74 |
| system-property | 1 | 25 |
| unparsed-text | 1 | 5 |

## Skips by reason (top 40)

| count | reason |
|--:|---|
| 1460 | excluded: --exclude-set |
| 1118 | bucket D: XSLT 1.0 only (at level 30: not XSLT 3.0) |
| 681 | bucket B: needs schema_aware |
| 247 | bucket B: needs schema_aware+streaming |
| 64 | bucket B: needs XML_1.1 |
| 26 | bucket B: needs streaming |
| 7 | dependency: year_component_values=support year above 9999 (absent required) |
| 6 | dependency: year_component_values=support negative year (absent required) |
| 6 | dependency: backwards_compatibility (absent required) |
| 5 | dependency: disabling_output_escaping (absent required) |
| 5 | bucket B: needs XSD_1.1 |
| 3 | bucket B: needs XSD_1.1+schema_aware |
| 2 | dependency: year_component_values=support year zero (absent required) |
| 2 | dependency: default_html_version=5 |
| 2 | bucket E: contradictory spec dependencies |
| 2 | env: validated source (unsupported) |
| 1 | env: xinclude source (unsupported) |
| 1 | bucket B: needs XML_1.1+schema_aware |
| 1 | dependency: extension-function=Q{http://relaxng.org/ns/structure/1.0}schema-report#1 |
| 1 | dependency: ignore_doc_failure (absent required) |
| 1 | dependency: XPath_3.1 (absent required) |
| 1 | skip-list: exceeds the per-test timeout; slow regex over a huge Unicode class |
| 1 | unsupported-assert: assert-type (unsupported assertion kind) |
| 1 | dependency: available_documents=https://www.w3.org/Consortium/mission.html |
