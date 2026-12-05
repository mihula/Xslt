# Changelog

Preview (`0.x`): the public API is not frozen. Newest first.

## Unreleased

### RT-05 follow-ups (2026-11-20)

- **Public API addition (owner decision 1-a):** `XsdSchemaCompiler.Cancellation` (`CancellationToken`, default none) lets a host that calls the standalone schema loader cancel it. `Load(Uri)`, `Load(Stream)`, `Load(XmlReader)`, the documents pulled in by `import`/`include`/`redefine`, and `Compile` poll it (new polls: start of `Load(Uri)`, of `Compile` and of every processed schema document); a cancel ends the call with a `SecurityPolicyException` XSEC0004. It was internal before (the XSLT compiler sets it for `xsl:import-schema`). It is on the compiler and not on `SchemaSecurityOptions` (reasons: docs/api-review.md section 8). No token, no wrapper, no extra allocation (tested). `api-baseline/Xslt.Schema.txt` has the one new line. Not polled, documented only: `XsdValidator`, the streaming token source (docs/security-redteam.md, "Still open").
- **Decided and documented (SECREV2-7, owner 2026-11-20: keep).** An empty `new SecurityPolicyBuilder()` equals `SecurityPolicy.Legacy` (every protection off); `XsltCompilerOptions.Security = new SecurityPolicyBuilder { AllowNetwork = true }` replaces the `Restricted` default by Legacy plus that one tweak. The behaviour is unchanged and now stated in the README security section, docs/security.md, the XML doc of `SecurityPolicyBuilder`, docs/api-review.md section 8 (decision record) and docs/security-review-2.md; pinned by `CompileApiTests.AnEmptyBuilderWithOneTweak_ReplacesTheRestrictedDefault_ByLegacyPlusTheTweak`. No API change.

- **Changed (F5, regex cache bound):** the translated-regex cache holds at most 2^23 (8.4 million) characters, about 250 MB, instead of 2^25 (32 million, about 1.5 GB); the 512-entry bound is unchanged. Measured on the QT3 and XSLT regex tests and the quick benchmark scenarios, the cache never held more than 1.03 million characters, so hits and misses are identical at 2^25, 2^24 and 2^23 (numbers in docs/security-redteam.md, "F5 measurement"). A host that keeps more than 8.4 million characters of distinct regexes alive pays more translations, nothing else. No allocation change on any default path (the constant is read only on a cache miss).
- **Fixed (RT-05-R7 remainder):** `StreamingCursor` returns its pooled char buffers (text buffer, also the old one when it grows, and the 256-char attribute scratch) to `ArrayPool<char>.Shared` cleared (`clearArray: true`), so document text does not reach the next renter. Test: `StreamingCursorPoolTests` (red without the fix). Cost: no allocation change (the call does not allocate), time within noise (a micro measurement of create, read to the end, dispose: 1.83 microseconds per tiny document with and without; 0.57 ms against 0.63 ms for a 2000-element document, noise in either direction). `quick --compare`: 0 regressions (the quick profile has no streaming scenario; `st-tiny-transforms-300` +0.95 percent is the longer working-directory path of the worktree, see benchmarking.md).

### RT-05 independent review of R4 and R5: three families the cost rule did not charge, uncleared pooled buffers (2026-11-19)

No public API change. Behaviour: patterns of the families below that the R4 rule accepted (and that built for seconds to hours) are now refused with the non-catchable `XSEC0002`; matching of every accepted pattern is unchanged (a differential run of about 2.5 million random patterns and 15 million inputs against the previous translator found no difference in result or in error code).

- **Fixed (RT-05-R7):** the construction cost rule now charges an exactly counted single-character literal (`a{1}` to `a{64}`: .NET writes it out and folds it into its neighbours, quadratic: `a{64}` 20 000 times 4 s), the loops that can match nothing (`*`, `?`, `{0,n}`) of one concatenation (such a loop followed by anything is quadratic: `a*b*c*` 34 000 times 16 s, `(a*)(b*)` 50 000 times 14 s; the limit admitted hours; loops with a minimum of 1 or more are linear and free, more than about 25 000 loops that can be empty in one concatenation are refused, linear ones such as `ab*` included), the case-insensitive class with a wide range (100 000 times `[U+0100-U+FFEF]` under `i`: 25 s) every class atom (6 to 24 microseconds each) and every anchor (`^$` 690 000 times under `m` took 4.9 s). Every family measured builds in 0.5 to 1.0 s at its limit now. A pattern with more than about 25 000 loops in one concatenation is refused.
- **Fixed (RT-05-R5 follow-up):** the pooled 80 KB and 8 K copy buffers of a compilation are returned cleared (they went back to the process-wide `ArrayPool<T>.Shared` holding the stylesheet text).
- Measured, no change: `quick --compare` under both policies: 0 regressions; under `Restricted` (default) a small stylesheet compiles with 1.3 KB (0.19 percent) more allocation than at the commit before R4/R5 (budget, polling readers), a large one +0.5 KB; `Permissive` -0.2 KB. Details in docs/security-redteam.md, RT-05-R7.

### RT-05 review, R4 and R5: regex cost rule, deadline without a token (2026-11-19)

No public API change (`api-baseline` unchanged). Behaviour: a regular expression that the length cap refused now builds (the cap was wrong in both directions), and a deadline now stops a compilation that has no token.

- **Fixed (R4):** the translated regular expression is no longer capped at 524 288 translated characters (it refused 41 repetitions of `\w`, 56 of `\W`, 71 of `\p{L}`, 156 of `\C` with a non-catchable `XSEC0002`, and still accepted patterns that took 1.7 to 5.4 s to build) but bounded by an estimated construction cost: translated characters, astral blocks a class expands, capturing groups, alternation branches (quadratic), and the adjacent literal nodes of a concatenation (quadratic: an escaped character, a one-character class, an astral character, a non-capturing group). Limit 20 million units (about 1.2 s), and 4.2 million for one character class with its subtractions together (the R1 check, which now also sums the enclosing classes of a nested subtraction). Counted quantifiers and nesting cost nothing. Accepted, measured: 1 000 each of `\w`, `\W`, `\p{L}`, `\C`, `\S`; 100 000 dots; 57 000 random words in one alternation; 57 000 escaped dots; plain text up to 16 million characters; the slowest accepted pattern took 1.6 s (translate plus construct). Literal characters are translated as themselves unless they are metacharacters (they were `\uXXXX` escapes, one node each: 67 000 spaces took 1.2 s, as a run 3 ms), so text with punctuation is linear and its translation is six times shorter; matching is unchanged. The `q` flag is checked by the same two terms, and the cache of translated regexes is also bounded by the characters it holds (32 million). Measurements, weights and limits: docs/security.md; the finding and the strongest counter-argument: docs/security-redteam.md (RT-05-R4). Tests: `RegexCostRuleTests` (pins), `RegexSliceReviewTests`; four tests that expected 100 `\P{L}` to be refused now use 5 000.
- **Fixed (R5):** a `WallClockTimeout` without a token now stops the parse of a stylesheet module (the module copy, its second pass, the XPath of `use-when`, `as` attributes and every compiled expression, the `xsl:import-schema` document copy) and the parse of an `xsl:evaluate` expression. A compilation has a budget of its own (`XsltCompilerOptions.CompileBudget`, internal: the token plus the `WallClockTimeout` of the policy, started at `Compile`, also for `Compile(string)` and `Compile(TextReader)`); `xsl:evaluate` hands the budget of the run to the parser, and the XPath parser holds the budget instead of the token (same field count). With neither token nor deadline there is no budget, wrapper or poll. `Restricted`, the policy of a default `XsltCompiler`, has a 5-minute deadline, so a default compilation now allocates one budget and two readers per module (the module copy buffer is pooled, and `Compile(string)` no longer copies the text through a reader). Measured (`quick --compare` from a 25-character path, both policies): 0 allocation regressions, `xp-regex-matches` and `xp-compile-only` byte-identical, total allocation -0.11 percent, `st-tiny-transforms-300` (300 small compilations) -11.1 percent (permissive) and -10.7 percent (restricted), because the string overload no longer copies the text. Un-skipped: both facts of `Rt05DeadlineOnlyReviewTests`; new `Rt05CompileBudgetTests`. Open: the schema loader behind `xsl:import-schema` and a running `use-when` expression poll the token (or a fresh deadline), not the deadline of the compilation.

### RT-05 review fixes (2026-11-19)

No public API change.

- **Reviewed (RT-05, independent):** the character-class atom is capped while it is read (a 300 KB class allocated 3.5 GB before XSEC0002), an input that is one enormous node is stopped through a polling stream (`Transform(Stream, token)`, `doc()`, schema documents, `stream-available`), and a budget with neither token nor deadline no longer wraps the reader. Open: the translated-length cap rejects 41 repetitions of `\w` (owner decision), a deadline without a token does not stop a module or `xsl:evaluate` parse. See `docs/security-redteam.md`, "RT-05 independent review".

### Sample host for schema awareness, CI pinned (2026-11-19)

No library change: no public API, behaviour or default differs.

- **Added:** `samples/SchemaAwareHost`, a fourth sample host built from the packed packages only: opt-in schema awareness (`EnableSchemaAwareness`) with `xsl:import-schema`, strict validation of the source, typed values and `xsl:validate` under the default `Restricted` policy, with the schema directory named in `Security.AllowedDirectories` (without it the import is refused, `XSEC0001`; without the option it is `XTSE1650`). `samples/run-samples.ps1` now builds the samples with `-warnaserror` and fails when a sample does not print its `<name> OK` line.
- **Changed:** the CI workflow pins the .NET SDK to `10.0.404` instead of `10.0.x`; the SourceLink and XML documentation settings were re-checked and are documented in `docs/packaging.md` (no change needed: `GenerateDocumentationFile` with CS1591 as an error was already on for the four packages).

### Parsing and compiling honour the token and the deadline (RT-05, 2026-11-19)

No public API changed (`api-baseline` is unchanged); a run or compilation without a token, deadline or limit takes the same path as before (`quick --compare`: allocation unchanged on both policies, see the notes in docs/security.md). The cancel ends in `XSEC0004` (a deadline in `XSEC0003`), which `xsl:try` cannot catch.

- **Fixed:** the text and the XML are read under the token of the compilation or the run, not only the XPath and the declarations. A stylesheet module, an included module and a schema document that never end are read in pieces and stop at the cancel (before: the whole stream was copied into memory first, a stream of gigabytes ended in a raw `IOException` or out of memory); the XML parser of the stylesheet module, `xsl:import-schema` documents, `doc()`, `document()`, `fn:parse-xml`, `fn:parse-xml-fragment` and the input of `XsltExecutable.Transform(Stream, Uri, token)` poll the token and the wall-clock deadline of the evaluation every 256 reads; `XsltCompiler.Compile(TextReader, ...)`, `XQueryCompiler.Compile(TextReader|Stream, ...)` read under the token; the XPath of `use-when`, the sequence types of `as` attributes, `xsl:evaluate` (the token of the run) and the nested stylesheet of `fn:transform` (the token of the calling run) are parsed with the token too. `xsl:import-schema` hands the token to the schema loader, which polls it while it reads a document, registers components, completes types and runs the completion steps.
- **Fixed:** a regular-expression match under a cancellation token or a wall-clock deadline, with a policy that sets no `RegexMatchTimeout` (`Permissive`, `Legacy`, or a custom policy), runs in slices (250 ms, doubled each time it times out) and the token and deadline are polled between slices. A catastrophic pattern (`^(a+)+$`) in `use-when`, a template or an XPath-only evaluation therefore ends within about the time it has already run after the cancel (before: it outlived any token and deadline, only a policy `RegexMatchTimeout` stopped it). **This also changes run time**: `Transform(token)`, `Evaluate(..., token)` and a `WallClockTimeout` now stop a running match; a match that takes longer than a slice is run again with the longer slice and gives the same answer (it is not an error). A policy that sets `RegexMatchTimeout` (`Restricted`: 2 s) keeps it exactly as before, nothing is sliced and the token is seen after the match. Without token, deadline or limit nothing is sliced (the regex has no timeout, as before).
- **Fixed:** the translation of a regular expression is capped (an engine limit, `XSEC0002`, also under `Permissive`, like the nesting limit of the same translator): a pattern that translates to more than 524 288 characters is refused. One `\p{L}` translates to about 7 500 characters and one `.` to about 55, so ten thousand characters of `\P{L}` became 15 million and building the .NET regex took seconds (59 million: six seconds, plus the translation; the .NET constructor cannot be interrupted); about 70 category escapes or 9 500 dots fit. The translator also polls the budget while it works.
- **Tests:** `tests/Xslt.Transform.Tests/Security/Hostile/CompileCancellationTests.cs` (20 tests, 15 of them fail on the previous commit: hang, raw `IOException`, or run to the end), `tests/Xslt.XPath.Tests/ParsePollingTests.cs`, `RegexCancellationTests.cs`, `tests/Xslt.XQuery.Tests/CompileCancellationTests.cs`, `tests/Xslt.Schema.Tests/LoaderCancellationTests.cs`.
- **Open:** the standalone `XsdSchemaCompiler.Load(...)` / `Compile()` has the internal token plumbing but no public member to set it (a public member would change the API surface; recommendation: one `CancellationToken` property on `SchemaSecurityOptions`, owner's call); `XsdValidator` location hints and the streaming reader of a streamed source are not polled; a single `Regex` construction of up to 524 288 characters (about 1.5 s measured) and the other uninterruptible BCL steps still run to their end.
- **Verified, no change (EntityCache keying, RS-05):** `UnparsedEntities.EntityCache` was fixed in `386021f` (keyed by the access scope of the run, then the document); the handoff and the review notes still listed it as open. New tests `EntityCacheKeyingTests` cover what the first ones did not: one document tree used by stylesheets in different directories, a reused transformation whose policy changes, a copied document node, a nested `fn:transform` run and the DTD mode; all pass on the unchanged source.

### Breaking: option renames (API 3.5, 2026-11-19)

Names only: no behaviour, default or signature shape changed (allocation of the benchmark scenarios is byte-identical). Hosts must rename; there are no obsolete shims. Details: [docs/api-review.md](docs/api-review.md) section 11.

| Type | Old | New |
| --- | --- | --- |
| `XsltCompilerOptions` | `StreamingExecution` | `EnableStreaming` |
| `XsltCompilerOptions` | `StreamabilityAnalysis` | `EnableStreamabilityAnalysis` |
| `XsltCompilerOptions` | `SchemaAware` | `EnableSchemaAwareness` |
| `XsltCompilerOptions` | `PackageVersionPolicy` (property) | `PackageVersionSelection` |
| `PackageVersionPolicy` (enum) | `PackageVersionPolicy` | `PackageVersionSelection` (members `Highest`, `Lowest` unchanged) |
| `XsltTransformation` | `StreamingStats` | `StreamingStatistics` |
| `XsltStreamingStats` (class) | `XsltStreamingStats` | `XsltStreamingStatistics` |
| `XsltTransformation` | `Services` | `ServiceProvider` |
### Trimming and AOT declarations, FIFO read guard (TRIM1 and SECTEST1-F1, 2026-11-18)

- **Changed:** `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` declare `IsTrimmable` and `IsAotCompatible`; the trim and AOT analyzers report 0 warnings. The extension-function machinery was annotated, not rewritten: the typed `Function<...>(Func<...>)` overloads now also carry `[RequiresUnreferencedCode]` (they had `[RequiresDynamicCode]` only), and the internal reflection chain carries both attributes. No AOT-safe registration path exists; host extension functions are not trim-safe and not native-AOT compatible, everything else is. See `docs/extension-functions.md` (Trimming and native AOT) and `docs/packaging.md`. A trimmed publish smoke script is `samples/trim-smoke.ps1` (not part of CI); native AOT publish was not run.
- **Fixed (SECTEST1-F1, UNVERIFIED on Linux):** a FIFO or other non-regular file below an allowed root no longer blocks a read: `AccessScope.Open` refuses it with `XSEC0001`. No cost on Windows (the existing `File.Exists` is the check; a device name is already refused by `PathGuard`).

### One policy for the schema loader, module count limit (3.3 and SECTEST1-F4, 2026-11-18)

Additive; no default of an existing option changed (`SchemaSecurityOptions` defaults are as before, `Legacy` and `Permissive` stay unlimited).

- **Added:** `SchemaSecurityOptions.From(SecurityPolicy)`: the loader options from the policy a host already built for the transformation. Mapped: `Dtd` (`ExternalSubset` becomes `InternalSubset`, which is what the loader does with it), `Read.Files`, `Read.BaseDirectories`, network and `Read.Hosts`, `Redaction.RedactPaths`, `Limits.MaxEntityCharacters` (null becomes 0, unlimited), `Limits.RegexMatchTimeout`. Not mapped (no equivalent in the loader): `Write`, `Features`, the other limits, `Read.Ports/MaxRedirects/MaxBytes/Timeout/DenyPrivateAddresses/FollowCrossHostRedirects/Custom`. See docs/security.md (RS-02 section) and docs/api-review.md 3.3.
- **Added:** `SecurityLimits.MaxModuleCount` (null by default; `SecurityPolicy.Restricted` sets 1 000; narrowing takes the smaller): the number of stylesheet modules one compilation loads through `xsl:include` / `xsl:import`, each occurrence counted; exceeding it is the static error `XSEC0002`. This fixes SECTEST1-F4: an include/import diamond (every module includes the next twice) loaded 2^n modules without bound (n = 10: 5 s). A cache or de-duplication was rejected because a module reached by two paths is legal and its declarations are repeated in the flattened stylesheet. Behaviour change under `Restricted` only: a stylesheet with more than 1 000 module occurrences is now refused (set `MaxModuleCount = null` to lift it). `Chain_Diamond_IsBounded` is un-skipped.

### Breaking: namespace consolidation (NS1, 2026-11-18)

Namespaces only: no type, member, signature or behaviour changed (the API snapshot differs from the previous one in namespace text only; allocation of the benchmark scenarios is byte-identical). One entry namespace per package: an XPath or XQuery host imports `Xslt.XPath` and `Xslt.XPath.Xdm` (plus `Xslt.XQuery`), an XSLT host `Xslt.Transform` and `Xslt.XPath.Xdm` (`Xslt.XPath` only to name `XPathErrorException` or the policy types), a schema host `Xslt.Schema`. Migration: replace the old `using` lines with the new ones; fully qualified names change the same way. Design, counts and the strongest counter-argument: [docs/api-review.md](docs/api-review.md) section 10.

| Old namespace | New namespace | Types |
| --- | --- | --- |
| `Xslt.XPath.Evaluation` | `Xslt.XPath` | `CodepointCollation`, `CollationRegistry`, `Collations`, `DynamicContext`, `IEnvironmentProvider`, `IUnparsedTextResolver`, `StaticContext`, `XPathCollation`, `XPathExpression`, `XPathLanguageVersion` |
| `Xslt.XPath.Security` | `Xslt.XPath` | `DtdMode`, `FileAccessMode`, `SecurityErrorCodes`, `SecurityFeatures`, `SecurityLimits`, `SecurityPolicy`, `SecurityPolicyBuilder`, `SecurityPolicyException`, `SecurityRedaction`, `UriPolicy` |
| `Xslt.XPath.Extensions` | `Xslt.XPath` | `ExtensionContext`, `ExtensionErrorCodes`, `ExtensionExceptionDetail`, `ExtensionFunctionDescriptor`, `ExtensionFunctionOptions`, `ExtensionFunctionSet`, `ExtensionFunctionSetBuilder`, `ExtensionInvokerMode`, `ExtensionLifetime`, `ExtensionNamespaceBuilder`, `ExtensionRegistrationException`, `ExtensionStreamability`, `ExtensionTypeMapper<T>`, `XPathFunctionAttribute`, `XPathNamespaceAttribute`, `XPathOptionalAttribute`, `XPathTypeAttribute` |
| `Xslt.XPath.Parsing` | `Xslt.XPath` | `StaticNamespaces` |
| `Xslt.XPath.Xdm.Nodes` | `Xslt.XPath.Xdm` | `NamespaceNode`, `XdmDocument`, `XdmNode`, `XdmTreeBuilder`, `XdmTreeBuilderOptions` |
| `Xslt.Schema.Loading` | `Xslt.Schema` | `SchemaCatalog`, `SchemaCompilationException`, `SchemaCompilationResult`, `SchemaDiagnostic`, `SchemaDiagnosticSeverity`, `SchemaResolver`, `SchemaSecurityOptions`, `XsdSchemaCompiler` |
| `Xslt.Schema.Validation` | `Xslt.Schema` | `SchemaValidatorOptions`, `ValidatedAttribute`, `ValidationError`, `ValidationMode`, `ValidationResult`, `Validity`, `XsdValidator` |
| unchanged | | `Xslt.XPath` (error family, `ErrorLocation`), `Xslt.XPath.Xdm`, `Xslt.XPath.Xdm.Streaming`, `Xslt.XPath.Serialization31` (its `SerializationParameters` would clash with the XSLT one), `Xslt.Transform`, `Xslt.XQuery` |

Files stay in their folders; internal types keep their old namespaces.

### Must stream or fail, processor version default, failure list (SMALL1, 2026-11-18)

Additive only; nothing on the default path changed.

| Change | Notes |
| --- | --- |
| `XsltCompilerOptions.RequireStreamedExecution` | opt-in (default false): implies `StreamingExecution`; `Compile` throws `XsltStaticException` `XSTR0001` listing every streamable construct that would run in memory instead of on the streaming cursor, with line and reason |
| `StreamabilityEntry.Execution` (`StreamingExecutionStatus`), `FallbackReason`, `StreamabilityReport.FallbackEntries` | which constructs of `XsltExecutable.Streamability` run on the cursor (decided at compile time with the executor's own plan builder) and why the others do not |
| Documentation | library default `ProcessorVersion = Xslt30` confirmed and recorded with its counter-argument (architecture document, READMEs); `known-failures.csv` and the documented failures re-verified against a fresh run (no stale row); `StreamNode.StringValue` stays as documented (api-review finding 7) |

### Security tests, edge-case catalogue and two fixes (SECTEST1, 2026-11-18)

Documentation, tests, one XML-doc paragraph and two small engine fixes (F2, F3 below). The security defaults did not change.

- **Empty builder is Legacy (SECREV2-7, kept).** `new SecurityPolicyBuilder()` has every protection off. `XsltCompilerOptions.Security = new SecurityPolicyBuilder { AllowNetwork = true }` therefore replaces the `Restricted` default by Legacy plus one tweak. Start from `SecurityPolicyBuilder.Restricted`, or edit `new XsltCompilerOptions().Security` in place. The owner has not decided to change the default; see docs/security.md "An empty builder is Legacy (SECREV2-7)".
- **Migration note (corpus finding CF3).** Under the default `Restricted` policy `Limits.MaxRecursionDepth` is 2000: stylesheets that loop by recursion deeper than that (a named template summing 1..3000, the `st-recursion-*-5000` benchmark scenarios) end in `XSEC0002`. Raise `Limits.MaxRecursionDepth`, choose `Legacy`/`Permissive` for trusted input, or loop with `xsl:iterate`/`for-each`. Related, unchanged (CF2): the `fn` and `err` prefixes must be declared in a stylesheet (XSLT rule).
- **Fixed (SECTEST1-F2):** `xsl:number level="any"` without a `count` pattern was cubic in the number of siblings (4 000 nodes took 204 s, now 2 s); `NumberInstruction.PreviousInDocumentOrder` goes by node index.
- **Fixed (SECTEST1-F3):** a chain of a few thousand `xsl:include` / `xsl:import` files ended the process with a stack overflow; it is now the static error `XSEC0002` (stack probe per module).
- **Open findings:** F1 (FIFO below the root blocks a read, suspected, Linux; F4 was fixed afterwards, see Unreleased); see docs/security.md "Edge-case catalogue and enforced limits".
- Hostile-path tests for Linux (symlinks, `/proc`, `/dev`, case-sensitive roots) and Windows (reserved device names, UNC, alternate data streams), an edge-case catalogue with limits and error codes (docs/security.md "Edge-case catalogue"), a thread-safety and memory-stability scenario for repeated runs of one executable.

### Deferred items of the API review (api-review.md section 8, 2026-11-17)

Mostly additive. Nothing on the default path changed (benchmark `quick --compare`, both policies: 0 allocation regressions).

| Change | Notes |
| --- | --- |
| **Breaking:** `Xslt.Schema.Loading.SchemaFileAccess` and `SchemaDtdMode` removed | `SchemaSecurityOptions.FileAccess` is now `Xslt.XPath.Security.FileAccessMode` (`Deny`, `BaseRelative`, `Unrestricted`: same names and values) and `SchemaSecurityOptions.Dtd` is `Xslt.XPath.Security.DtdMode` (`Prohibit`, `InternalSubset` as before). Migration: replace the type names and add `using Xslt.XPath.Security;`. New value `DtdMode.ExternalSubset` is accepted and behaves as `InternalSubset` (the loader never loads external subsets or entities) |
| **Behaviour:** `XdmResult.Items` | returns the items of `ResultSequence` when the run delivered items (initial function, `build-tree="no"`, json and adaptive methods); it used to be the document node wrapper in every case. Tree results are unchanged |
| `XQueryCompiler.Compile(Stream, Uri?, CancellationToken)`, `Compile(Uri, CancellationToken)` | same inputs as `XsltCompiler`; the base URI applies to the one compilation and the compiler is not modified. UTF-8 (byte order mark honoured) |
| `XsltTransformation.SetParameter(string, ISequence)` | fluent setter of a global parameter by name |
| `SchemaCompilationException.ErrorCode` | code of the first error diagnostic, or `schema-compilation-failed` |
| Documentation | `OnMultipleMatch`/`UseLast` semantics, `RawResult` |
| Tests | folders, files, namespaces and classes lose their sprint tags (no test removed; the xunit collection `S8 serial recursion` is `Serial recursion`) |

### Stylesheet corpus (2026-11-17)

- `tests/Xslt.Transform.Tests/Corpus`: 37 hand-verified real-world-style stylesheet cases with a data-driven xUnit runner (policies, result documents, streamability report, no warnings); see docs/testing.md and docs/corpus-findings.md.
- Fixed: a namespaced error code raised by `fn:error(QName('urn:app', 'E01'))` kept no namespace in `xsl:catch` (`$err:code`, `errors="app:E01"` did not match, the error escaped the `xsl:try`).

### Sample-host ergonomics (api-review.md section 9, 2026-11-17)

Additive only; no breaking change, nothing on the default path changed (the new members are thin wrappers over the existing entry points).

| Finding | New member | Notes |
| --- | --- | --- |
| 1 base URI types | `XdmTreeBuilder.Load(Stream, Uri, options)`, `StaticContext.WithBaseUri(Uri)`, `XsdValidator.Validate(Stream, Uri, buildTree, mode)` | `string` overloads stay; a `Uri` becomes `AbsoluteUri` (relative: `OriginalString`) |
| 2 argument order | `XsltCompiler.Compile(Stream, Uri baseUri, CancellationToken = default)` | same order as the `string` and `TextReader` forms; `Compile(Uri, Stream)` stays |
| 3 transform a file | `XsltExecutable.Transform(Uri inputLocation, token)`, `Transform(Stream, Uri?, token)`, `Transform(IItem, token)` | parse (DTD prohibited) + initial context item + run; the file named by the host is not policy-checked, like `Compile(Uri)` |
| 5 policy and token | `XPathExpression.Evaluate(IItem?, SecurityPolicy, CancellationToken = default)`, `Evaluate(IItem?, CancellationToken)`, `XQueryExecutable.Evaluate(IItem?, SecurityPolicy, CancellationToken = default, externals = null)` | wrappers over `DynamicContext { Security }` and `XQueryContext { Security }` |
| 6 sequence values | `XdmSequence.FirstOrDefault()`, `Single()`, `SingleString()`, `ToStringValue(separator = " ")` | `Single()` and `SingleString()` throw `InvalidOperationException` unless exactly one item |
| 8 IsValid semantics | `ValidationResult.IsAssessedValid` | true only for `Validity.Valid`; `IsValid` keeps meaning "no errors" (documented on both) |

### Security: long operator chains no longer overflow the stack (RT-13, 2026-11-17)

- Fixed (high): a single left-associative chain of 1 000 or more links (`1+1+1+...`, `or`, `and`, `||`, `|`, `!`, dynamic calls, lookups) in an XPath or XQuery expression, an XQuery prolog initialiser or a stylesheet expression ended the process with a stack overflow on a 1 MB stack (600 links worked). The static check walks long chains iteratively, and every recursive pass over an expression tree (static check, opt-in streamability analysis, pattern analysers, streaming `select`) probes the stack and ends in `XSEC0002` instead. Chains of 4 000 links compile everywhere; a 1 MB caller stack evaluates about 600 links before the evaluator reports `XSEC0002`, the XSLT worker (256 MB) all 4 000. See docs/security.md ("Long operator chains and the stack") and RT-13 in docs/security-redteam.md.
- `tools/SecurityFuzz`: about 270 `rt13-*` probes (20 chain families at 1 000 and 3 900 links; a representative subset in the quick run).

### Parser chain budget fix (2026-11-17)

- Fixed: the parser's operator-chain budget (SEC3, 4 000 links) was never reset and also counted every primary, so one XQuery module (or one parse with many declarations) was limited to about 2 000 primaries in total: a prolog with more than ~2 000 `declare variable` declarations, many functions, or a flat sequence of thousands of items failed with `XSEC0002`. The budget is now per top-level expression (reset for each declaration initializer, function body and main expression) and counts only chain links that are really applied (binary operators, `=>`, `!`, `||`, postfix calls and lookups). Genuinely chained expressions (`1+1+...`) and nested depth still end in `XSEC0002`.

### Security follow-up (RS-02, entity cache, path redaction, cancellation in parsers; 2026-11-17)

- RS-02: the standalone schema loaders (`XsdSchemaCompiler.Load`, schema references, validator location hints) read through `AccessScope`: links resolved, guarded network fetcher, root documents checked, paths redacted. Default is restricted (below the base directory, no network). New public members `SchemaSecurityOptions.AllowedHosts` and `SchemaSecurityOptions.RedactPaths`; `AllowNetwork` alone no longer opens every host; `SchemaSecurityOptions.Permissive` is the opt-out. RS-01 fall-through of `xsl:import-schema` closed. See [docs/security.md](docs/security.md).
- `unparsed-entity-uri` cache is per run (access scope) and document, not per document: the first run's policy no longer decides for later runs.
- `PathRedactor` (`RedactPaths`) also redacts bare POSIX absolute paths after a marker word (`file`, `path`, `cannot open`, ...) and the file names carried by an exception, without touching XPath or QName text; the root replacement is case-sensitive off Windows.
- RT-05 follow-up: XPath, XQuery and the XPath expressions of a stylesheet poll the compile `CancellationToken` while parsing (every 256 tokens), and an XQuery import chain polls it between modules. Import chains deeper than 500 modules are `XSEC0002` (a chain of 20 000 modules used to overflow the stack).

### Release preparation (2026-11-17)

- XML documentation for every public type and member of the four packages (`CS1591` is an error in them, the xml files ship in the packages); the remaining doc-comment warnings are fixed and no longer suppressed. No API surface change.
- SourceLink (bundled in the .NET 10 SDK) and deterministic CI builds; the symbol packages carry the source link map when the checkout has an origin remote.
- CI on Windows and Linux (build, tests, pack, package checks) and a conformance job; `SuiteLocation` finds the W3C suites next to the repository.
- Regular expressions accept the Unicode 9.0 block names `IsAdlam`, `IsBhaiksuki`, `IsMarchen` and `IsTangut` (astral blocks) at every language level.
- Stale "not yet enforced" and `xpath31-plan.md` comments corrected.

### Breaking: naming and consistency pass (api-review step 10, owner decision Q2 = A)

One breaking pre-1.0 change (versions stay `0.x` previews). Each row is its own commit; the API baselines in `tests/Xslt.ApiSurface.Tests/api-baseline/` show only these moves.

| Old | New |
| --- | --- |
| `Xslt.Transform.DtdMode`, `Xslt.Transform.FileAccessMode` (declared in the `Xslt.XPath` assembly) | `Xslt.XPath.Security.DtdMode`, `Xslt.XPath.Security.FileAccessMode` (add `using Xslt.XPath.Security;`) |
| `Xslt.Transform.XsltSecurityOptions` (in the `Xslt.Transform` assembly) | `Xslt.XPath.Security.SecurityPolicyBuilder` (in the `Xslt.XPath` assembly, so XQuery and schema hosts can use it too). Same members; an empty builder is still `Legacy`, not `Restricted` (SECREV2-7 is undecided) |
| `Xslt.XPath.Xdm.XPathErrorException`, `Xslt.XPath.Xdm.ErrorLocation` | `Xslt.XPath.XPathErrorException`, `Xslt.XPath.ErrorLocation` (root namespace; add `using Xslt.XPath;`). `ErrorName` is now a `QName` that is never null (the `err` namespace unless set); it was `QName?` |
| `Xslt.XPath.Xdm.XPathException` | `Xslt.XPath.XPathDynamicException` (same behaviour; not sealed because `SecurityPolicyException` derives from it) |
| `Xslt.XPath.Parsing.XPathStaticException` | `Xslt.XPath.XPathStaticException` |
| `Xslt.Transform.Serialization.SerializationParameters` (record, public) | internal (renamed `OutputParameters`); the one public type is `Xslt.XPath.Serialization31.SerializationParameters` (a mutable class, defaults of `fn:serialize`: `OmitXmlDeclaration` true) |
| `XdmResult.Serialization` (record, `with` expressions) | returns a new `Serialization31.SerializationParameters` with the effective values of `xsl:output`; use `XdmResult.Serialize(new SerializationParameters { ... })` instead of `r.Serialize(r.Serialization with { ... })` |
| `XdmResult.Serialize(Transform.Serialization.SerializationParameters)`, `XsltTransformation.ResultDocumentWriter` (`Func<Uri, record, TextWriter>`) | the same members with `Serialization31.SerializationParameters`. Everything set on the object counts as specified, so the output method is not chosen from the shape of the result tree any more (the class default is `xml`); `version`, `html-version` and `item-separator` count as specified only when set |
| public constructor `XdmResult(XdmDocument, SerializationParameters)` | internal |
| `XQueryCompiler.CompileLibrary(string, string)` | `CompileLibrary(string, string, CancellationToken)` (source compatible, binary incompatible) |

New API in the same pass: `XsltCompiler.Compile(string)`, `Compile(TextReader)`, `Compile(Uri)` and a `CancellationToken` variant of every compile entry point (`XsltCompiler`, `XQueryCompiler.Compile/CompileLibrary`, `XPathExpression.Compile`; `XSEC0004`, partial RT-05). `XsltCompiler` compiles with a snapshot of the options object (changes after `Compile` no longer reach the executable). `UriPolicy` has value equality (lists compared element by element), so equal policies built separately are equal; `SecurityPolicy` and the other records follow. `XPathErrorException.ErrorName` is never null. The extension function builder's registration methods carry `[RequiresDynamicCode]`/`[RequiresUnreferencedCode]`. Static expressions of a stylesheet now run under the step and time limits of the policy (they had no budget).


### Breaking: the public API is cut down to the designed surface (API freeze pass, steps 4 to 9)

The public surface of the four packages shrinks from 290 to 141 public types (nested types included). Everything the review classified as accidental is now `internal`: the parsers and the evaluator (`XPathParser`, `XQueryParser`, `XPathEvaluator`, `Coercion`, `AtomicMap`, `XQueryStaticSettings`), the function library and modules (`FunctionLibrary`, `XPathFunction`, `FunctionRegistry`, the `*FunctionsModule` classes), the formatting engines and `DecimalFormat`, `RegexTranslator`, the hook interfaces and registries (`ITransformHook`, `IXmlParserHook`, `ISerializerHook`, ...), the schema seam (`ISchemaContext`, `ISchemaType`, ...) and the component model, content models, simple types and validation plumbing of `Xslt.Schema`, `Seq`, `Atomics`, `NodeAxes`, `ArraySequence`, the function item subclasses, `ExecutionBudget`, `Serializer31`, `LanguageFeatures`, `IResultSink`, `NodeSerialization`, `PostureProbe`, `StreamSelect` and the token-source and window layers of the streaming cursor.

Public members that named those types went with them: `StaticContext.Functions/WithFunction(s)/Schema/WithSchema`, `DynamicContext.Functions/Schema` and the hook properties, `XdmNode.TypeAnnotation`, `XsdSchemaSet.Types/Elements/TryGet*` (the set implements `ISchemaContext` explicitly), `XsdSchemaCompiler.BuiltInTypes/CompletionSteps/...`, `XsdValidator.CreateValidator`, `XsdSchemaSetBuilder`, `StreamingCursor.Matches/MaterializeWindow/CopyCurrentTo`. Hosts register C# functions only through `ExtensionFunctionSet`; the raw `RawFunction` registration is gone from the guide (use `XdmSequence`/`ISequence`/`object` parameters and `params`, see [docs/extension-functions.md](docs/extension-functions.md)); casting and comparison of values go through XPath expressions ([docs/xdm.md](docs/xdm.md)).

The data model is closed: `ISequence`, `IItem`, `INode` and `IAtomicValue` cannot be implemented outside the library, `ItemBase` and `XdmFunctionItem` cannot be derived (private protected constructors, internal abstract members).

New API: `StreamingCursor.Select(string path)` (the streamable path subset; replaces the public `StreamSelect`), `XsltExecutable.Streamability` (`StreamabilityReport`, `StreamabilityEntry`, `StreamabilityVerdict`: which constructs the streamability analysis accepts; replaces `PostureProbe`). `XsltFnTransform` stays public.

Packaging: the dependencies between the four packages are exact (`[0.1.0-preview.1]`), and the packed assemblies carry no `InternalsVisibleTo` for the conformance and benchmark tools (`-p:IncludeToolFriends=false`, see [docs/packaging.md](docs/packaging.md)). No behaviour change; the API baseline (`tests/Xslt.ApiSurface.Tests`) records the diff of every step, and it now also lists auto-property accessors, which the first version of the dump had dropped. Details and decisions: [docs/api-review.md](docs/api-review.md), "Freeze pass results".

### Security: resource limits that the second review found to be bypassable (SECREV2-1 to SECREV2-6)

Under a policy with limits (the default `Restricted` and any policy you set limits on; `Permissive` and `Legacy` are unchanged), these now end in `XSEC0002`/`XSEC0003` instead of running for minutes or throwing `OutOfMemoryException`:
a quadratic general comparison (`$a < $b` over two long sequences, XPath and XQuery) is charged to the step budget and the wall clock; `xs:integer`/`xs:decimal` from a string longer than 1 000 000 characters is refused;
indented serialization is counted against `MaxOutputCharacters` and `fn:serialize` against `MaxStringLength`; `fn:analyze-string`, `fn:json-to-xml`, `fn:parse-json`, `fn:string-to-codepoints` and XQuery element and document constructors respect `MaxNodes` and `MaxSequenceLength`;
the width modifier of `format-date`, `format-dateTime` and `format-time` respects `MaxStringLength`. Errors of `unparsed-text*` and `json-doc` are redacted when they are created, so `$err:description` of a caught error shows no host path.
A policy that sets `MaxNodes` now also gets an execution budget object (for the per-run node count of XQuery constructors). No public API change. Details: [docs/security.md](docs/security.md), "SECREV2".

### Breaking: XPath-only and XQuery hosts without a policy get default access rules (SEC10b)

`DynamicContext`/`XQueryExecutable` evaluations that carry no `SecurityPolicy` used to read any local file with `fn:doc` and `fn:json-doc` and ran `fn:transform` under `Legacy`.
Now such an evaluation reads local files below the directory of the static base URI only, no network (`XSEC0001` otherwise), keeps one document cache per evaluation, and
`fn:transform` is off (`XSEC0005`) unless the host registers a policy. Limits and the execution budget stay opt-in: a policy with `MaxSteps`, `WallClockTimeout` or
`MaxRecursionDepth` now bounds an XPath-only or XQuery evaluation (a fresh budget per evaluation, `XSEC0003`), and a `CancellationToken` cancels it (`XSEC0004`). Removed: the
process-wide `LegacyDocCache` and the unpoliced branch of `fn:doc`, `fn:json-doc`, `fn:unparsed-text*`; the policy-less `Legacy` fallback of `fn:transform` (RS-03).

Migration: trusted hosts name `SecurityPolicy.Permissive` (or `Legacy`) on `DynamicContext.Security` / `XQueryCompiler.Security`, and call `XsltFnTransform.Register(SecurityPolicy.Permissive)` when XPath or XQuery without a policy must run `fn:transform`.

New API: `XPathExpression.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(XQueryContext, CancellationToken)`, `XsltFnTransform.Register(SecurityPolicy)`.
Details: [docs/security.md](docs/security.md), "Default for XPath-only and XQuery hosts (SEC10b)".

### Internal: context copies are smaller (LIM4c)

The resolvers and hooks of `DynamicContext` live in the shared host-services holder; a copy is 144 bytes instead of 208 and `quick` allocation drops by 4.6 percent. No API change.

### Breaking: the XSLT default security policy is now `Restricted` (SEC10a)

`XsltCompilerOptions.Security` used to start as the `Legacy` policy. It now starts as `XsltSecurityOptions.Restricted`, and a `null` security means `Restricted` as well.
A host that sets nothing now gets: file reads below the stylesheet directory only, no network, no `xsl:result-document` files, `xsl:evaluate`, `fn:transform` and
`fn:load-xquery-module` off, resource limits (100 000 000 steps, 5 minute wall clock, 2 000 nested calls, 10 M nodes, 100 M characters, 10 M sequence items) and host paths removed
from error texts.

Migration: trusted stylesheets and documents opt out explicitly.

```csharp
var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Legacy };       // the behaviour before this change
var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive };   // any local file, external DTD subsets
```

New API: `XsltSecurityOptions.Restricted` and `XsltSecurityOptions.Legacy` (builders of the presets, next to the existing `Permissive`). The property defaults of
`new XsltSecurityOptions()` are unchanged (they equal `Legacy`).

XPath-only and XQuery hosts (`DynamicContext.Security`, `XQueryCompiler.Security`) followed with SEC10b (above). Details, the list of what migrating hosts hit first and the opt-outs: [docs/security.md](docs/security.md), "Default policy and migration (SEC10a)".
