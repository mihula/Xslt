# QT3 failures summary

`total=220 passed=210 failed=9 (assert-fail=9 engine-crash=0 timeout=0) skipped=1`

## Top 50 failure buckets (expected -> actual)

| # | count | expected | actual | examples |
|--:|--:|---|---|---|
| 1 | 4 | assert-count | error:XPST0017 | map-get/map-get-100, map-merge/map-merge-012, map-merge/map-merge-027 |
| 2 | 2 | assert-deep-eq | error:XPST0017 | map-find/map-find-101, map-find/map-find-102 |
| 3 | 2 | assert-string-value | value | map-call/map-call-017, map-get/map-get-017 |
| 4 | 1 | assert-true | value | map-contains/map-contains-017 |

## Worst 30 test sets by failed count

| test-set | failed | run |
|---|--:|--:|
| map-find | 2 | 12 |
| map-get | 2 | 32 |
| map-merge | 2 | 32 |
| map-call | 1 | 26 |
| map-contains | 1 | 26 |
| map-put | 1 | 19 |

## Skips by reason (top 40)

| count | reason |
|--:|---|
| 1 | dep:spec=XQ31+ |
