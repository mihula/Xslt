# Streaming execution: design

Goal: run streamable XSLT 3.0 constructs through `StreamingCursor` with memory bounded by the largest *window* instead of the document, while anything not understood runs in memory with identical results. Streaming execution is **opt-in** (`XsltCompilerOptions.EnableStreaming`) and covers a defined set of shapes; every other construct falls back, per construct, to the in-memory path. Background: [streaming.md](streaming.md) (cursor, handles, `StreamSelect`, `Materialize()`), [streaming-analysis.md](streaming-analysis.md) (posture and sweep, XTSE3430), [xslt-architecture.md](xslt-architecture.md) (template rules, sinks).

## 1. Shapes and their status

The W3C streaming tests (`tests/strm`) are the reference population: most use `xsl:source-document streamable="yes"` with `value-of`, `copy-of`, aggregates over a striding path, `for-each` and `apply-templates` into streamable modes.

| # | Shape | Status |
| --- | --- | --- |
| 1 | `xsl:source-document streamable="yes"` whose body is grounded consuming: `value-of`, `copy-of`, `sum/count/avg/min/max/exists/empty` over a path `StreamSelect` can drive (child steps, `[@a]`, `[@a='x']` predicates) | implemented |
| 2 | `xsl:source-document` body with `xsl:for-each select=<striding path>` evaluated per window | implemented |
| 3 | Template rules of a `streamable="yes"` mode driven by `apply-templates select=<child steps> mode="m"` in a streamed `xsl:source-document` body (includes the built-in rules) | implemented |
| 4 | `xsl:iterate` over a streamed striding select | planned |
| 5 | `xsl:fork` | planned |
| 6 | Streamable accumulators | planned |
| 7 | `xsl:for-each-group`, `xsl:merge`, `xsl:stream`, streamable stylesheet functions and attribute sets, maps and arrays over nodes | not planned: always fall back |

Shapes 1 and 2 give the memory win with the evaluator never seeing a `StreamNode`; shape 3 needs the same windows; shape 4 would reuse them with grounded loop state.

## 2. Execution model

### 2.1 Windows, not a streaming evaluator

The generic evaluator, `ExecContext` and all instructions stay as they are. The stream executor owns the cursor; the evaluator only ever sees (a) **grounded** values (atomics, copies, constructed nodes) and (b) **windows**: ordinary `XdmDocument` fragments built by a bounded `MaterializeWindow` of one selected node. Peak memory is cursor state plus the largest window plus whatever the stylesheet itself retains.

```
open stream (StreamingOptions { SubtreeBuffering = true, StripWhitespace per xsl:strip-space })
plan = (select path as StreamSelect steps, per-window body, grounded parameters)
while select.MoveNext():                       // handle h is current, alive
    window = MaterializeWindow(h)              // fragment with an ancestor skeleton; the cursor now has no current node
    run body (or template rule) with context item = window element, position = sequence position
```

- **Why windows are sound.** The analysis accepts only bodies whose navigation from the window root is downward (the consumed subtree) or climbing (`parent`, `ancestor`). A window carries the subtree plus a skeleton of the ancestor chain (element names, namespaces, attributes, no siblings), so `ancestor::x/@a` and `..` work. `preceding*`, `following*`, `last()` and sibling axes never reach a window: the plan builder refuses them (fallback) whatever the analysis said.
- **Document order and identity.** Windows of one run are numbered from the cursor's global sequence, so `generate-id()`, `<<` and `is` stay consistent with the in-memory run.
- **Cost of a window.** Construction is a second walk of a subtree the tokenizer already read. If a selected node is itself huge (`for-each select="/*"` on a one-record file) memory is the document: this is the documented bound, not an error. `StreamWindowOptions.MaxNodes` / `MaxCharacters` can stop a window early (`STRM0001`, internal); there is no run-time window limit in the XSLT executor because a mid-run fallback is impossible once output exists.
- **Grounded-consuming bodies (shape 1)** never build a window: aggregates fold values one at a time with the library function (memory does not grow), string values come from `ConsumeStringValue()`, and `copy-of` copies through the streaming copy-to-sink.

### 2.2 Handle lifetime (XTDE3365)

1. A `StreamNode` never crosses a `MoveNext()`, `Skip()`, `Consume*()` or `Materialize*()`: the executor converts it to a window or to grounded data first. It is never stored in a variable, parameter, accumulator, key or `ExecContext`.
2. Ancestor handles are used only while the descendant is current; after that the skeleton in the window answers.
3. An XTDE3365 or XTSE3430 raised from the cursor during a streamed run is an **internal error** (the plan builder allowed something it should not have). It is never caught and retried, because output may already have been written. The differential gate (section 6) must show none.

### 2.3 Fallback rule

Fallback is decided **statically, at plan-build time, per construct**. A construct is executed streamed only if all hold:

1. `EnableStreaming` is on and the processor version is 3.0.
2. The analysis accepted the construct (per-construct acceptance recorded in a `StreamabilityMap` on the stylesheet model; "not analysed" counts as rejected for execution even though the analysis accepts doubtful constructs for compile purposes).
3. The executor's plan builder recognises the compiled shape. It is deliberately stricter than the analysis: it works on the compiled instruction tree and rejects any instruction type, axis, function or variable binding it does not list (a streamed node bound to a variable, `xsl:sort` over streamed nodes, `last()`, `for-each-group`, `merge`, a `//` select under `for-each`, and so on). Every refusal carries a reason that the run records.
4. The source can be opened as a stream: `XsltTransformation.StreamResolver` (`Func<string, Stream?>`; default: the built-in file loader under the run's security policy, and only when the host set no `DocumentResolver`; `null` means fallback). Whitespace stripping, base URI and DTD policy must equal the in-memory load: a source with a DOCTYPE, `xml:space="preserve"` under `strip-space`, an `href` with a fragment, or a sequence output for window shapes runs in memory.

Shape 3 is all-or-nothing per `xsl:source-document`: every rule of the streamable modes it can reach must pass 2 and 3, otherwise the whole instruction runs in memory.

## 3. The options

`XsltCompilerOptions.EnableStreaming` (default `false`, ignored at XSLT 2.0) and `EnableStreamabilityAnalysis` (default `false`) combine as follows.

| `EnableStreamabilityAnalysis` | `EnableStreaming` | Behaviour |
| --- | --- | --- |
| false | false | No analysis, in-memory. |
| true | false | The analysis throws XTSE3430 for constructs declared streamable but not guaranteed; execution is in-memory. |
| false | true | The analysis runs in **advisory mode**: it records per-construct acceptance (rejection means "do not stream") but does not throw XTSE3430. |
| true | true | The analysis throws as above; accepted constructs are additionally executed streamed. |

`system-property('xsl:supports-streaming')` stays `no`. `XsltCompilerOptions.RequireStreamedExecution` (see "Must stream or fail") implies `EnableStreaming`.

## 4. The shapes as implemented

Code: `src/Xslt.Transform/Streaming/Execution/` (`StreamPlan`, `StreamPlanBuilder`, `StreamedSourceDocument`, `Windows`, `Stats`), hooks in `SourceDocumentInstruction`, `ValueOfInstruction`, `CopyOfInstruction`, `ForEachInstruction` (one `ctx.Run.Stream` check each), `XsltTransformation.StreamResolver` and `XsltTransformation.StreamingStatistics`. Tests: `tests/Xslt.Transform.Tests/Streaming`.

**How a run goes.** `xsl:source-document` asks its `StreamedSourceDocument` before loading anything. If it is streamed, the body runs with an empty placeholder document as context item; the recognised instructions (looked up by compiled-instruction identity, linked to their declaration `XElement` through `StreamLinks`) each run on a fresh cursor, and everything else in the body must be literal result elements and text without value templates. Otherwise the reason is recorded (`RecordRefused`) and the instruction runs in memory unchanged. A body error after output has started cannot be retried.

- **Shape 1.** `value-of select="P"` (child elements or attributes, joined with a space, or a constant `separator`), `string-join(P, 'lit')`, `value-of select="f(P)"` with `f` in count, exists, empty, sum, avg, min, max, `boolean(P)`/`not(P)`, aggregates wrapped in `round, abs, ceiling, floor, string, number, boolean, not` with literal extra arguments, `copy-of select="P"` over child elements (one bounded window per element copied through the ordinary `CopyOf` code), and `xsl:sequence select="P"` / `select="f(P)"`.
- **Shape 2.** `for-each select="P"` where `P` is child steps with element tests (peers; `//` is refused because nested selections cannot be windowed) and `[@a]` / `[@a='v']` predicates only. The body runs per window with position counting the selected nodes. A textual guard (`WindowBody`) refuses bodies that need more than a window: `last()`, `preceding*`/`following*`, `generate-id`, `is`/`<<`/`>>`, `root()`, rooted paths, `id`/`key`/`base-uri`/`document-uri`/`path`, stylesheet function calls, `call-template`, `xsl:number`, accumulators, nested `fork`/`merge`/`stream`/`source-document`, and any prefixed or `Q{}` function call that is not `fn:`, `xs:`, `math:`, `map:`, `array:` (so a host extension function is not executed streamed).
- **Shape 3.** `xsl:apply-templates select="P" mode="m"` directly in a streamed body, `P` child element steps, no `with-param`/`xsl:sort`, an explicit mode (not `#current`). Each selected element becomes a window and goes through the ordinary rule selection of the mode (priorities, built-in rules of every `on-no-match` family, position of the window root among the selected nodes); the rules' own `apply-templates` into the same mode run on the window. Streamed only if every rule of the mode is window-safe: analysis `Accepted` for the template, pattern predicates only `[@a]` / `[@a='v']`, body passes the `WindowBody` guard, inner `apply-templates` only into the same mode and not upward, and the mode has no accumulators.
- **`xsl:strip-space elements="*"`** (and nothing else) maps to `StreamingOptions.StripWhitespace`; any other strip/preserve rule refuses (`strip-space-rules`).

## 5. Incremental result sink

A streamed input still builds the output tree unless the result is serialized while it is produced. The host asks with `XsltTransformation.TransformTo(TextWriter)` or `TransformTo(Stream)` (encoding from the `encoding` serialization parameter, UTF-8 without a byte order mark by default); both return a `StreamedTransformResult { Streamed, FallbackReason }`. The existing `Transform()` overloads are unchanged. With `EnableStreaming` on (XSLT 3.0) and an eligible output definition the principal result is serialized while the transformation runs and no result tree is built; otherwise the result is built and serialized afterwards with the same characters, and `FallbackReason` says why. Secondary results (`xsl:result-document`) stream the same way, to `XsltTransformation.ResultDocumentWriter` (a host writer per URI and parameters; null means "handle as before") or, with no `ResultDocumentHandler`, straight into the `file:` target. A result for the principal URI (an `xsl:result-document` without `href`) is always built in memory. There is no `XmlWriter` overload.

Code: `Output/StreamingResultSink.cs`, `XsltTransformation.StreamedOutput.cs`, `Serialization/Serializer.cs` (its loop is split into `Begin`/`Step`/`Finish`, shared by the batch and the incremental path, so output is identical by construction), hooks in `ResultDocumentInstruction` and `XdmResult.IsStreamed`. The sink is a `FixupSink` with bounded buffering: adjacent text is merged, one start tag waits for the next event (empty-element form), and events before the first element or non-whitespace text are held while the output method is undecided. Character maps, normalization, `cdata-section-elements`, doctype, byte order mark, `item-separator` and `disable-output-escaping` need nothing beyond the current text node and stay eligible.

**Not eligible** (`FallbackReason`): `indent="yes"` for every method except `text` (`indent`: whether an element has text children must be known before its start tag), the `json` and `adaptive` methods and `build-tree="no"` (`item-method`, `build-tree-no`), an invalid parameter value (`invalid-parameter`), the call-function entry point (`initial-function`), and a compilation without `EnableStreaming` or at XSLT 2.0 (`streaming-execution-off`). `xsl:try` and conditional-content buffers replay into the sink unchanged. The only behavioural difference: a dynamic error after output has started leaves what was already written in the writer or file, where the in-memory path writes nothing; serialization errors (SEPM*, SERE*) surface while writing instead of at the end.

## Must stream or fail

Two parts, both public API, both opt-in.

**The report.** `XsltExecutable.Streamability` (a `StreamabilityReport`) lists the constructs the analysis records: `xsl:source-document`, template rules of streamable modes, streamable accumulators and streamable attribute sets. Each `StreamabilityEntry` has the analysis verdict (`Verdict`) and `Execution` (`Streamed`, `InMemory`, `NotApplicable`) with a `FallbackReason` for `InMemory`; `StreamabilityReport.FallbackEntries` lists the in-memory ones. `Execution` is computed at compile time by the same code that plans a streamed run (`StreamPlanBuilder`), so it says what runs on the cursor:

| Construct | `Streamed` when | otherwise `InMemory`, reason |
| --- | --- | --- |
| `xsl:source-document streamable="yes"` | `EnableStreaming` is on and the body has a recognised shape (shapes 1 to 3) | `streaming-execution-off`, `analysis-rejected`, `analysis-not-analysed`, `for-each-sort`, `value-of-expression`, `window-body:...`, `instruction:xsl:...` and the other refusal reasons of the plan builder |
| `xsl:source-document` without `streamable="yes"` | never: `NotApplicable` | |
| template rule of a streamable mode | a planned `apply-templates` of a streamed source-document reaches its mode | `template-not-reached-by-a-streamed-apply-templates` |
| streamable accumulator, streamable attribute set | never | `accumulator-not-executed-streamed`, `attribute-set-not-executed-streamed` |

Without `EnableStreaming` every streamable construct is `InMemory` with `streaming-execution-off`. The report is the best case: a run can still fall back for a reason only the run knows (an `href` with a fragment or that is not absolute, a document with a DOCTYPE, `xml:space="preserve"` under whitespace stripping, a sequence output); those are in `XsltTransformation.StreamingStatistics.RefusedReasons`. Stylesheet functions with a streamability category are not recorded by the analysis and are not in the report. Only the principal package is reported.

**The option.** `XsltCompilerOptions.RequireStreamedExecution` (default false) implies `EnableStreaming` and makes `XsltCompiler.Compile` fail with an `XsltStaticException` with the code `XSTR0001` when `FallbackEntries` is not empty. The message names every construct with its line and reason. A stylesheet with no streamable construct compiles (nothing falls back); the option is ignored at `Xslt20` like the other streaming options. Cost: one boolean test per `Compile`; nothing at run time and nothing on the default path. `XSTR0001` is a library code (like `XSEC000x`), not a W3C one.

## 6. Gates

With the option off the engine behaves as without the feature.

1. **Default unchanged.** `XsltRunner` levels 20 and 30 with `--check-baseline`: the streaming buckets (G: tests that must run, H: tests that expect an error) are unchanged; QT3 baselines unchanged.
2. **Differential.** `XsltRunner --xslt 30 --streaming-execution` runs every bucket G test with `EnableStreaming = true` and `EnableStreamabilityAnalysis = false` (advisory) and compares the result with the in-memory run: the serialized output and the pass or fail must be identical, and a streamed run that differs, crashes or raises XTDE3365 / XTSE3430 is a failure. The runner reports `streamed / refused (by reason) / in-memory-only` counts per set, so how many tests actually stream is visible; the gate itself is "no differences". `--extension-fixtures` adds the host-function streaming fallback tests to this gate.
3. **Bucket H unchanged with both options on** (the analysis still throws the same errors).
4. **Unit tests:** plan builder accept and refuse tables, window ancestors, lifetime (a body that tries to keep a handle is refused), the cursor-level memory bounds, the streamed result sink (`StreamedResultTests`).
5. **Memory** (below) for every shape the executor enables.

## 7. Memory measurement

`tools/StreamBench` measures the stylesheet level so numbers can be reproduced ([benchmarking.md](benchmarking.md#streambench-memory-of-streaming-execution)). Input is a generated document of `N` records (about 200 bytes each, deterministic seed) at several sizes, written to a temp file and never committed. Each measurement is one child process (`--shape <id> --n <N> --mode memory|streamed`) so peaks are not polluted by earlier runs; it collects the peak working set (primary), allocated bytes, heap size, GC counts, wall time and the SHA-256 of the serialized result. The same stylesheet runs with `EnableStreaming` off (baseline) and on. Acceptance for a streamed shape: (1) the result hash equals the in-memory run; (2) the peak working set grows at most about 1.25x for a 16x larger input, while the in-memory run grows roughly linearly; (3) a shape that falls back is reported as such with its in-memory figure, so a silent fallback cannot pass as a win (`StreamingExecutionStats` exposes streamed and refused constructs with the reason). Single-run figures are indicative; quote the median of three.

Typical result (peak working set in MB, memory mode / streamed mode with the incremental sink, 4, 16 and 64 MB input; result hashes identical to the in-memory run for every shape):

| Shape | 4 MB | 16 MB | 64 MB | streamed growth 4 to 64 MB |
| --- | --- | --- | --- | --- |
| sum | 77 / 49 | 162 / 50 | 503 / 50 | about 1.0x |
| count | 76 / 39 | 161 / 41 | 487 / 49 | about 1.25x (noise on a 39 MB base) |
| copy-of | 169 / 50 | 516 / 57 | 1572 / 56 | about 1.1x |
| for-each | 101 / 49 | 254 / 57 | 686 / 57 | about 1.2x |
| apply-templates | 108 / 51 | 268 / 58 | 686 / 58 | about 1.1x |
| iterate | | | | in-memory fallback, same as memory mode |

The remaining 50 MB is the runtime baseline (managed heap about 9 MB). Without `TransformTo` (the result tree is built in memory) copy-of and for-each still grow with the output, not the input: the incremental sink is what bounds total memory.

## 8. Known limitations and planned work

Limits of what exists:

- Only the shapes of section 1 stream. One analysis-accepted body can hold only one consuming operand (a specification rule), so a plan is in practice one recognised instruction plus literal content. Most W3C streaming test bodies use shapes that are not recognised (`.`/`current()`, positional predicates, `//` selects, variables, `xsl:try`, expression forms the builder does not list); the refusal reasons of a differential run list the long tail.
- Output memory: the principal result tree is built in memory unless the host uses `TransformTo`; `indent="yes"`, `json`, `adaptive` and `build-tree="no"` outputs cannot stream.
- Constructs that read the same document twice (`fork`) would need a re-openable source; a non-seekable `StreamResolver` result makes such plans refuse.
- A source with a DOCTYPE, `xml:space` under strip-space, a host-supplied document, or a host `DocumentResolver` without `StreamResolver` runs in memory.
- A body error after output has started cannot be retried; a streamed run raising XTDE3365 or XTSE3430 is an internal error.
- Host extension functions are never executed in a streamed body ([extension-functions-design.md](extension-functions-design.md)).

Planned (see [roadmap.md](roadmap.md); deferred, not part of the first release):

- Shapes 4 to 6: `xsl:iterate` over a streamed striding select (the same windows; loop state is grounded), `xsl:fork` (one pass per branch by re-opening the stream, or a single pass when all branches are window-compatible), streamable accumulators (values before and after per window root without node-number tables, which `AccumulatorState` indexes today).
- More expression forms for shapes 1 and 3, chosen from the refusal-reason counts.
- End-to-end bounded memory for the streamable stylesheets of the W3C streaming tests, verified by the memory harness, then the decision to enable the analysis and streaming execution by default (and `system-property('xsl:supports-streaming')`), taken with the sweep-and-posture, false-rejection and memory data.
- Validation over the cursor (SC10, [schema-design.md](schema-design.md)).
