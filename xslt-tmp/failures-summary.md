# XSLT failures summary

`buckets: A=7444 B=630 C=6525 D=0 E=2 total=14601`

`total=1 passed=0 failed=1 (assert-fail=1 engine-crash=0 timeout=0) skipped=0 (outside bucket A=0, bucket A not run=0)`

## Top 50 failure buckets (expected -> actual)

| # | count | expected | actual | examples |
|--:|--:|---|---|---|
| 1 | 1 | assert-xml | value | namespace-alias/namespace-alias-1901 |

## Worst 30 test sets by failed count

| test-set | failed | run |
|---|--:|--:|
| namespace-alias | 1 | 1 |

## Skips by reason (top 40)

| count | reason |
|--:|---|
