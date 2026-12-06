# Testing

Four layers: unit tests (xunit), the W3C QT3 runner for XPath, F&O and XQuery, the W3C XSLT runner and the W3C XSD runner. The runners measure only and never change engine behaviour. Their results are summarized in the generated reports [conformance.md](conformance.md) (all runs, every non-passing test classified, per feature category), [qt3-status.md](qt3-status.md) and [xslt-status.md](xslt-status.md); numbers are kept there and not repeated in other documents.

## Unit tests

| Project | Covers |
| --- | --- |
| `tests/Xslt.XPath.Tests` | `Parsing/` (lexer, parser, AST shape, error codes and positions), `Evaluation/` (expressions, paths, namespace axis, functions end to end through the real parser, `StaticContext` compile-once API, XPath 1.0 compatibility mode), `Xdm/` (sequences, atomics, dates, node tree), `Streaming/` (cursor, axes, `StreamSelect`, allocation and live-heap assertions over a generated 200k-item file), `Functions31/`, `Regex31/`, maps, arrays, higher-order functions, JSON, formatting and serialization folders (XPath 3.1), `Extensions/` (host extension functions), `Schema/` (schema-aware XPath), `XQuery/` (XQuery grammar and evaluator), the security policy, limit and budget tests, `VersionModeTests.cs` (one negative test per 3.x syntax or function row: 2.0 mode must reject it), `Qt3/` (runner support code) |
| `tests/Xslt.Transform.Tests` | the XSLT processor by feature area: `Compilation/`, `Static/`, `Templates/`, `Patterns/`, `Instructions/`, `Variables/`, `Sorting/`, `Grouping/`, `Keys/`, `Text/`, `Formatting/`, `Functions/`, `Output/`, `Serialization/`, `Security/`, `Streaming/` (streamability analysis and streaming execution), `Extensions/` (host extension functions; `ExtensionFixtureTests` uses the runner's `ExtensionFunctionFixtures`, linked into the project), `Schema/`, folders for the XSLT 3.0 feature areas (`Accumulators/`, `EvaluateAndMerge/`, `PackageFeatures/`, `MapsAndFunctions/`, `Xslt30ErrorCodes/`, ...), `Corpus/` (below) and `Conformance/` |
| `tests/Xslt.Schema.Tests` | the XSD 1.0 implementation in `Xslt.Schema`: schema loader, simple types and facets, complex type derivation, content models, identity constraints, the validator, typed XDM end to end, loader cancellation and security |
| `tests/Xslt.XQuery.Tests` | the `Xslt.XQuery` package: compile API, prolog, modules, query output, static and dynamic errors, security, extension functions, `fn:load-xquery-module` |
| `tests/XsltRunner.Tests` | the XSLT runner and the shared runner code: dependency filter, catalog parser, every assertion evaluator, the executor (pass, wrong result, expected error, crash, timeout, skips), environments, baseline logic, streaming bucket classification, the schema level, the README examples (`ReadmeExampleTests`) and the extension-function fixture mode (`ExtensionFixtureModeTests`: support table, mini catalog end to end) |
| `tests/Xslt.ApiSurface.Tests` | the public API snapshot (below) |
| `tests/Xslt.Consumer.Tests` | the documented C# samples compiled and run as a consumer without friend access (below) |

### API surface snapshot (`tests/Xslt.ApiSurface.Tests`)

`ApiSurfaceTests` dumps every public type and every public or protected member of `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` by reflection (no packages, offline) into stable, ordinally sorted text and compares it with the committed baseline `tests/Xslt.ApiSurface.Tests/api-baseline/<assembly>.txt`. One line per type and per member, each starting with the full type name, so a git diff of a baseline is the reviewable public diff of a change. Parameter names, default values, constants and base types are part of the dump; nullable annotations, attributes and XML docs are not.

`ClosedDataModelTests` (same project) pins by reflection that the data model is closed to outside implementations (internal abstract member on `ISequence` and `XdmFunctionItem`, no public or protected constructor on a derivable item class). Property accessors count as members of the dump, auto-properties included.

A change to the public surface (also an accidental one: a new `public` type, a member that became internal) fails the test with the removed and added lines. If the change is intended, regenerate the baselines and commit them with the change, reviewing the diff:

```
XSLT_API_UPDATE=1 dotnet test tests/Xslt.ApiSurface.Tests              # bash
$env:XSLT_API_UPDATE=1; dotnet test tests/Xslt.ApiSurface.Tests        # PowerShell (then Remove-Item Env:XSLT_API_UPDATE)
```

### Consumer tests (`tests/Xslt.Consumer.Tests`)

References the four `src` projects like an application and has no `InternalsVisibleTo` grant (no `src` csproj names it), so it sees exactly the public surface. It compiles and runs the C# blocks of `README.md`, the four `src/*/README.nuget.md` and the guides (`docs/extension-functions.md`, `features.md`, `streaming.md`, `xdm.md`): `ExtensionFunctionsGuideTests` for the extension guide, `GuideSamplesTests` for the rest. A test mirrors one or more blocks and says so with `[DocSample("<file>", <block numbers>)]`.

`DocSamplesCoverageTests` keeps documents and tests in step: every `csharp` block of every markdown file needs a mirroring test or an entry in its `Excluded` table (design sketches and proposals with a reason), and the text of each block must match the fingerprint in `tests/Xslt.Consumer.Tests/doc-samples.txt`. When a document sample changes, change the mirroring test, then refresh the fingerprints:

```
XSLT_SAMPLES_UPDATE=1 dotnet test tests/Xslt.Consumer.Tests --filter DocSamplesCoverageTests
```

A sample that does not compile against the public surface is a finding, not something to fix by making a type public to suit the sample: fix the document, or change the public surface deliberately (with its api-baseline diff). The project references the source projects; testing against the packed packages from a local folder is not set up (the CI pack step produces them).

`Evaluation/X.cs` in the XPath test project is a small internal helper: `X.Doc` (a sample document), `X.Parse`, `X.Eval` (parse and evaluate against an optional XML string), `X.S` (items joined by a space), `X.At` (evaluate relative to a node selected by another path) and `X.Code` (the W3C error code an expression raises, static or dynamic).

```
dotnet build Xslt.slnx -c Release
dotnet test Xslt.slnx -c Release                         # everything
dotnet test tests/Xslt.XPath.Tests --no-build            # skip the build step
dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamSelectTests"   # one class
dotnet test tests/Xslt.XPath.Tests --list-tests          # enumerate
```

The streaming memory tests (`StreamingMemoryTests`) allocate and measure on the current thread and call `GC.Collect`; run them without other heavy work on the machine. They assert generous ratios rather than exact byte counts. To see the numbers they print: `dotnet test tests/Xslt.XPath.Tests --filter "FullyQualifiedName~StreamingMemoryTests" --logger "console;verbosity=detailed"`.

Performance gate: before reporting a change to `Xslt.XPath`, `Xslt.Transform` or `Xdm`, run `dotnet run -c Release --project tools/Benchmarks -- quick --compare` (about 10 to 60 s, 0 allocation regressions required; see [benchmarking.md](benchmarking.md)).

### Conventions for adding tests

- Put the test in the folder matching the code under test; one class per area, named `<Subject>Tests`, file-scoped namespace.
- Prefer testing a feature through the public pipeline (`X.Eval`, `X.S`, `X.Code`, `XPathExpression.Compile(...).Evaluate(...)`, `XsltCompiler`) so lexer, parser, checker and evaluator are all exercised. Test internals directly only when the behaviour is not observable otherwise.
- Use `[Fact]` for single cases and `[Theory]` + `[InlineData]` for tables. Keep names unique per class so a single test can be selected by `FullyQualifiedName~`.
- Assert W3C error codes, not messages: `Assert.Equal("FORG0001", X.Code("xs:integer('x')"))`. `XPathStaticException` and `XPathDynamicException` are siblings under `XPathErrorException`; `X.Code` catches both.
- A new XPath 3.x construct or function gets a negative test in `VersionModeTests` (2.0 mode must reject it); a new XSLT 3.0 construct gets a test in 2.0 mode that shows the 2.0 error.
- Allocation tests warm up first (JIT, buffers, name atomization), then compare `GC.GetAllocatedBytesForCurrentThread()` before and after with a margin, and print the measured value through `ITestOutputHelper`.
- Add a test with every bug fix, named after the symptom. Keep the build at zero warnings and the suite green before committing.

## API reference (`tools/ApiDocs`)

`docs/api/` is generated: one Markdown page per public type plus the index `docs/api/README.md`, produced by reflection over the four built assemblies and their XML documentation files (summary, remarks, parameters, returns, exceptions, examples, `see cref` links, `inheritdoc`). Do not edit the pages by hand; change the XML comment in the source and regenerate:

```text
dotnet run --project tools/ApiDocs               regenerate docs/api (writes only the files that changed, removes stale pages)
dotnet run --project tools/ApiDocs -- --check    exit 1 and name the missing, differing and stale files when docs/api is out of date
dotnet run --project tools/ApiDocs -- --weak     also list the members whose comment is missing or has undocumented parameters (informational)
```

The output is deterministic (stable ordering, no timestamps, LF line endings; the check ignores a CRLF checkout). CI runs the check after the build (gate 6 in [process.md](process.md)). A new public type must be given an area in `tools/ApiDocs/Areas.cs` (the index groups the types by purpose), otherwise the generator stops with that message. The pages contain no `csharp` blocks (signatures and examples are untagged fences), so they are outside the document sample rules of the consumer tests.

## QT3 runner (`tools/Qt3Runner`)

Runs the W3C QT3 suite against `Xslt.XPath`. Get the suite (outside this repository, read-only data) and build:

```
git clone --depth 1 https://github.com/w3c/qt3tests.git C:\Projects\_github\qt3tests
dotnet build tools/Qt3Runner -c Release
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results --check-baseline
```

The suite path defaults to `$QT3_PATH`, then a folder `qt3tests` found next to the repository (a child of the current directory, of the program directory or of any of their parents; `tools/Shared/SuiteLocation.cs`), then `C:\Projects\_github\qt3tests` (`--suite <path>` overrides). The XSLT runner does the same with `$XSLT30_PATH` and `xslt30-test`, the XSD runner with `$XSDTESTS_PATH` and `xsdtests`.

| Option | Meaning |
| --- | --- |
| `--xpath 20\|30\|31` | Language level (default 20, the XPath 2.0 gate). Every expression is compiled with that `LanguageVersion`; a test is applicable when one of its `XP` spec alternatives is satisfied (`XP30+` at 30 and 31, `XP31` only at 31, `XP20` only at 20; XQuery-only tests stay out). Results go to `qt3-results-30` / `qt3-results-31` and the baseline is `baseline-30.json` / `baseline-31.json` unless `--out` / `--baseline` say otherwise. |
| `--set <glob>`, `--test <glob>`, `--verbose` | Select test sets or test names; print details. |
| `--out <dir>`, `--timeout-ms`, `--parallel N`, `--skip-list <file>` | Output directory, per-test timeout, parallelism, quarantine list for tests that kill the process. |
| `--update-baseline`, `--check-baseline`, `--baseline <file>`, `--accept-regressions <idfile>`, `--allow-suite-change`, `--allowed-skips <file>` | Rewrite the committed baseline (refused while regressions exist); exit non-zero if a test that passed in the baseline now fails, is skipped or was not run. Rules: "Baseline gate rules" below. |
| `--include-unlanded` | Levels 30 and 31: also run sets listed in `SupportTable.Unsupported` (raw state). |
| `--schema` | Schema level ([schema-design.md](schema-design.md)), combinable with every level (`--xpath 31 --schema`, `--xquery 31 --schema`). Off by default; the default numbers and baselines are produced without it. Environment `<schema>` elements become an `XsdSchemaSet` (real loader, permissive security; `secondary` roles are not roots), `validation="strict|lax"` sources are validated through `XsdValidator` into annotated trees, the features `schemaImport`, `schemaValidation`, `typedData` and `schema-location-hint` count as supported (`staticTyping` does not), and the set is put into the static context (`StaticContext.WithSchema`). A schema that does not compile or an invalid source is an `env:` skip. Output goes to `qt3-results[-31|-xq31]-schema`, the baseline default is `baseline-schema-<20|30|31|xq31>.json` (`--baseline <file> --check-baseline` checks against any other file). The console and `failures-summary.md` print a table per schema class with total, applicable (run), pass, fail, skip and the skip reasons. |
| `--xp10-compat`, `--xp10-compat-all` | Probes for XPath 1.0 compatibility mode: tests tagged `xpath-1.0-compatibility`, or every test compiled in that mode (informational; see [xpath-support.md](xpath-support.md)). |

Scope: at the XPath levels, tests that need XQuery (run by the XQuery level below), schema awareness (the `--schema` level), XSD 1.1 (not supported, see [roadmap](roadmap.md#4-language-and-specification-coverage)), XML 1.1, static typing or the other features in `SupportTable` (`tools/Qt3Runner/Applicability.cs`) are skipped with a reason. Environment plumbing (`source`, `collection`) is wired to `DynamicContext.DocumentResolver` / `CollectionResolver`; the runner never decides a verdict from it. `assert-xml` is evaluated by the runner (canonicalised). A single-item result is also the context item of `assert` expressions when the environment has none (module tests assert with `/result/...`); the catalog's `<module>` elements are the module registry of the XQuery engine (`InMemoryModuleResolver`, by namespace and `location` hint). Caveat: `assert-eq`, `assert-deep-eq`, `assert` and `assert-type` are evaluated by this same engine, so an engine bug can change a verdict; error-code, count, string-value and boolean checks are done by the runner.

Output in `--out`: `results.csv`, `results.json` (per test: set, test, status, expected, actual, detail) and `failures-summary.md`. `results.csv` ends with a `schema` column and `results.json` carries `schema` when the test needs schema machinery (QT3: `typed`, `import`, `validate`, `static`, `xsd`; XSLT: `xsd11`, `typed`, `import`, `aware`; see `SchemaClasses.cs` in each runner; the XSLT runner writes the same column); `failures-summary.md` has a `Schema classes` table. Reporting only.

Status report: `python -I tools/qt3-status.py` turns `qt3-results/results.csv` (the XPath 2.0 gate) into [qt3-status.md](qt3-status.md). It covers XPath 2.0 scope only; the XPath 3.1 run (`--xpath 31`) is gated by `baseline-31.json` and is covered by [conformance.md](conformance.md). Regenerate after a conformance change and commit it with the baseline. Do not edit it by hand.

### XQuery level (`--xquery 31`)

`Qt3Runner --xquery 31 [--engine expression|xquery]` runs the XQuery 3.1 level (design: [xquery-design.md](xquery-design.md)). It sets both `XP`=31 and `XQ`=31, drops the prolog and `<module>` skips, supports the features `moduleImport` and `fn-load-xquery-module`, compiles through the `Xslt.XQuery` adapter (engine `xquery`, the default at this level; it parses the prolog and runs `XQueryCompiler`) or, with `--engine expression`, through `XPathLanguageVersion.XQuery31` without a prolog, writes `qt3-results-xq31` and gates on `baseline-xq31.json`. Results carry a bucket: Q (XQuery-only, the thing to flip), Q-accidental (XQuery-only error tests passing through XPST0003 on a construct the XPath grammar rejects), R (shared with the XPath gate), S (serialization), M (modules), L (`fn-load-xquery-module`), X (skipped, reason in the table). The bucket table is printed and added to `failures-summary.md`. `baseline-xq31.json` lists the passing tests (the 8 failing tests are documented in [xquery-support.md](xquery-support.md)); the XQuery rows of [conformance.md](conformance.md) come from `qt3-results-xq31`. Dialect per test: a test whose `spec` dependency names no XQuery version (`XP31` only, for example) is an XPath test and its query is compiled at XPath 3.1 even at this level (the lexical rules differ: XQuery resolves entity references in string literals); the assertion expressions are always XPath 3.1. Environment `param` names may carry a prefix (resolved with the namespaces of the `param` element).

Serialization assertions (all levels): `serialization-matches` (matched with the engine's `fn:matches`, `flags` honoured), `assert-serialization` (text equality, `normalize-space`) and `assert-serialization-error` serialize the result with `Serializer31` and the parameters the engine reports in `ActualResult.SerializationParameters` (defaults otherwise); a query error with the expected code also satisfies `assert-serialization-error`.

## XSLT runner (`tools/XsltRunner`)

Runs the W3C `xslt30-test` suite against `Xslt.Transform`. Get the suite and build:

```
git clone --depth 1 https://github.com/w3c/xslt30-test.git C:\Projects\_github\xslt30-test
dotnet build tools/XsltRunner -c Release
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90" --check-baseline
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --xslt 30 --out xslt-results-30 --exclude-set "misc/unicode-90" --check-baseline
```

The suite path defaults to `$XSLT30_PATH`, then `C:\Projects\_github\xslt30-test` (`--suite`).

| Option | Meaning |
| --- | --- |
| `--xslt 20\|30` | Run level (default 20, the XSLT 2.0 gate). At 30 the processor runs in 3.0 mode and the tests are classified into buckets F (runnable XSLT 3.0), G (streaming tests, run in memory), H (streamability-error tests), B, D, E (skipped). Baselines: `baseline.json` (20), `baseline-30.json` (30). `--check-survey` applies to level 20 only. |
| `--set <glob>`, `--test <glob>`, `--verbose` | Select test sets (name, directory such as `misc/regex`, or file glob) or test names. |
| `--exclude-set <glob>` | Skip matching sets (recorded as `excluded: --exclude-set`). Baseline runs exclude `misc/unicode-90`. |
| `--exclude-heavy` | Skip `misc/unicode-90` and `misc/regex-syntax-xslt20` (inner loop). |
| `--timeout-ms` (default 20000), `--heavy-timeout-ms` (default 2000), `--heavy-parallel N`, `--parallel N`, `--skip-list <file>` | Timeouts, parallelism, quarantine list (`tools/XsltRunner/skiplist.txt`). |
| `--update-baseline`, `--check-baseline`, `--baseline <file>` | As for QT3. |
| `--streamability-all` | Level 30: run the streamability analysis for every test, not only bucket H, so bucket G measures false rejections (a G test that then fails with XTSE3430 is a false rejection). |
| `--streaming-execution` | Level 30 only ([streaming-execution.md](streaming-execution.md)): the differential gate. Every bucket G test runs twice, in memory as usual and with `XsltCompilerOptions.EnableStreaming = true`; serialized result, error code, error message, `xsl:message` output and secondary result documents are compared. The table and every difference go to the console and to `streaming-differences.txt` in `--out`; the summary prints `streaming-execution: identical=N differing=M streamed-refused=R ran-streamed=S`. A difference never changes the test's status (the in-memory verdict stands), so it is never a regression and never enters a baseline; a streamed run refused with XTDE3365/XTSE3430 counts as `streamed-refused`. `ran-streamed` is the number of tests whose streamed run really used the streaming executor (`XsltTransformation.StreamingStatistics.Streamed`). |
| `--include-sandp` | Level 30: also run the W3C sweep-and-posture tests as bucket S (off by default; failures are expected failures, never regressions); see [streaming-analysis.md](streaming-analysis.md). |
| `--check-survey` | Compare per-set counts with `tools/XsltRunner/applicable-sets.csv`. |
| `--stub` | Drive the stub engine instead of the real one (every test is `not-implemented`). |
| `--schema` | Schema level ([schema-design.md](schema-design.md)), levels 20 and 30. Off by default; the default numbers and baselines are produced without it. `schema_aware` is not excluded at this level (a test that requires a basic processor, `schema_aware satisfied="false"`, is skipped instead), so the buckets SA (schema-dependent and runnable), SB (schema-dependent and needs streaming, not run) and SC (needs XSD 1.1, not run) appear beside F/G/H/B/D/E; `<schema>` environments are built through the real loader (`stylesheet-import` roles go to `TransformRequest.SchemaSet`, every non-secondary role validates sources), `validation="strict|lax"` sources are validated. The compiler options `EnableSchemaAwareness`/`SchemaSet` are set by a statically typed call in `EngineBinding`. Output goes to `xslt-results-schema`, the baseline default is `baseline-schema-<20|30>.json`. `results.json` carries `bucket`; console and `failures-summary.md` print the bucket and class tables. |
| `--xquery` | Installs the XQuery engine (`XQueryEngine.Install`) with a resolver over the `resource` entries of the test environment (by module namespace), so `fn:load-xquery-module` runs real modules instead of raising FOQM0006. Never part of a baseline run. On `--xslt 30 --set load-xquery-module --xquery` three of the four tests pass; `load-xquery-module-001` expects XQST0059 or FOQM0006 for a missing module while F&O 3.1 and the QT3 set (`fn-load-xquery-module-003`/`004`) prescribe FOQM0002, which the engine raises. |
| `--extension-fixtures` | Host extension functions ([extension-functions.md](extension-functions.md)): registers the fixtures of `ExtensionFunctionFixtures.cs` with the engine (`XsltCompilerOptions.ExtensionFunctions`), satisfies `extension-function` dependencies per `Q{uri}name#arity` through a `SupportTable` value rule, and adds the runner-owned mini catalog `tools/XsltRunner/extension-catalog` (set `extension-fixtures`, 24 tests in the W3C catalog format; combine with `--set extension-fixtures` and `--xslt 20` or `30`). Not part of any baseline run: no W3C suite test flips (the only dependent one, `misc/catalog/catalog-010`, needs Saxon's RELAX NG function); without the flag the dependency stays unsupported and nothing changes. |

**Engine binding.** The runner talks to the engine through `IXsltEngine` (`Engine.cs`); `EngineBinding.Create()` picks `RealEngine` (an adapter onto `src/Xslt.Transform`) or, with `--stub`, `StubEngine`. A message containing `not implemented` becomes `EngineNotImplementedException`, so an unimplemented instruction can never pass a test that expects `XTSE0010`.

**Buckets.** Every test is classified from its merged dependencies (test-set level plus test-case level; both must hold). At level 20: bucket A runs; B (needs schema awareness, streaming, higher-order functions, XML 1.1, XSD 1.1, HTML5, ...), C (XSLT 3.0 only), D (XSLT 1.0 only) and E (contradictory) are skipped with the reason recorded. At level 30: F runs, G runs in memory with the fallback, H runs with the analysis on (a failing H test is an expected failure), B, D, E are skipped. A runnable test can still be skipped at run time for a dependency the engine lacks (`SupportTable`), an unsupported environment (schema import, validated sources, `xinclude`) or a quarantine entry; the profile with each value rule is in [xslt-support.md](xslt-support.md#test-runner-profile).

**Environments and loading.** `source` (`role="."`, `role="$name"`, `uri` for `doc()`/`document()`), inline `content`, `collection`, `resource` (for `unparsed-text`, read with LF endings), `param` (evaluated by this repository's XPath engine; `static="yes"` goes to `StaticParameters`), `context-item`, `initial-template`, `initial-mode`, `output`. A source with `defines-stylesheet="true"` is the principal module itself (its `xml-stylesheet` PI selects `source.xml#id`). Source documents are loaded by `SourceLoader`: whitespace-only text under elements the DOCTYPE declares with element-only content is dropped, like SAX-based processors do; external entities are resolved from the file system only.

**Assertions.** `error`, `assert-xml` (canonicalised, C14N attribute order), `assert-string-value`, `assert` (XPath 3.1 evaluated by the engine under test with `$result` bound), `serialization-matches`, `assert-serialization`, `assert-eq`, `assert-message`, `assert-serialization-error`, `assert-result-document`, the containers `all-of`, `any-of`, `not`, and the 3.0 kinds the level-30 suite needs. Kinds the runner does not implement are skipped as `unsupported-assert: <kind>`, never failed.

**Crash isolation.** Each test runs on its own thread (16 MB stack) with a timeout; exceptions become `crash`, a hang becomes `timeout` (the thread is abandoned and the run exits explicitly at the end). A stack overflow cannot be caught: put the test into `skiplist.txt` (`<test-name or set/test-name> <reason>`, wildcards allowed).

**Heavy sets.** `misc/unicode-90` (generated documents of 6 to 54 MB, quadratic stylesheets) and `misc/regex-syntax-xslt20` are the heavy sets; they run their tests in parallel with the shorter heavy timeout. The default timeout turns many `unicode-90` tests into timeouts that depend on machine load, which is why baselines are generated with `--exclude-set "misc/unicode-90"`. For a real verdict: `--set "misc/unicode-90" --timeout-ms 120000 --heavy-timeout-ms 120000`. The catalog never passes the stylesheet parameter `charclass` that the generated stylesheets need; the runner derives it from the category in the test name (`ParamShims`, unit tests `ParamShimTests`) and changes no assertion. The classification of this set is in [conformance.md](conformance.md) (`tools/conformance/unicode90.csv`): the failures are suite defects with evidence (wrong test data, `Cs` and `LC` that XSD 1.0 appendix F.1.1 does not define, `fn-replace3/5` over empty elements, BMP-only expected counts, U+FFFE/U+FFFF and U+10000 data), and the timeouts have an open verdict because they depend on machine load.

Output in `--out`: `results.csv`, `results.json`, `failures-summary.md` (bucket counts, top failure buckets, worst test sets, skips by reason). The result directories are not committed (`.gitignore`).

## XSD runner (`tools/XsdTestRunner`)

Runs the W3C XSD test suite (`xsdtests`, outside this repository; `$XSDTESTS_PATH` or a folder `xsdtests` next to the repository) against the validator of `Xslt.Schema` for XSD 1.0 and counts, per test set and contributor group, how often the validator agrees with the expected instance validity (`agree-valid`, `agree-invalid`, `false-valid`, `false-invalid`; a schema that the compiler rejects although the suite expects it valid is `schema-blocked` and is not counted against the validator). XSD 1.1 tests are skipped.

```
dotnet build tools/XsdTestRunner -c Release
dotnet tools/XsdTestRunner/bin/Release/net10.0/XsdTestRunner.dll --out xsd-results --check-baseline tools/XsdTestRunner/baseline-xsd10.json
```

Options: `--suite DIR`, `--out DIR`, `--set TEXT`, `--limit N`, `--status accepted,stable`, `--no-hints` (do not use the `schemaLocation` hints), `--write-baseline FILE`, `--check-baseline FILE`, `--accept-regressions FILE`, `--allowed-skips FILE`, `--allow-suite-change`, `-v`. The baseline gate rules are those of "Regression gates and reports" below. The current result is 24,767 of 24,782 judged instance tests in agreement (99.9 %), the content of `baseline-xsd10.json`.

### Conformance report (`docs/conformance.md`)

`python -I tools/conformance-report.py` turns the `results.csv` files of the four standard runs (`qt3-results`, `qt3-results-31`, `xslt-results`, `xslt-results-30`; `qt3-results-xq31` too when it exists; the XQuery 3.1 section of the report is built from it) into [conformance.md](conformance.md). It never runs a runner: produce fresh results with the commands above first (only when a results directory is missing or stale; `--results-root DIR` points the script at results kept elsewhere, for example the main checkout when working in a git worktree). Every non-passing test gets exactly one cause (`NOT-APPLICABLE`, `UNSUPPORTED-OPTIONAL`, `UNSUPPORTED-MANDATORY`, `INCORRECT-IMPLEMENTATION`, `TEST-OR-SPEC-DISAGREEMENT`, `ENVIRONMENT`, `TIMEOUT/LOAD`) from the model in `tools/conformance/`: `classification.csv` (skip reasons and failure statuses), `failures.csv` (failing tests and root-cause clusters, plus the categories of `tools/XsltRunner/known-failures.csv`), `categories.csv` (test set to feature category), `features.csv` (optional features with the specification's wording). A skip reason, a failing test or a test set without a row stops the script with exit status 2: when a runner gains a new skip reason or a test starts failing, add the row and regenerate. `--check` verifies the document is current. Commit the regenerated document with the change that altered the results.

### Stylesheet corpus (`tests/Xslt.Transform.Tests/Corpus`)

A regression corpus of real-world-style stylesheets written for this repository (no third-party stylesheet is copied; the W3C `app-*` demos run in the XsltRunner and are not duplicated here). Each case is a directory with `stylesheet.xsl` (plus imported modules, packages and data files), `input.xml`, `expected.*` and a `case.json`. The expected output is derived by hand from the specification, never copied from the engine's output; where the engine and the expectation disagree, the disagreement is classified (engine bug, error in the stylesheet, spec doubt) and recorded in [corpus.md](corpus.md).

Coverage: identity transform with overrides, DocBook-like and Atom to HTML, CSV through `unparsed-text` and `analyze-string`, grouping reports and tag indexes, key joins, multi-level sorting, number and date formatting, maps, arrays and JSON (`json-to-xml`, `xml-to-json`, output method `json`), `xsl:iterate`, `xsl:merge`, accumulators, modes with `on-no-match`, packages with an abstract component, try/catch, text value templates, `xsl:source-document` with a streamable mode and `xsl:fork`, `xsl:result-document`, import and include chains, higher-order functions, recursion, XSLT 2.0 mode, `namespace-alias`, tunnel parameters and `xsl:next-match`, `xsl:where-populated` and `xsl:on-empty`.

`CorpusTests` runs every case under the policy named in `case.json` (default `restricted`; a restricted case is also run under Legacy and must give the same output), compares the principal result and every `xsl:result-document` output (canonical XML comparison for `.xml`, text for the rest), and asserts that the run reported no warning (`WarningHandler`). `case.json` keys: `version` (`2.0`), `policy`, `allowedDirectories`, `restrictedError` (the error code a plain Restricted run must end in, for cases that need more than Restricted gives), `input` (`none` for no initial context item), `initialTemplate`, `params`, `packages`, `resultDocuments` and `streamability` (the expected numbers of accepted and not accepted constructs of `XsltExecutable.Streamability`; a case expecting a rejection is compiled in the advisory mode). To add a case, add a directory; no code changes. `CorpusRegressionTests` holds the minimal repros of the recorded findings.

### Regression gates and reports

Baselines (ten files: `tools/Qt3Runner/baseline.json`, `baseline-31.json`, `baseline-xq31.json`, `baseline-schema-31.json`, `baseline-schema-xq31.json`, `tools/XsltRunner/baseline.json`, `baseline-30.json`, `baseline-schema-20.json`, `baseline-schema-30.json`, `tools/XsdTestRunner/baseline-xsd10.json`, plus the benchmark baselines `tools/Benchmarks/baseline-quick.json` and `baseline.json`) list the passing tests; `--check-baseline` fails on any regression (failure, skip or not run, see the gate rules below). Baselines change only with a change that alters behaviour. The gates to run before committing engine changes: `dotnet test Xslt.slnx -c Release`, XsltRunner level 20 and 30 with `--exclude-set "misc/unicode-90" --check-baseline` (the exclusion is required: a plain run of that set stalls, about 4400 s of CPU time), Qt3Runner `--xpath 20`, `--xpath 31` and `--xquery 31` with `--check-baseline`, and `XsdTestRunner --check-baseline tools/XsdTestRunner/baseline-xsd10.json`.

**Baseline gate rules (shared code in `tools/Shared/BaselineGate.cs`, used by Qt3Runner, XsltRunner and XsdTestRunner; unit tests `tests/XsltRunner.Tests/BaselineGateTests.cs`).**

- *A baseline pass must pass again.* `--check-baseline` fails (exit 1) for every baseline pass in scope that now fails, crashes, times out, is skipped (applicability, skip-list, `--exclude-set` is out of scope, see below) or has no result at all (for example a test set that failed to load: the `(test-set)` crash row of the load path leaves its baseline entries unmatched). Skipped and not-run regressions print as `REGRESSION (skipped/not run) <id>`. In scope means: tests of the selected test sets, narrowed by `--test`; sets removed on purpose with `--exclude-set` / `--exclude-heavy` are out of scope, a set that was selected but ran nothing is in scope.
- *Reviewed allow-list.* A skipped or not-run baseline pass is tolerated only when its id (`set/test`) is on `tools/<runner>/allowed-skips.txt` (override with `--allowed-skips <file>`): one entry per line, `<id> <reason>`, `#` starts a comment, an entry without a reason is a usage error (exit 2). The files start empty; an entry is a reviewed decision and goes through code review like code. A failure is never excused by the list.
- *`--update-baseline` refuses while regressions exist* (exit 1, nothing written, the regressed ids are printed) unless `--accept-regressions <idfile>` names every one of them (one id per line, `#` comments). Entries of the file that are not regressions in that run are reported as a notice. An update replaces the in-scope part of the baseline with this run's passes and keeps everything out of scope (a `--set` or `--test` run no longer drops the entries of other tests of the same set).
- *Never update and check in one run.* With both flags the check runs first; if it fails the update is refused (`baseline NOT updated`), and `--accept-regressions` is ignored in that run. Accepting regressions is an update-only run.
- *Suite pinning.* Every written baseline records `SuiteCommit` (`git rev-parse HEAD` of the suite clone, or `unknown`) next to `Generated` (date). `--check-baseline` exits 1 with `SUITE CHANGED` when the suite commit differs from the recorded one; `--allow-suite-change` turns that into a warning. A baseline without `SuiteCommit` or with an `unknown` commit skips the pin check with a notice; the next update records it. Keep the clones checked out at the recorded commit (`git -C <suite> fetch --depth 1 origin <commit>` / `checkout`); do not float them.
- *XSD suite.* `XsdTestRunner --write-baseline FILE` writes the same per-test format (`set/group/test` ids of the instance tests whose verdict agrees with the expected validity) and `--check-baseline FILE` applies the rules above (blocked, skipped and not-run tests count). The legacy format, a JSON object of test-set path to number of agreeing tests, is still read: the check reports a notice and compares counts as before; migrating such a file needs a full run (no `--set`, no `--limit`) and, when sets lost agreements, `--accept-regressions <file>`. `--limit` cannot be combined with the baseline flags.
- Exit codes: 0 ok, 1 regression / refused update / suite changed, 2 usage or I/O problem.

Regenerating the reports after a conformance change:

```
dotnet tools/Qt3Runner/bin/Release/net10.0/Qt3Runner.dll --out qt3-results --update-baseline
python -I tools/qt3-status.py                       # docs/qt3-status.md (XPath 2.0 scope)
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90" --update-baseline
python -I tools/qt3-status.py --suite xslt          # docs/xslt-status.md (XSLT 2.0 gate, bucket A)
python -I tools/xslt-support-report.py              # "Documented failures" section of docs/xslt-support.md
```

`xslt-status.md` and `qt3-status.md` describe the 2.0 gates (levels `--xslt 20` and `--xpath 20`) only; the 3.0 and 3.1 levels are gated by their baselines and described by the `failures-summary.md` of their run directories. `tools/xslt-support-report.py` rewrites the documented-failures section from `xslt-results/results.csv` and `tools/XsltRunner/known-failures.csv`, which gives every failing bucket A test (or glob) a reason category and a reason; a failing test without an entry makes the script exit with status 2 and list it, entries of tests that pass now are reported (`--prune` removes them). `--check` verifies the document is current without writing.
