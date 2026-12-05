# Roadmap

Planned and deferred work, nothing else. What the product does today is in [features.md](features.md) and [spec-coverage.md](spec-coverage.md); measured conformance is in the generated reports ([conformance.md](conformance.md), [qt3-status.md](qt3-status.md), [xslt-status.md](xslt-status.md)); how the work is done is in [process.md](process.md).

**Goal.** A universal, fully managed C# (.NET 10) XSLT 3.0 / XPath 3.1 library without a native or Java dependency, measured against stated criteria: conformance baselines that do not regress, memory and throughput characteristics that are documented and gated, and robustness under hostile inputs. "Best available processor" is not a criterion until a reference comparison exists.

**Guiding principle.** The default path stays small, fast and safe. A marginal feature that adds complexity, memory or steps to the common run is opt-in and has to prove that the default path is unchanged (allocation compare of the quick benchmark under both policies plus the conformance gates on every change; see [architecture.md](architecture.md) and [benchmarking.md](benchmarking.md)).

Effort: S about 1 to 2 days, M 2 to 3, L 3 to 4 or more (agent-days of the current way of working).

## 1. Before the first release

| Id | Task | Effort | Notes |
| --- | --- | --- | --- |
| NS2 | **Namespace consolidation, second pass.** The public types of all four packages in two namespaces, `Xslt` (everything a host calls or configures) and `Xslt.Xdm` (the data model); a host then needs 1 or 2 `using` lines instead of 2 to 4. Internal types keep their namespaces | M (1.5 to 2 days, one serialised pass, nothing else in flight) | Plan, target layout, files, risks and order of work: [namespace-plan.md](namespace-plan.md). Namespace text only: the API baseline is refreshed with the equivalence check and the benchmark must be byte-identical. It is a breaking change, so it belongs before the first release |
| REL1 | **CI that has run.** The workflow `.github/workflows/ci.yml` (Windows and Linux matrix: build, tests, pack, package checks, a conformance job) needs a remote to run on; Linux stays informational until seen green. Set `RepositoryUrl` and verify SourceLink in the packed pdb | S | Nothing of the workflow has run yet; what is unverified on Linux is listed in [process.md](process.md) |
| REL2 | **Linux evidence.** The Linux hostile-path tests (symlinks, `/proc`, `/dev`, case-sensitive roots, Windows device names, UNC, alternate data streams) exist but have never run on Linux. A FIFO or other non-regular file below an allowed root is refused with `XSEC0001`: unverified on Linux (the file-kind check uses a `statx` P/Invoke whose offsets and libc lookup have never run; a two-byte mode read should use `BitConverter.ToUInt16(buffer, 28)` to be big-endian safe; macOS has no FIFO probe). Also unverified: UNC-like `file://` URIs on Linux, the W3C suites on a case-sensitive file system, conformance timeouts on 2 to 4 vCPU runners. There is no `.gitattributes` (line endings) | S | Run the full unit suite, `PlatformHostilePathTests` and the conformance gates on a Linux container; the Linux conformance leg stays `continue-on-error` until seen green ([process.md](process.md)) |
| REL3 | **Third-party notices.** The legal wording of `THIRD-PARTY-NOTICES.md` is to be reviewed by the owner; the Unicode generator script and the `SpecialCasing` version are not recorded | S | |
| REL4 | **Truthful READMEs.** Re-check `README.md`, the package READMEs and [features.md](features.md) against the code at release time | S | Doc samples are compiled by `tests/Xslt.Consumer.Tests`; prose is not |
| REL5 | **Performance gate with a time baseline.** `perf` gates time as the summed minimum over rounds against a same-machine file (noise about 4.5 percent between two idle runs, so it catches 10 percent, not less); it is not part of `quick`. A committed time baseline does not travel between machines, so the time gate belongs on a fixed gate machine; the quick benchmark gates (allocation, both policies) are not for shared CI runners | S | See [benchmarking.md](benchmarking.md) |
| REL6 | **Exit criteria for performance.** Published baseline and final numbers, no known O(N^2) hot path, documented memory and throughput characteristics, a statement of the enforced limits (the limits are in [security.md](security.md)) | S | The remaining performance items are in section 5 |
| REL8 | **Flake list.** Entries of the flake list in [process.md](process.md) expire; fix them, extend with a reason, or promote them to gate failures. Unresolved causes: `HostServicesTests.Setter_ChangesOnlyItsOwnContextAndLaterCopies`, `ExtensionFixtureTests.Security_CallTimeoutIsPerCallNotPerRun` (could move to the timing collection), the exact failing names of `NetworkHostileTests` | S | |
| REL9 | **Stress tests.** A leak check over repeated runs of one executable, and a batch of 10,000 small documents (2,000 are measured) | S | [benchmarking.md](benchmarking.md) |
| CTX1 | **Run context cleanup.** Move the two remaining statics (`ResultDocumentInstruction.DefaultBase`, `AccessScope.OutputRootOf`) and the remaining side tables onto the run context, then delete the statics | M | [process.md](process.md), [benchmarking.md](benchmarking.md) |
| REL7 | **Corpus of real-world stylesheets.** The 37 authored cases under `tests/Xslt.Transform.Tests/Corpus` ([testing.md](testing.md)) grow with stylesheets from real users | ongoing | |

## 2. API

| Id | Task | Effort | Notes |
| --- | --- | --- | --- |
| POL1 | **Unification of the security option shapes.** One public policy concept, `SecurityPolicy`, for XSLT, XQuery, XPath and the schema loader alike (`SchemaSecurityOptions` becomes an internal projection of the policy); `SecurityPolicyBuilder` stays only as the optional builder; `AllowDynamicEvaluation` and `MaxExpressionDepth` leave `XsltCompilerOptions` in favour of `Security.Features.DynamicEvaluation` and `Security.Limits.MaxExpressionDepth` (or stay as documented shortcuts); one place to set the policy per run (`XsltTransformation.Security` read-only or removed, a narrower policy passed to `Transform(...)`) | M (2 to 3 days including docs) | Planned, to be started when wanted. Breaking for every host that sets `options.Security.AllowedDirectories.Add(...)`, `options.AllowDynamicEvaluation` or `SchemaSecurityOptions` (about 15 public members, the four samples, the security guide and the doc samples change); behaviour must be identical, so the hostile-input suite, the capability-matrix tests and the quick benchmark with both policies stay green. The shape is changed, not the checking mechanism of the limits. If it is done at all it belongs before the first release |
| API1 | **Remaining shape items** ([api-design.md](api-design.md) section 10): a compiler shape shared by XPath, XQuery and XSLT (options in the constructor, hook registration per compiler instead of per process: `XsltCompiler` registers process-wide `fn:transform` and XML parser hooks, `XQueryEngine.Install()` is a static switch); one parameter-bag shape and one resolver style; `ResultSequence` and the parameter dictionaries typed with `XdmSequence`; public sealed error leaves for schema errors; `XQueryExecutable.IsUpdating` placeholder and `Evaluate` overload alignment; `ExtensionInvokerMode` internal or kept; decide whether `XsltFnTransform` stays public | M | Each item is breaking or a behaviour decision; decide before the freeze or leave as documented limitations |
| API2 | **`StreamingCursor.SelectValues(path)`** or a dedicated streaming exception, so that reading the text of a selected element does not need `ConsumeStringValue()`: needs a design (how the cursor advances, what happens to nested content, how the error contract of `XTSE3430` is kept) | S to M | |
| API3 | **Tool friends.** The `InternalsVisibleTo` grants to the conformance and benchmark tools exist only in non-packing builds; shrink the list by public equivalents where a tool needs a type | S | |

## 3. Security

| Id | Task | Effort | Notes |
| --- | --- | --- | --- |
| RS-03 | **Policy-less XPath-only and XQuery hosts.** A context without a policy has the access rules of `Legacy` (below the base directory, no network) with `fn:transform` off. Open: `fn:load-xquery-module` without a policy still works with an `IModuleResolver` or a policy; a policy-less context does not get the `Restricted` limits (a budget and the limit reads on every XPath evaluation are an owner decision) | S if decided | See [security.md](security.md), "Default for XPath-only and XQuery hosts" |
| SEC-C | **Cancellation coverage.** Not polled and documented as such: `XsdValidator` (location hints), the reader of a streamed source; a single `Regex` construction of up to the cost limit and other uninterruptible BCL steps run to their end | S | The token is polled everywhere else ([security.md](security.md)) |
| SEC-H | **Caches that outlive a run.** The translated-regex cache is process-wide and bounded (512 entries, 2^23 characters), so a tenant that generates many distinct patterns evicts the compiled regexes of others; the per-instruction cache of `xsl:evaluate` expressions lives as long as the executable. A per-tenant scope, an eviction policy and a check of the `xsl:evaluate` cache bound would remove that interference | S to M | Not a defect for a single-tenant host; verify the `xsl:evaluate` cache bound before closing |

## 4. Language and specification coverage

| Id | Task | Status | Notes |
| --- | --- | --- | --- |
| SC12 | **XSD 1.1.** Assertions (`xs:assert`, `xs:assertion`), conditional type assignment (`xs:alternative`, `xs:error`), open content, `xs:override`, `notQName` and `notNamespace` wildcards, default attribute groups, `xs:all` relaxations, 1.1 datatypes and identity constraints; opt-in `XsdVersion` option, XSD 1.0 path unchanged | planned, ready to start; L (21 to 26 agent-days in ten packages SC12a to SC12j) | Breakdown, order, gates (a new `baseline-xsd11.json` from the W3C XSD suite, about 2,300 tests that are 1.1 only; `baseline-xsd10.json` must not regress), risks and the cost rule: [xsd11-plan.md](xsd11-plan.md). 8 XSLT and 22 XQuery catalog tests depend on it. Value is low until a host wants it. Out of scope: `xs:precisionDecimal`, XML 1.1 |
| SC10 | **Streaming validation.** The XSD validator driven by the events of the streaming cursor (no tree), so a streamed source can be validated while it is streamed; `xsl:source-document validation=` over the cursor; how the posture analysis treats typed `schema-element()` tests; re-measure the 255 XSLT tests of class H that need both streaming and schemas ([schema-design.md](schema-design.md)) | deferred; M (2 to 3 days) if started | No host needs it: validation over a tree already works and streaming execution is partial and opt-in. A validating cursor pays off only together with a streaming execution that covers the shapes hosts use. Triggers: a host that must validate and transform documents too large for memory, or the decision to complete streaming execution. `StreamNode` stays untyped until then |
| STR1 | **Streaming result sink.** The principal result and `xsl:result-document` outputs are serialized incrementally, so total memory (input plus output) is bounded, not only input memory; comes before more streamed constructs | in progress | [streaming-execution.md](streaming-execution.md) |
| STR2 | **More streaming execution:** template rules of streamable modes (`apply-templates`), `xsl:iterate`, `xsl:fork`, streamable accumulators, the common value-of and copy-of expression forms; **end-to-end streaming** with bounded total memory for the streamable stylesheets of the W3C streaming tests, verified by the memory harness; the decision on enabling the analysis and streaming execution by default (and `system-property('xsl:supports-streaming')`), taken with the sweep, false-rejection and memory data | deferred, not for the first release | Coverage of the W3C streaming tests is small (a long tail of one-off expressions); shape-by-shape recognition does not converge on end-to-end streaming. The shipped alternative is `RequireStreamedExecution` and the compile-time report |
| NUM1 | **Arbitrary-precision `xs:decimal`.** `div` and double-to-decimal casts are limited to `System.Decimal` precision | open | [xpath-support.md](xpath-support.md) |
| SER1 | **HTML5 serialization rules** beyond the DOCTYPE and version check | open | [xslt-support.md](xslt-support.md) |
| UNI1 | **`misc/unicode-90`** (regex Unicode category data pinned to Unicode 9.0): the engine defects and timeouts of that set are outside every gate; nothing replaces the exclusion yet | deferred | [conformance.md](conformance.md) |
| XQ-H | **Host invocation API for XQuery from XSLT** beyond `fn:load-xquery-module` | possible later enrichment | The specifications touch XQuery at the edges (`fn:load-xquery-module`, the `xquery_invocation` feature) |

## 5. Performance

Measure first, then optimize in independent streams, each justified by a measured baseline and protected by the conformance gates. A stream is dropped if the gain does not justify the complexity.

| Id | Task | Notes |
| --- | --- | --- |
| PERF-A | **Early exit** for `head(//a[1])`, `(//a[1])[1]` and `[1]` of a predicated path in order: the first result in document order is not the first hit of a depth-first search, so these keep the general evaluator | open |
| PERF-B | **Node store and context allocation:** the tree-builder `Int32[]` arrays (a design change of the node store), `ExecContext` (immutable and shared by captured sequences, not recycled), relative steps such as `@name` that allocate node wrappers and iterators per access, atomic map sizing | open |
| PERF-C | **Function-call and template-application hot path:** allocation per call and per `apply-templates`, name interning (a QName table with integer comparison), template-rule indexing, `ArrayPool<T>` for internal buffers, lazy sequences and struct enumerators beyond the early-exit forms | open |
| PERF-D | **Memory of large documents:** tree build cost, span-based tokenizing and parsing (including the UTF-8 token source of the cursor), node-tree memory model (namespace storage, string sharing) | open |
| PERF-E | **Run on the caller's thread.** A transformation runs on a pooled large-stack worker thread; running on the caller's thread needs an explicit depth limit and changes which thread-statics a run sees (a semantic change for `fn:transform` and the API) | open, needs a decision |
| PERF-F | **Remaining streams:** compiled evaluation of hot paths, allocation-free serialization, arbitrary-precision numerics with a small-value fast path, persistent map and array structures, compile-time slots for all variable kinds | open |
| PERF-G | **Reference comparison.** One comparison against another processor on a common subset to calibrate "fast" | open |

## 6. Packaging and trimming

| Id | Task | Effort | Notes |
| --- | --- | --- | --- |
| TRIM2 | **Document and script the publish modes (optional).** Extend `samples/trim-smoke.ps1` with a native AOT variant (skipped with a message when `vswhere` or the ILCompiler package is absent) and a trimmed plus ReadyToRun variant that print size and first-transform time, keep it out of CI; extend the "Trimming and native AOT" section of [packaging.md](packaging.md) with anything the script learns. No project file or public API change, no benchmark gate needed | S | The facts measured so far are in [packaging.md](packaging.md) |
| TRIM3 | **Diagnose `TrimMode=partial`**: a trimmed publish in partial mode crashes at run time with a missing `System.Runtime` facade, with and without the library's trim attributes, while an empty console application in that mode works; unknown whether it is an SDK issue or specific to the reference chain | S | Non-default mode; one line in the packaging notes if a consumer asks |

## 7. Not planned

- XML 1.1, the XSLT and XQuery static typing feature, XQuery Update, Full Text and Scripting, an XQuery 1.0 mode, `xs:precisionDecimal`.
- Extension instructions and vendor namespaces (EXSLT, `saxon:`).
- A trim-safe and AOT-safe registration path for host extension functions (it would need a host-side source generator, a new public API and a package, and has no effect on default-path speed). Native AOT works for everything else.
- A public AST-free declaration of raw extension functions (typed delegates with `XdmSequence`, `ISequence` or `object` parameters cover the need).
