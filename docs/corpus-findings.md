# Corpus findings

Findings of the stylesheet corpus ([testing.md](testing.md), "Stylesheet corpus"; `tests/Xslt.Transform.Tests/Corpus`), 2026-11-17. Each disagreement between the hand-derived expectation and the engine was checked against the specification. Most were errors of the stylesheet (the engine was right); one was an engine bug; two are decisions worth knowing.

## Bugs

| ID | Finding | Status |
| --- | --- | --- |
| CF1 | A namespaced error code raised by `fn:error(QName('urn:app', 'E01'))` lost its namespace in `xsl:catch`: `$err:code` was `Q{}E01` and `errors="app:E01"`, `app:*` and `Q{urn:app}E01` did not match, so the error escaped the `xsl:try` (code was kept only in the local part, a gap noted in the old comment of `ErrorCodes.CodeOf`). `fn:error` already stores the full name in `XPathErrorException.ErrorName`; `CodeOf` ignored it. | Fixed (error path only, `src/Xslt.Transform/Instructions/Message.cs`); corpus case `17-try-catch-validation`, repros in `CorpusFindingsTests` |

## Spec doubts and decisions (no code change)

| ID | Observation | Verdict |
| --- | --- | --- |
| CF2 | `fn:abs(-2)` and `xs:QName('fn:abs')` in a stylesheet need `xmlns:fn` to be declared (XPST0081 / FONS0004); the `err` prefix likewise (XPST0081). XPath 3.1 lists `fn` among the predeclared prefixes, but XSLT 3.0 builds the static context from the in-scope namespaces of the element. | Not changed: the XSLT rule is the more conservative reading and the W3C suite passes; a stylesheet that declares the prefixes works everywhere. Doubt: low |
| CF3 | The default `MaxRecursionDepth` of the Restricted policy is 2000 template and function calls; a 3000 deep tail-recursive named template (`sum 1..n`, a common idiom for loops in XSLT 1.0 stylesheets) ends in `XSEC0002`. Legacy (no limits) runs 5000 deep. | By design (SEC limits); case `37-deep-recursion-legacy` documents both sides. Hosts running old stylesheets that loop by recursion need `Limits` raised, or `xsl:iterate`/`for-each` |

## Engine right, stylesheet wrong (kept as notes, each cost a round of analysis)

- `match="@* | node()"` next to `match="comment()"` is an ambiguous rule match (both priority -0.5): the engine's `WarningHandler` warning is correct; real stylesheets give the override a `priority`.
- `analyze-string` raises FORX0003 when the *pattern* can match the empty string (`(,|^)([^,]*)`), not only when a particular match is empty.
- `@v lt 0` on an untyped attribute is a type error (value comparison casts to `xs:string`), `xs:integer(@v) lt 0` is right.
- An accumulator is only applicable to the initial source document when `xsl:mode use-accumulators` names it (XTDE3362 otherwise); `accumulator-before` of a node with a start-phase rule already includes that node's own rule (use `phase="end"` for a before/after difference).
- A map in a variable with content (`<xsl:variable name="m"><xsl:map>`) is XTDE0450; the variable needs `as="map(*)"`.
- The newline after `<!DOCTYPE html>` is not normative in the HTML output method; the corpus comparison ignores it.
