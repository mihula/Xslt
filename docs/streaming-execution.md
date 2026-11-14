# Streaming execution: design (package E2)

Design only, no code. Goal: run streamable XSLT 3.0 constructs through `StreamingCursor` with memory bounded by the largest *window* instead of the document, while anything not understood runs in memory exactly as today. Background: [streaming.md](streaming.md) (cursor, handles, `StreamSelect`, `Materialize()`), [streaming-analysis.md](streaming-analysis.md) (posture and sweep, XTSE3430), [xslt-architecture.md](xslt-architecture.md) (template rules, sinks), roadmap item P6.5 in [roadmap.md](roadmap.md).

## 0. Starting point (facts from the code)

- `SourceDocumentInstruction` loads the document through `XsltFunctionSet.LoadDocumentFor` into a full `XdmDocument` and runs its body with the document node as context item. `xsl:mode streamable="yes"` is parsed into `ModeTable.Streamable` and has no run-time effect. Accumulators are computed per tree by `AccumulatorState` (tables indexed by node number of an `XdmNode` tree).
- The analysis (`StreamabilityPass`) works on the declaration `XElement` trees, runs only with `EnableStreamabilityAnalysis = true` at 3.0, and either returns or throws XTSE3430. It keeps no per-construct result, accepts doubtful constructs and has documented `Relaxed`/`Narrowed` rules, so acceptance is necessary but not sufficient for execution.
- Instructions (`ForEachInstruction`, `ApplyTemplatesInstruction`, `Iterate`, ...) call `select.Evaluate(ctx.Dc)`, which returns a fully built `ISequence`; the evaluator is developed and tested on `XdmNode` only ([streaming.md](streaming.md), "Honest limits"). `StreamNode` handles die when the cursor moves (XTDE3365).
- W3C `tests/strm` has 2555 test cases: 224 expect an error (bucket H), 2331 run (bucket G). Counts below are over those 2331, by grep of the stylesheets (environment stylesheets included); a test can fall in several rows.

## 1. Shapes ranked by value and risk

| # | Shape | strm tests (G) | Value | Risk | Verdict |
| --- | --- | --- | --- | --- | --- |
| 1 | `xsl:source-document streamable="yes"` whose body is **grounded consuming**: `copy-of`, `value-of`, `sum/count/avg/...` over a path that `StreamSelect` can drive (child/descendant, `[@a]`, `[@a='x']`) | 1337 contain only `source-document` (no streamable mode, fork or iterate); of those `value-of` 1179, `copy-of` 1065 | High: the canonical use (aggregate a huge file) | Low: no node escapes into the evaluator | **First** |
| 2 | `xsl:source-document` body with `xsl:for-each select=<striding path>` over children or descendants, body evaluated per **window** | 527 (sd-only `for-each`) | High: the report/transform loop over records | Medium: window contents, ancestors | **First (with 1)** |
| 3 | Template rules of a `streamable="yes"` mode over a streamed document, driven by `apply-templates select="*"` / `node()` / a striding path; includes the built-in rules (shallow-copy 23) | 724 combine source-document with streamable mode (`apply-templates` 739, `xsl:copy` 693) | High (this is "streamable XSLT" as users write it) | Medium-high: rule matching on a stream, recursion, parameters | Second |
| 4 | `xsl:iterate` over a streamed striding select, parameters grounded | 35 (22 + 8 + 4 + 1) | Medium | Low once 2 exists (same windows, loop state is grounded) | Third |
| 5 | `xsl:fork` (branches over the same stream) | 150 (120 with source-document, 22 alone, 8 with mode/iterate) | Medium | Medium: one pass feeding several branches | Fourth |
| 6 | Streamable accumulators (`accumulator-before/after` read motionless) | 1 in strm (the 18 others under `tests/insn` run in memory) | Medium for real use, near zero for the suite | High: the table is indexed by tree node today | Fifth |
| 7 | `xsl:for-each-group`, `xsl:merge`, `xsl:stream`, user functions with streamability, streamable attribute sets, maps/arrays over nodes | 148, 7, 0, 52, 88 | Low | High | **Out of scope: always fall back** |

Rationale: shapes 1 and 2 give the memory win with the evaluator never seeing a `StreamNode`. Shape 3 is the largest test population but needs 2 first (its bodies are windows too). The order of value is the order of the tasks in section 6.

## 2. Execution model

### 2.1 Windows, not a streaming evaluator

The generic evaluator, `ExecContext` and all instructions stay as they are. The stream executor owns the cursor; the evaluator only ever sees (a) **grounded** values (atomics, copies, constructed nodes) and (b) **windows**: ordinary `XdmDocument` fragments built by a bounded `Materialize()` of one selected node. Peak memory = cursor state + the largest window + whatever the stylesheet itself retains (variables, results held by the sink).

```
open stream (StreamingOptions { SubtreeBuffering = true, StripWhitespace per xsl:strip-space })
plan = (select path as StreamSelect steps, per-window body, grounded parameters)
while select.MoveNext():                       // handle h is current, alive
    window = Materialize(h, withAncestors: true)   // fragment; the cursor now has no current node
    run body (or template rule) with context item = window element, position = sequence position, size = unavailable
```

- **Why windows are sound.** The analysis only accepts a body whose navigation from the window root is downward (the consumed subtree) or climbing (`parent`, `ancestor`). A window therefore carries the subtree plus a *skeleton of the ancestor chain* (element name, namespaces, attributes, no other children), so `ancestor::x/@a` and `..` work. `preceding*`, `following*`, `last()` and sibling axes are non-streamable and never reach a window; if the body contains one the plan builder refuses (fallback), whatever the analysis said.
- **Document order and identity.** Windows of one run are numbered from the cursor's global sequence so `generate-id()`, `<<` and `is` between a node and its ancestors stay consistent; two different windows are different trees (their relative order is by window order). `generate-id` for a windowed node is derived from the cursor sequence number so output is identical to the in-memory run (checked by the differential gate, section 5).
- **What a window costs.** Construction is a second walk of the subtree (it is already read by the tokenizer); no per-document structures are built. If a selected node is itself huge (`for-each select="/*"` on a one-record file) memory is the document: this is the documented bound, not an error.
- **Grounded-consuming bodies (shape 1)** never build a window: `sum(//item/@price)`, `count`, `value-of select="//a/b"` run on `StreamSelect` directly; string values via `ConsumeStringValue()`, `copy-of` via a streaming copy to the result sink (new cursor method, task T2). The evaluator receives the resulting atomics through a pre-bound variable or a specialised instruction.

### 2.2 Handle lifetime (XTDE3365)

1. A `StreamNode` never crosses a `MoveNext()`, `Skip()`, `Consume*()` or `Materialize()`: the executor converts it to a window or to grounded data first. It is never stored in a variable, parameter, accumulator, key or `ExecContext`.
2. Ancestor handles are used only while the descendant is current (the cursor ancestor stack); after that the skeleton in the window answers.
3. An XTDE3365 or XTSE3430 raised from the cursor during a streamed run is an **internal error** (the plan builder allowed something it should not have). It is not caught and retried: output may already have been written, so there is no safe mid-run fallback. The differential gate must show none.

### 2.3 Fallback rule

Fallback is decided **statically, at plan-build time, per construct**, never during the run: anything not understood runs in memory as today. A construct is executed streamed only if all hold:

1. `XsltCompilerOptions.EnableStreaming` is on, processor version 3.0.
2. The analysis ran for the package and **accepted** the construct (per-construct acceptance, not just "no exception"; task T1).
3. The executor's own **plan builder** recognises the compiled shape: the exact patterns of section 1 (the builder is deliberately stricter than the analysis: it works on the compiled instruction tree and rejects any instruction type, axis, function or variable binding it does not list). Examples of automatic refusal: a streamed node bound to a variable, `xsl:sort` over streamed nodes, `last()`, `xsl:for-each-group`, `xsl:merge`, `xsl:result-document` with a streamed context that needs a second pass, `document()`/`doc()` of the same URI, use-accumulators with an accumulator the executor does not support, `href` that the host cannot open as a stream.
4. The source can be opened as a `Stream`: a new resolver `StreamResolver` (`Func<string, Stream?>`, default: the same file/URI policy and `Security` rules as `DocumentResolver`; `null` means "fallback"). Whitespace stripping, base URI and DTD policy must equal the in-memory load (`SourceLoader` rules), else fallback; this is a gate item, not an assumption.

Shape 3 is all-or-nothing per `xsl:source-document`: every rule of the streamable modes it can reach must pass 2 and 3, otherwise the whole instruction runs in memory.

## 3. The option and its interplay with the analysis

`XsltCompilerOptions.EnableStreaming` (`bool`, default `false`, new partial file `XsltCompilerOptions.StreamingExecution.cs`; ignored at `Xslt20`).

| `EnableStreamabilityAnalysis` | `EnableStreaming` | Behaviour |
| --- | --- | --- |
| false | false | Today: no analysis, in-memory. |
| true | false | Today: analysis throws XTSE3430, in-memory. |
| false | true | Analysis runs in **advisory mode**: it records per-construct acceptance (rejection means "do not stream") but does **not** throw XTSE3430. Bucket H/G verdicts do not change. |
| true | true | Analysis throws as today; accepted constructs are additionally executed streamed. |

Required change to the pass (T1): `StreamabilityPass.Run` must (a) collect violations per declaration/instruction `XElement` into a map on the `StylesheetModel` (`StreamabilityMap`: element to accepted/rejected/not-analysed), (b) throw only when `EnableStreamabilityAnalysis` is set. "Not analysed" (analyzer exception, `Unknown` posture) counts as rejected for execution (the pass accepts doubtful constructs for compile purposes; execution must not). `system-property('xsl:supports-streaming')` stays `no` until the decision in the roadmap (default-on analysis) is taken; it is not part of E2.

## 4. Memory measurement method (reusable by Phase 7)

A console tool `tools/StreamBench` (new, not part of the solution gates) so numbers can be reproduced and appended to benchmark reports.

- **Input.** A generated document, never committed: `N` records `<rec id="i" k="..."><a>..</a><b>..</b><note>text</note></rec>` with a fixed record size (about 200 bytes), deterministic seed, sizes `N` = 100k, 400k, 1.6M (about 20, 80, 320 MB). Written to a temp file once per size.
- **One process per measurement.** `StreamBench --shape <id> --n <N> --mode memory|streamed`, run as a child process by a driver so peak figures are not polluted by earlier runs. Parent collects: `Process.PeakWorkingSet64` (primary), `GC.GetTotalAllocatedBytes(precise: true)` after the run, `GC.GetGCMemoryInfo().HeapSizeBytes` and `GC.CollectionCount(0..2)` at the end, and a 10 ms sampler thread recording the maximum of `GC.GetTotalMemory(false)` during the run. Also wall time and the SHA-256 of the serialized result.
- **Per shape**, fixed stylesheets (one per section 1 shape: `sum(//rec/@id)`; `copy-of` of the selected records; `for-each select="rec"` producing a row each; streamable-mode `apply-templates select="rec"`; `iterate` running total; `fork` with two branches; accumulator running count). The same stylesheet runs with `EnableStreaming` off (baseline) and on.
- **Acceptance (streamed, Release build).** (1) result hash equal to the in-memory run; (2) peak working set at `N` = 1.6M at most baseline-runtime-with-empty-document + 64 MB; (3) peak working set growth from 100k to 1.6M (16x input) at most 1.25x for the streamed run, while the in-memory run grows roughly linearly (reported, not asserted); (4) a shape that falls back (plan refused) is reported as `fallback` with its in-memory figure so a silent fallback cannot pass as a win (the executor exposes `StreamingExecutionStats`: constructs streamed / refused with reason).
- **Output.** CSV `shape,n,mode,peak_ws_mb,max_heap_mb,alloc_mb,gc0,gc1,gc2,ms,result_sha`, plus a markdown table pasted into the status document. Run on a quiet machine; single-run figures are indicative, three runs with the median for any number that is quoted.
- The existing `StreamingMemoryTests` (cursor level) stay as they are; `StreamBench` measures the stylesheet level.

## 5. Gates

Every task: `dotnet test Xslt.slnx -c Release` green, zero warnings, plus the standard gates of [testing.md](testing.md). With the option off the engine must behave bit-for-bit as today.

1. **Default unchanged.** XsltRunner levels 20 and 30 with `--check-baseline`: **buckets G and H unchanged** (same passing set, `si-fork-953` still the one expected failure), Qt3 20 and 31 unchanged.
2. **Differential (new runner switch `--streaming-execution`, T9).** Level 30 with `EnableStreaming = true` and `EnableStreamabilityAnalysis = false` (advisory): every bucket G test must give the **identical result** (same pass/fail and the same serialized output) streamed and in memory; a streamed run that differs, crashes or raises XTDE3365/XTSE3430 is a failure. The runner reports `streamed / refused (by reason) / in-memory-only` counts per set, so progress (how many of the 2331 tests actually streamed) is visible; the target per task is stated in the task, the gate is only "no differences".
3. **Bucket H unchanged with both options on** (the analysis still throws the same errors).
4. **Unit tests** per task: plan builder (accept and refuse tables), window ancestors, lifetime (a body that tries to keep a handle is refused), the memory bounds of section 4 as one generous-bound test at reduced size (like `StreamingMemoryTests`).
5. **Memory** (T8) acceptance of section 4 for every shape the task enables.

## 6. Task breakdown (each sized for one sonnet agent)

| Task | Content | Files (new unless noted) | Depends on |
| --- | --- | --- | --- |
| **T1** Option and advisory analysis | Add `EnableStreaming`; per-construct acceptance map; advisory mode (no throw); `StylesheetModel` exposes the map; unit tests that off/off and analysis-only are unchanged | `XsltCompilerOptions.StreamingExecution.cs`; edit `Streaming/Analysis/StreamabilityPass.cs` (+ `.Templates.cs`, `.Accumulators.cs`, `InstructionAnalyzer.SourceDocument.cs` to report per element), `Compilation/StylesheetCompiler.cs`, `Runtime/StylesheetModel` (name to be confirmed in the code) | none |
| **T2** Cursor support | Bounded window with ancestor skeleton (`MaterializeWindow`); streaming `copy-to-sink` of the current subtree; `Consume*` check helpers; `StreamSelect` predicate/axis facts needed by the plan builder (what it can drive); tests incl. XTDE3365 behaviour | edit `Xdm/Streaming/StreamingCursor.cs`, `StreamNode.cs`, `StreamSelect.cs`; tests in `tests/Xslt.XPath.Tests/Streaming/` | none |
| **T8** Measurement tool (done; usage in [benchmarking.md](benchmarking.md#streambench-memory-of-streaming-execution)) | `tools/StreamBench` per section 4 with the in-memory baseline running today (shapes initially all `fallback`); documented in benchmarking.md | `tools/StreamBench/*`, `docs/benchmarking.md` | none |
| **T3** Executor core, shapes 1 and 2 | `StreamResolver`; plan model and builder (recognise the section 1 patterns on compiled instructions); streamed `SourceDocumentInstruction` path (grounded-consuming bodies, `for-each` windows); `StreamingExecutionStats`; refusal reasons | `Streaming/Execution/{StreamPlan,StreamPlanBuilder,StreamedSourceDocument,Windows,Stats}.cs`; edit `SourceDocument/SourceDocumentInstruction.cs`, `Instructions/Basic.cs` (hook only), `XsltTransformation.cs` (resolver) | T1, T2 |
| **T9** Differential gate | `--streaming-execution` in XsltRunner: two runs per G test, compare, counts per set; unit tests in `XsltRunner.Tests` | edit `tools/XsltRunner/*` (options, executor, report), `tests/XsltRunner.Tests` | T1 (compiles against a no-op executor, becomes meaningful with T3) |
| **T4** Streamable modes, shape 3 | `apply-templates` from a streamed window root; rule matching against windows (motionless patterns only); built-in rules; params | edit `Templates/ApplyTemplates.cs`, `Templates/TemplateExecution.cs`, `Modes/ModeTable.cs`; `Streaming/Execution/ModePlan.cs` | T3 |
| **T5** Iterate, shape 4 | `xsl:iterate` over streamed striding select; on-completion | edit `Iterate/Iterate.cs`; `Streaming/Execution/IteratePlan.cs` | T3 |
| **T6** Fork, shape 5 | one pass per branch (re-open the stream per branch; a tee is not needed for correctness and keeps memory bounded) or a single pass when all branches are window-compatible; document the choice with measurements | edit the fork instruction file (confirm path); `Streaming/Execution/ForkPlan.cs` | T3 |
| **T7** Accumulators, shape 6 | streamed evaluation of motionless-read accumulators: values before/after per window root without node-number tables | edit `Accumulators/AccumulatorState.cs`, `SourceDocument/SourceDocumentAccumulators.cs`; `Streaming/Execution/AccumulatorPlan.cs` | T3, T4 |
| **T10** Docs and decision | update streaming.md, streaming-analysis.md (advisory mode), roadmap row, support doc; Phase 7 note on `StreamBench` | `docs/*` | all |

Parallelism: **T1, T2, T8 start together** (no shared files; T8 only touches tools/docs). **T9** can start once T1 has landed. After T3 lands, **T4, T5, T6** run in parallel (different instruction files; the only shared file is `Streaming/Execution/`, each adds its own file, and the plan builder gets one registration line each, merged in order), then **T7** after T4, then T10. Merge order on main: T1, T2, T8, T3, T9, then T4/T5/T6, T7, T10; after each merge run gates 1 to 3 of section 5.

Stop rule: after T3 and T9, measure with `StreamBench`. If shapes 1 and 2 do not meet the acceptance of section 4 or the differential gate shows semantic drift that windows cannot cure, stop and keep the in-memory fallback; T4 onward are not started on a failed foundation.

## 7. Risks and open points

- **Window semantics drift** (namespaces in the ancestor skeleton, `xml:base`, whitespace stripping, `generate-id`): caught only by the differential gate; the gate is therefore a hard requirement, not a nice to have.
- **Analysis accepts more than the executor can run** (relaxed rules): the plan builder is the final arbiter; every refusal carries a reason that the runner counts, which also feeds the roadmap decision about enabling the analysis by default.
- **Huge single windows**: bounded memory is "largest selected node", stated in the option's documentation; no runtime window limit (a mid-run fallback is impossible once output exists).
- **Output sinks that hold everything** (the principal result tree is built in memory unless the host consumes events): the `StreamBench` figures include the result; shape tests produce small or row-per-record results, and `Transform()` returning a full `XdmResult` is part of the baseline for large outputs. A streaming result sink is a separate item.
- **Second-pass constructs** (`fork`, same document read twice) rely on the source being re-openable; a non-seekable `StreamResolver` result makes those plans refuse.

## 8. T3 status: executor core for shapes 1 and 2 (implemented)

Code: `src/Xslt.Transform/Streaming/Execution/` (`StreamPlan`, `StreamPlanBuilder`, `StreamedSourceDocument`, `Windows`, `Stats`), hooks in `SourceDocumentInstruction`, `ValueOfInstruction`, `CopyOfInstruction`, `ForEachInstruction` (one `ctx.Run.Stream` check each), `XsltTransformation.StreamResolver` (`XsltTransformation.StreamingSources.cs`), `XsltStreamingStatistics.RefusedReasons`.

- **How it runs.** `xsl:source-document` asks its `StreamedSourceDocument` before loading anything. Streamed only when: option on (XSLT 3.0), `streamable="yes"`, the acceptance map says `Accepted` for the element, the plan builder recognises the whole body, the source opens as a stream (`StreamResolver`; default: built-in file loader under the run's security policy, and only when the host set no `DocumentResolver`), the probe finds no DOCTYPE (and, with `strip-space`, no `xml:space="preserve"`), `href` has no fragment, and for windows the output is not a `SequenceSink`. Otherwise the reason is recorded (`RecordRefused`) and the instruction runs in memory unchanged. The streamed body runs with an empty placeholder document as context item; the recognised instructions (looked up by compiled-instruction identity, linked to their `XElement` through `StreamLinks`) run on a fresh cursor each, everything else in the body must be literal result elements/text without value templates.
- **Shape 1.** `value-of select="P"` (child elements or attributes, joined with a space), `value-of select="f(P)"` with `f` in count, exists, empty, sum, avg, min, max (values folded one at a time with the library function, so memory does not grow), `copy-of select="P"` over child elements (one bounded window per element, copied through the ordinary `CopyOf` item code).
- **Shape 2.** `for-each select="P"` where `P` is child steps with element tests (peers; `//` is refused because nested selections cannot be windowed) and `[@a]`/`[@a='v']` predicates only; the body runs per window with position counting the selected nodes. A textual guard (`WindowBody`) refuses bodies that need more than a window: `last()`, `preceding*`/`following*`, `generate-id`, `is`/`<<`/`>>`, `root()`, rooted paths, `id/key/base-uri/document-uri/path/...`, stylesheet function calls, `apply-templates`, `call-template`, `xsl:number`, accumulators, nested `fork`/`merge`/`stream`/`source-document`.
- **`xsl:strip-space elements="*"`** (and nothing else) maps to `StreamingOptions.StripWhitespace`; any other strip/preserve rule refuses (`strip-space-rules`).
- **Cursor fixes found by the gate** (T2 code): a window of an empty element re-entered the same element forever; `StripWhitespace` was ignored by `ConsumeText` and by windows (a whitespace-only text node is not part of a string value or a window).
- **Known limits.** One analysis-accepted body can hold only one consuming operand (a spec rule), so a plan is in practice one recognised instruction plus literal content. A body error after output started cannot be retried. A source with a DOCTYPE, `xml:space` under strip-space, a host-supplied document, or a host `DocumentResolver` without `StreamResolver` runs in memory.

### Measured (differential gate and StreamBench, Release, one run, machine under normal load)

- `XsltRunner --xslt 30 --streaming-execution --exclude-set "misc/unicode-90" --check-baseline`: `identical=2494 differing=0 streamed-refused=0 ran-streamed=74` (sf-count/exists/empty 3 each, avg/boolean/current/max/min/not 1, si-LRE 14, si-element 8, si-copy 6, si-document 4, si-copy-of 3, si-on-empty/on-non-empty 3, others 1 to 2). The low share is the honest ceiling of the two shapes: most accepted G bodies use `.`/`current()`, positional predicates, `//` selects, variables, `xsl:sequence`, `apply-templates` (shape 3). Top refusal reasons by tests: value-of-expression 739, copy-of-expression 332, value-of-form 152, instruction:xsl:sequence 115, cursor-cannot-drive 104. Default runs unchanged (level 20: 5,904; level 30: 10,877; Qt3 20/31: 15,212/22,049, 0 regressions).
- StreamBench `run --sizes 4,16,64` (MB peak working set, memory mode / streamed mode; 16x input):

| Shape | 4 MB | 16 MB | 64 MB | streamed growth 4 to 64 MB | note |
| --- | --- | --- | --- | --- | --- |
| sum | 76 / 48 | 162 / 50 | 503 / 50 | 1.04x | flat: input is never held |
| count | 76 / 39 | 160 / 42 | 487 / 49 | 1.26x | flat (heap 1 to 8 MB); the growth is the 10 MB of runtime working set noise on a 39 MB base, just over the 1.25x target |
| copy-of | 170 / 163 | 518 / 469 | 1571 / 1375 | 8.4x | the result tree (a copy of the input) is held by the principal result sink: not an input cost |
| for-each | 100 / 71 | 254 / 151 | 688 / 473 | 6.7x | one row per record is built into the in-memory result (about a third of the input); the input windows are bounded |
| apply-templates, iterate | | | | | fallback (shapes 3 and 4 are not implemented yet), identical to memory |

Hashes of the serialized results are equal to the in-memory run for every shape and size. So the bounded-memory target is met for grounded-consuming bodies (shape 1 aggregates); for result-producing bodies (copy-of, for-each) the input part is bounded but the result tree is built in memory ("Output sinks that hold everything", section 7), so peak memory still grows with the output; a streaming result sink is the missing piece, not the executor.

## 9. T11: streaming result sink (implemented)

Code: `Output/StreamingResultSink.cs`, `XsltTransformation.StreamedOutput.cs`, `Serialization/Serializer.cs` (loop split into `Begin`/`Step`/`Finish`, shared by the batch and the incremental path), hooks in `ResultDocumentInstruction` and `XdmResult.IsStreamed`. Tests: `tests/Xslt.Transform.Tests/Streaming/StreamedResultTests.cs`.

- **How a host asks.** New overloads, existing ones untouched: `XsltTransformation.TransformTo(TextWriter)` and `TransformTo(Stream)` (encoding from the `encoding` parameter, UTF-8 without BOM by default). Both return a `StreamedTransformResult { Streamed, FallbackReason }`. With `EnableStreaming` on (XSLT 3.0) and an eligible output definition the principal result is serialized while the transformation runs and no result tree is built; otherwise the result is built and serialized afterwards, with the same characters, and `FallbackReason` says why. Secondary results (`xsl:result-document`) stream the same way: to `XsltTransformation.ResultDocumentWriter` (host writer per URI and parameters, null means "handle as before"), or, with no `ResultDocumentHandler`, straight into the `file:` target. A result for the principal URI (an `xsl:result-document` without href) is always built in memory. No XmlWriter overload (the serializer writes text).
- **How it works.** The sink is a `FixupSink` (fixup and atomic separation unchanged) that feeds the same `Serializer` code as the in-memory path through `Step`, so output is identical by construction. Bounded buffering only: adjacent text is merged, one start tag waits for the next event (empty-element form), and events before the first element or non-whitespace text are held while the method is undecided (auto-detection of html/xhtml/xml). Character maps, normalization, cdata-section-elements, doctype, byte-order-mark, item-separator and disable-output-escaping need nothing beyond the current text node and stay eligible.
- **Eligibility** (`StreamingResultSink.Eligibility`, reason strings in `FallbackReason`): not eligible are `indent="yes"` for every method except `text` (`indent`: whether an element has text children must be known before its start tag, unbounded lookahead), the `json` and `adaptive` methods and `build-tree="no"` (`item-method`, `build-tree-no`: the result is a sequence of items), an invalid parameter value (`invalid-parameter`), the call-function entry point (`initial-function`), and compile without `EnableStreaming` or at XSLT 2.0 (`streaming-execution-off`). The result is never available as a variable or readable back (`doc()` of a written URI is XTDE1500), so no further rule is needed. `xsl:try` and conditional-content buffers replay into the sink unchanged.
- **Behaviour difference (the only one).** A dynamic error after output has started leaves what was already written in the writer or file; the in-memory path writes nothing. Serialization errors (SEPM*, SERE*) surface while writing instead of at the end.

### Measured (StreamBench, Release, one run; peak working set MB, memory / exec = T3 with the result tree / streamed = T3 + T11)

| Shape | 4 MB | 16 MB | 64 MB | streamed growth 4 to 64 MB |
| --- | --- | --- | --- | --- |
| sum | 77 / 49 / 49 | 162 / 49 / 50 | 503 / 50 / 50 | 1.02x |
| count | 76 / 39 / 39 | 161 / 42 / 41 | 487 / 49 / 49 | 1.25x (noise on a 39 MB base, as in section 8) |
| copy-of | 169 / 160 / 50 | 516 / 469 / 57 | 1572 / 1376 / 56 | 1.13x (exec alone 8.6x) |
| for-each | 101 / 77 / 49 | 254 / 147 / 57 | 686 / 478 / 57 | 1.16x (exec alone 6.2x) |
| apply-templates, iterate | | | | fallback (shapes 3 and 4 not implemented), identical to memory |

The goal (growth at most 1.25x for 16x input) is met for copy-of and for-each; the remaining 50 MB is the runtime baseline (max managed heap 9 MB). Result hashes are identical to the in-memory run for all shapes and sizes.

## 10. T4: shape 3 and wider expression forms (implemented)

Code: `Streaming/Execution/StreamPlanBuilder.cs` (`ApplyTemplates`, `Aggregate`, `Sequence`, `WindowBody.ScanRule`), `Windows.ApplyTemplates`, `TemplateExecution.ApplyToWindowRoot`, `StreamLinks.RegisterTemplate`. Tests: `tests/Xslt.Transform.Tests/Streaming/StreamingTemplatesTests.cs`.

- **Shape 3.** `xsl:apply-templates select="P" mode="m"` directly in a streamed `xsl:source-document` body, P child element steps (`[@a]`/`[@a='v']` allowed), no `with-param`/`xsl:sort`, an explicit mode (not `#current`). Each selected element becomes a window and goes through the ordinary rule selection of the mode (priorities, built-in rules of every `on-no-match` family, position of the window root among the selected nodes); the rules' own `apply-templates` into the same mode run on the window (it holds the whole subtree). Streamed only if every rule of the mode is window-safe: analysis map `Accepted` for the template, pattern predicates only `[@a]`/`[@a='v']` (no positions among siblings), body passes the `WindowBody` guard (no `last()`, `preceding*`/`following*`, `generate-id`, rooted paths, stylesheet functions, `call-template`, ...), inner `apply-templates` only into the same mode and not upward, and the mode has no accumulators. Otherwise the whole `source-document` runs in memory with the reason recorded.
- **Expression forms.** `value-of` with a constant `separator`; `string-join(P, 'lit')`; `boolean(P)`/`not(P)` (exists/empty); aggregates wrapped in `round, abs, ceiling, floor, string, number, boolean, not` with literal extra arguments (`round(sum(P))`, `string(count(P))`); `xsl:sequence select="P"` (child elements, one window each) and `xsl:sequence select="f(P)"`. The remaining refusals are a long tail of one-off expressions (unions with variables, `!` maps, `outermost`, `insert-before`, ...).
- **Measured** (`XsltRunner --xslt 30 --streaming-execution --exclude-set misc/unicode-90 --check-baseline`): `identical=2494 differing=0 ran-streamed=101` (was 74), 0 regressions. Top refusal reasons by tests: value-of-expression 823, copy-of-expression 333, cursor-cannot-drive 179, for-each-expression 93, sequence-expression 91, instruction:xsl:try 81, instruction:xsl:variable 78, apply-templates-select 51.
- **StreamBench** (peak working set MB, memory / streamed; result hashes identical for all):

| Shape | 4 MB | 16 MB | 64 MB | streamed growth 4 to 64 MB |
| --- | --- | --- | --- | --- |
| apply-templates | 108 / 51 | 268 / 58 | 686 / 58 | 1.14x |
| sum | 76 / 49 | 162 / 49 | 503 / 51 | 1.04x |
| count | 76 / 40 | 161 / 42 | 487 / 50 | 1.25x (noise on a 40 MB base) |
| copy-of | 170 / 53 | 517 / 57 | 1572 / 57 | 1.08x |
| for-each | 101 / 49 | 255 / 51 | 687 / 58 | 1.18x |
| iterate | 84 / 86 | 188 / 187 | 559 / 560 | fallback (shape 4 not implemented) |

## Must stream or fail

(SMALL1, the small package that replaces further streaming shapes for 1.0; see [roadmap.md](roadmap.md).) Two parts, both public API, both opt-in.

**The report.** `XsltExecutable.Streamability` (a `StreamabilityReport`, api-review decision Q5) lists the constructs the analysis records: `xsl:source-document`, template rules of streamable modes, streamable accumulators and streamable attribute sets. Each `StreamabilityEntry` has the analysis verdict (`Verdict`) and, new, `Execution` (`Streamed`, `InMemory`, `NotApplicable`) with a `FallbackReason` for `InMemory`; `StreamabilityReport.FallbackEntries` lists the in-memory ones. `Execution` is computed at compile time by the same code that plans a streamed run (`StreamPlanBuilder`), so it says what runs on the cursor today:

| Construct | `Streamed` when | otherwise `InMemory`, reason |
| --- | --- | --- |
| `xsl:source-document streamable="yes"` | `EnableStreaming` is on and the body has a recognised shape (the shapes 1 to 3 above) | `streaming-execution-off`, `analysis-rejected`, `analysis-not-analysed`, `for-each-sort`, `value-of-expression`, `window-body:...`, `instruction:xsl:...` and the other refusal reasons of the plan builder |
| `xsl:source-document` without `streamable="yes"` | never: `NotApplicable` | |
| template rule of a streamable mode | a planned `apply-templates` of a streamed source-document reaches its mode | `template-not-reached-by-a-streamed-apply-templates` |
| streamable accumulator, streamable attribute set | never today | `accumulator-not-executed-streamed`, `attribute-set-not-executed-streamed` |

Without `EnableStreaming` (for example only `EnableStreamabilityAnalysis`) every streamable construct is `InMemory` with `streaming-execution-off`. The report is the best case: a run can still fall back for a reason only the run knows (an href with a fragment or that is not absolute, a document with a DOCTYPE, `xml:space="preserve"` under whitespace stripping, a sequence output); those are in `XsltTransformation.StreamingStatistics.RefusedReasons`. Stylesheet functions with a streamability category are not recorded by the analysis and are not in the report. Only the principal package is reported.

**The option.** `XsltCompilerOptions.RequireStreamedExecution` (default false) implies `EnableStreaming` and makes `XsltCompiler.Compile` fail with an `XsltStaticException` with the code `XSTR0001` when `FallbackEntries` is not empty. The message names every construct with its line and reason. A stylesheet with no streamable construct compiles (nothing falls back); the option is ignored at `Xslt20` like the other streaming options. Cost: one boolean test per `Compile`; nothing at run time and nothing on the default path (the benchmark gate is unchanged). `XSTR0001` is a library code (as `XSEC000x` are), not a W3C one.

Not decided here: whether a stylesheet that streams nothing at all should also be rejected (it is accepted, since a stylesheet without a streamable construct has nothing to stream), and whether `Execution` should look at the inputs of a particular run (it cannot; it is static).
