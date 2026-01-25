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

Regression gate: `--update-baseline` rewrites `tools/Qt3Runner/baseline.json` (commit it); `--check-baseline` exits non-zero if a test that passed in the baseline now fails.

Caveat: assertions such as `assert-eq`, `assert-deep-eq`, `assert` and `assert-type` are evaluated by this same engine, so an engine bug can change a verdict. Error-code, count, string-value and boolean checks are done by the runner itself. A test that kills the process (for example a stack overflow) can be excluded in `tools/Qt3Runner/skiplist.txt`.

Reference numbers are in [xpath-support.md](xpath-support.md) once a full run has been recorded there.
