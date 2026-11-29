# Benchmarking and stress tests

Phase 7a of the [roadmap](roadmap.md): a measure-only harness, `tools/Benchmarks` (memory of streaming execution: see [StreamBench](#streambench-memory-of-streaming-execution) at the end). It changes nothing in the engine; its numbers decide the order of the optimization streams of Phase 7b. BenchmarkDotNet is not used: it is not in the offline NuGet cache of the build machines, so the project is a small own harness (warm-up, adaptive iteration count, median and minimum time, allocated bytes per iteration, GC counts, peak working set).

## Run

The per-merge gate is the [quick profile](#quick-profile-the-per-merge-performance-gate). The full harness:

```
dotnet run -c Release --project tools/Benchmarks -- run --out results.json
dotnet run -c Release --project tools/Benchmarks -- compare tools/Benchmarks/baseline.json results.json --threshold 0.25 --metric alloc
dotnet run -c Release --project tools/Benchmarks -- list
dotnet run -c Release --project tools/Benchmarks -- generate --kind flat --mb 1000 [--dir D]
```

`run` options: `--filter a,b` (name substrings), `--group g` (`xpath`, `parse`, `compile`, `xslt`, `realistic`, `serialize`, `stress`, `big`), `--scale 1` (multiplies document sizes; 1 is about 2 MB documents and 500,000 items for the grouping/keys/sort stress cases), `--budget 1.5` (seconds of measured iterations per scenario), `--max-iter 25`, `--big-mb N` (adds `big-file-parse-Nmb`: generate an N MB file in the temp directory and parse it from disk; the file is not deleted, remove `xslt-bench-big-*.xml` from the temp directory afterwards). A full run at scale 1 takes about 3 minutes. Scenarios run on one thread with a 1 GB stack, so deep recursion is measured, not the default stack limit of an application thread.

`generate` writes a deterministic document (same kind, size, seed and depth give the same bytes) to a temp directory outside the repository (`%TEMP%/xslt-bench-data`), never to the repo. Kinds: `invoice` (orders with line items), `flat` (500,000-item class lists), `deep` (chains of `--depth` nested elements), `wide` (one parent, many tiny children). Sizes from 1 MB to 1 GB and beyond are only limited by disk and, for in-memory scenarios, RAM.

## Quick profile: the per-merge performance gate

The full run takes minutes and its timings are noisy, so it cannot run on every change. The `quick` profile is the gate for every package and merge: 53 scenarios at scale 0.1, about 8 seconds on an idle machine and 40 to 90 seconds when other work is running. It follows the cost principle of [architecture.md](architecture.md) ("Goal and cost principle"): the default paths must not get slower or fatter, and an opt-in feature costs nothing when it is off.

```
dotnet run -c Release --project tools/Benchmarks -- quick --compare          # everyone: run, compare with baseline-quick.json, exit 1 on regression
dotnet run -c Release --project tools/Benchmarks -- quick --update-baseline  # orchestrator only
dotnet run -c Release --project tools/Benchmarks -- quick --out q.json       # save a run; compare-quick <baseline-quick.json> q.json compares two saved runs
```

Options: `--threshold 0.05` (allocation growth that fails), `--floor 4096` (absolute bytes below which growth is ignored, so tiny scenarios do not flap), `--baseline f.json`.

- **Coverage.** XPath path, predicate, string, regex and sequence evaluation and expression compile; parse (flat, invoice, deep, wide); stylesheet compile; XSLT templates and modes, `for-each`, sort, grouping (three kinds), keys, `xsl:number`, `format-number/-dateTime/-integer`, `analyze-string`/`replace`, maps and arrays, `xsl:iterate`, `xsl:merge`, a realistic invoice report; serialization (XML, indented, HTML, text, JSON); stress: recursion 5,000 deep (template and function), a 1,000-level tree, a wide document, 1,000 templates. Scenarios that are single-run slow at full size (`format-dateTime`, `format-integer`, maps) use 2,000 items instead of 20,000.
- **Opt-in cost, default off.** `optin-off-plain` compiles and runs a stylesheet with default options; `optin-off-explicit` does the same with every opt-in compiler option set to its off value (streaming execution, streamability analysis, assertions, extension functions, package resolver). `quick` fails when their allocations differ by more than 0.5 % (or 1 KB). A package that adds an opt-in option (schema, security profile, XQuery, and so on) adds its off value to `optin-off-explicit` in `tools/Benchmarks/Quick.cs`; that pair must stay equal.
- **Metric.** The gate is allocated bytes per iteration (median of 3 measured iterations after 2 warm-ups; counts are fixed and do not depend on time). Time is recorded (median, min in `--out`) and shown only as a warning when it grows more than 2x and 2 ms; ignore time warnings unless they repeat on an idle machine.
- **Determinism.** The project runs Workstation non-concurrent GC with `TieredCompilation` and `TieredPGO` off, so the JIT does not allocate inside measured windows; documents are generated with fixed seeds; the quick scenarios use one thread (no concurrent scenario). Two consecutive idle runs gave byte-identical allocations for all 53 scenarios; under load, runs differed by at most a few hundred bytes in about a quarter of the scenarios (largest difference 0.00 %), far below the floor.
- **Working directory (PERF3, 2026-11-19).** Until PERF3 every run without `BaseOutputUri` copied the current directory about ten times (the default write root is derived from it), so allocation grew by about 20 bytes per character of the working directory and run. `st-tiny-transforms-300` (300 runs) showed it: 3,037,800 B from `C:/`, 3,204,192 B from a 31-character directory, 3,692,808 B from one of 112 characters, against the baseline's 3,167,424 B from the 22-character `C:\Projects\_github\Xslt`; the other scenarios run few transformations and moved by less than 1 KB. A baseline taken in one checkout therefore "regressed" in a worktree with a longer path, with no code change. Now the default base is kept while the directory string is equal and the scope keeps the last output root (`ResultDocumentInstruction.DefaultBase`, `AccessScope.OutputRootOf`), which leaves 2 bytes per character (the string of `Directory.GetCurrentDirectory`). If a scenario that runs many transformations ever differs by a few percent from its baseline with no code change, compare the length of the working directory first.
- **Reading the output.** `compare` lists only scenarios whose allocation changed (before KB, after KB, delta %, verdict), the total over all scenarios, and the count of byte-identical ones. `REGRESSION alloc` means growth above 5 % and 4 KB.

### Security policy of the profiles (LIM0)

`quick` and `budget` take `--policy permissive|legacy|restricted` (default `permissive`, so the committed `baseline-quick.json` stays valid). Every stylesheet scenario then compiles and runs with that preset (`Data.Policy`); the XPath scenarios have no policy and are unaffected.

```
dotnet run -c Release --project tools/Benchmarks -- quick --policy restricted --compare          # against baseline-quick-restricted.json
dotnet run -c Release --project tools/Benchmarks -- quick --policy restricted --steps            # also print the steps (budget ticks) each stylesheet scenario consumes
dotnet run -c Release --project tools/Benchmarks -- budget --policy restricted [--filter a,b] [--no-clock] [--no-warmup]
```

- **One baseline file per policy.** `permissive` uses `baseline-quick.json`; any other policy uses `baseline-quick-<policy>.json` (`baseline-quick-restricted.json`). `--compare` refuses a baseline taken under another policy (the file records `policy`, absent means permissive). `--update-baseline` writes the file of the chosen policy; as before only the orchestrator runs it. `baseline-quick-restricted.json` does not exist yet: the owner commits it after LIM1 (security-decision-brief.md, step 3).
- **Scenarios the policy refuses** (for example `st-recursion-*-5000` under `Restricted`, which allows 2,000 nested calls: `XSEC0002`) are printed as `DENIED by policy` and left out of that policy's profile; they are a result, not a failure.
- **`--steps`** runs each scenario once more with a counting budget (the engine's internal shared budget, set by reflection; no engine change) and prints the steps it consumed. Opt-in because it is an extra pass; the numbers are at scale 0.1 and grow roughly with document size.
- **`budget` modes.** `off` is the chosen policy unmodified, `carry` adds a limit that makes context copies carry the policy but creates no budget, `on` adds `MaxSteps`, `clk` adds a wall clock; with a policy other than `permissive` a fifth mode `ref` (Permissive, unmodified) is rotated in and `pol %` reports `off` against `ref`, which is the cost of the policy itself (the D1 flip margin). The first selected scenario is run once more up front as a warm-up row (`--no-warmup` skips it) and excluded from the aggregates, because the first scenario of a process is unstable by up to 30 percent. The profile also prints the GC pause per sample for each mode (dependent handles of the side table show up there) and allocation per run. Bytes per context copy need a counter inside the engine and are not part of this tool.
- **Flags** (`--compare`, `--update-baseline`, `--no-clock`, `--steps`, `--no-warmup`) no longer swallow the next argument, so `budget --no-clock --filter x` filters.

### Policy gate: Restricted against Permissive (LIM5)

The flip gate of the decision brief (D1) is two commands that compare the two policies with each other; neither needs a committed baseline, so both move with the code.

```
dotnet run -c Release --project tools/Benchmarks -- quick --gate [--margin 0.005]        # allocation, deterministic: exit 1 above the margin
dotnet run -c Release --project tools/Benchmarks -- budget --policy restricted [--rounds 21]   # time, quiet machine, minimum-based: exit 1 above 3 % aggregate or 10 % in one scenario
```

- `quick --gate` runs the profile under Permissive and under Restricted in one process and compares the scenarios both contain (the two `st-recursion-*-5000` scenarios are refused by `Restricted`). The total allocation of Restricted may be at most 0.5 percent above Permissive; every scenario that differs is listed and the ones above the margin are marked. The sum of the minimum times is printed for information only.
- `budget --policy restricted` prints, besides the budget overhead (on against off, target below 3 percent), `POLICY GATE ok` or `POLICY GATE FAILED` for the policy itself (`off` against `ref`, aggregate at most 3 percent, worst scenario at most 10 percent, minimum-based). Time is only meaningful on a quiet machine: on a loaded one run it twice and compare, and do not conclude from one failing run.
- The merge gate (section below) runs both, plus `quick --compare` for each policy against its committed baseline.

### Merge gate policy

- Every package that touches `Xslt.XPath`, `Xslt.Transform` or `Xdm` runs `quick --compare` before reporting and states the result (regressions, the largest deltas) in its report. 0 regressions is required. An intentional increase (a new feature on the default path) must be named and justified in the report; the orchestrator decides.
- Only the orchestrator refreshes `tools/Benchmarks/baseline-quick.json` (`quick --update-baseline`), after a merge, on an idle machine, and adds a row to the table below. Packages never commit a changed baseline.
- New default-path behaviour needs a quick scenario in `Quick.cs` (add the name to `Selected` or a quick-sized scenario); new opt-in options extend the zero-cost pair.
- A package that touches the policy, the limits, the context or the security state also runs the policy gate above and states both results.
- The full `run`/`compare` and `baseline.json` stay for deeper investigation (Phase 7b); `tools/StreamBench` is separate.

### First `Restricted` numbers (LIM0, 2026-11-16, noisy machine: times indicative, allocation and steps exact)

`quick --policy restricted` against the permissive baseline: allocation +1.2 percent in total (366.7 against 362.4 MB), identity templates +3.8, wide document +4.9, 1,000 templates +5.8 percent, everything else within 0.25 percent; time +7.4 percent in total (+11.4 percent over the stylesheet scenarios), minimum of three alternating runs. Two scenarios (`st-recursion-*-5000`) are refused by `MaxRecursionDepth` 2,000. Largest step count at scale 0.1: `xs-keys` 90,327. `budget --policy restricted`: `Restricted` against `Permissive` +22 to +48 percent aggregate, worst scenario +61 to +98 percent (two runs, other work on the machine). Details and reading in [security-decision-brief.md](security-decision-brief.md) section 9. These figures predate LIM4a; `baseline-quick-restricted.json` is committed since BL1 (see the history below for the current numbers).

### Time gate: `perf`

`quick` gates allocation, which is deterministic. Time is not: between two idle runs of the quick profile the per-scenario minimum of three iterations differed by 25 percent on average and by 80 percent at worst (scenarios of 1 to 60 ms), so a time verdict per scenario or against a committed file from another machine is not stable and is not attempted. What is stable enough is the minimum over several complete rounds, summed over the scenarios of at least 1 ms, compared with a file taken on the same machine shortly before:

```
dotnet run -c Release --project tools/Benchmarks -- perf --rounds 5 --out before.json                 # old build
dotnet run -c Release --project tools/Benchmarks -- perf --rounds 5 --against before.json [--tolerance 0.10] [--policy restricted]   # new build
```

`--against` exits 1 when the summed minima are more than `--tolerance` (default 10 percent) slower; scenarios more than `--scenario-tolerance` (default 50 percent) off are listed as warnings only. The file records the machine and the policy and is refused on another machine or policy (`--any-machine` overrides). Measured noise (2026-11-17, 24 cores, quiet machine, 5 rounds against 5 rounds of the same build): summed minima 587.8 against 614.1 ms, ratio 1.045, so the gate detects a regression of about 10 percent in aggregate and nothing smaller; individual scenarios swung up to 1.9x. There is no committed time baseline, because timings do not travel between machines; the orchestrator takes `before.json` on the merge machine from the commit before the package and compares the merged build with it.

### Performance track measurements (2026-11-17)

Each row is the quick scenario that targets the change, minimum of the measured iterations, before and after, same machine and session; allocation from `quick --compare` (both policies: 0 regressions).

| Item | Scenario | Before | After |
| --- | --- | --- | --- |
| Pooled run threads | `st-tiny-transforms-300` (300 transformations of a one-item document) | 101.8 ms, 3,624 KB | 4.5 ms, 3,520 KB |
| Pooled run threads | `st-batch-2000-small-docs` (full run, 2,000 documents of 2,000 items) | 1,480 ms | about 500 ms |
| Indexed global variables | `st-globals-1000` (1,000 globals, 3,000 function calls) | 52.7 ms, 6,748 KB | 10.0 ms, 6,904 KB (one dictionary per run) |
| Early exit | `xp-early-exit` (`exists`, `empty`, `head`, `[1]` over 2,000 items) | 2.44 ms, 2,452 KB | 0.23 ms, 239 KB |
| Closure-free namespace fixup | quick total, permissive | 366,703 KB | 348,758 KB (-4.9 percent; `st-wide-document-apply` -12.6, `st-deep-apply-templates-1000` -12.3, `st-many-templates-1000` -10.1) |

The quick profile gained three scenarios (st-tiny-transforms-300, st-globals-1000, xp-early-exit; 57 scenarios); quick --compare lists them as new until the orchestrator refreshes the baselines.

New opt-in commands: `perf` (above) and `allocprofile --filter <quick scenario>[,..] [--rounds 20] [--top 18]`, which lists the sampled allocation by type from the runtime's `GCAllocationTick` event (statistical, one sample per about 100 KB; use it to choose a target, then confirm with the exact numbers). Current top types of the template scenarios: `DynamicContext` (26 to 30 percent), `Int32[]` of the result tree builder (10 to 15), `ExecContext` (6 to 10), node iterators and `INode[]`, `Matcher` (4).
### PERF2 measurements (2026-11-18)

Quick scenarios, allocation from `quick --compare` against the committed baselines (0 regressions, both policies), minimum time of the three measured iterations on a shared machine (times indicative). Permissive total 358,670 to 328,552 KB (-8.4 percent), Restricted 349,021 to 320,776 KB (-8.1 percent); `quick --gate` Restricted +0.37 percent (margin 0.5). `perf --rounds 5 --against` (summed minima, 51 scenarios): 761.1 to 750.8 ms, ratio 0.986, time gate ok.

| Item | Scenario | Before | After |
| --- | --- | --- | --- |
| Early exit: `some`, `boolean`, `not`, predicated paths | `xp-early-exit-2` (new scenario) | 18.8 ms, 11,553 KB | 10.0 ms, 6,027 KB |
| `//a[pred]` as `descendant::a[pred]` | `xp-predicate-attr-eq` / `xp-union-doc-order` / `xp-regex-matches` | 2,337 / 4,676 / 2,376 KB | 1,265 / 2,531 / 1,304 KB |
| Smaller and recycled `DynamicContext`, struct `Matcher` | `xs-identity-apply-templates` | 14,933 KB | 11,197 KB |
| the same | `st-many-templates-1000` / `st-wide-document-apply` | 36,106 / 21,340 KB | 29,897 / 17,924 KB |
| the same | `st-recursion-named-template-5000` | 5,487 KB | 4,678 KB |

The pinned allocation numbers of `UntypedAllocationTests` were lowered by 96 bytes (a context copy is 96 bytes, was 144), the two predicate cases by about 3.5 KB (no sort step), and the reference-field pin of `HostServicesTests` rose from 6 to 7 (the invoking function's name is one object reference). Conformance after the change, unchanged: QT3 XPath 3.1 22,049 passes, XPath 2.0 15,212, XQuery 3.1 30,329, XSLT 3.0 10,877 (`misc/unicode-90` excluded), 0 failing in each baseline check.

### Baseline history

| Date | Commit | Machine | Headline |
| --- | --- | --- | --- |
| 2026-11-12 | `3a6715e` | 24 cores, Windows 11, .NET 10.0.13 | first quick baseline: 53 scenarios, 374.9 MB allocated in total per round, zero-cost pair 6,405,008 B both, 8.5 s idle |
| 2026-11-16 | `5ccbccc` (code of main `96b60a8`, BL1) | 24 cores, Windows 11, .NET 10.0.13, idle | permissive, `baseline-quick.json`: 54 scenarios (adds `ext-call-string-quick`), 393,640,752 B (375.4 MiB) allocated in total per round, zero-cost pair 6,405,808 B both, 8.6 s |
| 2026-11-16 | `5ccbccc` (BL1) | same | restricted, `baseline-quick-restricted.json` (new): 52 scenarios (`st-recursion-*-5000` refused by `MaxRecursionDepth` 2,000), 379,965,776 B (362.4 MiB) in total, zero-cost pair 6,405,968 B both, 7.9 s |
| 2026-11-16 | `28b64a1` (BL2) | same | permissive, `baseline-quick.json`: 54 scenarios, about 375,503,000 B (366,702.5 KB, 358.1 MiB) allocated in total per round (-4.61 percent against BL1, LIM4c context copy 208 to 144 bytes plus a tiny SEC10b change), zero-cost pair 6,083,248 B both, 8.3 s |
| 2026-11-16 | `28b64a1` (BL2) | same | restricted, `baseline-quick-restricted.json`: 52 scenarios, about 365,472,000 B (356,906.2 KB, 348.5 MiB) in total (-3.81 percent), zero-cost pair 6,083,440 B both, 7.7 s |
| 2026-11-17 | `1836f9d` (BL2 repeat, after the performance track) | same | permissive, `baseline-quick.json`: 57 scenarios (adds `st-tiny-transforms-300`, `st-globals-1000`, `xp-early-exit`), about 367,278,000 B (358,669.9 KB, 350.3 MiB) allocated in total per round (the 54 old scenarios 366,703.4 to 348,757.8 KB, -4.89 percent), zero-cost pair 5,560,728 B both, 8.9 s |
| 2026-11-17 | `1836f9d` (BL2 repeat) | same | restricted, `baseline-quick-restricted.json`: 55 scenarios, about 357,397,000 B (349,020.5 KB, 340.8 MiB) in total (the 52 old scenarios 356,906.2 to 338,966.7 KB, -5.03 percent), zero-cost pair 5,560,936 B both, 7.9 s |
| 2026-11-19 | `6fc3a42` (main after PERF3, RT-05 and its reviews) | same, measured from a 24-character working directory (allocation of `st-tiny-transforms-300` depends on cwd length, see PERF3) | permissive, `baseline-quick.json`: 58 scenarios, zero-cost pair 5,316,976 B both; `st-tiny-transforms-300` -11.8 percent (PERF3, `Compile(string)` without copy), total -0.12 percent against the previous baseline |
| 2026-11-19 | `6fc3a42` | same | restricted, `baseline-quick-restricted.json`: 56 scenarios, zero-cost pair 5,317,752 B both; `st-tiny-transforms-300` -11.5 percent, total -0.12 percent |

BL2 notes. `quick --compare` before the refresh: 0 regressions in both policies (permissive TOTAL 384,414.8 to 366,703.4 KB, -4.61 percent; restricted 371,060.3 to 356,906.2 KB, -3.81 percent; the largest drops were `st-recursion-*-5000` -18.6 and -18.9 percent, `xs-iterate` -9.2, `st-many-templates-1000` -8.5, `xs-group-starting-with` -8.1 percent); after `--update-baseline` both re-compare with 0 regressions (permissive -0.00 percent, restricted identical). `quick --gate` (three runs, idle machine): `GATE ok` every time, Restricted allocates +0.30 percent more than Permissive over 52 scenarios (limit 0.5 percent); informational minimum times -2.3, +4.9 and -7.3 percent. `budget --policy restricted` (scale 1, rounds 21, four runs; policy line "off against ref", minimum-based): aggregate minimum -1.4, +1.3, -14.9 and -5.4 percent (limit 3), worst scenario minimum 6.0, 4.5, 6.0 and 3.1 percent (limit 10); aggregate median -0.2, 0.0, +0.2 and +0.2 percent; `POLICY GATE ok` in all four runs. Run 3 printed `RESULT: ABOVE the 3 percent target` for the `on` arm (aggregate minimum +15.0 percent, `xpath-path-steps` `on` minimum 46 percent above `off`; one lucky `off` minimum of 62 ms against a usual 86 to 88), a timing outlier that did not repeat in run 4 (below target) and is not the policy gate. All nine conformance baselines (`--check-baseline`, schema ones included) pass with 0 failing and 0 skipped, content unchanged.

BL2 repeat notes (`1836f9d`, machine idle, everything sequential after `dotnet build-server shutdown`). `quick --compare` before the refresh: 0 regressions in both policies; the three new scenarios were listed as new; permissive TOTAL 366,703.4 to 348,757.8 KB (-4.89 percent), restricted 356,906.2 to 338,966.7 KB (-5.03 percent); 20 and 19 scenarios byte-identical. After `--update-baseline` both re-compare with 0 regressions (permissive -0.00, restricted +0.00 percent). `quick --gate` (three runs): `GATE ok` every time, Restricted allocates +0.34, +0.35 and +0.34 percent more than Permissive over 55 scenarios (limit 0.5; BL2 was +0.30 over 52); informational minimum times +2.1, +0.3 and +2.2 percent. `budget --policy restricted` (scale 1, rounds 21, four runs): aggregate minimum -6.4, +1.1, -5.4 and -0.2 percent (limit 3), worst scenario minimum 3.9, 22.6, 8.4 and 3.7 percent (limit 10), aggregate median +0.2, -0.8, -0.7 and +1.2 percent. `POLICY GATE ok` in runs 1, 3 and 4; run 2 printed `POLICY GATE FAILED` on the worst scenario only: `for-each-items` `off` minimum 66.0 ms against a median of 141.1 ms (one lucky `off` sample; the `on` minimum was 90.8), `group-by` the same pattern (43.2 against 61.4 ms); the aggregate was +1.1 percent, below the limit, and no allocation differs. Runs 1 and 3 printed `RESULT: ABOVE the 3 percent target` for the `on` arm (aggregate minimum, noise of the same kind). No threshold was changed. `perf --rounds 5` on this commit, three runs, summed minima over 49 scenarios of at least 1 ms: 618.9, 577.1 and 617.8 ms; run 3 against run 1 ratio 0.998 (`time gate ok`), run 2 against run 1 ratio 0.932, so the A/A noise of the summed minima is about 7 percent on this machine; no time baseline is committed. All nine conformance baselines (`--check-baseline`, schema ones included) and `XsdTestRunner` pass with 0 failing and 0 skipped, content unchanged, no SuiteCommit refresh needed: xpath31 22,049, xquery31 30,329, xpath20 15,212, xslt30 10,877, xslt20 5,904, schema xpath31 22,284, schema xquery31 31,320 (`--timeout-ms 120000`), schema xslt20 6,623 (184 out of scope), schema xslt30 11,484, XSD 24,767 baseline passes.

BL1 notes. `quick --compare` against the stale `3a6715e` baseline before the refresh: 0 regressions, TOTAL +0.01 percent (383,890.9 against 383,923.1 KB over the 53 scenarios of the old baseline); the only deltas above 0.5 percent were `xp-compile-only` +1.68, `compile-100-templates` -1.31 and `st-deep-apply-templates-1000` +0.59 percent, everything else within 0.26 percent; 17 scenarios byte-identical. Restricted against Permissive on the 52 common scenarios, after LIM4a: +4,360 B in total (+0.001 percent; 28 scenarios differ by up to 184 B per run, the others are identical), so the earlier +1.2 percent (identity templates +3.8, wide document +4.9, 1,000 templates +5.8) is gone; time (median sum of the 52 scenarios, one run each) 875.3 against 862.3 ms, informational. `budget --policy restricted` (scale 1, 21 rotating rounds, idle machine): `Restricted` against `Permissive` (`pol %`) aggregate median +1.1 percent, minimum -1.9 percent; worst scenario median +4.8, minimum +2.6 percent (before LIM4a: +22 to +48 percent aggregate, worst +61 to +98); RESULT below the 3 percent target. Budget `on` against `off` aggregate median -0.4, minimum -1.6 percent; carry-only median -0.3, minimum -4.7 percent; allocation of `off`, `on`, `carry` and `ref` equal within 2 KB per scenario. `function-recursion-5000` is refused by the policy and left out.

## Scenarios (70)

| Group | What is measured |
| --- | --- |
| `xpath` (20) | Compiled expression evaluated on a parsed document: descendant and child paths, attribute/numeric/positional predicates, union, sibling and ancestor axes (deep documents), string functions, regex, `tokenize`/`replace`, `distinct-values`, ranges, nested `for`, quantified expressions, expression compile cost |
| `parse` (4) | XML parsing into the XDM tree: flat, invoice, 1,000-level deep, wide |
| `compile` (4) | Stylesheet compile cost: small, 100 and 1,000 templates, a realistic invoice stylesheet |
| `xslt` (21) | Identity and modes with `apply-templates`, `for-each`, `xsl:sort` (numeric, string), `for-each-group` (group-by, adjacent, starting-with), keys, `xsl:number` (single, any), `format-number`/`format-dateTime`/`format-integer`, `analyze-string` and `replace`, maps and arrays, `xsl:iterate`, `xsl:merge` |
| `realistic` (1) | Invoice report: grouping, key, sort, functions, number formatting, indented output |
| `serialize` (5) | Serialization of a prebuilt result: XML, indented XML, HTML, text, JSON |
| `stress` (15) | Recursion (named template 5,000, function 5,000, tail-style 100,000), deep trees (1,000 and 3,000 levels), 1M-item sequence, 200k-item string join, wide document, 1,000 templates, 500,000-item grouping, keys and sort, batch of 2,000 small documents (GC pressure), 4 threads sharing one executable |

Compile and run are separated: `compile-*` measures only `XsltCompiler.Compile`, the other scenarios compile in setup and measure `CreateTransformation` plus `Transform` (and `Serialize` where stated). Each result carries `allocBytes` (per iteration, all threads), `gen0/gen1/gen2` collections per iteration and `peakWsMb`, the process peak working set after the scenario (cumulative, so only increases are meaningful: a jump marks a memory-hungry scenario).

## Baseline and compare

`results.json` is a `BaselineFile` (format 1): machine description, scale, and per scenario `medianMs`, `minMs`, `allocBytes`, `gen0/1/2`, `peakWsMb`, or an error. `compare` prints base and new values per scenario and flags a regression when the median time or the allocation grows by more than the threshold (default 25 %) and by more than 2 ms or 64 KB in absolute terms; the exit code is 1 when there are regressions. Allocation numbers are deterministic (two full runs on this machine agreed to the byte for nearly every scenario). Timings are not: on this machine, with other work running, medians differed by a factor of two to four between identical runs. `tools/Benchmarks/baseline.json` is therefore the allocation baseline; compare with `--metric alloc` for a reliable gate, and use `--metric time` only on a quiet machine after taking a fresh baseline with the same command on the same machine (a baseline from another machine is not comparable for time). Do not touch the conformance baselines (`tools/XsltRunner/baseline*.json`); they are a different thing.

## First measurement (this machine, scale 1, 24 cores, .NET 10.0.13)

Allocations are exact; times are the first of two runs and indicative (see above).

| # | Scenario | Time | Allocated | Observation |
| --- | --- | --- | --- | --- |
| 1 | `xs-number-any-600` | 4.7 s | 5.6 GB | `xsl:number level="any"` is super-linear: 250 items 0.35 s and 385 MB, 600 items 4.7 s and 5.6 GB (2.4x items, 14x time and memory: roughly cubic). The one O(N^2) or worse hot path found |
| 2 | `st-sort-500k-items` | 4.0 s | 950 MB | two sort keys over 500,000 items; about 2 KB per item |
| 3 | `st-keys-500k-items` | 3.3 s | 750 MB | key index over 500,000 items, 48 gen0 and 2 gen2 collections: the index build is allocation-heavy |
| 4 | `st-group-500k-items` | 3.1 s | 525 MB | `group-by` on a near-unique key; scaling is plausible but allocation is about 1 KB per item |
| 5 | `st-recursion-tail-100000` | 2.1 s | 200 MB | no tail-call optimization: about 20 us and 2 KB per call; 5,000 and 3,000-deep recursion are fine |
| 6 | `st-batch-2000-small-docs` | 2.4 to 3.9 s | 205 MB | 1.2 to 2 ms and about 100 KB per 2 KB document: per-transformation setup dominates small inputs |
| 7 | `st-wide-document-apply` | 0.5 to 0.85 s | 245 MB | 200,000 tiny children: about 1.2 KB per template application |
| 8 | `xs-identity-apply-templates` | 0.5 to 0.7 s | 155 MB | identity copy of 2 MB, 75 bytes allocated per input byte |
| 9 | `st-large-sequence-1m` | 0.5 to 0.9 s | 143 MB | sequences of 1,000,000 integers are materialized (about 140 bytes per item); `xp-sequence-range-sum` shows the same for 300,000 |
| 10 | `big-file-parse-100mb` (`--big-mb 100`) | 3.0 s | 1.6 GB | parse of a 100 MB file: 16 bytes allocated per input byte, 970 MB peak working set |

Other notes: `compile-1000-templates` 250 to 470 ms (about linear in template count); `xs-format-number` about 3.7 KB per call and `xs-format-datetime` about 5.7 KB per call; `xs-merge` and `xs-maps-arrays` are slow for their size (0.3 to 1 s); concurrent use of one executable from 4 threads works and allocates 4x as expected. `fn:sort` and inline functions are not available in the default XPath language mode of `XPathExpression.Compile` (they work inside stylesheets), so XPath scenarios use 2.0 syntax. These measurements justify, in order: `xsl:number` any-level counting, sort and key/group index structures, per-item allocation in template application and sequence handling, and per-transformation setup cost.

## Host extension functions (EX9)

Package EX9 of [extension-functions-design.md](extension-functions-design.md) (section 6). Everything lives in `tools/Benchmarks/ExtensionBench.cs`; nothing runs on the default path (no extension functions registered), and the committed baselines are untouched.

- **Full profile, group `ext` (20 scenarios).** `ext-call-{string,long,int,double,bool,nodes,context,reflection}` (200,000 calls of one function inside `count(for $i in 1 to N return ...)`), their built-in counterparts `ext-builtin-{string,string-length,abs}` and `ext-call-string-length`, `ext-xslt-function-vs-ext` and `ext-xsl-function-call` (extension function against an `xsl:function`), `ext-build-{1,50,500}` and `ext-warmup-50` (set start-up), `ext-static-context-500` (20 compiles with a set of 500 functions in the static context), `ext-concurrent-4`. Select with `run --group ext`.
- **Quick profile: one scenario**, `ext-call-string-quick` (2,000 calls of a string function), appended after the existing ones. `quick --compare` lists it as "new scenario, not in baseline" and reports every existing scenario exactly as before; the orchestrator adds it to `baseline-quick.json` when it next updates the baseline.
- **Opt-in `ext` command** (not part of quick): `dotnet run -c Release --project tools/Benchmarks -- ext [--calls 1000000] [--rounds 7]` prints per-call time and allocation (loop overhead subtracted) against built-ins, the effect of `Warmup()`, start-up of N = 1, 50, 500 functions, and concurrency scaling on 1 to 8 threads.
- **Allocation tests**: `tests/Xslt.XPath.Tests/Extensions/ExtensionPerformanceTests.cs` calls the adapter directly (`ExtensionFunctionDescriptor.Function`) and pins the bytes allocated per call after warm-up: string, integer, double, boolean, and node-sequence arguments and results, no `ExtensionContext` unless declared, cold first call versus warm, first call after `Warmup()`.

### Measurements (this machine, 24 cores, .NET 10.0.13, a busy machine: times are indicative, allocations are exact)

Per call, loop overhead subtracted (allocations include the `ISequence[]` of arguments that `EvalCall` allocates for every call, 32 bytes for one argument):

| Call | ns/call | B/call | Note |
| --- | --- | --- | --- |
| built-in `string-length(string($i))` | 175 | 32 | |
| ext `string -> long` | 118 | 32 | small result cached: only the argument array |
| built-in `upper-case(string($i))` | 643 | 64 | |
| ext `string -> string` | 403 | 64 | argument array plus the result `XsString` |
| built-in `abs($i)` | 321 | 32 | |
| ext `long -> long` / `int -> int` | 288 / 283 | 64 | argument array plus the result `XsInteger` (values above the cache) |
| ext `double -> double` | 545 | 112 | argument preparation (`xs:double($i)`, 56) plus argument array plus result |
| ext `bool -> bool` | 233 | 32 | `XsBoolean.True/False`, nothing beyond the argument array |
| ext declaring `ExtensionContext` | 86 | 80 | the context object is the only addition, and only for such functions |
| ext `INode[]` (10 nodes) -> long | 422 | 104 | exactly one typed array |
| ext `INode[]` -> `INode[]` | 709 | 264 | typed array, `IItem[]` result and the sequence wrapper |
| ext, reflection invoker (`string -> string`) | 1,613 | 208 | about 4x the compiled invoker |

Against an `xsl:function` doing the same increment (`ext-xslt-function-vs-ext` and `ext-xsl-function-call`, 40,000 calls at scale 0.2): the extension function took 14 ms and 7.2 MB, the stylesheet function 99 ms and 80 MB.

Reading: a scalar extension call costs the same as a built-in of comparable work and allocates the argument array plus the result item and nothing else (the unit tests in `ExtensionPerformanceTests` assert exactly that, so a regression of the adapter fails them, not just a benchmark). Small integers and booleans are cached items: zero bytes beyond the argument array.

Warm-up and start-up (median of 9 to 15 samples):

| Measurement | Before EX9 | After EX9 |
| --- | --- | --- |
| first call of a function, no `Warmup()` | 1.6 to 1.9 ms (expression-tree compile) | unchanged (lazy by design) |
| first call after `Warmup()` | 0.011 to 0.019 ms (second call 0.003 to 0.006 ms: the JIT remainder is about 10 us) | unchanged |
| `Build()` of N = 1 / 50 / 500 functions | 0.19 / 1.3 / 18 ms | 0.10 / 1.0 / 11.8 ms (mostly reflection in `DelegatePlan.Analyze`; differences are within noise) |
| `Build()` of 5,000 functions | 305 ms (quadratic duplicate check) | 81 to 154 ms |
| `Warmup()` of N = 10 / 50 / 500 functions | 18.9 / 87 / 827 ms (serial, about 1.65 ms per function) | 3.3 / 7.9 to 10.8 / 55 to 68 ms (parallel, 24 cores) |
| static context with 500 functions, compile of `1+1` | 0.49 ms and 0.014 ms (the compile costs the same as without a set) | unchanged |

Concurrency: one compiled expression and one set on 1, 2, 4, 8 threads reached 1.0x, 1.4x, 1.9x and 1.5x of the single-thread rate (the built-in `upper-case` loop 1.0x, 2.3x, 2.1x, 1.8x). Both are limited by allocation (workstation non-concurrent GC in the harness), not by locks: the invokers and the set are immutable and read-only after the lazy build.

## StreamBench: memory of streaming execution

`tools/StreamBench` (in `Xslt.slnx`) measures peak memory at stylesheet level for the shapes of [streaming-execution.md](streaming-execution.md) section 4. It is separate from the harness above because every measurement needs its own process: a peak working set is cumulative within a process.

```
dotnet run -c Release --project tools/StreamBench -- run [--sizes 4,16,64] [--shapes sum,copy-of,...] [--modes memory,streamed] [--runs 1] [--out r.json] [--csv r.csv]
dotnet run -c Release --project tools/StreamBench -- check r.json [--max-growth 1.25]
dotnet run -c Release --project tools/StreamBench -- list
```

- **Input.** Records `<rec id k><a/><b/><note/></rec>` of about 200 bytes, deterministic, generated per size into a temp directory (default `%TEMP%`, option `--dir`) and deleted afterwards. Nothing is committed.
- **Shapes (6).** `sum`, `count` (grounded-consuming bodies), `copy-of`, `for-each`, `apply-templates` (streamable mode), `iterate` (running total); one fixed stylesheet each, see `Shapes.cs`.
- **Modes.** `memory` is today's behaviour; `exec` sets `XsltCompilerOptions.EnableStreaming` and still builds the result tree (T3 alone); `streamed` (default with `memory`) also writes the result with `TransformTo` while it is produced (T11, no result tree). Measured at 4/16/64 MB, peak working set `memory / streamed`: copy-of 169/50, 516/57, 1572/56; for-each 101/49, 254/57, 686/57 (growth 1.13x and 1.16x for 16x input; `exec` alone 8.6x and 6.2x), see streaming-execution.md section 9. Every shape reads the file with `xsl:source-document` (URI passed as the parameter `src`, no tree built up front): in memory the document is loaded as a tree, streamed the T3 executor reads it through the cursor. A shape whose construct is refused reports `fallback` in `check` (taken from `XsltTransformation.StreamingStatistics`), never a pass.
- **Per measurement** (child process `measure`): peak working set, `GC.GetTotalAllocatedBytes`, gen0/1/2 counts, maximum `GC.GetTotalMemory` (10 ms sampler), wall time (load, transform, serialize), SHA-256 prefix of the serialized result (streamed into a hash, no big string).
- **`check`** is the acceptance rule: per shape, the streamed peak working set at the largest size is at most 1.25x that at the smallest size (16x input), and the result hash equals the in-memory run at the same size. It prints the in-memory growth for reference (not asserted) and exits 1 on any failure. 
- The default run is 4, 16, 64 MB (16x), all shapes, both modes, about 6 to 8 minutes today because the in-memory tree build is slow (about 0.25 s per MB, `copy-of` about 0.5 s per MB). `--sizes 16,64,256` is the full run of the design: `copy-of` at 256 MB then needs about 6 GB of RAM and the whole run takes well over 10 minutes. Use `--shapes` for quick runs and `--runs 3` (median by peak working set) for quoted numbers.
