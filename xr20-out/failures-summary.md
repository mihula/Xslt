# XSLT failures summary

`buckets: A=7444 B=630 C=6525 D=0 E=2 total=14601`

`total=14601 passed=5904 failed=59 (assert-fail=59 engine-crash=0 timeout=0) skipped=8638 (outside bucket A=7157, bucket A not run=1481)`

## Top 50 failure buckets (expected -> actual)

| # | count | expected | actual | examples |
|--:|--:|---|---|---|
| 1 | 37 | assert | value | attribute/attribute-0601, docbook/docbook-002, namespace/namespace-3301 |
| 2 | 6 | assert-xml | value | as/as-1303, as/as-1304, attribute-set/attribute-set-1508 |
| 3 | 4 | assert | error:XPST0003 | for-each-group/for-each-group-084, function/function-0302, match/match-248 |
| 4 | 1 | assert | error:XTSE0010 | collection/collection-005 |
| 5 | 1 | assert | error:XTDE1425 | docbook/docbook-001 |
| 6 | 1 | assert | error:XTDE0040 | format-number/format-number-070 |
| 7 | 1 | assert-xml | error:XTSE0010 | collations/collations-0128 |
| 8 | 1 | assert-xml | error:XTSE0090 | function/function-1902 |
| 9 | 1 | assert-xml | error:XPST0003 | id/id-041 |
| 10 | 1 | assert-xml | error:XTTE0570 | namespace/namespace-0912 |
| 11 | 1 | error:XTDE3160 | error:XTSE0010 | system-property/system-property-022 |
| 12 | 1 | error:XTTE0570 | error:XTSE0010 | sequence/sequence-0132 |
| 13 | 1 | error:XTTE0990 | error:XTSE0010 | number/number-1004 |
| 14 | 1 | serialization-matches | error:XTSE1570 | character-map/character-map-026 |
| 15 | 1 | serialization-matches | error:XPST0003 | disable-output-escaping/doe-0409 |

## Worst 30 test sets by failed count

| test-set | failed | run |
|---|--:|--:|
| regex-classes | 28 | 119 |
| as | 2 | 104 |
| attribute-set | 2 | 46 |
| docbook | 2 | 2 |
| for-each-group | 2 | 56 |
| function | 2 | 50 |
| match | 2 | 110 |
| namespace | 2 | 205 |
| regex-syntax-xslt20 | 2 | 987 |
| strip-space | 2 | 22 |
| attribute | 1 | 23 |
| character-map | 1 | 29 |
| collations | 1 | 42 |
| collection | 1 | 5 |
| disable-output-escaping | 1 | 7 |
| format-number | 1 | 70 |
| id | 1 | 42 |
| number | 1 | 260 |
| sequence | 1 | 88 |
| system-property | 1 | 14 |
| unparsed-text | 1 | 5 |
| variable | 1 | 102 |
| xpath-default-namespace | 1 | 21 |

## Skips by reason (top 40)

| count | reason |
|--:|---|
| 6525 | bucket C: XSLT 3.0 only |
| 1460 | excluded: --exclude-set |
| 581 | bucket B: needs schema_aware |
| 44 | bucket B: needs XML_1.1 |
| 5 | dependency: backwards_compatibility (absent required) |
| 4 | dependency: year_component_values=support negative year (absent required) |
| 4 | dependency: disabling_output_escaping (absent required) |
| 3 | dependency: year_component_values=support year above 9999 (absent required) |
| 3 | bucket B: needs XSD_1.1+schema_aware |
| 2 | bucket E: contradictory spec dependencies |
| 1 | env: packages are not supported |
| 1 | bucket B: needs XSD_1.1 |
| 1 | dependency: ignore_doc_failure (absent required) |
| 1 | bucket B: needs higher_order_functions |
| 1 | env: environment expression 'parse-xml('<root/>')' failed: XPST0017: XPST0017: Unknown function parse-xml#1 |
| 1 | skip-list: exceeds the per-test timeout; slow regex over a huge Unicode class |
| 1 | dependency: available_documents=https://www.w3.org/Consortium/mission.html |
