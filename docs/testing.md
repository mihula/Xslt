# Testing

## Layout

One test project, `tests/Xslt.XPath.Tests` (xunit 2.9.3, `net10.0`, `InternalsVisibleTo` from the library). 1948 tests at the time of writing (theory rows counted individually). The folders mirror the library namespaces:

| Folder | Tests | Covers |
| --- | --- | --- |
| `Parsing/` | 170 | `XPathLexerTests`, `XPathParserTests` (AST shape, error codes and positions) |
| `Evaluation/` | 1434 | `ExpressionTests`, `PathTests`, `NamespaceAxisTests`, `FunctionTests` (end-to-end through the real parser), `StaticContextTests` (compile-once API, contexts, custom functions, thread-sharing), `XPath10CompatibilityTests` (compatibility mode) |
| `Xdm/` | 172 | `XdmSequenceTests`, `AtomicsTests` (casting, comparison, arithmetic), `XsDateTests`, `NodeTreeTests` (tree builder, axes, document order) |
| `Qt3/` | 14 | `Qt3RunnerTests`: unit tests of the QT3 runner support code |
| `Streaming/` | 142 | `StreamingCursorTests`, `StreamingAxesTests`, `StreamSelectTests`, `StreamingMemoryTests` (allocation and live-heap assertions over a generated 200k-item file) |

`Evaluation/X.cs` is a small internal helper used by the expression tests: `X.Doc` (a sample document), `X.Parse`, `X.Eval` (parse + evaluate against an optional XML string), `X.S` (items joined by a space), `X.At` (evaluate relative to a node selected by another path) and `X.Code` (the W3C error code an expression raises, static or dynamic).

## Running

```
dotnet test Xslt.slnx                                   # everything (about 5 s; the memory tests dominate)
dotnet test tests/Xslt.XPath.Tests --no-build           # skip the build step
```

Subsets use xunit filters on the fully qualified name:

```
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~Xslt.XPath.Tests.Parsing"      # one folder/namespace
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamSelectTests"             # one class
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StaticContextTests.Compile_ReusedAcrossDocuments"   # one test
dotnet test tests/Xslt.XPath.Tests --list-tests                                                # enumerate
```

To see the numbers the streaming memory tests print:

```
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamingMemoryTests" --logger "console;verbosity=detailed"
```

The memory tests allocate and measure on the current thread and call `GC.Collect`, so run them without other heavy work on the machine; they assert generous ratios rather than exact byte counts.

## Conventions for adding tests

- Put the test in the folder matching the code under test; one test class per area, named `<Subject>Tests`, file-scoped namespace `Xslt.XPath.Tests.<Folder>`.
- Prefer testing a feature **through the public pipeline** (`X.Eval`, `X.S`, `X.Code`, or `XPathExpression.Compile(...).Evaluate(...)`) so the lexer, parser, checker and evaluator are all exercised. Test internals directly (lexer tokens, AST shape, `Atomics.*`) only when the behaviour is not observable otherwise.
- Use `[Fact]` for single cases and `[Theory]` + `[InlineData]` for tables of expression/expected pairs. Test names read `Subject_Condition_Expectation` or a plain descriptive phrase; keep them unique per class so a single test can be selected by `FullyQualifiedName~`.
- Assert **W3C error codes**, not messages: `Assert.Equal("FORG0001", X.Code("xs:integer('x')"))`. Remember the two exception types (`XPathStaticException` for static errors, `XPathException` for dynamic ones); `X.Code` catches both.
- Compare results by string value or by `ReferenceEquals` for caches; avoid asserting on `ToString()` of records.
- Streaming tests: dispose cursors (`using`), use `StripWhitespace` when you count element siblings in indented XML, and assert error codes XTSE3430 / XTDE3365 for the unsupported or stale cases.
- Allocation tests must warm up first (JIT, buffers, name atomization) and then compare `GC.GetAllocatedBytesForCurrentThread()` before and after; give a threshold with margin and print the measured value through `ITestOutputHelper`.
- Add a test with every bug fix, named after the symptom. New function: cover each registered arity, the empty-sequence behaviour, a type error (XPTY0004) and a value error with its specific code.
- Keep the build at zero warnings and the suite green before committing.

## QT3 conformance runner

`tools/Qt3Runner` runs the W3C QT3 test suite (qt3tests) against this engine. It measures only; it never changes engine behaviour.

Get the suite (outside this repository, read-only data):

```
git clone --depth 1 https://github.com/w3c/qt3tests.git C:\Projects\_github\qt3tests
```

Build and run (the suite path defaults to `$env:QT3_PATH`, then `C:\Projects\_github\qt3tests`):

```
dotnet build tools/Qt3Runner -c Release
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --set fn-abs --verbose      # one test set (glob)
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --test "K-*Func-1" --verbose # test names (glob)
```

Scope: only tests whose dependencies include XPath 2.0 (`XP20`) run. Tests that need XQuery, XPath 3.0+, schema awareness, XML 1.1 and similar features are skipped with a reason. The support table is `SupportTable` in `tools/Qt3Runner/Applicability.cs`; it declares the optional features `infoset-dtd` and `namespace-axis` as supported.

Current result (baseline): 31821 tests in the catalogue, 15212 run and passed, 0 failed, 16609 skipped for out-of-scope dependencies. What stays skipped inside the XPath 2.0 area: `staticTyping` (15 tests; the engine does no static type inference, an optional feature), `higherOrderFunctions` / `serialization` / `schemaImport` / `schemaValidation` / XSD 1.1 / XML 1.1 / `advanced-uca-fallback` and similar (not XPath 2.0 features or not implemented), and the QT3 environments that import a schema (70). `assert-xml` is evaluated by the runner (expected XML is parsed as a fragment and canonicalised); a source file that is not well-formed and is reachable via `uri` yields FODC0002 from `fn:doc` rather than a skipped test.

Environment plumbing: `source` (context item, `$variables`, `uri` for `fn:doc`) and `collection` elements (`uri=""` is the default collection; items come from `source` files or a `query`) are wired to `DynamicContext.DocumentResolver` / `CollectionResolver`. The runner never decides a verdict from them.

Output (in `--out`): `results.csv` and `results.json` (per test: set, test, status, expected, actual, detail with the engine's error message) and `failures-summary.md` (top failure buckets, worst test sets).

XPath 1.0 compatibility probes: `--xp10-compat` runs tests tagged with the feature `xpath-1.0-compatibility` in compatibility mode; `--xp10-compat-all` compiles every test in that mode (informational, errors that XPath 2.0 expects legitimately differ). See [xpath-support.md](xpath-support.md).

XPath levels: `--xpath 20|30|31` (default 20, the frozen 2.0 gate) selects the language level. The run compiles every expression with `StaticContext.LanguageVersion` set to the level and counts a test as applicable when one of its `XP` spec alternatives is satisfied by it (`XP30+` at 30 and 31, `XP31` only at 31, `XP20` only at 20; XQ-only tests stay out). Results go to `qt3-results-30` / `qt3-results-31` and the baseline is `baseline-30.json` / `baseline-31.json` unless `--out` / `--baseline` say otherwise. At levels 30 and 31 the sets of work packages that have not landed (`SupportTable.Unsupported`, one row per package X1 to X9) are skipped as `unsupported:Xn`; `--include-unlanded` runs them too (raw state). A package deletes its own row when it merges.

Regression gate: `--update-baseline` rewrites `tools/Qt3Runner/baseline.json` (commit it); `--check-baseline` exits non-zero if a test that passed in the baseline now fails.

Caveat: assertions such as `assert-eq`, `assert-deep-eq`, `assert` and `assert-type` are evaluated by this same engine, so an engine bug can change a verdict. Error-code, count, string-value and boolean checks are done by the runner itself. A test that kills the process (for example a stack overflow) can be excluded in `tools/Qt3Runner/skiplist.txt`.

Status report: `python -I tools/qt3-status.py` turns `qt3-results/results.csv` into [qt3-status.md](qt3-status.md) (passing, failing, not runnable but in XPath 2.0 scope, out of scope; per area, per reason, per test set). Regenerate it after every conformance change and commit it with the baseline. Do not edit it by hand.

## XSLT runner

`tools/XsltRunner` runs the W3C XSLT 3.0 test suite (`xslt30-test`) against the XSLT engine. Like `Qt3Runner` it measures only and never changes engine behaviour. Its own unit tests live in a separate project, `tests/XsltRunner.Tests` (xunit; it references the runner project, so the runner stays a plain executable with no test dependencies). They cover the dependency filter, the catalog parser, every assertion evaluator, the executor (pass, wrong result, expected error, crash, timeout, skips) and the baseline logic.

Get the suite (outside this repository, read-only data):

```
git clone --depth 1 https://github.com/w3c/xslt30-test.git C:\Projects\_github\xslt30-test
```

Build and run (the suite path defaults to `$env:XSLT30_PATH`, then `C:\Projects\_github\xslt30-test`):

```
dotnet build tools/XsltRunner -c Release
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --set "insn/value-of" --verbose   # set name, directory (misc/regex) or file glob
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --test "message-00*" --verbose    # test names (glob)
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --exclude-heavy                   # skips misc/unicode-90 and misc/regex-syntax-xslt20
```

Other options: `--timeout-ms` (default 10000 per test), `--heavy-timeout-ms` (default 2000, the timeout for the heavy sets), `--heavy-parallel N` (tests of a heavy set in parallel), `--parallel N`, `--skip-list <file>`, `--streamability-all` (level 30: run the streamability analysis for every test, not only bucket H, so that bucket G measures false rejections of the analysis; a G test that then fails with XTSE3430 is a false rejection), `--exclude-set <glob>` (skip matching sets, recorded as `excluded: --exclude-set`), `--check-survey`, `--stub` (drive the stub engine instead of the real one: every test is `not-implemented`). `--xslt 20|30` (default 20, the A20 gate; 30 classifies at XSLT 3.0 level into buckets F = runnable 3.0, G = streaming, B, D, E, runs F with the processor in 3.0 mode and refuses the baseline and survey options).

**Engine binding.** The runner talks to the engine through `IXsltEngine` (`Engine.cs`), a thin adapter shaped like the API contract in [xslt-plan.md](xslt-plan.md) (`InitialContextItem`, `InitialMode`, `InitialTemplate`, `Parameters`, `DocumentResolver`, `ResultDocumentHandler`, `MessageHandler`, plus `StaticParameters`, template/tunnel parameters, `UnparsedTextResolver`, `CollectionResolver`, `BaseOutputUri`). `EngineBinding.Create()` in `EngineBinding.cs` is the one place that picks the engine: `RealEngine` (an adapter onto `src/Xslt.Transform`) by default, `StubEngine` with `--stub`. `RealEngine` compiles the stylesheet with `XsltCompiler`, copies the request onto `XsltTransformation` (context item, initial match selection, initial mode/template, global, template and tunnel parameters, resolvers, `BaseOutputUri`, message and result-document capture) and wraps the result as tree plus lazy serializer. Errors: `XsltStaticException`/`XPathStaticException` become `EngineErrorException` with `IsStatic`, other `XPathErrorException`s (including `XsltDynamicException`) keep their W3C code. The engine reports a construct it does not implement as `XTSE0010 ... not implemented yet`; the binding turns every message containing `not implemented` into `EngineNotImplementedException`, so an unimplemented instruction can never pass a test that expects `XTSE0010` (it is reported as a failure with actual `not-implemented`, and the message feeds the failure buckets of the status report). A run against `--stub` therefore passes nothing.

**Scope (buckets).** Every test is classified from its merged dependencies (test-set level plus test-case level; both must hold): spec dependencies are intersected (`XSLT20`, `XSLT20+`, `XSLT10+`, `XSLT10 XSLT20` allow 2.0; `satisfied="false"` contributes the complement) and a satisfied feature in `schema_aware, streaming, streaming-fallback, higher_order_functions, dynamic_evaluation, xquery_invocation, XPath_3.1, XSD_1.1, XML_1.1, HTML5` excludes the test. Bucket A runs; B (needs an excluded feature), C (XSLT 3.0 only), D (XSLT 1.0 only) and E (contradictory) are skipped with the reason recorded (`bucket B: needs schema_aware`, ...). The suite today: A 7444, B 630, C 6525, D 0, E 2 (14601 tests in 234 test-sets). `--check-survey` compares the per-set counts with `tools/XsltRunner/applicable-sets.csv`, the survey of the suite that fixed these numbers. Tests of bucket A can still be skipped at run time, with a reason: a dependency the engine lacks (`SupportTable.Unsupported`, and `satisfied="false"` dependencies the engine supports, such as `backwards_compatibility`), or an unsupported environment (schema import, packages, streaming or validated sources, `initial-function`, a stylesheet embedded in the source document, a missing file).

**Environments.** `source` (`role="."` is the context item, optionally narrowed by `select`; `role="$name"` binds a stylesheet parameter; `uri` makes the document available to `doc()`/`document()`, with files under the test-set directory also found by URI), inline `content`, `collection` (an empty one holds every source with a `uri`), `resource` (for `unparsed-text`), `param` with `select` (evaluated by this repository's XPath engine, with the in-scope namespaces of the `param` element; `static="yes"` goes to `StaticParameters`), `context-item`, `initial-template` and `initial-mode` (names, `#default`/`#unnamed`, `select`, tunnel parameters) and `output` (`file` sets the base output URI). `file=` paths are relative to the test-set directory. Details that matter for the results:

- **Embedded stylesheets.** A source with `defines-stylesheet="true"` is the principal module itself: the runner reads its `xml-stylesheet` processing instruction (`href="#id"`) and passes `source.xml#id` as the stylesheet URI (the engine loads fragment modules); a `<stylesheet role="secondary">` of such an environment is only something the embedded module includes or imports, resolved against the source's own URI. Without a processing instruction the whole document is passed. An embedded stylesheet in inline `content` is skipped.
- **Source documents** are loaded by `SourceLoader`: whitespace-only text under elements that the DOCTYPE declares with element-only content is dropped (element content whitespace, which SAX-based processors report as ignorable); undeclared, mixed and ANY content, and documents without a DOCTYPE, keep all whitespace; external entities are resolved from the file system only. A source with only a `select` (no file, no content) is evaluated with the XPath engine (`parse-xml(...)` fails with XPST0017, so such a test is skipped with that reason). `file="doc.xml#id"` selects the element with that `xml:id` or `id` (members of a collection). A collection's URI is made absolute against the environment's directory.
- **Resources** (`unparsed-text`) are read with LF line endings: the suite is stored with LF and a `core.autocrlf` checkout converts it, which the expected results do not contain.
- **Support profile.** `SupportTable.ForXsltTransform()` states which optional dependencies the engine meets, with value rules (`maximum_number_of_decimal_digits` up to 28, calendars AD and ISO, `unicode-version` up to the .NET data version, ...); every rule is explained in [xslt-support.md](xslt-support.md#test-runner-profile). A test whose `satisfied="true"` dependency is not met, or whose `satisfied="false"` dependency is met, is skipped with `dependency: name=value`.

**Assertions**, in order of value: `error` (code, `*` accepts any), `assert-xml` (the expected fragment and the result are canonicalised and compared, as the catalog schema says: attributes in C14N order, that is by namespace URI with no namespace first and then by local name; unless `ignore-prefixes="true"`, prefixes and in-scope namespaces take part; whitespace inside elements, and between the nodes of a genuine fragment (several top-level nodes or text beside an element), is content and must match, while whitespace around the single document element of a document-like fragment is not; an XML declaration and the whitespace after it are not part of the expected fragment; for `file=` the file is read with the encoding of its XML declaration and its surrounding whitespace is dropped), `assert-string-value` (`normalize-space`), `assert` (XPath evaluated by the engine under test with the result document as context item and `$result` bound, namespaces from the catalog; `fn:base-uri` applies `xml:base` as the XSLT engine's does, see `XmlBaseFunctions`; the inline `<content>` of an environment has the test-set file as base URI), `serialization-matches` (evaluated through `fn:matches`, so flags `i s x m` behave as in XPath), `assert-serialization` (line endings and surrounding whitespace ignored; `file=` is decoded with the assertion's `encoding` attribute, which the schema says describes the file), `assert-eq` (`$result eq (expression)`, so the string value of a tree or a message body is compared), `assert-message` (any captured message satisfies the child), `assert-serialization-error`, `assert-result-document` (relative `uri` resolved against the base output URI) and the containers `all-of`, `any-of`, `not`. Not implemented and therefore skipped with `unsupported-assert: <kind>` (never failed): `assert-warning`, `assert-deep-eq`, `assert-count`, `assert-empty`, `assert-true`, `assert-false`, `assert-type`, `assert-permutation`, `assert-posture-and-sweep` (none of them occurs in bucket A except where nested in the kinds above). A combination containing a skipped leaf is skipped unless another leaf already decides it.

**Crash isolation.** Each test runs on its own thread (16 MB stack) with a timeout; exceptions become `crash`, a hang becomes `timeout` (the thread is abandoned, and keeps consuming CPU, and the run exits explicitly at the end). A stack overflow cannot be caught: put the test into `tools/XsltRunner/skiplist.txt` (`<test-name or set/test-name> <reason>`, `*` and `?` wildcards allowed), where it is reported as skipped. The skip list currently quarantines only `regex-classes-001`; the large `misc/unicode-90` documents are run (see Heavy sets).

**Heavy sets.** `misc/unicode-90` (1 460 tests) and `misc/regex-syntax-xslt20` (987) are the two heavy sets. `regex-syntax-xslt20` runs in a few seconds. In `unicode-90` about a third of the tests need 1.5 to 60 seconds each (quadratic stylesheets over 1.1 million code points, or documents of 6 to 54 MB). Heavy sets run their tests in parallel (`--heavy-parallel N`, default `min(8, cores)`; the other sets run their tests in sequence and are parallel across sets) with `--heavy-timeout-ms`. The default of 2 000 ms keeps the baseline run short but turns about 540 tests into `timeout`; for a real verdict run `--heavy-timeout-ms 120000` (no timeouts left, about 19 minutes on 24 cores). Abandoned (timed-out) workers keep spinning and slow the machine, so timeouts are load dependent. Use `--exclude-heavy` (about 6 s for the rest of bucket A) for the inner loop, and `--exclude-set "misc/unicode-90"` for the baseline run.

```
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out u90 --set "misc/unicode-90" --timeout-ms 120000 --heavy-timeout-ms 120000
```

**`misc/unicode-90` classification** (`--heavy-timeout-ms 120000 --heavy-parallel 12`, about 19 minutes, with the engine's Unicode 9.0 category tables and the `charclass` shim: 1 287 pass, 173 fail of which 2 are timeouts, 0 crash, 0 skipped; before the shim 397 pass, with .NET's newer Unicode data 886 pass). The category tables are pinned to Unicode 9.0 (`Functions/UnicodeCategoryData.cs`, see [xpath-support.md](xpath-support.md)) and equal the set's reference lists `docs/unicode-*.xml`, so no failure is left that comes from the Unicode data version. The set is 38 test categories (Unicode general categories) times 38 modes plus 16 tests of `\d \w \p{N}`.

**Deviation from the catalog: `charclass` (`ParamShims`).** The catalog (generated by `_unicode-90-generate-test-set.xsl`) never passes the stylesheet parameter `charclass`, although `unicode90-Gen-001.xsl` declares it with the default `'Ll'` and builds every regex from it (`\p{$charclass}`), while the test name (`unicode90-Nd-005`) and the source (`docs/unicode-Nd.xml`) both name the category. Taken literally, 1 444 tests check the data of category X against `\p{Ll}` and `/res = 'true'` cannot hold. The runner therefore derives `charclass` from the category in the test name (`ParamShims.Extra`, `tools/XsltRunner/ParamShims.cs`) and passes it as a stylesheet parameter, for this set and the generated names `unicode90-<category>-NNN` only (`unicode90-001` to `008` and `100` to `107` are not touched); a `charclass` parameter given by the catalog would win. This restores the evident intent; no assertion is changed or weakened. Unit tests: `ParamShimTests`.

| Class | Tests | Cause | Verdict |
| --- | --- | --- | --- |
| Pass | 1 287 | all other tests |  |
| Fail, test data | 72 | `fn-replace3` and `fn-replace5` (modes 33 and 35; 36 categories each) compare against `string-join(*/c, '')`, the string value of empty `c` elements, instead of `*/c/@c` | test data defect |
| Fail, test data | about 27 | `fn-matches23` builds the quantifier `{-1}` for a category with fewer than three characters (`Zl`, `Zp`), which `fn:matches` correctly rejects with FORX0002; the `C` and `Cn` documents cannot hold U+FFFE and U+FFFF (not storable in XML) although the data lists them; the counting modes of `L` and `Lo` use `65537 to $highupperbound` and so omit U+10000; the `Cs` document is empty | test data defects |
| Fail, spec | 56 | `Cs` (25) and `LC` (31): the XSD regular expression syntax that XPath uses has no `\p{Cs}` and no `\p{LC}` (its `Others` are `C`, `Cc`, `Cf`, `Co`, `Cn`), so FORX0002 "unknown category" is the correct answer; the 4 `Cs` tests that do not raise it check an empty document | test data (the tests use categories the regex grammar lacks); not an engine defect (this row said so before) |
| Fail, XPath 3.0 | 16 | `unicode90-001` to `008` and `100` to `107` use the simple map operator `!` (XPath 3.0) although the dependencies say XSLT20+; XPST0003 | engine gap (needs XPath 3.0) or test data |
| Timeout | 2 with 120 s (`unicode90-C-019`, `unicode90-Lo-020`; these also fall under the test data rows), 538 with the default 2 s | Quadratic stylesheets and 6 to 54 MB sources; heavy tests are 1.5 to 60 s; with 12 parallel workers the slowest exceed 120 s | runner timeout, load dependent |

Output (in `--out`): `results.csv` and `results.json` (set, test, status, expected, actual, detail), `failures-summary.md` (bucket counts, top failure buckets, worst test sets, skips by reason).

Regression gate: `--update-baseline` rewrites `tools/XsltRunner/baseline.json`; `--check-baseline` exits non-zero if a test that passed in the baseline now fails. The baseline is committed by the orchestrator after merging (see the plan), not by feature branches. It is generated from a run that excludes `misc/unicode-90` (`--exclude-set "misc/unicode-90"`), because that set's verdicts depend on machine load.

**Status report.** `tools/qt3-status.py` serves both suites. `python -I tools/qt3-status.py --suite xslt [xslt-results/results.csv] [docs/xslt-status.md]` turns the runner's `results.csv` into [xslt-status.md](xslt-status.md): the four classes (passing, failing, not runnable, out of scope = bucket B, C, D, E), per area and per test set (names are mapped to their catalog group with `tools/XsltRunner/applicable-sets.csv`), and the failures grouped three ways: by expected versus actual outcome, by the first unimplemented construct (`XTSE0010 xsl:sort not implemented yet`, `XPST0017 unknown function document#1`: each bucket is a work item) and by actual error code. Regenerate it, and the baseline, after every merge that changes behaviour:

```
dotnet build tools/XsltRunner -c Release
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90" --update-baseline
python -I tools/qt3-status.py --suite xslt
python -I tools/xslt-support-report.py
```

**Documented failures.** `tools/xslt-support-report.py` (standard library only) rewrites the "Documented failures" section of [xslt-support.md](xslt-support.md) from `xslt-results/results.csv` and `tools/XsltRunner/known-failures.csv`, which gives every failing bucket A test (or a glob such as `regex-classes/*`) a reason category (engine bug, documented engine limit, needs XSLT 3.0, XPath 3.0 syntax in assertions, Unicode data version, spec erratum or ambiguity, test data issue) and a reason. A failing test without an entry makes the script exit with status 2 and list it, so new failures cannot go unnoticed; entries of tests that pass now are reported and should be deleted. `--check` verifies the document is current without writing.
