# Benchmarking and performance

`tools/Benchmarks` is a measure-only harness: it changes nothing in the engine. BenchmarkDotNet is not used because it is not in the offline NuGet cache of the build machines; the project is a small own harness (warm-up, adaptive iteration count, median and minimum time, allocated bytes per iteration, GC counts, peak working set). Memory of streaming execution is measured by a separate tool, [StreamBench](#streambench-memory-of-streaming-execution). The design that the numbers protect is in [Performance design](#performance-design) at the end.

## Run

The per-merge gate is the [quick profile](#quick-profile-the-per-merge-performance-gate). The full harness:

```
dotnet run -c Release --project tools/Benchmarks -- run --out results.json
dotnet run -c Release --project tools/Benchmarks -- compare tools/Benchmarks/baseline.json results.json --threshold 0.25 --metric alloc
dotnet run -c Release --project tools/Benchmarks -- list
dotnet run -c Release --project tools/Benchmarks -- generate --kind flat --mb 1000 [--dir D]
```

`run` options: `--filter a,b` (name substrings), `--group g` (`xpath`, `parse`, `compile`, `xslt`, `realistic`, `serialize`, `stress`, `big`, `ext`), `--scale 1` (multiplies document sizes; 1 is about 2 MB documents and 500,000 items for the grouping/keys/sort stress cases), `--budget 1.5` (seconds of measured iterations per scenario), `--max-iter 25`, `--big-mb N` (adds `big-file-parse-Nmb`: generate an N MB file in the temp directory and parse it from disk; the file is not deleted, remove `xslt-bench-big-*.xml` from the temp directory afterwards). A full run at scale 1 takes about 3 minutes. Scenarios run on one thread with a 1 GB stack, so deep recursion is measured, not the default stack limit of an application thread.

`generate` writes a deterministic document (same kind, size, seed and depth give the same bytes) to a temp directory outside the repository (`%TEMP%/xslt-bench-data`). Kinds: `invoice` (orders with line items), `flat` (500,000-item class lists), `deep` (chains of `--depth` nested elements), `wide` (one parent, many tiny children). Sizes from 1 MB to 1 GB and beyond are limited only by disk and, for in-memory scenarios, RAM.

## Quick profile: the per-merge performance gate

The full run takes minutes and its timings are noisy, so it cannot run on every change. The `quick` profile is the gate for every change and merge: about 58 scenarios at scale 0.1, about 8 seconds on an idle machine and 40 to 90 seconds when other work is running. It follows the cost principle of [architecture.md](architecture.md#goal-and-cost-principle): the default paths must not get slower or fatter, and an opt-in feature costs nothing when it is off.

```
dotnet run -c Release --project tools/Benchmarks -- quick --compare          # run, compare with the baseline, exit 1 on regression
dotnet run -c Release --project tools/Benchmarks -- quick --update-baseline  # maintainer only
dotnet run -c Release --project tools/Benchmarks -- quick --out q.json       # save a run; compare-quick <baseline-quick.json> q.json compares two saved runs
```

Options: `--threshold 0.05` (allocation growth that fails), `--floor 4096` (absolute bytes below which growth is ignored, so tiny scenarios do not flap), `--baseline f.json`.

- **Coverage.** XPath path, predicate, string, regex and sequence evaluation and expression compile; parse (flat, invoice, deep, wide); stylesheet compile; XSLT templates and modes, `for-each`, sort, grouping (three kinds), keys, `xsl:number`, `format-number/-dateTime/-integer`, `analyze-string`/`replace`, maps and arrays, `xsl:iterate`, `xsl:merge`, a realistic invoice report; serialization (XML, indented, HTML, text, JSON); stress: recursion 5,000 deep (template and function), a 1,000-level tree, a wide document, 1,000 templates, 300 transformations of a one-item document, 1,000 global variables, early-exit XPath forms, an extension-function call. Scenarios that are slow at full size (`format-dateTime`, `format-integer`, maps) use 2,000 items instead of 20,000. `list` shows every scenario.
- **Opt-in cost, default off.** `optin-off-plain` compiles and runs a stylesheet with default options; `optin-off-explicit` does the same with every opt-in compiler option set to its off value (streaming execution, streamability analysis, assertions, extension functions, package resolver). `quick` fails when their allocations differ by more than 0.5 % (or 1 KB). A change that adds an opt-in option (schema, security profile, XQuery, and so on) adds its off value to `optin-off-explicit` in `tools/Benchmarks/Quick.cs`; that pair must stay equal.
- **Metric.** The gate is allocated bytes per iteration (median of 3 measured iterations after 2 warm-ups; counts are fixed and do not depend on time). Time is recorded (median and minimum in `--out`) and shown only as a warning when it grows more than 2x and 2 ms; ignore time warnings unless they repeat on an idle machine.
- **Determinism.** The project runs Workstation non-concurrent GC with `TieredCompilation` and `TieredPGO` off, so the JIT does not allocate inside measured windows; documents are generated with fixed seeds; the quick scenarios use one thread. Two consecutive idle runs give byte-identical allocations for all scenarios; under load, runs differ by at most a few hundred bytes in a part of the scenarios, far below the floor.
- **Working directory.** Every run without `BaseOutputUri` derives its default write root from the current directory, so allocation of a scenario that runs many transformations (`st-tiny-transforms-300`) depends on the length of the working directory string (about 2 bytes per character per run, see [Kept statics](#kept-statics-default-output-base-and-write-root)). A baseline taken in one checkout can therefore differ by a few percent in `st-tiny-transforms-300` when it runs from a directory with a much longer path, with no code change. If a scenario that runs many transformations differs from its baseline with no code change, compare the length of the working directory first.
- **Reading the output.** `compare` lists only scenarios whose allocation changed (before KB, after KB, delta %, verdict), the total over all scenarios, and the count of byte-identical ones. `REGRESSION alloc` means growth above 5 % and 4 KB.

### Security policy of the profiles

`quick` and `budget` take `--policy permissive|legacy|restricted` (default `permissive`). Every stylesheet scenario then compiles and runs with that preset; the XPath scenarios have no policy and are unaffected.

```
dotnet run -c Release --project tools/Benchmarks -- quick --policy restricted --compare          # against baseline-quick-restricted.json
dotnet run -c Release --project tools/Benchmarks -- quick --policy restricted --steps            # also print the steps (budget ticks) each stylesheet scenario consumes
dotnet run -c Release --project tools/Benchmarks -- budget --policy restricted [--filter a,b] [--no-clock] [--no-warmup]
```

- **One baseline file per policy.** `permissive` uses `baseline-quick.json`; any other policy uses `baseline-quick-<policy>.json` (`baseline-quick-restricted.json`). `--compare` refuses a baseline taken under another policy (the file records `policy`, absent means permissive). `--update-baseline` writes the file of the chosen policy.
- **Scenarios the policy refuses** (for example `st-recursion-*-5000` under `Restricted`, which allows 2,000 nested calls: `XSEC0002`) are printed as `DENIED by policy` and left out of that policy's profile; they are a result, not a failure.
- **`--steps`** runs each scenario once more with a counting budget (the engine's internal shared budget, set by reflection; no engine change) and prints the steps it consumed. It is opt-in because it is an extra pass; the numbers are at scale 0.1 and grow roughly with document size.
- **`budget` modes.** `off` is the chosen policy unmodified, `carry` adds a limit that makes context copies carry the policy but creates no budget, `on` adds `MaxSteps`, `clk` adds a wall clock; with a policy other than `permissive` a fifth mode `ref` (Permissive, unmodified) is rotated in and `pol %` reports `off` against `ref`, which is the cost of the policy itself. The first selected scenario is run once more up front as a warm-up row (`--no-warmup` skips it) and excluded from the aggregates, because the first scenario of a process is unstable by up to 30 percent. The profile also prints the GC pause per sample for each mode and allocation per run. Bytes per context copy need a counter inside the engine and are not part of this tool.
- **Flags** (`--compare`, `--update-baseline`, `--no-clock`, `--steps`, `--no-warmup`) do not take a value, so `budget --no-clock --filter x` filters.

### Policy gate: Restricted against Permissive

The policy gate is two commands that compare the two policies with each other; neither needs a committed baseline, so both move with the code.

```
dotnet run -c Release --project tools/Benchmarks -- quick --gate [--margin 0.005]        # allocation, deterministic: exit 1 above the margin
dotnet run -c Release --project tools/Benchmarks -- budget --policy restricted [--rounds 21]   # time, quiet machine, minimum-based: exit 1 above 3 % aggregate or 10 % in one scenario
```

- `quick --gate` runs the profile under Permissive and under Restricted in one process and compares the scenarios both contain (the two `st-recursion-*-5000` scenarios are refused by `Restricted`). The total allocation of Restricted may be at most 0.5 percent above Permissive; every scenario that differs is listed and the ones above the margin are marked. The sum of the minimum times is printed for information only.
- `budget --policy restricted` prints, besides the budget overhead (on against off, target below 3 percent), `POLICY GATE ok` or `POLICY GATE FAILED` for the policy itself (`off` against `ref`, aggregate at most 3 percent, worst scenario at most 10 percent, minimum-based). Time is only meaningful on a quiet machine: on a loaded one run it twice and compare, and do not conclude from one failing run. A single lucky `off` minimum can fail the worst-scenario check while the aggregate is far below its limit; that is noise, and the thresholds are not loosened for it.

### Merge gate policy

- Every change that touches `Xslt.XPath`, `Xslt.Transform` or `Xdm` runs `quick --compare` (both policies) before it is proposed and states the result (regressions, the largest deltas). 0 regressions is required. An intentional increase (a new feature on the default path) is named and justified; the maintainer decides.
- Only the maintainer refreshes `tools/Benchmarks/baseline-quick.json` and `baseline-quick-restricted.json` (`quick --update-baseline`, once per policy), after a merge, on an idle machine. A change proposal never commits a changed baseline. After a refresh, both profiles must re-compare with 0 regressions.
- New default-path behaviour needs a quick scenario in `Quick.cs` (add the name to `Selected` or a quick-sized scenario); new opt-in options extend the zero-cost pair.
- A change that touches the policy, the limits, the context or the security state also runs the policy gate above and states both results.
- The full `run`/`compare` and `baseline.json` stay for deeper investigation; `tools/StreamBench` is separate.

### Time gate: `perf`

`quick` gates allocation, which is deterministic. Time is not: between two idle runs of the quick profile the per-scenario minimum of three iterations differs by 25 percent on average and by 80 percent at worst (scenarios of 1 to 60 ms), so a time verdict per scenario or against a committed file from another machine is not stable and is not attempted. What is stable enough is the minimum over several complete rounds, summed over the scenarios of at least 1 ms, compared with a file taken on the same machine shortly before:

```
dotnet run -c Release --project tools/Benchmarks -- perf --rounds 5 --out before.json                 # old build
dotnet run -c Release --project tools/Benchmarks -- perf --rounds 5 --against before.json [--tolerance 0.10] [--policy restricted]   # new build
```

`--against` exits 1 when the summed minima are more than `--tolerance` (default 10 percent) slower; scenarios more than `--scenario-tolerance` (default 50 percent) off are listed as warnings only. The file records the machine and the policy and is refused on another machine or policy (`--any-machine` overrides). The noise of the summed minima between runs of the same build on a quiet 24-core machine is about 5 to 7 percent, so the gate detects a regression of about 10 percent in aggregate and nothing smaller; individual scenarios can swing by 2x. There is no committed time baseline, because timings do not travel between machines: take `before.json` on the merge machine from the commit before the change and compare the merged build with it.

### Allocation profile

`allocprofile --filter <quick scenario>[,..] [--rounds 20] [--top 18]` lists the sampled allocation by type from the runtime's `GCAllocationTick` event (statistical, one sample per about 100 KB). Use it to choose a target, then confirm with the exact numbers of `quick`. For the template scenarios the dominant types are `DynamicContext`, the `Int32[]` of the result tree builder, `ExecContext`, node iterators and `INode[]`, and `Matcher`.

## Scenarios of the full profile

| Group | What is measured |
| --- | --- |
| `xpath` | Compiled expression evaluated on a parsed document: descendant and child paths, attribute/numeric/positional predicates, union, sibling and ancestor axes (deep documents), string functions, regex, `tokenize`/`replace`, `distinct-values`, ranges, nested `for`, quantified expressions, early-exit forms, expression compile cost |
| `parse` | XML parsing into the XDM tree: flat, invoice, 1,000-level deep, wide |
| `compile` | Stylesheet compile cost: small, 100 and 1,000 templates, a realistic invoice stylesheet |
| `xslt` | Identity and modes with `apply-templates`, `for-each`, `xsl:sort` (numeric, string), `for-each-group` (group-by, adjacent, starting-with), keys, `xsl:number` (single, any), `format-number`/`format-dateTime`/`format-integer`, `analyze-string` and `replace`, maps and arrays, `xsl:iterate`, `xsl:merge` |
| `realistic` | Invoice report: grouping, key, sort, functions, number formatting, indented output |
| `serialize` | Serialization of a prebuilt result: XML, indented XML, HTML, text, JSON |
| `stress` | Recursion (named template 5,000, function 5,000, tail-style 100,000), deep trees (1,000 and 3,000 levels), 1M-item sequence, 200k-item string join, wide document, 1,000 templates, 500,000-item grouping, keys and sort, a batch of 2,000 small documents (GC pressure), 300 tiny transformations, 1,000 global variables, 4 threads sharing one executable |
| `ext` | Host extension functions, see below |

Compile and run are separated: `compile-*` measures only `XsltCompiler.Compile`, the other scenarios compile in setup and measure `CreateTransformation` plus `Transform` (and `Serialize` where stated). Each result carries `allocBytes` (per iteration, all threads), `gen0/gen1/gen2` collections per iteration and `peakWsMb`, the process peak working set after the scenario (cumulative, so only increases are meaningful: a jump marks a memory-hungry scenario).

## Baseline files and compare

Committed baselines in `tools/Benchmarks`:

| File | Used by |
| --- | --- |
| `baseline-quick.json` | `quick --compare` (policy `permissive`) |
| `baseline-quick-restricted.json` | `quick --policy restricted --compare` |
| `baseline.json` | full `run` / `compare`, allocation metric |

The conformance baselines (`tools/XsltRunner/baseline*.json` and the others listed in [process.md](process.md)) are a different thing and are not touched by benchmark work.

`results.json` is a `BaselineFile` (format 1): machine description, scale, and per scenario `medianMs`, `minMs`, `allocBytes`, `gen0/1/2`, `peakWsMb`, or an error. `compare` prints base and new values per scenario and flags a regression when the median time or the allocation grows by more than the threshold (default 25 %) and by more than 2 ms or 64 KB in absolute terms; the exit code is 1 when there are regressions. Allocation numbers are deterministic; timings are not (with other work running, medians can differ by a factor of two to four between identical runs). `baseline.json` is therefore the allocation baseline: compare with `--metric alloc` for a reliable gate, and use `--metric time` only on a quiet machine after taking a fresh baseline with the same command on the same machine (a baseline from another machine is not comparable for time).

Refreshing a baseline: build in Release, shut down the build server (`dotnet build-server shutdown`), run on an idle machine from the commit that is merged, run `quick --compare` first (0 regressions expected or each accepted and explained), then `quick --update-baseline` for each policy, then `quick --compare` again for each policy (0 regressions). The zero-cost pair of the new files must be equal.

## Host extension functions

Everything lives in `tools/Benchmarks/ExtensionBench.cs`; nothing runs on the default path (no extension functions registered). Design in [extension-functions-design.md](extension-functions-design.md).

- **Full profile, group `ext`.** `ext-call-{string,long,int,double,bool,nodes,context,reflection}` (200,000 calls of one function inside `count(for $i in 1 to N return ...)`), their built-in counterparts `ext-builtin-{string,string-length,abs}` and `ext-call-string-length`, `ext-xslt-function-vs-ext` and `ext-xsl-function-call` (extension function against an `xsl:function`), `ext-build-{1,50,500}` and `ext-warmup-50` (set start-up), `ext-static-context-500` (compiles with a set of 500 functions in the static context), `ext-concurrent-4`. Select with `run --group ext`.
- **Quick profile: one scenario**, `ext-call-string-quick` (2,000 calls of a string function).
- **Opt-in `ext` command** (not part of quick): `dotnet run -c Release --project tools/Benchmarks -- ext [--calls 1000000] [--rounds 7]` prints per-call time and allocation (loop overhead subtracted) against built-ins, the effect of `Warmup()`, start-up of N = 1, 50, 500 functions, and concurrency scaling on 1 to 8 threads.
- **Allocation tests**: `tests/Xslt.XPath.Tests/Extensions/ExtensionPerformanceTests.cs` calls the adapter directly (`ExtensionFunctionDescriptor.Function`) and pins the bytes allocated per call after warm-up: string, integer, double, boolean, and node-sequence arguments and results, no `ExtensionContext` unless declared, cold first call versus warm, first call after `Warmup()`.

Reading the results (24 cores, .NET 10; times indicative, allocations exact):

- A scalar extension call costs about the same as a built-in of comparable work (about 120 to 550 ns) and allocates the argument array (`ISequence[]`, 32 bytes for one argument) plus the result item and nothing else. Small integers and booleans are cached items: zero bytes beyond the argument array. An extension that declares `ExtensionContext` adds the context object (80 bytes) only for such functions. A node-array argument allocates exactly one typed array. The unit tests in `ExtensionPerformanceTests` assert exactly this, so a regression of the adapter fails them, not just a benchmark.
- The reflection invoker (a function that cannot be compiled to a delegate) is about 4x the compiled invoker.
- Against an `xsl:function` doing the same increment, the extension function is about 7x faster and allocates about a tenth.
- The first call of a function without `Warmup()` costs 1.6 to 1.9 ms (expression-tree compile; lazy by design); after `Warmup()` it costs 0.01 to 0.02 ms. `Build()` of 1, 50 and 500 functions takes about 0.1, 1 and 12 ms; `Warmup()` runs in parallel and takes about 3, 8 to 11 and 55 to 68 ms for 10, 50 and 500 functions. A static context with 500 functions adds nothing to the compile of a small expression.
- One compiled expression and one set on 1, 2, 4 and 8 threads scale 1.0x, 1.4x, 1.9x and 1.5x, limited by allocation (workstation non-concurrent GC in the harness), not by locks: the invokers and the set are immutable and read-only after the lazy build.

## StreamBench: memory of streaming execution

`tools/StreamBench` (in `Xslt.slnx`) measures peak memory at stylesheet level for the shapes of [streaming-execution.md](streaming-execution.md). It is separate from the harness above because every measurement needs its own process: a peak working set is cumulative within a process.

```
dotnet run -c Release --project tools/StreamBench -- run [--sizes 4,16,64] [--shapes sum,copy-of,...] [--modes memory,streamed] [--runs 1] [--out r.json] [--csv r.csv]
dotnet run -c Release --project tools/StreamBench -- check r.json [--max-growth 1.25]
dotnet run -c Release --project tools/StreamBench -- list
```

- **Input.** Records `<rec id k><a/><b/><note/></rec>` of about 200 bytes, deterministic, generated per size into a temp directory (default `%TEMP%`, option `--dir`) and deleted afterwards. Nothing is committed.
- **Shapes.** `sum`, `count` (grounded-consuming bodies), `copy-of`, `for-each`, `apply-templates` (streamable mode), `iterate` (running total); one fixed stylesheet each, see `Shapes.cs`. Every shape reads the file with `xsl:source-document` (URI passed as the parameter `src`, no tree built up front): in memory the document is loaded as a tree, streamed the executor reads it through the cursor. A shape whose construct is refused reports `fallback` in `check` (taken from `XsltTransformation.StreamingStatistics`), never a pass.
- **Modes.** `memory` is in-memory execution; `exec` sets `XsltCompilerOptions.EnableStreaming` and still builds the result tree; `streamed` (default, together with `memory`) also writes the result with `TransformTo` while it is produced (no result tree). Typical peak working set at 4/16/64 MB, `memory` against `streamed`: `copy-of` 169/50, 516/57, 1572/56 MB; `for-each` 101/49, 254/57, 686/57 MB (streamed growth 1.13x to 1.16x for 16x input). See streaming-execution.md.
- **Per measurement** (child process `measure`): peak working set, `GC.GetTotalAllocatedBytes`, gen0/1/2 counts, maximum `GC.GetTotalMemory` (10 ms sampler), wall time (load, transform, serialize), SHA-256 prefix of the serialized result (streamed into a hash, no big string).
- **`check`** is the acceptance rule: per shape, the streamed peak working set at the largest size is at most 1.25x that at the smallest size (16x input), and the result hash equals the in-memory run at the same size. It prints the in-memory growth for reference (not asserted) and exits 1 on any failure.
- The default run is 4, 16, 64 MB (16x), all shapes, both modes, about 6 to 8 minutes because the in-memory tree build is slow (about 0.25 s per MB, `copy-of` about 0.5 s per MB). `--sizes 16,64,256` is the full run: `copy-of` at 256 MB needs about 6 GB of RAM and the whole run takes well over 10 minutes. Use `--shapes` for quick runs and `--runs 3` (median by peak working set) for quoted numbers.

## Performance design

What the engine does on the hot paths, and what is planned. The gates above protect these; a change that undoes one shows up in the named scenario.

**Current design**

- **Pooled run threads.** Transformations run on pooled large-stack worker threads, so a run does not pay for thread creation (`st-tiny-transforms-300`, `st-batch-2000-small-docs`).
- **Indexed global variables.** Global variables are looked up through one dictionary per run (`st-globals-1000`).
- **Early exit.** `exists`, `empty`, `head`, `[1]`, `some`, `every`, `boolean`, `not` and the effective boolean value of a path run on a lazy node search instead of a materialized sequence; `//a[pred]` is evaluated as `descendant::a[pred]` without a sort step (`xp-early-exit`, `xp-early-exit-2`, `xp-predicate-*`).
- **Cheap context copies.** The per-template-application copy of the global `DynamicContext` is small (96 bytes) and recycled through a small per-run free list; `Matcher` is a struct (`xs-identity-apply-templates`, `st-many-templates-1000`, `st-wide-document-apply`). The unit tests `UntypedAllocationTests` and `HostServicesTests` pin these sizes.
- **Namespace fixup without closures**, and a streaming cursor on the input side (see [streaming.md](streaming.md)).
- **Sorting, key index and grouping** use allocation-lean structures; `xsl:number level="any"` is near-linear.
- **Opt-in features cost nothing when off** (the `optin-off-*` pair), and the restricted policy costs at most 0.5 percent allocation over permissive.

**Known cost characteristics** (no gate fails on them; they are the places to look first)

- Per-item allocation is about 1 to 2 KB for sort keys and template applications over very wide documents; keys over 500,000 items allocate in bursts (gen0 and gen2 collections).
- There is no tail-call optimization: a recursion 100,000 deep costs about 20 microseconds and 2 KB per call (5,000-deep recursion is fine on the default large-stack worker).
- Sequences are materialized in general: 1,000,000 integers take about 140 bytes per item.
- Small inputs are dominated by per-transformation setup; parsing a large file allocates about 16 bytes per input byte (a 100 MB file peaks near 1 GB working set).
- `format-number` and `format-dateTime` allocate about 4 to 6 KB per call.

**Planned performance work** (see [roadmap.md](roadmap.md))

- Span-based tokenizing and parsing, and a UTF-8 token source for the cursor, to lower the memory of large documents.
- Name interning (a QName table with integer comparison) and template-rule indexing.
- `ArrayPool<T>` for internal buffers; lazy sequences and struct enumerators beyond the early-exit forms.
- Stress and robustness tests: a leak check, a catalogue of enforced limits and an edge-case catalogue.

### Kept statics: default output base and write root

Two values are kept in statics to avoid copying the current directory string about ten times per run (20 bytes per character). `src/Xslt.XPath/Security/AccessScope.cs` is a sensitive file ([process.md](process.md), section 3), so the exception to the "no new static" rule is recorded here.

| Static | Where | Key | Value |
| --- | --- | --- | --- |
| `_defaultBase` | `ResultDocumentInstruction.DefaultBase` | the current directory string (ordinal equality) | the base output `Uri` built from it |
| `_lastOutputRoot` | `AccessScope.OutputRootOf` | the `Uri` instance (reference equality) | the writable root derived from it |

Each is one immutable object behind a `volatile` reference, replaced as a whole. A reader takes a local copy of the reference and uses both fields from that copy, so there is no torn read and no lock. Neither entry holds a policy, a scope, a run or anything the stylesheet supplied.

*Why a static and not a field.* A field on the per-run object saves nothing, because the run object is created per run. The one owner that outlives a run is `XsltExecutable`, and a field there would work for the default base; it is not used because `OutputRootOf` lives in `Xslt.XPath`, which does not know the executable, so the `AccessScope` constructor would need a new parameter for a saving of a few hundred bytes per run, and because the key (the current directory) is itself process-wide mutable state: a memo of a pure function of process-wide state has the same scope as its input. The strongest counter-argument is that this is a preference, not an impossibility: when the planned context refactor gives the run a home for such values, both entries move there and the statics are deleted.

*Why it cannot leak or go stale.*

- The values are pure functions of the key: the default base is `new Uri(new Uri(dir + separator), "result")`, the root is `DirectoryOf(uri.AbsoluteUri)`. `System.Uri` is immutable, so equal by reference means equal by value. The directory is read on every call and only the construction of the `Uri` is skipped, so a change of the current directory between runs or threads is picked up on the next call (tests `DefaultOutputBaseTests`).
- The root of a path that depends on process or file-system state is never kept. `file:///foo/out.xml` has the local path `/foo/out.xml` on Windows and its root is the current drive plus `\foo\`; the guard `Path.IsPathFullyQualified(LocalPath)` keeps only the paths that are a function of the URI. A path with a `~` is not kept either, because `Path.GetFullPath` expands a short (8.3) name against the file system. A working directory or output URI given in short form is therefore recomputed on every run.
- Links are not part of the key or the value. The root kept is the lexical directory; `AccessScope` resolves symbolic links and junctions of the roots on the first check of each scope (`RealWrite`), so a link retargeted between runs is followed.
- The root does not depend on the `SecurityPolicy`: the constructor adds it for every policy and `DenyWrite` decides by the mode. A nested run (`fn:transform`, `xsl:evaluate`) takes no URI at all, so the kept values are not on its path.
- The write root is the current directory at the start of the run. If the directory changes while the run executes (another thread, an extension function), an `xsl:result-document` target outside the root is denied (`XSEC0001`).

*Accepted residual risks.* A single entry: a host that alternates between several `BaseOutputUri` instances on several threads gets a miss on most scopes; a miss costs the uncached work plus one small entry and the result is always correct. The two statics keep one `Uri` and one directory string alive, including a host's `BaseOutputUri` after the host has dropped it. The key of the default base is compared ordinally (two directories that differ only in case are different on Linux and just a miss on Windows); never `OrdinalIgnoreCase`.

*Rules for a change here.* Keep the key a value that fully determines the result; keep the entry free of policy and run state; never key by a `Uri` string for the root (the instance is cheaper and exact); a new reason to read process state (current drive, environment) in `DirectoryOf` or `FullDirectory` means the guard of `OutputRootOf` must exclude it.
