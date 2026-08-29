# QT3 conformance status

Generated 2026-11-12 by `tools/qt3-status.py` from `qt3-results/results.csv` (`tools/Qt3Runner`). Regenerate after every conformance change (commands at the top of the script and in [testing.md](testing.md)). Do not edit by hand. The XQuery 3.1 level (`Qt3Runner --xquery 31`, 30,329 passes, 8 documented failures) is reported in [conformance.md](conformance.md) and [xquery-support.md](xquery-support.md); this report covers the XPath 2.0 gate only.

Every test falls into exactly one class:

| Class | Meaning |
| --- | --- |
| **passing** | the engine ran it and the verdict matched |
| **failing** | the engine ran it and the verdict did not match: a real defect (or a feature that is not implemented yet) |
| **not runnable** | in scope for XPath 2.0 but skipped: unsupported feature, environment or assertion kind the runner cannot handle, missing Unicode/collation data |
| **out of scope** | targets another language or version (XQuery, XPath 3.x, XSD 1.1, higher-order functions, ...) |

## Summary

| Class | Tests | Share of all |
| --- | --: | --: |
| passing | 15212 | 47.8 % |
| failing | 0 | 0.0 % |
| not runnable | 157 | 0.5 % |
| out of scope | 16452 | 51.7 % |
| **all** | **31821** | |

XPath 2.0 scope (passing + failing + not runnable) is **15369** tests. Of those, **15212** pass (99.0 %), **0** fail, **157** are not runnable. Of the tests the engine can actually run, 100.0 % pass.

## By area

Area is the first part of the test-set name (`fn-abs` is area `fn`).

| Area | Passing | Failing | Not runnable | Out of scope | All |
| --- | --: | --: | --: | --: | --: |
| prod | 5875 | 0 | 16 | 6316 | 12207 |
| fn | 5594 | 0 | 118 | 5423 | 11135 |
| op | 3306 | 0 | 23 | 1037 | 4366 |
| app | 336 | 0 | 0 | 1821 | 2157 |
| misc | 31 | 0 | 0 | 840 | 871 |
| method | 0 | 0 | 0 | 343 | 343 |
| map | 0 | 0 | 0 | 220 | 220 |
| array | 0 | 0 | 0 | 209 | 209 |
| xs | 70 | 0 | 0 | 94 | 164 |
| math | 0 | 0 | 0 | 149 | 149 |

## Failing tests (run, but wrong result)

None. Every in-scope test the engine can run passes.

## Not runnable (in scope, skipped)

| Tests | Reason | Test sets (top 5 by count) |
| --: | --- | --- |
| 70 | `env: environment imports a schema (unsupported)` | fn-local-name-from-QName (14), fn-namespace-uri-from-QName (12), op-intersect (8), op-union (8), op-except (7) |
| 28 | `dep:feature=advanced-uca-fallback` | fn-compare (7), fn-contains (7), fn-starts-with (4), fn-substring-after (4), fn-ends-with (3) |
| 17 | `dep:feature=schemaImport` | fn-nilled (15), fn-local-name-from-QName (1), fn-namespace-uri-from-QName (1) |
| 15 | `dep:feature=staticTyping` | prod-AxisStep.static-typing (15) |
| 7 | `dep:feature=non_empty_sequence_collection` | fn-collection (7) |
| 7 | `dep:feature=schemaValidation` | fn-normalize-space (4), fn-string-length (2), fn-string (1) |
| 5 | `dep:feature=non_unicode_codepoint_collation` | fn-deep-equal (2), fn-compare (1), fn-substring-after (1), fn-substring-before (1) |
| 2 | `dep:unicode-version=7.0` | fn-lower-case (1), fn-upper-case (1) |
| 2 | `dep:unicode-normalization-form=FULLY-NORMALIZED` | fn-normalize-unicode (2) |
| 1 | `dep:feature=directory-as-collection-uri` | fn-collection (1) |
| 1 | `dep:unicode-normalization-form=NFD` | fn-normalize-unicode (1) |
| 1 | `dep:unicode-normalization-form=NFKD` | fn-normalize-unicode (1) |
| 1 | `dep:unicode-normalization-form=NFKC` | fn-normalize-unicode (1) |

## Out of scope (other languages and versions)

| Tests | Reason |
| --: | --- |
| 6730 | `dep:spec=XQ10+` |
| 3981 | `dep:spec=XP30+ XQ30+` |
| 2372 | `dep:spec=XP31+ XQ31+` |
| 1135 | `dep:spec=XQ30+` |
| 784 | `dep:spec=XQ31+` |
| 346 | `dep:spec=XP30+ XQ10+` |
| 337 | `dep:spec=XP31+ XQ31+ XT30+` |
| 247 | `dep:feature=higherOrderFunctions` |
| 143 | `dep:feature=serialization` |
| 125 | `dep:spec=XQ31+ XP31+` |
| 84 | `dep:spec=XP31 XQ31` |
| 73 | `dep:xsd-version=1.1` |
| 30 | `dep:spec=XP30+` |
| 24 | `dep:spec=XQ10` |
| 16 | `dep:spec=XQ30+ XP30+` |
| 8 | `dep:xml-version=1.1` |
| 7 | `dep:spec=XQ10+ XP30+` |
| 3 | `xquery-prolog` |
| 3 | `dep:spec=XQ10 XQ30` |
| 2 | `dep:xml-version=1.0:4-` |
| 1 | `dep:spec=XP31+` |
| 1 | `dep:spec=XP30 XQ30` |

## By test set

Only sets that have at least one in-scope test (passing, failing or not runnable). Sets with failing or not-runnable tests come first.

| Test set | Passing | Failing | Not runnable | Out of scope | Pass rate (of in-scope) |
| --- | --: | --: | --: | --: | --: |
| fn-local-name-from-QName | 12 | 0 | 15 | 1 | 44.4 % |
| fn-nilled | 7 | 0 | 15 | 42 | 31.8 % |
| prod-AxisStep.static-typing | 0 | 0 | 15 | 0 | 0.0 % |
| fn-namespace-uri-from-QName | 12 | 0 | 13 | 5 | 48.0 % |
| fn-collection | 17 | 0 | 8 | 8 | 68.0 % |
| fn-compare | 57 | 0 | 8 | 31 | 87.7 % |
| op-intersect | 21 | 0 | 8 | 46 | 72.4 % |
| op-union | 20 | 0 | 8 | 54 | 71.4 % |
| fn-contains | 35 | 0 | 7 | 33 | 83.3 % |
| op-except | 18 | 0 | 7 | 47 | 72.0 % |
| fn-local-name | 35 | 0 | 6 | 19 | 85.4 % |
| fn-element-with-id | 0 | 0 | 5 | 0 | 0.0 % |
| fn-normalize-unicode | 40 | 0 | 5 | 3 | 88.9 % |
| fn-substring-after | 36 | 0 | 5 | 14 | 87.8 % |
| fn-normalize-space | 35 | 0 | 4 | 0 | 89.7 % |
| fn-not | 76 | 0 | 4 | 3 | 95.0 % |
| fn-starts-with | 33 | 0 | 4 | 27 | 89.2 % |
| fn-string-length | 31 | 0 | 4 | 1 | 88.6 % |
| fn-substring-before | 35 | 0 | 4 | 15 | 89.7 % |
| fn-ends-with | 32 | 0 | 3 | 20 | 91.4 % |
| fn-deep-equal | 159 | 0 | 2 | 102 | 98.8 % |
| fn-prefix-from-QName | 25 | 0 | 2 | 0 | 92.6 % |
| fn-in-scope-prefixes | 8 | 0 | 1 | 53 | 88.9 % |
| fn-lower-case | 27 | 0 | 1 | 0 | 96.4 % |
| fn-string | 62 | 0 | 1 | 8 | 98.4 % |
| fn-upper-case | 28 | 0 | 1 | 0 | 96.6 % |
| prod-ValueComp | 88 | 0 | 1 | 12 | 98.9 % |
| app-FunctxFn | 334 | 0 | 0 | 168 | 100.0 % |
| app-UseCaseSEQ | 1 | 0 | 0 | 4 | 100.0 % |
| app-UseCaseSTRING | 1 | 0 | 0 | 3 | 100.0 % |
| fn-QName | 25 | 0 | 0 | 9 | 100.0 % |
| fn-abs | 183 | 0 | 0 | 5 | 100.0 % |
| fn-adjust-date-to-timezone | 37 | 0 | 0 | 4 | 100.0 % |
| fn-adjust-dateTime-to-timezone | 46 | 0 | 0 | 2 | 100.0 % |
| fn-adjust-time-to-timezone | 38 | 0 | 0 | 4 | 100.0 % |
| fn-avg | 237 | 0 | 0 | 2 | 100.0 % |
| fn-base-uri | 4 | 0 | 0 | 78 | 100.0 % |
| fn-boolean | 131 | 0 | 0 | 12 | 100.0 % |
| fn-ceiling | 87 | 0 | 0 | 7 | 100.0 % |
| fn-codepoint-equal | 30 | 0 | 0 | 6 | 100.0 % |
| fn-codepoints-to-string | 68 | 0 | 0 | 11 | 100.0 % |
| fn-concat | 95 | 0 | 0 | 1 | 100.0 % |
| fn-count | 74 | 0 | 0 | 242 | 100.0 % |
| fn-current-date | 26 | 0 | 0 | 0 | 100.0 % |
| fn-current-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-current-time | 24 | 0 | 0 | 0 | 100.0 % |
| fn-data | 45 | 0 | 0 | 20 | 100.0 % |
| fn-dateTime | 52 | 0 | 0 | 0 | 100.0 % |
| fn-day-from-date | 27 | 0 | 0 | 0 | 100.0 % |
| fn-day-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-days-from-duration | 31 | 0 | 0 | 0 | 100.0 % |
| fn-default-collation | 7 | 0 | 0 | 0 | 100.0 % |
| fn-distinct-values | 91 | 0 | 0 | 15 | 100.0 % |
| fn-doc | 38 | 0 | 0 | 7 | 100.0 % |
| fn-doc-available | 12 | 0 | 0 | 5 | 100.0 % |
| fn-document-uri | 13 | 0 | 0 | 41 | 100.0 % |
| fn-empty | 52 | 0 | 0 | 2 | 100.0 % |
| fn-encode-for-uri | 29 | 0 | 0 | 0 | 100.0 % |
| fn-error | 89 | 0 | 0 | 9 | 100.0 % |
| fn-escape-html-uri | 34 | 0 | 0 | 0 | 100.0 % |
| fn-exactly-one | 50 | 0 | 0 | 4 | 100.0 % |
| fn-exists | 56 | 0 | 0 | 2 | 100.0 % |
| fn-false | 24 | 0 | 0 | 1 | 100.0 % |
| fn-floor | 88 | 0 | 0 | 0 | 100.0 % |
| fn-hours-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-hours-from-duration | 31 | 0 | 0 | 0 | 100.0 % |
| fn-hours-from-time | 27 | 0 | 0 | 0 | 100.0 % |
| fn-id | 30 | 0 | 0 | 31 | 100.0 % |
| fn-idref | 24 | 0 | 0 | 30 | 100.0 % |
| fn-implicit-timezone | 27 | 0 | 0 | 0 | 100.0 % |
| fn-index-of | 53 | 0 | 0 | 0 | 100.0 % |
| fn-insert-before | 43 | 0 | 0 | 0 | 100.0 % |
| fn-iri-to-uri | 46 | 0 | 0 | 1 | 100.0 % |
| fn-lang | 36 | 0 | 0 | 10 | 100.0 % |
| fn-last | 54 | 0 | 0 | 15 | 100.0 % |
| fn-matches | 150 | 0 | 0 | 16 | 100.0 % |
| fn-max | 186 | 0 | 0 | 22 | 100.0 % |
| fn-min | 185 | 0 | 0 | 22 | 100.0 % |
| fn-minutes-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-minutes-from-duration | 32 | 0 | 0 | 0 | 100.0 % |
| fn-minutes-from-time | 27 | 0 | 0 | 0 | 100.0 % |
| fn-month-from-date | 27 | 0 | 0 | 0 | 100.0 % |
| fn-month-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-months-from-duration | 31 | 0 | 0 | 0 | 100.0 % |
| fn-name | 32 | 0 | 0 | 2 | 100.0 % |
| fn-namespace-uri | 15 | 0 | 0 | 18 | 100.0 % |
| fn-namespace-uri-for-prefix | 2 | 0 | 0 | 27 | 100.0 % |
| fn-node-name | 10 | 0 | 0 | 34 | 100.0 % |
| fn-number | 66 | 0 | 0 | 0 | 100.0 % |
| fn-one-or-more | 53 | 0 | 0 | 3 | 100.0 % |
| fn-position | 67 | 0 | 0 | 0 | 100.0 % |
| fn-remove | 51 | 0 | 0 | 0 | 100.0 % |
| fn-replace | 81 | 0 | 0 | 10 | 100.0 % |
| fn-resolve-QName | 8 | 0 | 0 | 23 | 100.0 % |
| fn-resolve-uri | 37 | 0 | 0 | 2 | 100.0 % |
| fn-reverse | 66 | 0 | 0 | 4 | 100.0 % |
| fn-root | 11 | 0 | 0 | 27 | 100.0 % |
| fn-round | 245 | 0 | 0 | 18 | 100.0 % |
| fn-round-half-to-even | 128 | 0 | 0 | 0 | 100.0 % |
| fn-seconds-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-seconds-from-duration | 32 | 0 | 0 | 0 | 100.0 % |
| fn-seconds-from-time | 27 | 0 | 0 | 0 | 100.0 % |
| fn-static-base-uri | 5 | 0 | 0 | 13 | 100.0 % |
| fn-string-join | 34 | 0 | 0 | 12 | 100.0 % |
| fn-string-to-codepoints | 44 | 0 | 0 | 0 | 100.0 % |
| fn-subsequence | 98 | 0 | 0 | 9 | 100.0 % |
| fn-substring | 48 | 0 | 0 | 0 | 100.0 % |
| fn-sum | 221 | 0 | 0 | 1 | 100.0 % |
| fn-timezone-from-date | 28 | 0 | 0 | 6 | 100.0 % |
| fn-timezone-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-timezone-from-time | 27 | 0 | 0 | 0 | 100.0 % |
| fn-tokenize | 49 | 0 | 0 | 18 | 100.0 % |
| fn-trace | 26 | 0 | 0 | 4 | 100.0 % |
| fn-translate | 42 | 0 | 0 | 2 | 100.0 % |
| fn-true | 24 | 0 | 0 | 1 | 100.0 % |
| fn-unordered | 40 | 0 | 0 | 3 | 100.0 % |
| fn-year-from-date | 27 | 0 | 0 | 0 | 100.0 % |
| fn-year-from-dateTime | 27 | 0 | 0 | 0 | 100.0 % |
| fn-years-from-duration | 31 | 0 | 0 | 0 | 100.0 % |
| fn-zero-or-one | 49 | 0 | 0 | 2 | 100.0 % |
| misc-AppendixA4 | 9 | 0 | 0 | 0 | 100.0 % |
| misc-ErrorsAndOptimization | 4 | 0 | 0 | 3 | 100.0 % |
| misc-Surrogates | 17 | 0 | 0 | 15 | 100.0 % |
| misc-XMLEdition | 1 | 0 | 0 | 18 | 100.0 % |
| op-QName-equal | 36 | 0 | 0 | 2 | 100.0 % |
| op-add-dayTimeDuration-to-date | 22 | 0 | 0 | 5 | 100.0 % |
| op-add-dayTimeDuration-to-dateTime | 24 | 0 | 0 | 3 | 100.0 % |
| op-add-dayTimeDuration-to-time | 24 | 0 | 0 | 2 | 100.0 % |
| op-add-dayTimeDurations | 24 | 0 | 0 | 37 | 100.0 % |
| op-add-yearMonthDuration-to-date | 24 | 0 | 0 | 3 | 100.0 % |
| op-add-yearMonthDuration-to-dateTime | 26 | 0 | 0 | 3 | 100.0 % |
| op-add-yearMonthDurations | 24 | 0 | 0 | 3 | 100.0 % |
| op-anyURI-equal | 22 | 0 | 0 | 0 | 100.0 % |
| op-anyURI-greater-than | 10 | 0 | 0 | 0 | 100.0 % |
| op-anyURI-less-than | 8 | 0 | 0 | 0 | 100.0 % |
| op-base64Binary-equal | 27 | 0 | 0 | 3 | 100.0 % |
| op-boolean-equal | 48 | 0 | 0 | 9 | 100.0 % |
| op-boolean-greater-than | 39 | 0 | 0 | 10 | 100.0 % |
| op-boolean-less-than | 39 | 0 | 0 | 10 | 100.0 % |
| op-concatenate | 54 | 0 | 0 | 0 | 100.0 % |
| op-date-equal | 39 | 0 | 0 | 8 | 100.0 % |
| op-date-greater-than | 39 | 0 | 0 | 9 | 100.0 % |
| op-date-less-than | 39 | 0 | 0 | 9 | 100.0 % |
| op-dateTime-equal | 63 | 0 | 0 | 10 | 100.0 % |
| op-dateTime-greater-than | 36 | 0 | 0 | 8 | 100.0 % |
| op-dateTime-less-than | 36 | 0 | 0 | 8 | 100.0 % |
| op-dayTimeDuration-greater-than | 28 | 0 | 0 | 30 | 100.0 % |
| op-dayTimeDuration-less-than | 28 | 0 | 0 | 18 | 100.0 % |
| op-divide-dayTimeDuration | 37 | 0 | 0 | 18 | 100.0 % |
| op-divide-dayTimeDuration-by-dayTimeDuration | 25 | 0 | 0 | 0 | 100.0 % |
| op-divide-yearMonthDuration | 28 | 0 | 0 | 3 | 100.0 % |
| op-divide-yearMonthDuration-by-yearMonthDuration | 23 | 0 | 0 | 0 | 100.0 % |
| op-duration-equal | 144 | 0 | 0 | 14 | 100.0 % |
| op-gDay-equal | 45 | 0 | 0 | 6 | 100.0 % |
| op-gMonth-equal | 39 | 0 | 0 | 6 | 100.0 % |
| op-gMonthDay-equal | 45 | 0 | 0 | 6 | 100.0 % |
| op-gYear-equal | 40 | 0 | 0 | 6 | 100.0 % |
| op-gYearMonth-equal | 40 | 0 | 0 | 6 | 100.0 % |
| op-hexBinary-equal | 32 | 0 | 0 | 3 | 100.0 % |
| op-is-same-node | 22 | 0 | 0 | 16 | 100.0 % |
| op-multiply-dayTimeDuration | 33 | 0 | 0 | 14 | 100.0 % |
| op-multiply-yearMonthDuration | 40 | 0 | 0 | 4 | 100.0 % |
| op-node-after | 26 | 0 | 0 | 9 | 100.0 % |
| op-node-before | 26 | 0 | 0 | 10 | 100.0 % |
| op-numeric-add | 131 | 0 | 0 | 24 | 100.0 % |
| op-numeric-divide | 119 | 0 | 0 | 21 | 100.0 % |
| op-numeric-equal | 178 | 0 | 0 | 24 | 100.0 % |
| op-numeric-greater-than | 92 | 0 | 0 | 26 | 100.0 % |
| op-numeric-integer-divide | 125 | 0 | 0 | 11 | 100.0 % |
| op-numeric-less-than | 154 | 0 | 0 | 29 | 100.0 % |
| op-numeric-mod | 113 | 0 | 0 | 11 | 100.0 % |
| op-numeric-multiply | 73 | 0 | 0 | 36 | 100.0 % |
| op-numeric-subtract | 106 | 0 | 0 | 13 | 100.0 % |
| op-numeric-unary-minus | 61 | 0 | 0 | 5 | 100.0 % |
| op-numeric-unary-plus | 52 | 0 | 0 | 3 | 100.0 % |
| op-string-equal | 9 | 0 | 0 | 6 | 100.0 % |
| op-string-greater-than | 9 | 0 | 0 | 0 | 100.0 % |
| op-string-less-than | 10 | 0 | 0 | 0 | 100.0 % |
| op-subtract-dateTimes | 30 | 0 | 0 | 0 | 100.0 % |
| op-subtract-dates | 30 | 0 | 0 | 0 | 100.0 % |
| op-subtract-dayTimeDuration-from-date | 21 | 0 | 0 | 2 | 100.0 % |
| op-subtract-dayTimeDuration-from-dateTime | 20 | 0 | 0 | 2 | 100.0 % |
| op-subtract-dayTimeDuration-from-time | 26 | 0 | 0 | 1 | 100.0 % |
| op-subtract-dayTimeDurations | 32 | 0 | 0 | 37 | 100.0 % |
| op-subtract-times | 33 | 0 | 0 | 0 | 100.0 % |
| op-subtract-yearMonthDuration-from-date | 23 | 0 | 0 | 2 | 100.0 % |
| op-subtract-yearMonthDuration-from-dateTime | 21 | 0 | 0 | 2 | 100.0 % |
| op-subtract-yearMonthDurations | 30 | 0 | 0 | 3 | 100.0 % |
| op-time-equal | 52 | 0 | 0 | 6 | 100.0 % |
| op-time-greater-than | 38 | 0 | 0 | 6 | 100.0 % |
| op-time-less-than | 38 | 0 | 0 | 6 | 100.0 % |
| op-to | 161 | 0 | 0 | 7 | 100.0 % |
| op-yearMonthDuration-greater-than | 28 | 0 | 0 | 6 | 100.0 % |
| op-yearMonthDuration-less-than | 28 | 0 | 0 | 6 | 100.0 % |
| prod-AxisStep | 230 | 0 | 0 | 119 | 100.0 % |
| prod-AxisStep.abbr | 21 | 0 | 0 | 2 | 100.0 % |
| prod-AxisStep.ancestor | 21 | 0 | 0 | 22 | 100.0 % |
| prod-AxisStep.ancestor-or-self | 21 | 0 | 0 | 10 | 100.0 % |
| prod-AxisStep.following | 21 | 0 | 0 | 5 | 100.0 % |
| prod-AxisStep.following-sibling | 21 | 0 | 0 | 12 | 100.0 % |
| prod-AxisStep.preceding | 17 | 0 | 0 | 15 | 100.0 % |
| prod-AxisStep.preceding-sibling | 18 | 0 | 0 | 10 | 100.0 % |
| prod-AxisStep.unabbr | 26 | 0 | 0 | 0 | 100.0 % |
| prod-CastExpr | 2724 | 0 | 0 | 54 | 100.0 % |
| prod-CastableExpr | 779 | 0 | 0 | 180 | 100.0 % |
| prod-Comment | 27 | 0 | 0 | 18 | 100.0 % |
| prod-ContextItemExpr | 43 | 0 | 0 | 2 | 100.0 % |
| prod-DirElemContent | 4 | 0 | 0 | 131 | 100.0 % |
| prod-DirectConstructor | 2 | 0 | 0 | 89 | 100.0 % |
| prod-ForClause | 75 | 0 | 0 | 114 | 100.0 % |
| prod-FunctionCall | 53 | 0 | 0 | 99 | 100.0 % |
| prod-GeneralComp.eq | 115 | 0 | 0 | 78 | 100.0 % |
| prod-GeneralComp.ge | 58 | 0 | 0 | 54 | 100.0 % |
| prod-GeneralComp.gt | 67 | 0 | 0 | 51 | 100.0 % |
| prod-GeneralComp.le | 57 | 0 | 0 | 51 | 100.0 % |
| prod-GeneralComp.lt | 71 | 0 | 0 | 62 | 100.0 % |
| prod-GeneralComp.ne | 89 | 0 | 0 | 51 | 100.0 % |
| prod-IfExpr | 27 | 0 | 0 | 15 | 100.0 % |
| prod-InstanceofExpr | 259 | 0 | 0 | 50 | 100.0 % |
| prod-LetClause | 1 | 0 | 0 | 88 | 100.0 % |
| prod-Literal | 118 | 0 | 0 | 56 | 100.0 % |
| prod-NameTest | 44 | 0 | 0 | 83 | 100.0 % |
| prod-NodeTest | 29 | 0 | 0 | 39 | 100.0 % |
| prod-OrExpr | 329 | 0 | 0 | 42 | 100.0 % |
| prod-ParenthesizedExpr | 14 | 0 | 0 | 6 | 100.0 % |
| prod-PathExpr | 13 | 0 | 0 | 15 | 100.0 % |
| prod-Predicate | 159 | 0 | 0 | 48 | 100.0 % |
| prod-QuantifiedExpr | 161 | 0 | 0 | 42 | 100.0 % |
| prod-ReturnClause | 15 | 0 | 0 | 6 | 100.0 % |
| prod-SequenceType | 21 | 0 | 0 | 0 | 100.0 % |
| prod-StepExpr | 3 | 0 | 0 | 55 | 100.0 % |
| prod-TreatExpr | 34 | 0 | 0 | 37 | 100.0 % |
| xs-anyURI | 13 | 0 | 0 | 4 | 100.0 % |
| xs-base64Binary | 39 | 0 | 0 | 0 | 100.0 % |
| xs-double | 2 | 0 | 0 | 3 | 100.0 % |
| xs-float | 3 | 0 | 0 | 3 | 100.0 % |
| xs-hexBinary | 1 | 0 | 0 | 0 | 100.0 % |
| xs-normalizedString | 6 | 0 | 0 | 1 | 100.0 % |
| xs-token | 6 | 0 | 0 | 1 | 100.0 % |

189 further test sets contain only out-of-scope tests and are not listed (for example: app-CatalogCheck, app-Demos, app-Duplicates, app-FunctxFunctx, app-UseCaseCompoundValues, app-UseCaseJSON, app-UseCaseNLP, app-UseCaseNS).
