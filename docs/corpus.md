# Stylesheet corpus

The corpus (`tests/Xslt.Transform.Tests/Corpus`, run by `CorpusTests`) is a set of real-world-style stylesheets written for this repository. How it is built and run is in [testing.md](testing.md), "Stylesheet corpus". This page lists the behaviours it documents that a stylesheet author is likely to meet, and the authoring rules that follow from the specification.

Run it with `dotnet test tests/Xslt.Transform.Tests -c Release --filter "FullyQualifiedName~Corpus"`. The expected output of every case is derived from the specification, not from the engine's output.

## Behaviours worth knowing

- **Predeclared prefixes.** `fn:abs(-2)`, `xs:QName('fn:abs')` and the `err` prefix in a stylesheet need the prefix declared with `xmlns:fn` and `xmlns:err`. XPath 3.1 lists `fn` among the predeclared prefixes, but XSLT 3.0 builds the static context from the in-scope namespaces of the element; the engine follows the XSLT rule (XPST0081 / FONS0004 without the declaration). A stylesheet that declares the prefixes works everywhere.
- **Recursion depth under Restricted.** The default `MaxRecursionDepth` of the Restricted policy is 2,000 template and function calls. A 3,000-deep tail-recursive named template (`sum 1..n`, the loop idiom of XSLT 1.0 stylesheets) ends in `XSEC0002`; under Legacy (no limits) it runs 5,000 deep. A host that runs old stylesheets that loop by recursion raises `Limits`, or the stylesheet uses `xsl:iterate` or `for-each`. Case `37-deep-recursion-legacy` documents both sides.

## Authoring rules the corpus confirmed

- `match="@* | node()"` next to `match="comment()"` is an ambiguous rule match (both priority -0.5); the `WarningHandler` warning is correct. Give the override a `priority`.
- `analyze-string` raises FORX0003 when the pattern can match the empty string (for example `(,|^)([^,]*)`), not only when a particular match is empty.
- `@v lt 0` on an untyped attribute is a type error (a value comparison casts to `xs:string`); write `xs:integer(@v) lt 0`.
- An accumulator is applicable to the initial source document only when `xsl:mode use-accumulators` names it (XTDE3362 otherwise). `accumulator-before` of a node with a start-phase rule already includes that node's own rule; use `phase="end"` to see a before/after difference.
- A map in a variable with content (`<xsl:variable name="m"><xsl:map>`) is XTDE0450; the variable needs `as="map(*)"`.
- The newline after `<!DOCTYPE html>` is not normative in the HTML output method; the corpus comparison ignores it.

## Known limitations

None open. A new disagreement between a hand-derived expectation and the engine is checked against the specification: either the stylesheet is corrected, or the behaviour is recorded here or fixed with a minimal repro in `CorpusRegressionTests`.
