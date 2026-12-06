# Working procedure

How changes are checked and merged in this repository. Details of each gate are in [testing.md](testing.md) and [benchmarking.md](benchmarking.md); the plan is [roadmap.md](roadmap.md). The flake list in section 2 is the only part that expires.

## 1. Gate order

Run in this order and stop at the first failure. A change runs the scoped subset it touches before it is proposed; the full gate runs once on a quiet machine before a merge. Main is green after every merge.

| # | Gate | Command | Passes when |
| --- | --- | --- | --- |
| 1 | Build | `dotnet build Xslt.slnx -c Release -warnaserror` | 0 warnings, 0 errors |
| 2 | Unit tests | `dotnet test Xslt.slnx -c Release` | green (skips only where documented) |
| 3 | API snapshot and consumer tests | `dotnet test tests/Xslt.ApiSurface.Tests -c Release` and `dotnet test tests/Xslt.Consumer.Tests -c Release` | the public surface equals `api-baseline/<assembly>.txt`; every documented C# sample compiles and runs without friend access. A change of the public surface commits the baseline diff with the change (`XSLT_API_UPDATE=1`); a changed documented C# block commits its fingerprint (`XSLT_SAMPLES_UPDATE=1`, see testing.md) |
| 4 | Runner baselines | see the table below | no baseline pass regresses (rules below) |
| 5 | Quick benchmark, both policies | `dotnet run -c Release --project tools/Benchmarks -- quick --compare` and the same with `--policy restricted`; for a change of the policy, limits, context or security state also `quick --gate` and `budget --policy restricted` ([benchmarking.md](benchmarking.md), "Policy gate") | 0 regressions; an intended increase on the default path is named and justified; `quick --gate` within 0.5 percent allocation; `budget` policy gate within 3 percent aggregate and 10 percent per scenario (quiet machine, minimum-based) |
| 6 | API reference is current | `dotnet run --project tools/ApiDocs -- --check` | exit 0: the committed `docs/api` equals what the tool generates from the XML comments of the built assemblies. After a change of a public member or of its comment, run `dotnet run --project tools/ApiDocs` and commit the changed pages with the change ([testing.md](testing.md), "API reference") |

Runner baselines (build the runner in Release first; the suites `qt3tests`, `xslt30-test` and the XSD suite are checked out next to the repository):

```text
Qt3Runner  --xpath 20  --check-baseline                       baseline.json
Qt3Runner  --xpath 31  --check-baseline                       baseline-31.json
Qt3Runner  --xquery 31 --check-baseline                       baseline-xq31.json
XsltRunner --xslt 20 --exclude-set "misc/unicode-90" --check-baseline   baseline.json            (XSLT 2.0)
XsltRunner --xslt 30 --exclude-set "misc/unicode-90" --check-baseline   baseline-30.json
XsltRunner / Qt3Runner with --schema ... --check-baseline     baseline-schema-*.json   (only when schema, validation or typed values are touched)
XsdTestRunner --check-baseline tools/XsdTestRunner/baseline-xsd10.json   (only when the validator is touched; one entry per test id)
```

Both XSLT gates exclude `misc/unicode-90` (`--exclude-set "misc/unicode-90"`). A plain run of that set stalls on the heavy generated documents (about 4400 s of CPU time) and never reaches a verdict; the exclusion is the one every committed XSLT baseline is written with (see [testing.md](testing.md)).

A full `Qt3Runner --xquery 31 --schema` run can time `app-Demos/raytracer` out at the default 30 s when it runs inside the whole suite (it passes alone); take that baseline with `--timeout-ms 120000`.

### Baseline-gate rules (shared code `tools/Shared/BaselineGate.cs`)

- A baseline pass must pass again. A failure, crash, timeout, skip or missing result fails the check.
- A skip or not-run is tolerated only if its id is on the reviewed allow-list `tools/<runner>/allowed-skips.txt` (`<id> <reason>` per line).
- `--update-baseline` refuses while regressions exist, unless `--accept-regressions <idfile>` names every one of them. Updating and checking never happen in one run (the check runs first; a failed check refuses the update).
- Every written baseline records the suite commit; a changed suite fails with `SUITE CHANGED` unless `--allow-suite-change`.

### Refreshing baselines

Only the maintainer who merges refreshes baselines, after a merge, on a quiet machine, in a run of its own, with the regressions (if any) accepted by id and explained in the commit message. A change proposal never commits a changed baseline file (runner baselines, `baseline-quick*.json`, `allowed-skips.txt`); it states the expected change in its description. The exception is the API snapshot (`api-baseline/`) and the documented-sample fingerprints, which the change that alters the surface commits with that change. One baseline change per commit, so each is attributable to one change.

## 2. Flake list

Tests and scenarios known to fail or vary under load without a code change. An entry is not a licence to ignore a failure: re-run it alone on a quiet machine, and if it still fails it is a regression. Every entry has an owner and an expiry date; at expiry the owner fixes the cause, extends the entry with a written reason, or the test becomes a normal gate failure.

| Entry | Gate | Symptom | Owner | Expiry |
| --- | --- | --- | --- | --- |
| `number-250*` (XSLT tests of the `xsl:number` family) | XsltRunner | timeout under load | maintainers | 2026-11-30 |
| `si-iterate`, `sf-avg`, `si-choose-012` | XsltRunner | load-dependent failure | maintainers | 2026-11-30 |
| `regex-syntax` | XsltRunner / Qt3Runner | load-dependent failure | maintainers | 2026-11-30 |
| `app-Demos` `currencysvg`, `raytracer` | XsltRunner | timeout under load | maintainers | 2026-11-30 |
| `StreamingMemoryTests` | `dotnet test` | live-heap measurement (`GC.GetTotalMemory`) counts other test classes running at once; the class is in the serial `Timing` collection | maintainers | 2026-11-30 |
| `ResourceLimitTests.SettingALimit_DoesNotSlowTheRun_MoreThanTenPercent` | `dotnet test` | timing ratio of two minima; it asserts allocation (within 10 percent, deterministic) and a loose time bound (minimum of 25 alternating runs each, 35 percent margin) | maintainers | 2026-11-30 |
| `AmplificationLimitTests.QuadraticGeneralComparison_*` (time-boxed) | `dotnet test` | wall-clock bound missed under load | maintainers | 2026-11-30 |
| `MemoryBombTests` `Loops_InAnXsltRun_EndInXsec0003` and `StepsOfAnExistingStylesheet_StayWithinAGenerousBudget` | `dotnet test` | wall-clock bound missed under load | maintainers | 2026-11-30 |
| `OutputCounterAndParserLimitTests` (for example `RetryingAHostileDocument_InsideTry_EndsInXSEC0003`) | `dotnet test` | wall-clock bound missed under load | maintainers | 2026-11-30 |
| `SortingTests.SortsAHundredThousandItemsQuickly` | `dotnet test` | 24 s against a 20 s bound in a full parallel run | maintainers | 2026-11-30 |
| `HostServicesTests.Setter_ChangesOnlyItsOwnContextAndLaterCopies` | `dotnet test` | failed in a parallel full run, passes alone; no timing in the test, cause not found | maintainers | 2026-11-30 |
| `ExtensionFixtureTests.Security_CallTimeoutIsPerCallNotPerRun` | `dotnet test` | a single 40 ms call exceeded the 300 ms call timeout in one full run (thread starvation); passes alone | maintainers | 2026-11-30 |
| `LargeStackWorkersTests.SequentialRuns_ReuseWorkerThreads` | `dotnet test` | failed in one full run, passes alone | maintainers | 2026-11-30 |
| `PathAndNetworkPolicyTests.ResponseSizeAndTimeoutComeFromThePolicy` | `dotnet test` | time-boxed against the local hostile server; failed (9 s) in one parallel full run, passes alone | maintainers | 2026-11-30 |
| `KeyTests.LookupsOnALargeDocumentAreIndexed`, `GroupingTests.GroupingAHundredThousandItemsIsLinear` | `dotnet test` | time-boxed scaling tests; failed (27 s and 36 s) in one parallel full run on a loaded machine, pass alone | maintainers | 2026-11-30 |
| `NetworkHostileTests` (time-boxed tests against the local hostile server, for example `TrickledBody_IsCutByTheTimeout`, `HangingServer_IsCutByTheTimeout`) | `dotnet test` | wall-clock bound missed in parallel full runs (thread and socket starvation); pass alone | maintainers | 2026-11-30 |

Cause of most `dotnet test` entries: xUnit runs the test classes of one assembly in parallel, so a time-boxed or whole-process-measuring test competes with every core's worth of other tests. A collection declared with `DisableParallelization` runs alone after the parallel ones; `[Collection("Timing")]` (declared once per test assembly) is that collection and is used by `StreamingMemoryTests` and, in Xslt.Transform.Tests, `SortingTests`, `OutputCounterAndParserLimitTests`, `AmplificationLimitTests` and `MemoryBombTests`. A new time-boxed test goes into it. `ExtensionFixtureTests` and `HostServicesTests` are not in it (the first is a large class; moving it serializes about a hundred tests).

Benchmark timings are never a flake excuse for allocation: allocations are deterministic, only time varies (the first scenario of a process is unstable by up to 30 percent; the profiles run a warm-up).

## 3. Sensitive files and the static rule

These files are where merges hurt and where state gets added around shared types instead of in them. Changes to them are made one at a time.

- `src/Xslt.XPath/Evaluation/DynamicContext.cs`
- `src/Xslt.XPath/Evaluation/XPathEvaluator.cs`
- `src/Xslt.Transform/XsltTransformation.cs` (and its partial files)
- the security files: `src/Xslt.XPath/Security/*`, `src/Xslt.Transform/Security/*`, the path and URI guards and the execution budget

Rule: **no new static side table and no new thread-static without a design note** saying why a field on the owning type (or on the per-run object) is impossible. The statics that exist are described in [benchmarking.md](benchmarking.md#kept-statics-default-output-base-and-write-root). The planned context refactor (see [roadmap.md](roadmap.md)) moves the remaining side tables onto the run context.

## 4. Review

- Every merge gets a review by a reviewer with fresh context: the diff, the public API diff and the gate summary, not the author's own design conclusions.
- An **independent adversarial review** is required for anything that touches files, URIs, limits, dynamic code or the security policy. The reviewer's brief is "break it"; the reviewer writes reproductions, not opinions. Findings are recorded as label, severity, reproduction, fix and regression test.
- A sweep driven by failing test names cites the specification clause for every behaviour change; "make this test pass" is not a reason.
- The author, the test writer and the reviewer of a security or API change are different people.

## 5. Decision records

A decision on an API shape or a security default is recorded in the design document it belongs to ([api-design.md](api-design.md), [security.md](security.md)) as: the question, the options, the evidence, the decision, **the strongest counter-argument**, and what would change it. For API and security defaults at least one independent objection exists before the record is written. A recorded decision that proves wrong is corrected in place.

## 6. Cost rule and the metric

The default path stays small, fast and safe ([architecture.md](architecture.md#goal-and-cost-principle)). Allocation is gated as "not higher" on the default path; time (minimum of N runs on a quiet machine) is gated with the `perf` command ([benchmarking.md](benchmarking.md#time-gate-perf)). An opt-in feature that is on has a stated budget that is gated, not only reported. A marginal feature is opt-in and must show zero cost with it off (`optin-off-plain` against `optin-off-explicit`).

## 7. Linux

`.github/workflows/ci.yml` builds, tests and packs on `windows-latest` and `ubuntu-latest`; a second job runs the conformance gates (QT3 XPath 3.1, XQuery 3.1 and 2.0, XSLT 3.0 and 2.0) with the suites cloned at the commits recorded in the baselines. The Windows conformance leg gates (the baselines were written there); the Linux leg runs the same commands with `continue-on-error` until a Linux run has been seen green. The suites are found by `SuiteLocation` (environment variable, then a sibling folder), so the workflow clones them next to the repository.

The code was developed on Windows. Platform-dependent tests are guarded by `LinuxFact`, `WindowsFact` and `SymlinkFact` (skip with a reason when the platform or the privilege is missing); the hostile-path tests are in `tests/Xslt.Transform.Tests/Security/Hostile/PlatformHostilePathTests.cs`.

Known limitations of the Linux support (not verified by a run; the assertions of the Linux-only tests are predictions from reading the code, so a failure may mean a wrong expectation rather than a hole):

- The whole `dotnet test` run on Linux; the timing-bounded tests have only been seen on a many-core Windows machine.
- `file://host/share/...` and `file:////host/...` URIs (`Uri.LocalPath` forms and what `PathGuard` makes of them; the UNC rule applies on Windows only), `/proc/self/...` and device files (`ProcAndDev_AreDenied_ForEveryReader`, expecting `XSEC0001`), symlinks as seen by `PathGuard.ResolveLinks`, and case-only differences of file names.
- `AccessScope.Open` refuses a non-regular file (`FileKinds.Classify`; on Linux a `statx` P/Invoke). Never run on Linux: the `statx` struct offset (`stx_mode` at byte 28), the `libc` lookup and `Fifo_BelowTheRoot_DoesNotBlockTheRun`. The two mode bytes are combined little-endian, which would be wrong on a big-endian Linux; `BitConverter.ToUInt16(buffer, 28)` is right on both. macOS and other Unix systems have no type probe, so a FIFO below a root still blocks there.
- The W3C suites on a case-sensitive file system: a catalog entry whose case differs from the file name works on Windows only.
- Line endings: the baselines record the suite commit, not the bytes; local clones may be CRLF, Linux checkouts are LF; the readers normalise `\r\n`; no `.gitattributes` exists.
- Conformance per-test timeouts on 2 to 4 vCPU hosted runners: the Windows conformance gate may need `--timeout-ms` or `--parallel` set for the runner size.
- `PathAndNetworkPolicyTests.TraversalAliasesAreDenied` and the `file://server/share` and `file:////server/share` expectations of `PathAndNetworkPolicyTests` and `FileSystemHostileTests` on Linux.
- `Process` use by the tests (`dotnet` for the hostile child process; the junction helper is Windows-only and falls back to symlinks).

`PathRedactor` redacts a bare POSIX absolute path after a marker word (`file`, `path`, `cannot open`, ...) and the paths an exception names; root replacement uses the platform's path comparison (case-sensitive off Windows). See [security.md](security.md) (`RedactPaths`). The string tests run on every platform.
