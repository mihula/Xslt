# Roadmap

Status legend: **Done** (in the repository, covered by unit tests), **Planned** (not started), **Open** (known gap inside a finished phase). Nothing below the Phase 1 heading exists yet; the phase boundaries and contents are intentions, not commitments, and will change as the work teaches us things.

Long-term goal: a universal XSLT 2.0 library that passes the W3C XSLT 2.0 and XPath 2.0 conformance suites (QT3 and the XSLT test suite).

## Phase 1: XPath 2.0 / XDM library (Done)

| Item | Status |
| --- | --- |
| Lexer, parser, immutable AST for XPath 2.0 | Done |
| Evaluator: paths, predicates, `for`/`some`/`every`/`if`, set operators, `instance of`/`cast`/`castable`/`treat`, 12 axes | Done |
| XDM: flat sequences, `XdmSequence`, atomics (string, boolean, integer, decimal, float, double, untypedAtomic, anyURI, QName), struct-of-arrays node tree, tree builder | Done |
| F&O core: 61 `fn:` functions, 9 `xs:` constructors, regex translation | Done |
| Compile-once API: `StaticContext`, `XPathExpression`, `DynamicContext`, user functions | Done |
| Streaming cursor, `StreamSelect`, bounded `Materialize()` | Done |
| Unit tests (1223) and allocation/memory tests | Done |
| Documentation (this set) | Done |
| QT3 conformance runner | Planned: being developed separately, not in this repository (see [testing.md](testing.md#todo-qt3-runner)) |
| Known gaps carried into Phase 2 | Open: no date/time types in XPath, no collations, no `fn:doc`, no derived types, XPST0051/XPST0008 raised at run time, collation arguments silently ignored, 64-bit `xs:integer` |

## Phase 2: complete the XPath 2.0 type system and functions (Planned)

- Date/time and duration types: `xs:dateTime`, `xs:date` (reachable from XPath: constructor, cast, `instance of`), `xs:time`, `xs:duration`, `xs:dayTimeDuration`, `xs:yearMonthDuration`, Gregorian partial types; arithmetic and comparison; the `fn:*-from-*` accessors, `fn:current-date*`, `fn:implicit-timezone`, `fn:adjust-*`. `XsDate` exists already and is the starting point; the implicit timezone must move off the process-wide static onto `DynamicContext`.
- Derived built-in types: the integer family (`xs:long`, `xs:int`, ...), string family (`xs:token`, `xs:NCName`, ...), `xs:hexBinary`/`xs:base64Binary`; correct type hierarchy for `instance of` and function conversion; arbitrary-precision `xs:integer` and larger-range `xs:decimal`.
- Collations: a collation registry, FOCH0002 for unknown collations, collation arguments honoured by `compare`, `contains`, `min`, `max`, `distinct-values`, `index-of`, `deep-equal`, `sort`-like uses; `fn:default-collation`; at least codepoint plus an ICU/culture-based option.
- `fn:doc`, `fn:doc-available`, `fn:collection`, `fn:document-uri`, `fn:idref`, URI resolution (`fn:resolve-uri`, `fn:static-base-uri`), a pluggable document resolver (a security-conscious default).
- Remaining F&O 1.0 functions listed in [xpath-support.md](xpath-support.md#not-implemented-xpath-20-fo): QName and namespace functions, `fn:normalize-unicode`, URI encoding functions, `fn:nilled`.
- Static typing fixes: raise XPST0051 and the undeclared-variable error statically; settle the two-exception-type error model (a shared base class would let callers catch one type).
- Regex: replace the translation layer with a fuller XSD-regex implementation or close the gaps found by conformance tests (class subtraction, edge cases).

## Phase 3: XSLT 2.0 core (Planned)

The detailed, work-package level plan (test-suite measurement, architecture decisions, parallel subagent packages, exit criteria, and the road to XSLT 3.0) lives in [xslt-plan.md](xslt-plan.md). The list below is the original scope sketch.

- Stylesheet compiler: parse the XSLT document into an executable model, static analysis, `xsl:import` / `xsl:include`, `xsl:stylesheet` / `xsl:transform`, version handling, whitespace stripping of the stylesheet, static errors with XTSE codes.
- Template matching: pattern compilation, default priorities, import precedence, modes, built-in template rules, `xsl:apply-templates`, `xsl:call-template`, `xsl:apply-imports`, `xsl:next-match`.
- Instructions: `xsl:value-of`, `xsl:copy`, `xsl:copy-of`, `xsl:if`, `xsl:choose`, `xsl:for-each`, `xsl:variable`, `xsl:param`, `xsl:with-param`, `xsl:sort`, `xsl:text`, `xsl:element`, `xsl:attribute`, `xsl:comment`, `xsl:processing-instruction`, `xsl:message`, attribute value templates.
- Sequence constructors and the XSLT 2.0 additions to the data model: temporary trees, `xsl:sequence`, `xsl:variable` with `as`, sequence-type matching with schema-less types.
- Result tree construction and serialization: XML, HTML, XHTML and text output methods, `xsl:output`, character maps, `xsl:result-document`.
- XSLT functions needed for the core: `current()`, `document()`, `generate-id()`, `system-property()`, `element-available()`, `function-available()`, `unparsed-text()`.

## Phase 4: streaming-capable transforms and advanced instructions (Planned)

- Streaming-capable transforms: feed `StreamingCursor` into template processing for the subset of stylesheets that are streamable; static streamability analysis where practical; bounded `Materialize()` as the fallback. Builds on the existing cursor (`docs/streaming.md`), plus the span-based UTF-8 token source that is only an interface today.
- Grouping: `xsl:for-each-group` (all four grouping modes), `current-group()`, `current-grouping-key()`.
- Keys: `xsl:key`, `key()`.
- Regex instructions: `xsl:analyze-string`, `regex-group()`.
- `xsl:function` (user-defined stylesheet functions, callable from XPath through the existing `StaticContext.WithFunction` seam), `xsl:number`, `xsl:decimal-format` and `format-number()`, `format-date`/`format-dateTime`/`format-time`, `xsl:namespace-alias`.
- Schema-aware features are out of scope unless a later decision changes that.

## Phase 5: conformance drive and performance (Planned)

- Conformance: run the QT3 XPath 2.0 test sets and the W3C XSLT 2.0 test suite through the runner; record pass rates and known failures per test set; fix by failure class. The runner is in development elsewhere; this phase starts when it is integrated.
- Performance: profile with realistic stylesheets and large inputs; candidates are number allocation (atomic values are sealed classes with small caches), the tree-walking evaluator (a compiled/delegate form of the AST), path evaluation and document-order sorting, the regex translation, and the UTF-8 span tokenizer for streaming. Add BenchmarkDotNet benchmarks and track regressions; keep the allocation tests.
- Packaging: NuGet package, public API review (including exception types and `InternalsVisibleTo` surface), and a license decision. No license has been chosen yet.
