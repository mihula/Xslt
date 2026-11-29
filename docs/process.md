# Working procedure

How changes are made, checked and merged in this repository. It exists so that a new contributor, human or agent, can reproduce the process from the repository alone ([solution-review.md](solution-review.md) 4.3 item 8 and 4.4). Details of each gate are in [testing.md](testing.md) and [benchmarking.md](benchmarking.md); the plan is [roadmap.md](roadmap.md). Status of this document: first version, written from the reviews and the current practice; the flake list below is the only part that expires.

## 1. Gate order

Run in this order; stop at the first failure. Every package runs the scoped subset it touches before reporting; the orchestrator runs the full gate once on a quiet machine before a merge. Main must be green after every merge.

| # | Gate | Command | Passes when |
| --- | --- | --- | --- |
| 1 | Build | `dotnet build Xslt.slnx -c Release -warnaserror` | 0 warnings, 0 errors |
| 2 | Unit tests | `dotnet test Xslt.slnx -c Release` | green (skips only where documented) |
| 3 | API snapshot and consumer tests | `dotnet test tests/Xslt.ApiSurface.Tests -c Release` and `dotnet test tests/Xslt.Consumer.Tests -c Release` | the public surface equals `api-baseline/<assembly>.txt`; every documented C# sample compiles and runs without friend access. A change of the public surface commits the baseline diff with the change (`XSLT_API_UPDATE=1`); a changed documented C# block commits its fingerprint (`XSLT_SAMPLES_UPDATE=1`, see testing.md) |
| 4 | Runner baselines | see the table below | no baseline pass regresses (GH1 rules) |
| 5 | Quick benchmark, both policies | `dotnet run -c Release --project tools/Benchmarks -- quick --compare` and the same with `--policy restricted`; for a change of the policy, limits, context or security state also `quick --gate` and `budget --policy restricted` ([benchmarking.md](benchmarking.md), "Policy gate") | 0 regressions; an intended increase on the default path is named and justified in the report; `quick --gate` within 0.5 percent allocation; `budget` policy gate within 3 percent aggregate and 10 percent per scenario (quiet machine, minimum-based) |

Runner baselines (build the runner in Release first; the suites `qt3tests`, `xslt30-test` and the XSD suite are checked out next to the repository):

```text
Qt3Runner  --xpath 20  --check-baseline                       baseline.json
Qt3Runner  --xpath 31  --check-baseline                       baseline-31.json
Qt3Runner  --xquery 31 --check-baseline                       baseline-xq31.json
XsltRunner --xslt 20 --exclude-set "misc/unicode-90" --check-baseline   baseline.json            (XSLT 2.0)
XsltRunner --xslt 30 --exclude-set "misc/unicode-90" --check-baseline   baseline-30.json
XsltRunner / Qt3Runner with --schema ... --check-baseline     baseline-schema-*.json   (only when schema, validation or typed values are touched)
XsdTestRunner --check-baseline tools/XsdTestRunner/baseline-xsd10.json   (only when the validator is touched; per-test format since BL1, formerly a count per test set)
```

Both XSLT gates must exclude `misc/unicode-90` (`--exclude-set "misc/unicode-90"`). A plain run of that set stalls on the heavy generated documents (about 4400 s of CPU time) and never reaches a verdict; the exclusion is the one every committed XSLT baseline was written with (see [testing.md](testing.md)).

Baseline commits (BL2, 2026-11-16, main `28b64a1`): `baseline-quick.json` and `baseline-quick-restricted.json` retaken after SEC10a/SEC10b, LIM4a-c and LIM5 (about -4.6 and -3.8 percent allocation); conformance baselines checked, unchanged, see [benchmarking.md](benchmarking.md).

Baseline commits (BL1, 2026-11-16, main `96b60a8`): all nine QT3 and XSLT conformance baselines were refreshed with unchanged content plus `SuiteCommit` (qt3tests `201a6e4`, xslt30-test `fddf1cf`); `tools/XsdTestRunner/baseline-xsd10.json` was migrated from the count-per-set format (sum 24,767 agreeing tests of 24,782) to the per-test format (24,767 ids, xsdtests `7bc3365`); the quick benchmark baselines `baseline-quick.json` (permissive, 54 scenarios) and `baseline-quick-restricted.json` (52 scenarios) were taken at `5ccbccc`, see [benchmarking.md](benchmarking.md). The quick benchmark baselines are valid again: `quick --compare` and `quick --policy restricted --compare` are the check. The git log entries `BL1: ...` name each file with old and new totals.

A full `Qt3Runner --xquery 31 --schema` run can time `app-Demos/raytracer` out at the default 30 s when it runs inside the whole suite (it passes alone); refresh that baseline with `--timeout-ms 120000`.

### GH1 rules (shared code `tools/Shared/BaselineGate.cs`)

- A baseline pass must pass again. A failure, crash, timeout, skip or missing result fails the check.
- A skip or not-run is tolerated only if its id is on the reviewed allow-list `tools/<runner>/allowed-skips.txt` (`<id> <reason>` per line).
- `--update-baseline` refuses while regressions exist, unless `--accept-regressions <idfile>` names every one of them. Updating and checking never happen in one run (the check runs first; a failed check refuses the update).
- Every written baseline records the suite commit; a changed suite fails with `SUITE CHANGED` unless `--allow-suite-change`.

### Who may refresh baselines

Only the orchestrator, after a merge, on a quiet machine, in a run of its own, with the regressions (if any) accepted by id and explained in the commit message. A package never commits a changed baseline file (runner baselines, `baseline-quick*.json`, `api-baseline/`, `allowed-skips.txt`); it states the expected change in its report. The exception is the API snapshot and the documented-sample fingerprints, which the package that changes the surface commits with its change. One baseline change per commit, so each is attributable to one package.

## 2. Flake list

Tests and scenarios known to fail or vary under load without a code change. An entry is not a licence to ignore a failure: re-run it alone on a quiet machine, and if it still fails it is a regression. Every entry has an owner and an expiry date; at expiry the owner either fixes the cause, extends the entry with a written reason, or the test becomes a normal gate failure. All entries below were entered on 2026-11-16 and expire on 2026-11-30 (two weeks); the owner of the list for now is the orchestrator, who reassigns entries when the cause is known.

| Entry | Gate | Symptom | Owner | Expiry |
| --- | --- | --- | --- | --- |
| `number-250*` (XSLT tests of the `xsl:number` family) | XsltRunner | timeout under load | orchestrator | 2026-11-30 |
| `si-iterate` | XsltRunner | load-dependent failure | orchestrator | 2026-11-30 |
| `sf-avg` | XsltRunner | load-dependent failure | orchestrator | 2026-11-30 |
| `regex-syntax` | XsltRunner / Qt3Runner | load-dependent failure | orchestrator | 2026-11-30 |
| `si-choose-012` | XsltRunner | load-dependent failure | orchestrator | 2026-11-30 |
| `app-Demos` `currencysvg`, `raytracer` | XsltRunner | timeout under load | orchestrator | 2026-11-30 |
| `StreamingMemoryTests` | `dotnet test` | live-heap measurement (`GC.GetTotalMemory`) counts other test classes running at once; fixed by the `Timing` collection (no parallelization) since the BL2 repeat, kept here until it has stayed green for two weeks | orchestrator | 2026-11-30 |
| `ResourceLimitTests.F11_SettingALimit_DoesNotSlowTheRun_MoreThanTenPercent` | `dotnet test` | timing ratio of two minima (14 percent in one full run, off 124 ms against on 141 ms); also fails when the class runs alone in its serial collection, so it is noise of the test, not parallel load. Made robust (2026-11-17): the test now asserts allocation (within 10 percent, deterministic) and a loose time bound (minimum of 25 alternating runs each, 35 percent margin); six full `Xslt.Transform.Tests` runs afterwards: five green, one with one failing test that was not captured (not shown to be F11), see the commit | orchestrator | 2026-11-30 |
| `SecurityReview2Tests.SECREV2_1_*` (time-boxed, Transform.Tests) | `dotnet test` | wall-clock bound missed under load | orchestrator | 2026-11-30 |
| `MemoryBombTests` `R1` tests | `dotnet test` | wall-clock bound missed under load | orchestrator | 2026-11-30 |
| `RedTeamStep4Tests` (for example `S3_RetryingAHostileDocument_InsideTry_EndsInXSEC0003`, "one failed load took 3,38s") | `dotnet test` | wall-clock bound missed under load | orchestrator | 2026-11-30 |
| `SortingTests.SortsAHundredThousandItemsQuickly` | `dotnet test` | took 24 s against a 20 s bound in a full parallel run | orchestrator | 2026-11-30 |
| `HostServicesTests.Setter_ChangesOnlyItsOwnContextAndLaterCopies` | `dotnet test` | failed in a parallel full run, passes alone; no timing in the test, the cause is not found (not reproduced in this repeat) | orchestrator | 2026-11-30 |
| `ExtensionFixtureTests.Security_CallTimeoutIsPerCallNotPerRun` | `dotnet test` | a single 40 ms call exceeded the 300 ms call timeout in one full run (thread starvation); passes alone | orchestrator | 2026-11-30 |
| `LargeStackWorkersTests.SequentialRuns_ReuseWorkerThreads` | `dotnet test` | failed in one full run (2026-11-17, ergonomics merge), 6 of 6 green alone | orchestrator | 2026-11-30 |
| `NetworkHostileTests` (three time-boxed tests against the local hostile server, for example `TrickledBody_IsCutByTheTimeout`, `HangingServer_IsCutByTheTimeout`) | `dotnet test` | wall-clock bound missed in parallel full runs (thread and socket starvation); the exact three names were not recorded, capture them at the next failure; pass alone | orchestrator | 2026-11-30 |

The entries added in the BL2 repeat (2026-11-17) have owner and expiry set to the orchestrator and 2026-11-30 (owner decision: take the recommendation). Load test (BL2 repeat): four full `dotnet test Xslt.slnx -c Release` runs on an idle machine each failed one to two of these tests (StreamingMemoryTests; SortsAHundredThousandItemsQuickly and Security_CallTimeoutIsPerCallNotPerRun; RedTeamStep4Tests; F11), a different one each time; each passes alone. xUnit runs the test classes of one assembly in parallel, so a time-boxed or whole-process-measuring test competes with 24 cores of other tests. A collection declared with `DisableParallelization` runs alone after the parallel ones. Done: `[Collection("Timing")]` (declared once per test assembly) on `StreamingMemoryTests` (Xslt.XPath.Tests: green in 3 of 3 following full runs) and, in Xslt.Transform.Tests, on `SortingTests`, `RedTeamStep4Tests`, `SecurityReview2Tests` and `MemoryBombTests` (after that, two full runs: one green, one with only F11 failing). `ResourceLimitTests` was already in a serial collection (`Serial recursion`, formerly named after a sprint) and F11 still failed there, so F11 needs a more robust measurement (more runs, a larger margin, or only the allocation gate) rather than a collection. Not moved: `ExtensionFixtureTests` (a large class; moving it serializes about a hundred tests; one test, `Security_CallTimeoutIsPerCallNotPerRun`, could be split out) and `HostServicesTests` (cause unknown).

Benchmark timings are never a flake excuse for allocation: allocations are deterministic, only time varies (the first scenario of a process is unstable by up to 30 percent; the profile runs a warm-up).

## 3. Single-writer hot files

These files are where merges hurt and where state gets added around shared types instead of in them. Only one package at a time may edit them; the others queue (the orchestrator says who holds the file in the briefs).

- `src/Xslt.XPath/Evaluation/DynamicContext.cs`
- `src/Xslt.XPath/Evaluation/XPathEvaluator.cs`
- `src/Xslt.Transform/XsltTransformation.cs` (and its partial files)
- the security files: `src/Xslt.XPath/Security/*`, `src/Xslt.Transform/Security/*`, the path and URI guards and the execution budget

Rule: **no new static side table and no new thread-static without a design note** saying why a field on the owning type (or on the per-run object) is impossible. Side tables keyed by a shared object and reserved variables were the way parallel packages avoided editing these files; the context refactor (roadmap item 3) removes the existing ones and this rule stops new ones.

Design notes for statics that exist: [perf3-statics-design-note.md](perf3-statics-design-note.md) (the kept default base output URI and write root).

## 4. Review

- Every merge gets a review by a reviewer with fresh context: the diff, the public API diff and the gate summary, not the package's own design conclusions.
- **Independent adversarial review** is required for anything that touches files, URIs, limits, dynamic code or the security policy. The reviewer's brief is "break it"; the reviewer does not get the capability matrix or the author's test list, and writes reproductions, not opinions. Findings are recorded like [security-redteam.md](security-redteam.md): label, severity, reproduction, fix, regression test.
- Periodically an outsider pass over the whole solution, like [solution-review.md](solution-review.md).
- A sweep package (driven by failing test names) cites the specification clause for every behaviour change; "make this test pass" is not a reason.

## 5. Model allocation

- Security packages and API-shaping packages (anything that changes public shape, defaults, limits or the policy) go to the strongest model, with an independent reviewer who is not the author and does not share the author's brief.
- Cheaper models do mechanical work: sweeps with a specification citation per behaviour change, renames, documentation alignment, reading and exploration, bulk tool operations.
- Mid-size models write ordinary engine code under a written design with a gate.
- The author, the test writer and the reviewer of a security or API change are not the same session.

## 6. Decision records

Every owner decision on an API shape or a security default is recorded in the design document it belongs to (for example [api-review.md](api-review.md) section 6, [security-decision-brief.md](security-decision-brief.md) section 8) as: the question, the options, the evidence, the decision, **the strongest counter-argument**, and what would change it. For API and security defaults at least one independent objection exists before the record is written. "Do the best" produces a recommendation together with its strongest counter-argument, not an applied default. A recorded decision that proves wrong (as Q3 did) is corrected in place with a pointer to the finding.

## 7. Cost rule and the metric

The default path stays small, fast and safe ([architecture.md](architecture.md#goal-and-cost-principle)). Allocation is gated as "not higher" on the default path; time (minimum of N runs on a quiet machine) is gated too once the performance gate of roadmap item 6 exists. An opt-in feature that is on has a stated budget that is gated, not only reported. A marginal feature is opt-in and must show zero cost with it off (`optin-off-plain` against `optin-off-explicit`).

## 8. Linux

`.github/workflows/ci.yml` builds, tests and packs on `windows-latest` and `ubuntu-latest`; a second job runs the conformance gates (QT3 XPath 3.1, XQuery 3.1 and 2.0, XSLT 3.0 and 2.0) with the suites cloned at the commits recorded in the baselines. The Windows conformance leg gates (the baselines were written there); the Linux leg runs the same commands with `continue-on-error` until a Linux run has been seen green. The suites are found by `SuiteLocation` (environment variable, then a sibling folder), so the workflow clones them next to the repository.

Code and tests were reviewed statically for Windows assumptions (the repository was written on Windows and no Linux run of anything had happened). Changed: the suite default paths (`C:\Projects\_github\...`) became a sibling search, the directory enumerations that fed an ordered result are sorted (`SecurityFuzz` corpus, the `sf-*` listing), and `FileSystemHostileTests.ClearEscapes_AreXSEC0001` no longer expects a backslash escape (`%5c`) to be a separator on Linux. Not verified (nothing could run on Linux here, no WSL or Docker):

- the whole `dotnet test` run on Linux (timing-bounded tests have only been seen on a 24-core Windows machine);
- `file://host/share/...` and `file:////host/...` URIs on Linux (`Uri.LocalPath` forms and what `PathGuard` makes of them; the Windows UNC rule is `OperatingSystem.IsWindows()` only), `/proc/self/...` and device files, symlinks as seen by `PathGuard.ResolveLinks` (the symlink tests run on Linux, where creating a link needs no privilege, but were never run), and case-only differences of file names (`FileSystemHostileTests` checks `DATA.XML` on Windows only);
- the W3C suites on a case-sensitive file system: a catalog entry whose case differs from the file name works on Windows only, which would show as a new failure in the Linux conformance leg;
- the line-ending assumptions of the baselines and fingerprints (the readers normalise `\r\n`; no `.gitattributes` exists);
- conformance per-test timeouts on 2 to 4 vCPU hosted runners (the flake list already shows load timeouts on a 24-core machine); the Windows conformance gate may need `--timeout-ms` or `--parallel` set for the runner size;
- line endings of the suite clones (`core.autocrlf=true` here, so local clones are probably CRLF, Linux checkouts are LF; the baselines record the commit, not the bytes);
- `Sec7Tests.TraversalAliasesAreDenied` and the `file://server/share` and `file:////server/share` expectations of `Sec7Tests` and `FileSystemHostileTests` on Linux (the backslash case was made Windows-only, the UNC-like URIs were not changed).

- `Process` use by the tests (`dotnet` for the hostile child process; the junction helper is Windows-only and falls back to symlinks).

SECTEST1 hostile-path tests (`tests/Xslt.Transform.Tests/Security/Hostile/PlatformHostilePathTests.cs`). OS-guarded attributes skip with a reason: `LinuxFact` (not Linux), `WindowsFact` (not Windows), `SymlinkFact` (a symbolic link cannot be created). On the Windows development machine, which had no symlink privilege, 12 of the 21 tests ran and passed (look-alike sibling roots, UNC and device names, alternate data streams that really exist, the case rule, a junction to the drive root and a junction as stylesheet directory); the other 9 were skipped (7 Linux-only, 2 file-symlink tests, plus the FINDING test counted among the skipped). **Written but never run, review first on a Linux run (UNVERIFIED):** `ProcAndDev_AreDenied_ForEveryReader` (`/proc/self/environ`, `/proc/self/root/etc/passwd`, `/dev/zero`, `/dev/stdin`, ... expect `XSEC0001`), `SymlinksToProcAndDev_InsideTheRoot_AreDenied_AndDoNotHang`, `CaseDiffers_IsADifferentPath_RootsAreCaseSensitive` (creates `SITE` next to `site`), `BackslashIsAnOrdinaryFileNameCharacter_NotASeparator`, and the symlink tests (`RelativeFileSymlink_OutOfTheRoot_IsDenied`, `SymlinkChain_InsideThenOut_IsDenied`, `SymlinkInsideTheRoot_ToInsideTheRoot_IsFollowed`, `DanglingSymlink_AndSymlinkLoop_*`, `DirectorySymlink_ToTheFileSystemRoot_*` (reads `/etc/passwd` through a link to `/`), `LinkedRoot_*`, `DirectoryLink_*` (junction on Windows, so they ran there)), the file-symlink ones also run on Windows with developer mode. The assertions of the Linux tests are predictions from reading `PathGuard`, not observations; a failure may mean a wrong expectation (for example `FODC0002` instead of `XSEC0001` for a missing file) rather than a hole. `Fifo_BelowTheRoot_DoesNotBlockTheRun` is a skipped FINDING (F1) that would block a Linux run if un-skipped without a fix.

SECTEST1-F1 (FIFO below a root, fixed 2026-11-18): `AccessScope.Open` refuses a non-regular file (`FileKinds.Classify`; on Linux a `statx` P/Invoke for the file type). **UNVERIFIED on Linux**: the `statx` struct offset (`stx_mode` at byte 28), the `libc` library lookup, and `Fifo_BelowTheRoot_DoesNotBlockTheRun` (`LinuxFact`) have never run on Linux; on Windows the `FileKinds` tests, the directory-as-file test and the device-name test ran. macOS and other Unix systems have no type probe (a FIFO there still blocks). Read-only review of that code (2026-11-19, still not run): `stx_mode` is at byte 28 of `struct statx` (`stx_mask` 0, `stx_blksize` 4, `stx_attributes` 8, `stx_nlink` 16, `stx_uid` 20, `stx_gid` 24), the 256-byte buffer is the size of the struct, `statx` follows a final symbolic link (flags 0) and does not block on a FIFO, the runtime maps `DllImport("libc")` to the system C library, and a missing `statx` (glibc older than 2.28) is caught. One assumption is not portable: the two mode bytes are combined little-endian, which is wrong on a big-endian Linux (s390x); the native-endian read `BitConverter.ToUInt16(buffer, 28)` would be right on both. Not changed here (the file is in the security area). The test itself (`mkfifo` from `PATH`, a 3 s wall clock, any `ERR:` accepted) reads correctly.

Finding (resolved 2026-11-17): `PathRedactor` now also redacts a bare POSIX absolute path after a marker word (`file`, `path`, `cannot open`, ...) and the paths an exception names; root replacement uses the platform's path comparison (case-sensitive off Windows). See [security.md](security.md) (`RedactPaths`). Not verified on Linux itself: the string tests run on every platform.
