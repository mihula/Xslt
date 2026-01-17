# Testing

## Layout

One test project, `tests/Xslt.XPath.Tests` (xunit 2.9.3, `net10.0`, `InternalsVisibleTo` from the library). 1223 tests at the time of writing (theory rows counted individually). The folders mirror the library namespaces:

| Folder | Tests | Covers |
| --- | --- | --- |
| `Parsing/` | 170 | `XPathLexerTests`, `XPathParserTests` (AST shape, error codes and positions) |
| `Evaluation/` | 739 | `ExpressionTests`, `PathTests`, `FunctionTests` (end-to-end through the real parser), `StaticContextTests` (compile-once API, contexts, custom functions, thread-sharing) |
| `Xdm/` | 172 | `XdmSequenceTests`, `AtomicsTests` (casting, comparison, arithmetic), `XsDateTests`, `NodeTreeTests` (tree builder, axes, document order) |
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

## TODO: QT3 runner

> **Not implemented in this repository.** A runner for the W3C QT3 (XQuery/XPath 3 Test Suite) catalogue is being developed separately and is not part of this tree. When it lands, this section will describe: how to obtain the QT3 test-suite checkout, how to run the runner against `Xslt.XPath` (full run and per-test-set subsets), how results and known failures are recorded, and which test sets are considered in scope for XPath 2.0 / XSLT 2.0. Until then there is no conformance number for this library; `docs/xpath-support.md` reflects the unit tests and manual verification only.
