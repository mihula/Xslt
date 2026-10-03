# Limits specialisation: why any limit costs 45 percent, and how to make it cost nothing (SEC11-F11)

Status: analysis and plan only (no engine change). Main at `a7d25fd`. Input: [security.md](security.md) section "Hostile-input tests and fuzzing (SEC11)", finding SEC11-F11, and the `budget` profile (`tools/Benchmarks/BudgetOverhead.cs`).

Question of the owner: any `SecurityPolicy` that sets a limit makes template- and function-heavy transforms 20 to 130 percent slower, although the default path is unchanged. Can the engine be assembled once per run from the settings (singletons, interfaces with null objects, specialisation) so that the hot path does not re-test the settings, and which way is cheapest and safest?

## 0. Result in brief

1. The overhead reproduces: aggregate +43 to +47 percent, carry-only (a limit is set, no budget) +51 to +58 percent, worst scenario (stylesheet function calls) +104 to +120 percent, in four runs of the `budget` profile (section 1.1).
2. It is **not** the tick and **not** the limit checks. It is the `ConditionalWeakTable` side table of `DynamicContext` (SEC4b/SEC8): every context copy of a limited run adds an entry (`AddOrUpdate`: a lock plus a dependent GC handle, 0.35 to 1.3 microseconds measured), every check site does a lookup (18 ns) instead of a field read (about 1 ns), and the dependent handles load the GC (in the function-call scenario the GC pause grows by about 500 ms of the 700 ms added, section 1.3).
3. A run copies the context 73 000 to 1 200 000 times in the benchmark scenarios (one copy per template rule, per function call, per pattern test, per `Fork`); the number of table writes is that count, the lookups about twice that (section 1.2).
4. Proof by experiment (scratch copies, not committed). (a) The side table replaced by one field: aggregate ON +1.2 / -1.6 percent (median, two runs), +3.7 / +2.6 percent (minimum); (b) the state carried by the object that every XSLT run already puts in the `DynamicContext._transform` field (`FnTransformHook`, **zero bytes more per copy**): aggregate ON -1.6 percent (minimum), -1.9 percent carry-only, default path allocation byte-identical (section 1.4). The cost is the carrying mechanism, nothing else.
5. The default path is **not** free either: the run's global context always holds a state (`carry: false`), so every copy made from it pays one table lookup to read `Carry` (196 000 to 400 000 lookups per run in the identity and function scenarios). With the XQuery engine installed (`XQueryEngine.Install`) there is one `AddOrUpdate` per copy even **without any limit**: measured +2.6 to +3.2 percent allocation on the default path (section 1.5, finding F11b); the GC pause of the function-call run was about three times higher (indicative, noisy machine).
6. Owner idea A (static singletons holding the settings) is unsafe (tenants, nested runs); static *null-object instances* are fine. Idea B (assemble once per run, hold in an object every copy reaches in one hop) is the right idea and is what the recommendation does. Interface-with-null-object versus a null test: not measurably different in a monomorphic micro benchmark (0.6 versus 0.6 ns), so the choice is about testability, not speed; under `TieredPGO=false` (the benchmark configuration) it was not measured.
7. Recommended: **carry the state in a per-run object that is already in the copy** (step one, zero bytes: the existing `_transform` field; later a dedicated holder if the owner wants XPath-only/XQuery hosts on the same path), in five small packages LIM0 to LIM5, each gated by `quick --compare`, the `budget` profile (at most 3 percent ON) and all SEC tests (section 3). No public API changes; the SEC tests only use the public API.
8. Owner decisions: do hosts that only use XPath/XQuery with a policy matter (they keep the slow side table in step one), does `Restricted` get a default step budget, and whether to shrink the context further (section 3.4).
9. Not measured: the `Restricted` preset itself, XPath-only/XQuery hosts with a policy (they have the same mechanism and presumably the same cost), the wall-clock variant, Linux, a CPU sampling profile (none installed), the effect with default JIT tiering (section 1.6).

## 1. Measured breakdown

### 1.1 Reproduction of SEC11-F11

Machine: 24 cores, Windows 11, .NET 10.0.13, shared with other agents' builds and test runs, so only the minimum over rounds, ratios between variants measured in alternating order, and counts are trustworthy (the OFF medians moved by a factor of two between rounds, as security.md already says).

```
dotnet build tools/Benchmarks -c Release
dotnet tools/Benchmarks/bin/Release/net10.0/Benchmarks.dll budget --rounds 9 --no-clock
```

Beware of a bug in the harness found while doing this: `ParseOptions` (`tools/Benchmarks/Program.cs:106`) gives every `--name` the next argument as its value, so `--no-clock --filter x` stores `no-clock = "--filter"` and treats `x` as positional: the filter is silently ignored and all 13 scenarios run (about five minutes). `--no-clock` has to be the last option (or `--filter` before it).

| Run (9 rounds, no deadline variant) | Aggregate ON vs OFF (median / minimum) | Carry-only (median / minimum) | Worst scenario (median / minimum) |
|---|---|---|---|
| A | +41.8 % / +46.8 % | +41.8 % / +57.7 % | +112.7 % / +119.6 % |
| B | +45.1 % / +45.5 % | +49.5 % / +52.3 % | +102.3 % / +105.9 % |
| C | +44.6 % / +42.7 % | +48.2 % / +51.1 % | +109.3 % / +104.2 % |
| SEC11 (security.md, three runs) | +44 to +48 % / +40 to +45 % | +52 to +57 % / +52 to +54 % | +101 to +113 % |

The worst scenario is always the stylesheet function calls. Per scenario (run B, minimum-based, ON): for-each +34 %, identity apply-templates +22 %, template modes +31 %, stylesheet function calls +106 %, function recursion +41 %, XPath function calls +4 %, XPath path steps -7 %, XPath `for` loop +10 %, sort +38 %, group-by +17 %, keys +40 %, iterate +52 %, invoice +9 %. The scenarios that spend their time in one big XPath expression (path steps, function calls, `for`) are the cheap ones; the ones that enter a template or a function per item are the expensive ones.

### 1.2 What happens per run: counts

Instrumented scratch copy (counters in `DynamicContext.Clone`, `AttachSecurity`, `SecurityState`, `TickBudgetSlow`; the counters distort time, only the counts are used). One run of each scenario:

| Scenario | Mode | Context copies | `AddOrUpdate` (attach) | Table lookups | Evaluator tick (slow path) |
|---|---|---|---|---|---|
| for-each-items | OFF | 73 671 | 1 | 2 | 0 |
| | carry-only | 73 671 | 73 672 | 122 785 | 49 114 |
| identity-apply-templates | OFF | 221 008 | 1 | **196 451** | 0 |
| | carry-only | 221 008 | 221 009 | 270 122 | 49 114 |
| stylesheet-function-calls | OFF | 1 200 002 | 1 | **400 001** | 0 |
| | carry-only | 1 200 002 | 800 003 | 1 600 005 | 800 001 |
| xpath-for-loop | OFF | 2 | 1 | 1 | 0 |
| | carry-only | 2 | 3 | 600 005 | 600 001 |
| sort-numeric | OFF | 73 671 | 1 | 2 | 0 |
| | carry-only | 73 671 | 73 672 | 147 341 | 73 670 |

Reading: with a limit, **every** copy made from a carrying context writes an entry (`DynamicContext.cs:230` calls `AttachSecurity`, `:155` is `SecurityTable.AddOrUpdate`); copies are made per template rule (`TemplateRule.cs:49`), per function call (`UserFunctions.cs:59`), per pattern test (`Pattern.cs:335`, `Pattern.S2.cs:163`), per `Fork` (`ExecContext.cs:159`, 11 call sites), per built-in rule (`BuiltInRules.S2.cs:39`). The evaluator reads the table at every XPath function call, path step and `for` iteration (`XPathEvaluator.cs:138, 447, 594` through `DynamicContext.TickBudget`, `:147`) and at every sequence expression, path expression and `for` (`c.Security?.Limits.MaxSequenceLength`: `XPathEvaluator.cs:70, 124, 533`). In the XPath-only scenarios there are 2 copies and 600 000 lookups, and they cost +0 to +18 percent (4 runs, noise-limited), that is about 20 to 70 ns per iteration of 200 to 400 ns of work, against 18 ns per lookup in the micro benchmark; a copy with an attach costs 20 to 70 times more than a lookup.

### 1.3 Unit costs and the GC share

Micro benchmark (scratch project, best of 7, `Server GC` off):

| Operation | ns per operation |
|---|---|
| `ConditionalWeakTable.TryGetValue`, hit, 1 key live | 18.6 |
| the same with 1025 live keys | 24.7 |
| the same, miss (key never added) | 4.3 |
| field read plus null test | 0.9 |
| allocate a small object (the copy without a side table) | 6.5 to 6.8 |
| allocate it with one more field | 10.1 to 10.5 |
| allocate plus `CWT.AddOrUpdate`, short-lived key | 377 to 587 |
| allocate plus `TryGetValue` plus `AddOrUpdate` (what `Clone` does) | 1 290 to 1 370 |
| `AddOrUpdate` while 100 000 keys are alive | 351 to 377 |

`AddOrUpdate` takes a lock, allocates an entry and a dependent GC handle, and the handle has to be scanned by every GC and released when the key dies. Time added by a limited run is roughly attaches times 0.35 to 1.3 microseconds plus lookups times 20 ns: identity templates 221 000 attaches = 80 to 290 ms against an OFF time of 270 to 340 ms; function calls 800 000 attaches = 280 to 1 000 ms against 730 to 1 200 ms. That brackets the measured +22 to +60 percent and +100 to +155 percent.

GC share (the probe prints `GC.GetTotalPauseDuration` per run; workstation, non-concurrent GC as in the benchmark project):

| Scenario | GC pause per run OFF | carry-only | ON (steps) | Time added (min) |
|---|---|---|---|---|
| stylesheet-function-calls | 718 ms | 1 226 ms | 1 223 ms | +698 ms (carry) |
| identity-apply-templates | 115 ms | 170 ms | 242 ms | +82 ms (carry) |
| realistic-invoice | 83 ms | 108 ms | 109 ms | +88 ms (carry) |

In the template and function scenarios about 60 to 70 percent of the added time is GC pause (dependent handles are scanned by every collection). The same probe with the zero-byte carrier of 1.4 shows the same pause for OFF, carry-only and ON (function calls 217, 218, 211 ms). One more effect, inferred and not isolated: the OFF function-call minimum was 1 213 ms in the process that also ran the limited variants against 727 ms in the process of 1.4 with identical allocation; the likely cause is the garbage of the previous limited runs' handle table being swept during the OFF runs. If so, alternating profiles understate the true cost of a limited run against a clean OFF (about +160 percent for function calls), and a host that runs limited transforms continuously keeps paying.

### 1.4 Experiments: removing the side table (scratch copies, never committed)

The scratchpad holds copies of `src` and `tools/Benchmarks` with a one-file change in `DynamicContext.cs` (and for (b) a three-line change in `FnTransform.S8d.cs` and `PolicyAccess.cs`).

**(a) Field.** `SecurityState` returns a field `_secField`, `AttachSecurity` assigns it, `Clone` copies it when `Carry`. Same `budget --rounds 9 --no-clock`, alternating with the base build in the same session:

| | Aggregate ON (median / minimum) | Carry-only (median / minimum) | Worst scenario (median / minimum) |
|---|---|---|---|
| base (side table), runs B and C | +45.1 / +44.6 % and +45.5 / +42.7 % | +49.5 / +48.2 % and +52.3 / +51.1 % | +102 / +109 %, +106 / +104 % |
| field, run 1 | +1.2 % / +3.7 % | +0.5 % / -2.2 % | +21.5 % / +35.2 % |
| field, run 2 | -1.6 % / +2.6 % (**below the 3 percent target**) | -4.1 % / +2.1 % | +12.1 % / +41.5 % |

The worst scenario of the field runs is for-each-items, the first scenario of the profile, in both runs: ON +35 and +41 percent (minimum) while carry-only is -14 and -18 percent. This is **not explained**. The probe below puts the same scenario twice (a warm-up copy first) and the first copy is also off in the base process (warm-up copy: carry +58 percent, steps +51 percent; second copy: carry +21, steps -9 percent), so there is a first-scenario instability of the harness of at least +-30 percent; the evidence says it is not the budget (the tick is 1 ns, 49 000 ticks in this scenario), but it is not proven. The other 12 scenarios are within +-12 percent of OFF (minimum-based) in both field runs. The allocation of the OFF path rises by the 8 bytes of the field per copy: a `DynamicContext` copy is 208.2 bytes in the base build and 216.2 bytes with the field (measured), for-each +0.7 %, identity +1.1 %, function calls +2.2 % of the allocation of the run.

**(b) Zero bytes: the state rides in the object that is already in the copy.** In an XSLT run every context of the run has `_transform` set (a `FnTransformHook` per global context, `XsltTransformation.cs:213`), and `CloneCore` already copies it (`DynamicContext.cs:238`). The experiment gives `FnTransformHook` a base class `RunCarrier` with a field `State`; `SetRunSecurity` stores the `SecurityState` there when `_transform` is a `RunCarrier`; `SecurityState` reads `rc.State` before it looks at the table; `Clone` sets only the `_hasSecurity` flag when the state carries (no table write). Contexts of XPath-only hosts still use the table. `probe 7` (six scenarios, three modes, alternating order, 7 rounds, minimum-based):

| | Aggregate carry-only | Aggregate ON (steps) | Medians (carry / ON) | Allocation OFF, identity | copy size |
|---|---|---|---|---|---|
| base | +41.9 % | +37.5 % | +52.5 / +55.9 % | 158 695 KB | 208.2 bytes |
| field (a) | -3.3 % | +2.0 % | -3.1 / -1.7 % | 160 422 KB | 216.2 bytes |
| carrier in `_transform` (b) | **-1.9 %** | **-1.6 %** | +1.4 / +0.6 % | **158 695 KB (identical)** | **208.2 bytes (identical)** |

Per scenario with (b), carry-only and ON minimum against OFF: for-each -6 / -4 %, identity -17 / -20 %, function calls +1 / +2 %, `for` 0 / -1 %, sort -1 / -2 %, invoice +1 / +2 % (the identity numbers are noise in the favour of ON; the OFF run of that scenario varied from 260 to 334 ms). GC pause identical for OFF/carry/ON. The conclusion holds for both: the whole overhead is the carrying mechanism. The budget tick (`ExecutionBudget.Tick`), the limit checks and the regex timeout cost nothing measurable; the SEC6 argument ("about 1 ns per tick") was right, the SEC8/SEC9 carrying was the mistake. The noise of this shared machine is about +-10 percent per scenario, so the 3 percent target has to be confirmed on a quiet machine by the package gates.

### 1.5 The default path (no limits) is not free either (F11b)

Counts of 1.2, OFF rows: the run's global context always gets a `SecurityState` (`XsltTransformation.cs:214`, `SetRunSecurity`, `carry` false without limits), so `_hasSecurity` is true on it, and each copy made from it (every template rule and function call) runs `SecurityTable.TryGetValue(this, ...)` just to read `state.Carry` (`DynamicContext.cs:230`): 196 451 lookups in the identity scenario, 400 001 in the function scenario. At 18 to 25 ns that is 4 to 10 ms of 270 to 730 ms, about 1 percent on the default path. The carrier of 1.4 (b) removes it (a field read instead).

With the XQuery engine installed (`XQueryEngine.Install()`, XQ8), `XQueryHookRegistry.ForRun` returns a loader for **every** run (`XsltTransformation.cs:215`), so the global context has `_hasXQueryLoader`, and every copy executes `XQueryLoaders.TryGetValue` plus `c.XQueryLoader = xq`, which is a `CWT.AddOrUpdate` (`DynamicContext.cs:229`, setter at `:110`): one table write per copy on the default path, with no limit set. `GlobalVariables` (`:228`, set by XQuery function bodies) has the same pattern. Measured with `XQueryEngine.Install()` called in the benchmark process (probe `XQ=1`, no limits): the allocation of the OFF run rises by 3.2 percent (identity templates, 158 695 to 163 815 KB) and 2.6 percent (function calls, 580 047 to 595 409 KB), and by 2.9 percent for the warm-up copy of the for-each scenario (87 228 to 89 788 KB; the second copy of the same scenario shows 87 228 again, unexplained); allocation does not depend on machine load. That is the table entries, one per copy. The times of that probe are not usable (the machine was busy; the OFF total was 4 336 ms against 1 863 to 2 371 ms in the other probes), but the GC pause of the OFF function-call run was 2 091 ms against 718 ms (base) and 182 to 217 ms (variants without the side table), which points the same way. So a host that installs the XQuery engine pays a part of the limited-run cost on the default path today (size not established, the timing was too noisy), and the standing "default path unchanged" statement of security.md does not hold for such a host. LIM2 removes it.

### 1.6 What could not be measured

- No sampling profiler or `dotnet-counters`/`dotnet-trace` is installed (`dotnet tool list -g` shows only `dotnet-t4` and `ilspycmd`), so the attribution is by counting, by micro benchmark, by GC pause totals and by controlled A/B builds, not by a CPU profile. The A/B is stronger evidence than a profile for the question asked, but the split inside `AddOrUpdate` (lock, handle allocation, finalisation) was not measured.
- The shared machine made the OFF medians vary by up to 2x and single scenarios by +-10 to 30 percent; conclusions use minima, ratios between variants measured in alternating order, and deterministic counts.
- `Restricted` itself was not profiled (the profile uses `Permissive` plus limits, as in security.md). It sets limits, so it carries, so it pays the same (inferred).
- XPath-only and XQuery hosts that set `DynamicContext.Security` (policy carried by every copy, `Carry` true) were not measured; the mechanism is the same side table, so presumably the same cost per copy (XQuery function bodies copy the context through `ForBody`, `DynamicContext.cs:271`).
- The wall-clock deadline variant (not run, for speed), Linux and ARM, default JIT tiering (the benchmark project sets `TieredCompilation=false` and `TieredPGO=false`) were not measured.
- The unexplained first-scenario effect of 1.4 (a).
- The prototype (b) does not cover `GlobalVariables`/`XQueryLoader`, nor a host that replaces `TransformHook` after the run started (not done by the engine).

### 1.7 Costs of the alternatives (micro benchmark, ns per tick, default tiering with PGO, one monomorphic call site)

| Way of reaching the budget | ns per tick |
|---|---|
| field null test, budget absent | 0.6 |
| field null test plus `Tick`, budget present | 1.0 |
| interface call on a no-op object (null object), budget absent | 0.6 |
| interface call on the real budget | 0.9 |
| `[ThreadStatic]` read plus null test, absent | 0.8 |
| `[ThreadStatic]` read plus `Tick` | 0.9 |
| `AsyncLocal` read plus `Tick` | 10.0 |
| `ConditionalWeakTable` lookup plus work (today) | 17.7 |

With one call site and one implementation the JIT (guarded devirtualisation) turns the interface call into the same code as the null test; the engine has two implementations (null object and real) behind one site and the benchmarks run with PGO off, so the equality is **not** shown for the engine. The thread-static read is as cheap as a field read on this runtime; the objection to it is safety, not speed (section 2).

## 2. Design options

Common facts that bound the options:

- The evaluator and the whole function library only receive a `DynamicContext` (`XPathEvaluator.Eval(expr, c)`, function delegates `(args, c)`); XSLT instructions receive an `ExecContext` that has `Run` (the `RunState`) and `Dc`. So XSLT instruction code already reaches per-run objects in one hop (`ctx.Run.Budget`, `ExecContext.cs:68`, the SEC6 tick sites), but the evaluator cannot without help from the context.
- `DynamicContext` copies are cheap and frequent (73 000 to 1 200 000 per benchmark run). A copy is 208 bytes (measured); `CloneCore` copies 14 fields by name (`DynamicContext.cs:234`) and `Clone` three side tables by hand (`:228-230`).
- A compiled stylesheet (`XsltExecutable`) is shared by many runs and tenants, and the policy is set per transformation (`XsltTransformation.Security`). So the state must be per run, never per compiled expression (`StaticContext`) and never process-wide.
- Nested runs share a budget on purpose: `fn:transform` passes the caller's `ExecutionBudget` (`FnTransformHook`, `XsltTransformation.cs:213`), `xsl:evaluate` runs inside the run (SEC9). They must keep their own policy otherwise (`MaxNestedTransforms`, inherited `MaxExpressionDepth`).
- A property of today's code that every option must preserve: the XSLT run without limits does **not** let copies see the policy (`doc()` keeps using the run's resolver, `doc-available` keeps answering false, `PolicyAccess.Effective` stays null: `PolicyAccess.cs:40`, `DynamicContext.cs:131`).

### 2.1 The options

| Id | Idea | Where the state lives | Reaches the evaluator by |
|---|---|---|---|
| O0 | Status quo | `ConditionalWeakTable` keyed by context, entry per copy when limited | table lookup at every check |
| O1 | One new field `SecurityState?` on `DynamicContext` | the context instance | field read |
| O1z | **Piggyback on a per-run object already referenced by every copy** (`_transform` holds a `FnTransformHook` per run; give it a base class that carries the state) | the per-run hook object | `_transform is RunCarrier` (type test) plus field |
| O2 | One immutable `HostServices` holder per context lineage that replaces the hook fields and the side tables, with a per-run `RunLimits` inside | one reference field on the context | holder field, then field |
| O3 | Owner idea A: singletons holding the settings | `static` | static read |
| O4 | Owner idea B: interfaces plus implementations per capability, built once per run (null object for unlimited) | the carrier of O1z or O2 | interface call |
| O5 | Carry in `RunState`, `ExecContext`, global context or `StaticContext` | those objects | `ctx.Run` (XSLT code only) |
| O6 | `[ThreadStatic]` / `AsyncLocal` ambient state | thread or execution context | thread-local read |
| O7 | Generic specialisation or separate evaluator entry points (limits OFF compiled without checks) | type parameter | none (compiled out) |
| O8 | Tick amortisation and coarse boundaries | unchanged | n/a |
| O9 | Ref-struct context | stack | parameter |
| O10 | Source generators or expression-tree compilation of the instruction tree | generated code | n/a |

### 2.2 Comparison

"OFF" is the default path, the one the owner's principle protects; "ON" is a run with limits. (M) measured, (E) estimated from section 1.

| | Correctness / security | Hot path OFF | Hot path ON | Memory per copy | Complexity | Public API, SEC4-SEC9 code and tests | Thread safety, nested runs | Testability | Migration |
|---|---|---|---|---|---|---|---|---|---|
| **O0** | Correct, SEC tests pass | flag test per check site; one table lookup per copy from the global context (F11b) (M) | +43 to +47 % aggregate, +104 to +120 % worst (M) | 0 bytes, but an entry and a GC handle per copy | none | n/a | per-run state, nested runs share the budget explicitly | existing tests | none |
| **O1** | Same semantics | flag test; copy reads the field | +1 to +4 % aggregate (M) | **+8 bytes**: 208.2 to 216.2 per copy, +0.7 to +2.2 % allocation of template/function runs (M) | trivial: 1 file, about 10 lines | none (internal) | as O0 | existing tests | 1 task, 1 file |
| **O1z** | Same semantics; the carrier is per run by construction (built in `NewGlobalContext`, one per global context, a nested `fn:transform` builds its own) | flag test; the copy needs no lookup (F11b gone) | **-1.6 % aggregate, -1.9 % carry-only (M, prototype)** | **0 bytes (M: 208.2, allocation identical)** | low to medium: base class `RunCarrier` in `Xslt.XPath.Security`, `FnTransformHook` derives from it, 3 methods of `DynamicContext`; XPath-only hosts keep the table | none public; internal `SetRunSecurity`/`SecurityState` change | per-run, single-threaded like the run; **hazard: a host that replaces `TransformHook` on a context drops the carrier** (the engine never does; XPath-only contexts are not affected) | existing tests plus a test that copies see the state iff `Carry` | 1 to 2 tasks, 3 files (`DynamicContext.cs`, `PolicyAccess.cs`, `FnTransform.S8d.cs`) |
| **O2** | Same semantics, kept by a `ForCopies` pointer (itself when carrying, a stripped sibling otherwise); one place to forget a hook instead of three | flag byte test as today; a copy is one reference | about +1 to +3 % (E) | **-64 bytes (E)**: nine references (six hooks, `TraceHandler`, `DocumentResolver`, `CollectionResolver`) move into the holder, one reference is added | medium: setters become copy-on-write; getters one load more; about 6 files in `Xslt.XPath`, the XQuery users, three construction sites in `Xslt.Transform` | none public (`Serializer`, `XmlParser`, ... keep getter and setter) | holder immutable except the shared caches (as `SecurityState.Documents/Texts` today); nested runs build their own holder | direct unit tests of `With(...)`, clone and copy-on-write; SEC tests need no change (no test line uses `SecurityState`, `SetRunSecurity` or `TickBudget`: checked by grep over `tests/`) | 3 to 4 tasks |
| **O3** | **Unsafe as a settings store**: two runs in one process with different policies (multi-tenant, `fn:transform` with its own options, parallel runs) would see each other's limits; SEC8 states "Nothing is static, so nothing leaks between runs or tenants" (`PolicyAccess.cs:8`). Safe for stateless null objects (`NoBudget.Instance`) | static read | static read | 0 | low | none | **breaks** nested and concurrent runs with different settings | hard (global state between tests) | not for settings |
| **O4** | Same semantics when built from the same settings; fits where a decorator already exists | equal to a null test in a monomorphic micro (M, 1.7), not shown for the engine | equal (M, 1.7) | holder only | medium: every check site and its object | none public | per-run objects, as O1z/O2 | best: each capability object testable alone with a fake | per capability, section 3 |
| **O5** | `RunState`/`ExecContext` already hold the run's objects, but only XSLT instruction code sees them. `StaticContext` is shared by all runs of an executable: **wrong lifetime**, a policy would leak between runs | `ctx.Run.Budget` null test (cheap, M) | same | 0 | none for XSLT code | none | per run | existing | the XSLT half already is O5; the evaluator and function library need the link in the context (O1z/O2) |
| **O6** | `[ThreadStatic]` is **fail-open**: a lazy sequence enumerated after the run left, a host callback on another thread, or an `await` hop sees no policy and runs unlimited; nested runs need save and restore in `try/finally` and an exception path that skips it leaks limits into the next run on the thread. `AsyncLocal` flows with async but costs 10 ns (M) and copies on write | 0.8 ns (M) | 0.9 ns (M) | 0 | medium plus the nesting and async rules | none | **weak**: needs discipline at every entry and exit; the engine already uses `AsyncLocal` for decimal formats (`DecimalFormatScope.cs:13`) and thread-statics for stack guards, none of it security | hard (ambient state between tests) | not for security state |
| **O7** | Best OFF (the checks do not exist); the checked and unchecked variants must stay in step | zero | zero extra | 0 | high: the evaluator is a large static class with recursion through helpers and the function library (`FunctionLibrary` delegates are not generic); the type parameter reaches every `Eval` overload; two JIT instantiations | internal only; function signatures change | per run | doubles the paths to test | most of `Evaluation/`; not worth it after O1z (the remaining cost is about 1 ns per check) |
| **O8** | Counting locally and flushing every N steps loses the exactness of the step counter (tests such as `ExecutionBudgetTests` assert exact fuel) and delays the error; ticking only at calls, path steps and iterations is already what SEC6/SEC9 do | n/a | the tick is about 1 ns (M); amortising saves nothing measurable | 0 | low | changes exact-fuel semantics | n/a | n/a | not needed: the tick is not the cost |
| **O9** | A `ref struct` cannot be captured by closures, lazy sequences or function items; `DynamicContext` is public API and is stored in sequences | n/a | n/a | n/a | rewrite | breaks public API | n/a | n/a | rejected |
| **O10** | Compiling to delegates could bake "no limits" into the tree, but it is a rewrite of the evaluator, outside this problem | zero | zero | n/a | very high | large | n/a | n/a | rejected for this problem |

Notes on single rows:

- **O1 versus O1z versus O2.** O1 is the minimum code but pays 8 bytes on every copy of every run including the default path, the cost SEC4b measured and rejected; it also breaks the "default path byte-identical in allocations" gate. O1z meets that gate (measured identical) and is as fast; its price is a conceptual coupling (the hook object doubles as a per-run carrier) and the hazard of a replaced `TransformHook`. O2 is the clean version of O1z (a dedicated field and holder, merged with the other rarely used fields); it shrinks the default path and brings XPath-only/XQuery hosts and the XQuery loader/`GlobalVariables` side tables onto the fast path, at the price of changing all hook accessors.
- **O1z details.** `RunCarrier` (internal abstract class in `Xslt.XPath.Security`, field `SecurityState? State`; later also `XQueryLoader`) is the base class of `FnTransformHook`. `SetRunSecurity` stores the state in the carrier of its own `_transform`; `SecurityState` returns `rc.State` for contexts whose `_hasSecurity` is true, falling back to the table for host-set policies; `Clone` sets `_hasSecurity` on the copy iff `state.Carry`, and writes nothing else. `Carry` keeps its meaning, so copies of a run without limits do not see the policy (gate item 5 in 3.3 pins it).
- **O2 details.** `HostServices` (internal sealed class, immutable): the six hook slots, `TraceHandler`, `DocumentResolver`, `CollectionResolver`, `XQueryLoader`, `GlobalVariables`, `SecurityState`, `RunLimits` and the pointer `ForCopies`. `DynamicContext` keeps one field `_host` and the flag bytes in existing padding. A setter does `_host = (_host ?? HostServices.Empty).With(serializer: x)`; setters run at set-up, not in hot paths. `RunLimits` (internal sealed, one per run, null when nothing is limited) holds the `ExecutionBudget`, `MaxSequenceLength`, `MaxStringLength` and `RegexMatchTimeout`.
- **O4 as a rule, not a blanket.** Use a null reference on the per-step sites: budget tick (`TemplateRule.cs:45`, `UserFunctions.cs:56`, `TemplateExecution.cs:22, 50`, `XPathEvaluator.cs:138, 447, 594`) and the sequence/string limit sites (`XPathEvaluator.cs:70, 124, 239, 286, 533`, `LimitChecks.cs:13-21`), because it is the established pattern, keeps the default-path code byte-for-byte and was measured as cheap; a null-object interface would be equally cheap in the monomorphic micro but is not shown for the engine. Use interfaces and decorators, assembled once per run, where a seam already exists or the site is per document or per result rather than per step: the output sink (`LimitedFinalSink.cs`, `FinalSinks.Limit` at `XsltTransformation.cs:256, 323`, `ResultDocument.cs:151`: already an assembled decorator, nothing to do), URI access (`AccessScope`, built once per run at `XsltTransformation.cs:153`), the regex factory (`RegexTranslator.Get(pattern, flags, timeout)`, called from about 10 sites with `LimitChecks.RegexTimeout(c)`, which re-reads the policy per call).
- **O5.** The XSLT code already follows it for the budget. The only reason the policy is in the context at all is that the XPath evaluator, the function library and XQuery have only the context.

## 3. Recommendation and migration plan

### 3.1 Recommendation

**Carry the per-run state in an object that every copy already references, in two stages.** Stage 1: O1z (zero bytes, byte-identical default path, measured as fast as the field). Stage 2, if the owner wants it (decision D3/D6): O2, which generalises the same carrier into a dedicated holder, moves the XQuery loader and `GlobalVariables` side tables into it (F11b for XQuery hosts) and shrinks the copy. The owner's idea B is adopted in the form "assemble once per run, null means off on the per-step sites, decorators or interfaces where a seam already exists" (O4 note); reject O3 for settings, O6 (fail-open), O7, O9, O10, treat O8 as unnecessary (the tick is not the cost).

Reasons: (1) two A/B experiments show that a lookup-free carrying removes the whole overhead and the GC load; (2) O1z does it without any byte on the default path, so the standing gate "quick --compare byte-identical" does not need to change for the package that cures F11; (3) it also removes the default-path lookups of F11b; (4) it keeps the explicit per-run lifetime of SEC8 (no statics, no ambient state); (5) public API and the SEC tests are untouched.

Why not O1 (the field) as stage 1: it breaks the allocation gate for no speed gain over O1z; use it only if the owner rejects the coupling of O1z (the measured result of the field is the same).

### 3.2 Packages

Each package ends with the gates in 3.3. Packages touch `DynamicContext.cs` (LIM1 to LIM4) and must run one after another, not in parallel with each other or with another package that edits that file.

| Package | Content | Files | Gate specific to the package |
|---|---|---|---|
| **LIM0** (small) | Make the `budget` profile usable as a gate: fix `ParseOptions` (a flag such as `--no-clock` must not swallow the next argument; `--filter` then works), add a `--policy restricted` option (runs `Restricted` itself, not measured so far), print the allocation of `Restricted` too; add the probe of this analysis (OFF/carry/ON in rotating order, warm-up scenario first, GC pause per run, bytes per context copy). No engine change | `tools/Benchmarks/Program.cs`, `BudgetOverhead.cs` | profile runs with `--filter`; baseline numbers recorded in this document |
| **LIM1** | O1z: `RunCarrier`; `FnTransformHook : RunCarrier`; `SetRunSecurity`, `SecurityState` (table only as fallback for host-set policies), `Clone` (set the flag, no table write for a carrying run); `TickBudget` unchanged. Removes F11 and the lookups of F11b | `src/Xslt.XPath/Evaluation/DynamicContext.cs` (lines 124-160, 225-232), `src/Xslt.XPath/Security/PolicyAccess.cs`, `src/Xslt.Transform/Functions/FnTransform.S8d.cs` (line 17), `XsltTransformation.cs:213-214` | budget profile aggregate ON and carry-only at most 3 percent (min-based, two runs); `quick --compare` default path allocation **byte-identical** and time within noise; a test that copies of a run without limits do not see the policy and of a run with limits do |
| **LIM2** | Move `XQueryLoader` and `GlobalVariables` into the carrier (an XSLT run with the XQuery engine installed no longer writes the table per copy: F11b for XQuery); keep the table for host-set loaders on contexts without a carrier | `DynamicContext.cs` (lines 107-117, 228-229, 254-265), `src/Xslt.Transform/XsltTransformation.cs:215`, `Static/UseWhen.cs:41`, `src/Xslt.XQuery/Modules/QueryModule.cs`, `XQueryLibrary.cs`, `Output/XQueryOutput.cs` | all XQuery tests and the XQuery baseline (30 195) no regression; probe with `XQueryEngine.Install()`: OFF time and allocation equal to the run without the engine |
| **LIM3** | `RunLimits`: flatten what the check sites read (`Budget`, `MaxSequenceLength`, `MaxStringLength`, `RegexMatchTimeout`) into one per-run object on the carrier, so `c.Security?.Limits.X` (3 loads) becomes one; `LimitChecks` and the evaluator read it, each site still once per expression | `Security/LimitChecks.cs`, `XPathEvaluator.cs` (70, 124, 138, 239, 286, 447, 533, 594), the regex call sites (about 10 files in `Xslt.XPath/Functions/`), `XsltTransformation.cs:152` | budget profile at most 3 percent ON with `Permissive` plus limits and with `Restricted`; `Sec5LimitTests`, `Sec9Tests`, `ExecutionBudgetTests` unchanged and green. Optional: skip if LIM1 already meets the gate with margin |
| **LIM4** (optional, owner decision D3/D6) | O2 proper: a dedicated `HostServices` holder in a dedicated field; host-set `DynamicContext.Security` (XPath-only, XQuery) and the hook fields move into it; the table disappears completely; copy shrinks by about 64 bytes | `DynamicContext.cs`, `Hooks.cs`, new `Evaluation/HostServices.cs`, construction sites of hooks | `quick --compare`: allocation **not higher** in every scenario (expected lower, then the baseline may be re-based by the owner); copy-on-write unit tests (a hook set on a copy does not change the original) |
| **LIM5** | Close the loop: put the `budget` profile (all modes) into the documented gates ([security.md](security.md) "Overhead of the budget", [benchmarking.md](benchmarking.md)); un-skip `ResourceLimitTests.F11_*`; mark SEC11-F11 fixed | docs, one test file under `tests/Xslt.Transform.Tests/Security/` | `F11_*` passes (timing test, quiet machine only) |

Order: LIM0, LIM1, LIM2, LIM3, LIM4, LIM5. LIM1 alone cures F11 and F11b for the default XSLT path; LIM2 to LIM4 can be stopped at any point without losing it.

### 3.3 Gates (every package)

1. `quick --compare` against `tools/Benchmarks/baseline-quick.json`: default path time within the 5 percent threshold and allocation byte-identical (LIM0 to LIM3), not higher (LIM4). Rebaseline only by the owner.
2. `budget` profile, two runs on a quiet machine, minimum-based: aggregate ON at most 3 percent, carry-only at most 3 percent, per scenario at most 10 percent; OFF time not worse than before the package. The first scenario of the profile is unstable on a loaded machine (1.4 (a)); LIM0 adds a warm-up scenario.
3. Full SEC test set green: `tests/Xslt.Transform.Tests/Security/*` (Sec2, Sec4, Sec5, Sec7, Sec9, `ExecutionBudgetTests`, `DepthLimitTests`, `SecurityTests`), `tests/Xslt.XPath.Tests/Sec5LimitTests.cs`, `Sec8AccessTests.cs`, `SecurityPolicyTests.cs`, `tests/Xslt.XQuery.Tests/XQuerySecurityTests.cs`, plus the hostile-input suite and the fuzz harness seed 1 (`FuzzHarness_Seed1_IsClean`).
4. XQuery and XSLT conformance baselines unchanged (30 329 XQuery; the XSLT and QT3 gates).
5. A regression test for the property that must stay (write it first, in LIM1): an XSLT run without limits shows no policy in copies (`doc-available` of a denied URI is still `false`), a run with limits shows it in copies (`XsltRun` true), a host-set `DynamicContext.Security` is carried by every copy, a nested `fn:transform` with stricter limits is bound by its own limits and shares the caller's budget.

### 3.4 What the owner must decide

- **D1. Allocation gate.** With O1z/LIM1 the gate "default path byte-identical in allocations" can stay. Only LIM4 (O2) would make the default path allocate less (estimated -64 bytes per copy of 208), which needs "not higher" as the gate and a re-based baseline.
- **D2. Do `Restricted` and other presets get a default step budget?** `Restricted` sets no `MaxSteps` or `WallClockTimeout` (security.md observation); once carrying is free there is no performance reason left not to, but it is a behaviour change (`XSEC0003` for long legitimate transforms).
- **D3. XPath-only and XQuery hosts.** A host-set `DynamicContext.Security` makes every copy carry the policy and write a table entry (`Carry` true); stage 1 does not change that (presumably the same cost, not measured). Decide whether such hosts matter enough for LIM4, and whether XPath-only/XQuery should get an evaluator budget too (security.md: "XPath-only and XQuery cases have no step budget").
- **D4. Scope of interfaces.** Whether to go beyond the rule in the O4 note and introduce `IBudget`/`IUriAccess`/`IRegexFactory` interfaces for the cold seams as a refactor (more testable, more code, no speed gain); this document recommends not doing it as part of F11.
- **D5. Coupling.** O1z lets the transform hook double as the per-run carrier. If the owner dislikes that, LIM1 can use O1 (field, +8 bytes, gate D1 changes) or go straight to LIM4.
- **D6. Whether to do LIM4 at all** (the clean holder), after LIM1 to LIM3 have met the 3 percent target.

## 4. Risks

| Risk | Detail | Mitigation |
|---|---|---|
| Behavioural drift of "carry only for limits" | The XSLT run without limits must not expose the policy to copies (`doc()`, `doc-available`, `unparsed-text` paths). Carrying the state in the shared carrier makes it reachable from copies | the `_hasSecurity` flag on the copy keeps `Carry` exactly as today; gate 3.3 item 5 is written before LIM1 and pins it |
| Replaced `TransformHook` | Setting `DynamicContext.TransformHook` on a context of a run replaces the carrier and drops the state | the engine never does it; a host cannot reach the run's contexts; LIM1 adds an assertion test; LIM4 removes the coupling |
| Shared mutable caches | `SecurityState.Documents/Texts` are shared by all copies on purpose (SEC8); a carrier shared across runs would share them across runs | one carrier per global context, built in `NewGlobalContext` (`XsltTransformation.cs:213`), as today one state per run; nested runs build their own |
| Nested runs | `fn:transform` and `xsl:evaluate` share the budget but not the policy | the nested run builds its own carrier and gets `SharedBudget` as today (`XsltTransformation.cs:152`); the test in gate item 5 |
| Packages | A second global context per used package (`PackageRuntimes`) gets its own carrier | `NewGlobalContext` is called for each; gate: a stylesheet with packages under limits (the existing package tests with a policy) |
| Gate noise | The 3 percent target is below the noise of a shared machine (+-10 percent per scenario here) | minimum-based aggregate over two runs on a quiet machine; the counts of 1.2 are deterministic and can be asserted in a unit test through a test-only counter (no table write per copy); GC pause is a second, less noisy indicator |
| First-scenario instability | for-each-items is off by +-30 percent as the first scenario in both A/B builds (1.4 (a)), unexplained | warm-up scenario in LIM0; if it persists on a quiet machine, investigate the harness before blaming the engine |
| Timing test `F11_*` is flaky by nature | It was skipped for that reason; since LIM5 it runs (minimum of 9 runs, 10 percent margin) | passed alone three times and inside the full suite; if it fails, re-run it alone on a quiet machine first; the deterministic gates are the allocation tests and `quick --gate` |
| `Restricted` and XPath-only hosts untested | Not measured here (1.6) | LIM0 adds the `Restricted` mode; D3 |
| JIT effects | The benchmark runs with `TieredCompilation=false` and `TieredPGO=false` (`Benchmarks.csproj`); default hosts tier up and PGO may inline the type test and null tests differently | the ratio OFF versus ON is what the gate uses; re-check once with default tiering before LIM5 |
| Type test cost | `_transform is RunCarrier` is a class test on an abstract base (one load and a compare against the method table, plus a parent walk for a derived class) on every check of a run with a state; in the prototype it was within noise | LIM3 can cache the `RunLimits` reference in a per-run object read once per expression; measured in the LIM1 gate |
| Scratch evidence is not reproducible from the repository | The A/B builds and the counter build exist only in a scratch folder | the recipes are in 1.2 and 1.4 (about 15 lines changed in `DynamicContext.cs`, 2 in `FnTransform.S8d.cs`, 2 in `PolicyAccess.cs`); LIM1 reproduces the A/B with the real code and LIM0 commits the probe |

## Appendix: scratch experiments (not committed)

Located in the session scratchpad, outside the repository: `exp` (copy of `src` and `tools/Benchmarks`, plus a `probe` command), `expcount` (counters in `DynamicContext`, command `count`), `expfield` (variant 1.4 (a)), `expz` (variant 1.4 (b)), `micro` (the micro benchmarks of 1.3 and 1.7). The repository itself changed only by this document and its link in [README.md](README.md).
