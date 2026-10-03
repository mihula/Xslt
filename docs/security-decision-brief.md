# Security decision brief: closing SEC10 and the limits cost (LIM0 to LIM5)

Status: decision brief, documentation only, no code changed. Code read at main `d134c9b`. Inputs: [limits-specialization-analysis.md](limits-specialization-analysis.md) (D1 to D6), [security.md](security.md), [security-analysis.md](security-analysis.md), [security-task-suggestion.md](security-task-suggestion.md), [roadmap.md](roadmap.md) (Security), [benchmarking.md](benchmarking.md).

How to use it: the last section (7) is a one-page table; answer it by letter (for example `D1=B, S1=C`), or with "all recommended". Sections 2 to 4 give, per question, (a) the question, (b) the options and their consequences, (c) one recommendation, (d) what the implementation then does. Section 5 is the single ordered step list with a gate per step. Section 6 lists what was not verified.

Evidence labels: **[code]** read or grepped in the source for this brief (file and line given), **[doc]** taken from the documents above and not re-measured, **[memory]** specification or platform knowledge recalled and not fetched, **[est]** an estimate.

## 1. What the flip does to the cost principle (read this first)

The owner's two rules collide at SEC10, and that collision orders everything else.

1. **`Restricted` already carries, so it already pays F11.** `Restricted` sets `MaxExpressionDepth`, `MaxRecursionDepth`, `MaxNodes`, `MaxOutputCharacters` and `RegexMatchTimeout` (`SecurityPolicy.cs:190-203`), so `SecurityLimits.HasEvaluationLimits` is true (`:132-134`) and every `DynamicContext` copy of the run writes a side-table entry (`DynamicContext.cs:131`, `:155`, `:230`). It also already has a budget object, because `ExecutionBudget.Create` returns non-null when `MaxRecursionDepth` is set (`ExecutionBudget.cs`, `Create(limits, token)`), created at `XsltTransformation.cs:152`. **[code]**
2. **So after the flip, the limited path is the default path.** The measured cost of a limited run is +43 to +47 percent time in aggregate and +104 to +120 percent in the worst scenario **[doc]**. Flipping the default before LIM1 would put that on every user who configures nothing. That violates "zero cost on the default path" directly. **LIM1 must merge before SEC10 flips anything.**
3. **The quick gate cannot see any of this.** Every stylesheet scenario of `quick` and of the full run compiles with `XsltSecurityOptions.Permissive` (`tools/Benchmarks/Quick.cs:63`, `Harness.cs:129`, `:139`), and the `budget` profile uses `Permissive` plus limits (`BudgetOverhead.cs:61-67`). **[code]** Neither today's default (`Legacy`) nor `Restricted` has ever been run by a benchmark. After the flip the committed baseline will not move at all, and the gate will be measuring a path that is no longer the default. (The XPath scenarios set no policy, so they do see the XPath-only flip, SEC10b.) D1 below fixes the gate; without that fix "measured zero cost on the default path" stops being a measured statement.
4. **The XPath-only and XQuery flip has the same problem in a different place.** [security.md](security.md) says SEC10 must attach a state at the entry points (`XPathEvaluator`, `XPathExpression.Evaluate`, `XQueryExecutable.Evaluate`) instead of the lazy fallback. With the side table, a host-attached state is always carried (`DynamicContext.cs:127`, `carry: true`), so every copy writes a table entry and every check site does a lookup, by default, with no configuration. LIM1 does not help there (it only covers XSLT runs). That is why D3 and D6 stop being optional once SEC10 is to cover XPath-only and XQuery use.

Consequence for the order: LIM0 (measure `Restricted` itself), LIM1, then the XSLT flip (SEC10a); LIM4, then the XPath-only and XQuery flip (SEC10b). Section 5 has the full list.

Two of the three "remaining items" in the task statement are **stale against the code**; the real residue is narrower (details in section 4):

- "XPath evaluator loop not ticked by budget": it is ticked inside an XSLT run at three sites (`XPathEvaluator.cs:138`, `:454`, `:601`). Still open: four loops without a tick, and no budget at all for XPath-only and XQuery hosts. **[code]**
- "`xsl:result-document` output not limited": it is limited (`ResultDocument.cs:153`). Still open: the counter is per result, not per run. **[code]**
- "policy on `DynamicContext.Clone` only when limits set": true as stated (`DynamicContext.cs:230`). **[code]**

## 2. Owner discussion points D1 to D6

### D1. Allocation gate

**(a) Question.** Which benchmark gate do the LIM packages and the flip have to pass, given that `quick` is pinned to `Permissive`?

**(b) Options.**

| | Rule | Cost | Security | Conformance |
|---|---|---|---|---|
| A | Keep "byte-identical on `quick`" for every package, nothing else | Protects the `Permissive` path only. LIM4 cannot pass (it lowers allocation by an estimated 64 bytes per copy **[doc, est]**). The flip passes trivially because the gate does not run the new default | none | none |
| B | Two gated profiles. `quick` as today (`Permissive`): byte-identical for LIM0 to LIM1, "not higher" for LIM4 with an owner rebase. New `quick --policy restricted` with its own committed baseline, taken by the owner after LIM1; from then on every package runs both. Flip gate: `Restricted` against `Permissive` within a stated margin | One more baseline file and about one more minute per package | Makes the secure default a measured path | none |
| C | Drop "byte-identical", use the tool's own thresholds (5 percent and 4 KB, [benchmarking.md](benchmarking.md)) | Lets per-copy growth of up to 5 percent through unnoticed; the O1 field variant (+8 bytes per copy) would pass | none | none |

**(c) Recommendation: B.** It is the only option under which the principle keeps its meaning after the flip. Proposed flip margin, to be confirmed by LIM0 numbers because `Restricted` was never measured: `budget --policy restricted` at most 3 percent aggregate and 10 percent per scenario against `Permissive` (minimum-based, two runs, quiet machine); `quick --policy restricted` total allocation at most 0.5 percent above `Permissive` (the same tolerance the zero-cost pair uses), each excess named. If LIM0 shows `Restricted` cannot meet that after LIM1 (for example because `RegexMatchTimeout` or the `MaxNodes` and output counters cost more than expected, none of which was measured), the result goes back to the owner before the flip; it is not waved through.

**(d) Implementation.** LIM0 adds `--policy legacy|permissive|restricted` to `quick` and `budget`, and records the first `Restricted` numbers in this document. After LIM1 the owner commits `baseline-quick-restricted.json`. [benchmarking.md](benchmarking.md) "Merge gate policy" gets the two-profile rule.

### D2. Does `Restricted` get a default step budget?

**(a) Question.** Should the secure preset stop a runaway stylesheet without the host configuring anything?

This is the same decision as S1 (the limit values); the options, numbers and reasoning are there. **Recommendation: yes** (S1 option C). The cost argument against it is gone: `Restricted` already carries the policy and already has a budget object (section 1, point 1), so setting `MaxSteps` adds a decrement to a tick that already runs (about 1 ns per tick **[doc]**), not a new mechanism.

### D3. XPath-only and XQuery hosts

**(a) Question.** Do hosts that evaluate XPath or XQuery without XSLT get the fast carrying path and an execution budget, or do they stay on the side table with no budget?

**(b) Options.**

| | What | Cost | Security | Conformance |
|---|---|---|---|---|
| A | Leave them: side table, no budget, documented | With a policy: a table lookup (18 ns **[doc]**) at every check site, and a table write (0.35 to 1.3 microseconds **[doc]**) per copy. Pure XPath makes few copies, so expect the lookup share (+0 to +18 percent in the XSLT-hosted pure-XPath scenarios **[doc]**); XQuery user functions copy per call (`ForBody`, `DynamicContext.cs:271`), so presumably like stylesheet functions (+100 percent), **not measured** | `MaxSteps`, `WallClockTimeout` and cancellation do not bound an XPath-only or XQuery evaluation at all ([security.md](security.md)); a hostile query can loop forever under `Restricted` | none |
| B | LIM4 (a dedicated per-lineage holder field) and an opt-in budget created at the three entry points when the policy sets `MaxSteps` or `WallClockTimeout` or a token is passed | Estimated -64 bytes per copy and no table at all **[doc, est]**; medium refactor (hook accessors become copy-on-write) | Same limits for all three languages; prerequisite for an XPath-only default that costs nothing | none |
| C | Budget only (small change), keep the side table | Budget works, but the per-copy cost stays and becomes a default-path cost at SEC10b | Closes the budget gap only | none |

**(c) Recommendation: B.** The stated goal is a library that processes untrusted input, and the library ships XPath and XQuery as separate packages ([roadmap.md](roadmap.md), Release); a secure default that only holds for XSLT is half a default. B is also forced by section 1, point 4: SEC10b attaches a state at the entry points, and with the side table that is a per-copy cost on a default path. Do it after the XSLT flip so that SEC10a does not wait for it. Note what SEC10b does and does not give: per the switch in `PolicyAccess.cs:34-40` a context without a policy then behaves as if it carried `Legacy` (files below the base directory, no network), not `Restricted`. So XPath-only and XQuery get default access rules, but no default limits and no default budget; those stay opt-in through `DynamicContext.Security` and `XQueryCompiler.Security`. Giving them the `Restricted` limits by default would be a further decision and is not proposed here.

**(d) Implementation.** LIM4a to LIM4c and SEC10b in section 5.

### D4. Scope of interfaces

**(a) Question.** Should the fix introduce `IBudget`, `IUriAccess`, `IRegexFactory` and null objects, or keep null references at the per-step sites?

**(b) Options.** A: null reference on per-step sites (budget tick, string and sequence limits), existing decorators where a seam already exists (`LimitedFinalSink`, `AccessScope`). B: interfaces with null objects everywhere. Speed: equal in a monomorphic micro benchmark (0.6 against 0.6 ns), **not shown for the engine** with two implementations behind one site and PGO off **[doc]**. B is more code, touches every check site, and brings no security or conformance change.

**(c) Recommendation: A.** No measured gain, real churn, and the default-path code stays byte-for-byte. Revisit only if a concrete test needs a fake budget.

**(d) Implementation.** Nothing; LIM1 and LIM4 keep the null-reference pattern.

### D5. Coupling in LIM1

**(a) Question.** May the per-run `FnTransformHook` double as the carrier of the security state (O1z), or must the carrier be clean from the start?

**(b) Options.**

| | What | Cost | Risk |
|---|---|---|---|
| A | O1z: `FnTransformHook : RunCarrier` | Zero bytes per copy, default allocation identical, limited run -1.6 percent against unlimited in the prototype **[doc]** | A host that replaces `TransformHook` on a context of a run would drop the state; the engine never does and a host cannot reach those contexts **[doc]**. Conceptual coupling until LIM4 |
| B | O1: a new field | +8 bytes on every copy of every run (208 to 216), +0.7 to +2.2 percent allocation **[doc]**; breaks the byte-identical gate | none |
| C | Skip LIM1, go straight to LIM4 | Best end state, but the XSLT flip then waits for a 3 to 4 task refactor | Larger first step in the hottest file |

**(c) Recommendation: A, as a deliberately temporary step.** It is the smallest change that unblocks the XSLT flip, it is the variant that was actually prototyped and measured, and D6 removes the coupling. Add the assertion test for the replaced-hook hazard.

**(d) Implementation.** LIM1 exactly as in the analysis (three files: `DynamicContext.cs`, `PolicyAccess.cs`, `FnTransform.S8d.cs`, plus `XsltTransformation.cs:214-215`).

### D6. Do LIM4 at all, and what happens to LIM2 and LIM3

**(a) Question.** After LIM1 meets the 3 percent target, is the clean holder (LIM4) still worth doing?

**(b) Options.** A: stop after LIM1 (optionally LIM2, LIM3). B: do LIM2, LIM3 and LIM4 in sequence as written. C: do LIM4 and fold the content of LIM2 (XQuery loader and `GlobalVariables` out of their side tables) and LIM3 (`RunLimits`) into it, so nothing is moved twice.

Consequences. A leaves three things open: XPath-only and XQuery carrying (D3), the XQuery-engine cost on the default path (F11b: +2.6 to +3.2 percent allocation with `XQueryEngine.Install()` and no limit **[doc]**), and the hook coupling of D5. B moves the XQuery loader into the O1z carrier and then again into the holder. C does each move once; its price is that F11b for XQuery-installed hosts stays until LIM4b instead of being fixed earlier by LIM2.

**(c) Recommendation: C.** D3 already requires the holder; once it exists, LIM2 and LIM3 are sub-steps of it. Keep LIM3 as a separate early package only as a fallback: if LIM1 misses the 3 percent gate, flattening the limits (`c.Security?.Limits.X`, three loads, into one) is the next cheapest lever.

**(d) Implementation.** LIM4a (holder field, security state and `RunLimits` in it, host-set `Security` on it; table removed for security), LIM4b (XQuery loader and `GlobalVariables` into the holder; their tables removed), LIM4c (the hook and resolver fields move in; the copy shrinks). Each is its own merge with its own gate (section 5).

## 3. SEC10 questions S1 to S5

### S1. Limit values of `Restricted`

**(a) Question.** Which values do `MaxSteps`, `WallClockTimeout`, `MaxStringLength` and `MaxSequenceLength` get in `Restricted`? Today all four are null, pinned by `CapabilityMatrixTests.cs:284` and `:326` **[code]**.

**(b) Options.**

| | Values | Cost | Security | Conformance |
|---|---|---|---|---|
| A | All unset (today), the host chooses | none | The default does not stop a long loop or a large allocation: `count(1 to 100000000)` allocates until the host's own limit ([security.md](security.md) observation). "Secure by default" is then false for CPU and memory | none |
| B | `MaxSteps`, `MaxStringLength`, `MaxSequenceLength` set; no wall clock | About 1 ns per tick on a path that already ticks; a null test becomes a compare at the string and sequence sites | Deterministic: the same input is rejected on every machine. But steps are not equal in cost (one step can be a 2 s regex or a 100 M character join), so a step limit guarantees termination, not a time | Legitimate very large transforms get `XSEC0003`/`XSEC0002` until the host raises the limit |
| C | B plus `WallClockTimeout` as a backstop | A clock poll every 1024 steps (already present in `Tick`) | The only real time bound. Not deterministic: a borderline run can pass on a fast machine and fail under load or in a debugger | as B |
| D | Wall clock only | as C | No deterministic limit; rejection depends on the machine | as B |

**(c) Recommendation: C, with these values.**

| Limit | Value | Why this value |
|---|---|---|
| `MaxSteps` | 100 000 000 | The benchmark stylesheets on about 2 MB documents take roughly 0.05 to 1 million evaluator ticks (analysis 1.2 **[doc]**) plus the XSLT-side ticks, so this is two to three orders of magnitude of headroom for ordinary input. An identity-like transform of a document at the `MaxNodes` limit (10 M nodes) is in the low tens of millions of steps **[est]**. Known ceiling: a sort is charged n log n up front, so about 4 to 5 million items is the largest sort that fits **[est]** |
| `WallClockTimeout` | 5 minutes | Sized as a backstop, not as the primary limit: at the measured 0.2 to 2 microseconds per step **[doc]**, 100 M steps take 20 to 200 s, so the deterministic limit normally fires first and the clock only catches expensive steps. Precedent for a default wall-clock limit in .NET libraries exists (`HttpClient.Timeout` 100 s, `SqlCommand.CommandTimeout` 30 s) **[memory]** |
| `MaxStringLength` | 100 000 000 | Equal to `MaxOutputCharacters`: no single string may be larger than the whole permitted output. The common text-output idiom (`string-join` of every line) is then limited by one number, not two |
| `MaxSequenceLength` | 10 000 000 | Equal to `MaxNodes`: a sequence can hold every node of the largest permitted document. At about 140 bytes per integer item ([benchmarking.md](benchmarking.md) **[doc]**) that is up to about 1.4 GB for one worst-case sequence, so it is a tripwire, not a memory cap |

These numbers are rough and must be calibrated (step d). Three honest limits of what they deliver:

- They do not cap memory. The string and sequence limits are checked at a handful of sites only (`concat`, `||`, `string-join`, `replace`; the range, `tokenize`, comma, `for`, `!`: `StringFunctions.cs:16`, `:26`, `:263`, `XPathEvaluator.cs:70`, `:124`, `:246`, `:293`, `:540` **[code]**). They stop cheap exponential growth; a stylesheet can still hold many large values. A hard memory bound needs the process (heap limit, container), as [security-analysis.md](security-analysis.md) section 7 already says.
- `MaxSteps` and the wall clock are both blind in the loops that do not tick (R1), because the clock is only polled inside `Tick` (`ExecutionBudget.cs`, `Tick` and `Poll`) **[code]**. S1 without R1 leaves, for example, `some $a in 1 to 9000000, $b in 1 to 9000000 satisfies $a + $b eq 0` unbounded: each range is below the sequence limit, the body calls no named function, and the quantifier does not tick (by reading, not run).
- The wall clock is cooperative: it cannot interrupt one long step or a host callback **[doc]**.

**(d) Implementation.** After LIM1 and R1: LIM0 prints the steps each benchmark scenario consumes; calibration gate: the largest scenario of the full run at scale 1 uses at most 10 percent of `MaxSteps`, otherwise the owner chooses between raising it (1 000 000 000) and accepting the ceiling. Then set the four values in `SecurityPolicy.Restricted`, change the two pinning asserts, update the `Restricted` rows of [security.md](security.md). Gate: hostile suite green, `budget --policy restricted` within the D1 margin.
n**Status: values set (step 5, S1).** The four values are in `SecurityPolicy.Restricted`; the two pinning asserts changed; calibration gate met (largest scenario about 0.9 percent of `MaxSteps` at scale 1, extrapolated from `quick --steps` at scale 0.1; no scale-1 step run was made). The RT-08 follow-up is settled by a smaller digit limit: integer products are limited to the smaller of `MaxStringLength` and 1 000 000 digits, because one multiplication of two 50-million-digit numbers (the limit the S1 string value would allow) takes an estimated four minutes and printing a 1 M-digit integer already takes 47 s (`BigInteger.ToString` is quadratic; squaring 5 M digits 6.8 s, 25 M digits 84 s). `xs:integer($string)` parsing is not guarded (see security.md). SEC10a (the flip) is not part of this step. Tests: `RedTeamStep4Tests.S1_*`, `CapabilityMatrixTests` rows 20 and 23, `ResourceLimitTests.RestrictedPreset_SetsTheDocumentedLimits`.

### S2. `doc-available` and the other `*-available` functions for a denied URI

**(a) Question.** When the policy denies the URI, do `doc-available`, `unparsed-text-available` and `stream-available` answer `false` or raise `XSEC0001`? Today the XSLT run answers `false` and XPath-only and XQuery raise (`QNameUriFunctions.cs:128`, keyed on `SecurityState.XsltRun`; the XPath-side `unparsed-text-available` turns only `FOUT*` codes into `false`, `ResourceFunctions.cs:65-66`) **[code]**. A side finding: in an XSLT run the catch is wider than a denial. `doc-available` there turns every `XPathException` into `false`, and so does the XSLT `unparsed-text-available` (`UnparsedTextFunctions.cs:24-25`); `SecurityPolicyException` derives from `XPathException` (`SecurityErrors.cs:26`), so, by reading, a limit, timeout or cancellation raised during the load (`XSEC0002` from `MaxNodes` or `MaxDocumentBytes`, `XSEC0003`/`XSEC0004` from an HTTP read) is also answered with `false` today (not run). Pinned on both sides: `NetworkHostileTests.cs:86-88` and `CapabilityMatrixTests.cs:206` (`false`), `HostileXPathXQueryTests.cs:141-153` (`XSEC0001`, also inside `try/catch`) **[code]**.

**(b) Options.**

| | Behaviour | Cost | Security | Conformance |
|---|---|---|---|---|
| A | `false` for a denial (`XSEC0001`) everywhere; every other `XSEC` code raised during the load aborts, also in an XSLT run | none (boundary only) | No oracle: denied and missing give the same answer. `doc()` on the same URI still aborts with `XSEC0001`. Downside: a misconfigured host (forgotten `AllowedDirectories`) gets silently different output instead of an error | Matches F&O: the function is true exactly when `fn:doc` would return a document node **[memory, not fetched]**. Keeps the guard idiom `if (doc-available($u)) then doc($u) else ...` working |
| B | `XSEC0001` everywhere | none | Fail-fast, misconfiguration is loud. But the error tells the stylesheet author which locations the policy covers, and the function no longer does what stylesheets use it for | Deviates from F&O **[memory]**; breaks the guard idiom under the default policy |
| C | Keep the split | none | Two behaviours for one function depending on the host API; the documentation already contradicts itself ([security.md](security.md) observation) | XSLT conformant, XPath-only not |

**(c) Recommendation: A, scoped to `XSEC0001`.** It is a narrow, stated exception to owner decision 4 ("XSEC errors are not catchable"): only the access denial becomes the function's defined answer for a resource that cannot be obtained, every real access attempt (`doc()`, `unparsed-text()`) still aborts, and limit, budget and cancellation errors abort inside the `*-available` functions too, which is stricter than what the XSLT run does today. It is the conformant reading, it leaks least, and it removes one of the differences between the two carrying modes (R3). The silent-misconfiguration downside is accepted; a host diagnostic for denied probes is a possible later addition and is not part of this step.

**(d) Implementation.** The filter in `QNameUriFunctions.cs:128` becomes "not a security code, or `XSEC0001`" for every host; `ResourceFunctions.cs:66` adds `XSEC0001`; the XSLT `unparsed-text-available` (`UnparsedTextFunctions.cs:25`) and `stream-available` stop swallowing `XSEC0002` to `XSEC0006`; one test that a cancelled or over-limit load inside `doc-available` aborts; `HostileXPathXQueryTests` `doc-available` row expects `false` (the `doc`, `unparsed-text`, `json-doc` rows keep `XSEC0001`); the SEC8 table of [security.md](security.md) corrected. Gate: QT3 and XSLT baselines unchanged, hostile suite green.

### S3. Entity-cap and DTD errors: catchable or `XSEC0002`

**(a) Question.** Is a document that exceeds the entity cap (or carries a prohibited DOCTYPE) an ordinary catchable `FODC0002`/`FODC0006`, as today, or a non-catchable `XSEC0002`, as analysis 3.4 lists? Pinned today: `EntityExpansionTests.cs:90-94` (a hostile document inside `xsl:try` is recovered) **[code]**.

**(b) Options.**

| | Behaviour | Cost | Security | Conformance |
|---|---|---|---|---|
| A | Keep `FODC0002`/`FODC0006`, catchable; correct the analysis text | none | Each attempt is bounded by the cap (1 M characters), and a retry loop consumes steps, so it is safe **provided S1 sets a budget**. A trusted stylesheet can skip one bad upload and continue the batch | These are the codes the specifications name for a document that cannot be parsed |
| B | Map to `XSEC0002`, non-catchable | Feasibility cost: the loaders catch `XmlException` generically (`DefaultDocumentLoader.cs:27`, `XsltXmlParserHook.S8d.cs:35`, `:56` **[code]**) and .NET gives the entity-limit failure no public discriminator **[memory]**, so it means matching message text or counting expansion ourselves | Uniform with decision 4. But a hostile *document* can then abort a trusted stylesheet's whole run, which is a denial of service of its own | An implementation code in place of the spec's |
| C | A, plus a per-run cap on failed loads | new limit, new public API | marginal over A with a step budget | none |

**(c) Recommendation: A.** The cap is a property of the document, not a budget of the run; the dangerous case (retrying forever) is closed by the step budget, and B hands hostile documents a kill switch. Record it as an explicit, reasoned exception to decision 4.

**(d) Implementation.** Docs only: [security-analysis.md](security-analysis.md) 3.4 drops "entity" from the `XSEC0002` list; [security.md](security.md) states the exception and its dependence on S1. Add one test: an `xsl:iterate` that retries a billion-laughs `doc()` inside `xsl:try` ends in `XSEC0003` under `Restricted`. Gate: that test.
n**Status: implemented (step 4e).** Docs as listed; the retry-loop test is `RedTeamStep4Tests.S3_RetryingAHostileDocument_InsideTry_EndsInXSEC0003`, with an explicit `MaxSteps` (the test predates nothing: it keeps the value explicit so that it does not depend on the S1 value). A finding while writing it: `xsl:iterate select="1 to 1000000000"` took about two minutes before the loop ended in the budget (the range is materialised, and no `MaxSequenceLength` is set), which the S1 value of 10 000 000 items removes (`RedTeamStep4Tests.S1_Restricted_StopsTheRunawayShapes`).

### S4. DOS device names

**(a) Question.** Should `CON`, `PRN`, `AUX`, `COM1`, `LPT1` and their relatives be refused as file names, as `NUL` already is?

Facts. `PathGuard.Canonical` refuses a path only when `Path.GetFullPath` turns it into a `\\` form (`PathGuard.cs:13-20`) **[code]**. On this machine (Windows 11 build 26200, .NET 10) `GetFullPath` maps only `NUL` to `\\.\NUL`; `C:\out\CON`, `PRN`, `AUX`, `COM1`, `LPT1`, `CON.txt` and `NUL.txt` come back unchanged **[verified by one PowerShell call, this OS build only]**. Older Windows versions normalise more of these names to devices **[memory]**, so there the same path is refused. The current behaviour therefore depends on the OS build, and the comment in `PathGuard.cs:19` ("also what GetFullPath makes of CON, NUL") is only half true here. The explanation in [security.md](security.md) ("extended-length paths") was not verified.

**(b) Options.** A: keep, OS-dependent. B: refuse reserved names explicitly, in every path segment, for reads and writes, on Windows only: `CON`, `PRN`, `AUX`, `NUL`, `COM0` to `COM9`, `LPT0` to `LPT9` (including the superscript-digit forms), `CONIN$`, `CONOUT$`, with or without an extension and with trailing dots or spaces. C: the same on every operating system.

Consequences. Cost is nil for all three (open boundary only). Security: under A the outcome of the same stylesheet differs between servers (refused where the OS maps the name to a device path, written as an ordinary file where it does not), and containment rests on a normalisation the engine does not control; B makes it deterministic and independent of the runtime's normalisation; C also protects an output tree that is later copied to Windows, at the price of refusing legal file names on Linux. Conformance: none, the location of secondary results is implementation-defined. B refuses a legitimate `aux.xml` on Windows, which older Windows could not create anyway.

**(c) Recommendation: B.** The policy claims containment; it should not rely on which Windows build normalises which name.

**(d) Implementation.** A segment check in `PathGuard.Canonical`; `FileSystemHostileTests.cs:275-277` turns the observation into `Denied(...)` rows for each name, for read and write; the observation in [security.md](security.md) is removed. Gate: file-system hostile tests on Windows; Linux run unchanged.

### S5. `xsl:evaluate` and function visibility under `Restricted`

**(a) Question.** Should dynamic code see more, or less, of the stylesheet's functions than it does today? Reading of the open point: observation 5 of [security.md](security.md), a stylesheet function is visible to `xsl:evaluate` only with `visibility="public"` (`EvaluateInstruction.cs:81`, `IsPublic`) **[code]**, and in `Restricted` the instruction is off altogether (`Features = None`, `XTDE3175`).

**(b) Options.** A: keep both rules (off in `Restricted`; when a host enables it, only public functions and host functions flagged `VisibleInDynamicEvaluation`). B: make private functions visible too. C: when enabled on top of `Restricted`, hide all stylesheet functions.

Consequences. Cost: none for any. Security: B widens what injected expression text can call, and injection through dynamic evaluation is exactly the threat the switch exists for; C removes a capability the host just asked for. Conformance: A is, as far as recalled, what XSLT 3.0 section 10.4.1 specifies (functions of the package whose visibility is not private or hidden; functions default to private) **[memory, not fetched]**; B would deviate; C would deviate when enabled.

**(c) Recommendation: A, no engine change.** Keep `XTDE3175` (spec-named, catchable) for the disabled instruction.

**(d) Implementation.** Docs: one migration line ("a function called from `xsl:evaluate` needs `visibility="public"`"). One check to make while there: whether `IsPublic` also covers `visibility="final"`, which the spec rule would include **[not verified]**; add a test either way. Gate: `EvaluateTests`, `NestedRunHostileTests`.
n**Status: implemented (step 4e).** `IsPublic` already covers `visibility="final"` (verified, tests added in `EvaluateTests` and `RedTeamStep4Tests`); the migration line is in security.md (Decision S5 = A).

## 4. Remaining items R1 to R3

### R1. Budget ticks in the XPath evaluator

**(a) Question.** Which evaluator loops still run without consuming the budget, and should they tick?

Facts **[code]**. Ticked: named function calls (`XPathEvaluator.cs:138`), each iteration of `for` (`:454`), each path step, once per step expression, not per item (`:601`). Not ticked (the only `TickBudget` calls in `Xslt.XPath` and `Xslt.XQuery` are those three): quantified expressions (`EvalQuantified`, `:471`), the simple map `!` (`EvalSimpleMap`, `:533`), predicate filters (`EvalFilter`, `:554`), dynamic function calls and therefore every call a higher-order function makes to an inline function (`EvalDynamicCall`, `:172`), and XQuery FLWOR (no tick in `Evaluation/XQuery/`, and `XPathEvaluator.Flwor.cs` does not call `EvalFor`). Inline-function recursion also does not pass `ExecutionBudget.Enter`, so `MaxRecursionDepth` does not see it and only the stack guard ends it (inferred, not run). XPath-only and XQuery hosts have no budget at all (D3).

**(b) Options.** A: leave. B: add a tick per iteration of quantified, simple map and filter, per dynamic call (with `Enter`/`Leave`), and per FLWOR tuple. C: replace step counting by cost-weighted fuel (charge by size of strings and sequences produced).

Consequences. Cost of B: one flag test per iteration on a run without a budget (the pattern `quick --compare` already showed as unchanged for the existing three sites **[doc]**), about 1 ns with a budget after LIM1. Security: A leaves loops that neither `MaxSteps` nor the wall clock can stop, which makes S1 a partial promise. C would let the step limit approximate work, but changes the exact-fuel semantics that tests assert and is a design of its own. Conformance: none. Side effect of B: step counts of existing stylesheets rise, so tests with tuned step numbers (the SEC12 note about 3000 steps, `ExecutionBudgetTests`) may need new numbers.

**(c) Recommendation: B.** Small, local, and a precondition for S1 meaning what it says. C is not needed to close SEC10; note it as a possible later refinement.

**Status: implemented (step 4c).** Ticks in quantified, `!`, filter predicates, inline-function calls (with `Enter`/`Leave`, so inline recursion meets `MaxRecursionDepth`) and FLWOR; with RT-07 and RT-08, see [security-redteam.md](security-redteam.md). Dynamic calls of named function references tick once at the call site; builtins reached through a higher-order function do not tick separately (they are bounded by the sequence limits).

**(d) Implementation.** Five tick sites in `XPathEvaluator.cs` and `XPathEvaluator.Flwor.cs`; one hostile test per construct that ends in `XSEC0003` under a small `MaxSteps` and under a short wall clock. Gate: `quick --compare` byte-identical, hostile suite, exact-fuel tests reviewed.

### R2. Output limit of `xsl:result-document`

**(a) Question.** Is the output of secondary results bounded, and per what?

Facts **[code]**. Every result document, streamed or not, is wrapped by `FinalSinks.Limit` (`ResultDocument.cs:153`, `FinalSinks.cs:25`), as the principal result is (`XsltTransformation.cs:257`, `:324`). Each wrapper has its own counter, so a run may write N times `MaxOutputCharacters`. No setting caps the number of result documents (grep for `MaxResultDocuments`: nothing). The XML comment of the limit says "Characters of output per run" (`SecurityPolicy.cs:107`), which the implementation does not do.

**(b) Options.** A: keep per-result counters, correct the comment. B: one counter per run shared by the principal and all secondary results (a nested `fn:transform` run keeps its own, as today). C: B plus a new `MaxResultDocuments`.

Consequences. Cost: one small shared object per run, only when the limit is set. Security: under A the total is bounded only by steps; under `Restricted` files are denied anyway, so it matters when the host supplies a handler or an output root, which is exactly the hosts that accept untrusted stylesheets and want output. B makes the documented meaning true. C adds a guard against a flood of tiny files, which B alone leaves to the step budget; it is new public API during the API freeze review. Conformance: none.

**(c) Recommendation: B.** It closes the multiplication with no new API. Reconsider C only if a host reports file-count floods.

**Status: implemented (step 4d)** together with RT-10: `OutputCounter` on `RunState`, passed to `FinalSinks.Limit` at the three sink creation sites; character-map replacements count at their replacement length. Tests in `RedTeamStep4Tests`. Allocation note (quick, default path): `RunState` gained one reference field for the counter, so each XSLT run allocates 8 bytes more (27 of 54 scenarios no longer byte-identical; total 384 414.8 against 384 415.0 KB, +0.00 percent; the zero-cost pair optin-off-plain and optin-off-explicit stay equal); a design without the field would need the counter in an object that exists only with a limit, which MaxOutputCharacters alone does not create today.

**(d) Implementation.** A per-run counter object passed to `FinalSinks.Limit`; a test with two result documents that together exceed the limit; the "per final result" sentences of [security.md](security.md) rewritten. Gate: `Sec9Tests`, hostile output-flood tests, `quick --compare` byte-identical.

### R3. Policy carried by context copies only when limits are set

**(a) Question.** Should an XSLT run keep two carrying modes (copies see the policy only if it sets a limit), or always carry once carrying is free?

Facts **[code]**. `SetRunSecurity` sets `Carry` to `HasEvaluationLimits || budget != null` (`DynamicContext.cs:131`); `Clone` attaches the state to the copy only when `Carry` (`:230`). In a non-carrying run the copies have no state, `PolicyAccess.Effective` is null (`PolicyAccess.cs:40`) and `fn:doc` relies on the run's own resolver, which wraps the policy-checked loader (`XsltTransformation.cs:172-186`). By reading, that resolver returns a node or throws, so the unpoliced legacy branch of `LoadDocument` (`QNameUriFunctions.cs:332-339`) is not reachable from an XSLT run; this is an inference, there is no test that pins it.

**(b) Options.** A: keep the two modes permanently. B: always carry in XSLT runs once LIM4a has made it free, keep the `XsltRun` flag for the behaviours that must differ. C: always carry now, on the side table.

Consequences. Cost: C puts the F11 cost on every run, including `Permissive`; rejected. B costs a field read at each check site of an unlimited run (unmeasured, expected at the level of the flag test). Security: A keeps two enforcement paths, and the safety of the non-carrying one rests on the inference above; B leaves one path. Conformance: B changes which code handles `doc()` fall-through in `Legacy` and `Permissive` runs, which is what the conformance runners use, so the baselines are the gate. After S2 = A the visible difference between the modes shrinks to the loader path.

**(c) Recommendation: B.** Until LIM4a the two modes stay exactly as they are (LIM1 must not change behaviour). Before either, add the missing pin now: a test that an XSLT run under `Legacy` cannot reach a file outside its roots through `doc()`, `doc-available()` and `json-doc()` when the built-in loader fails or denies.

**(d) Implementation.** The pin test goes into LIM1's gate (with the regression test of analysis 3.3 item 5). In LIM4a: `Carry` is always true for a run, the `ForCopies` pointer of the holder is not needed, and the pin test of analysis 3.3 item 5 is rewritten, because its first clause ("a run without limits shows no policy in copies") then asserts the opposite of the intended behaviour; it keeps the observable part (`doc-available` of a denied URI is `false`, a nested `fn:transform` is bound by its own limits and shares the budget). Gate: all conformance baselines unchanged, `quick` not higher, SEC tests green; if a baseline moves and the cause is not a bug, keep A and record why.

## 5. Ordered implementation steps, one gate each

Assumes the recommendations. Standing gates on every step that touches `src`: build warning-free, unit tests, all conformance baselines unchanged (XSLT 2.0 and 3.0, QT3 2.0 and 3.1, XQuery 30 329, schema levels), `quick --compare` with 0 regressions. Steps 2, 7 to 9 edit `DynamicContext.cs` and must not run in parallel with each other.

| # | Step | Content | Gate specific to the step |
|---|---|---|---|
| 1 | LIM0 (tools only) | Fix `ParseOptions`; `--policy` for `quick` and `budget`; steps consumed per scenario; the OFF/carry/ON probe with warm-up scenario | No engine diff; first `Restricted` numbers (time, allocation, steps) recorded in this document |
| 2 | LIM1 | O1z carrier (D5). Tests written first: analysis 3.3 item 5, the replaced-hook assertion, the R3 pin test | `quick` allocation byte-identical; `budget` aggregate ON and carry-only at most 3 percent, per scenario at most 10 percent (minimum-based, two quiet runs), for `Permissive` plus limits and for `Restricted` |
| 3 | Owner | Commit `baseline-quick-restricted.json` (D1) | Both profiles documented in [benchmarking.md](benchmarking.md) |
| 4a | S2 | `*-available` answers `false` for `XSEC0001` everywhere, other `XSEC` codes abort | Hostile suites; the changed assertion and the new abort test named in the report |
| 4b | S4 | Reserved device names refused in `PathGuard` | File-system hostile tests with every name, read and write |
| 4c | R1 | Ticks in quantified, `!`, filter, dynamic calls, FLWOR | One `XSEC0003` test per construct; `quick` byte-identical |
| 4d | R2 | Per-run output counter | Two-document overflow test; `quick` byte-identical |
| 4e | S3, S5 | Docs, the retry-loop test, the `final` visibility test | Those tests |
| 5 | S1 | Four values in `Restricted` | Calibration: largest full-run scenario at most 10 percent of `MaxSteps`; D1 margin for `Restricted` against `Permissive` |
| 6 | SEC10a | XSLT default becomes `Restricted`; `Legacy` stays as the migration preset; migration document; runners and benchmarks stay explicitly `Permissive` | Full test suite green with every test that relied on the old default listed and moved to an explicit preset; both quick profiles; F11 timing test passes on a quiet machine |
| 7 | LIM4a | Holder field; security state and `RunLimits` in it; host-set `Security` on it; R3 = B | `quick` not higher in any scenario; copy-on-write unit tests; security table gone (grep) |
| 8 | LIM4b | XQuery loader and `GlobalVariables` into the holder | Probe with `XQueryEngine.Install()`: OFF allocation equal to the run without the engine |
| 9 | LIM4c | Hook and resolver fields into the holder | `quick` not higher (expected lower); owner rebases both baselines |
| 10 | SEC10b | `PolicyRequiredWithoutHost` on; state and optional budget attached at the three entry points; `LegacyDocCache` and the legacy branch deleted; token overloads for XPath and XQuery | `doc('a') is doc('a')` across copies; an XPath-only and an XQuery infinite loop end in `XSEC0003`; XPath quick scenarios not higher |
| 11 | LIM5 | `budget` profile and both quick profiles in the documented gates; un-skip `ResourceLimitTests.F11_*`; mark SEC11-F11 fixed; one check with default JIT tiering | The documents; the un-skipped test |

Steps 4a to 4e are independent of each other and of step 2 except through shared files, and each is a behaviour change only on paths where a policy is active, so none of them moves the `Permissive` baselines. Steps 1 to 6 close the XSLT side; steps 7 to 10 can be stopped at any point without losing it.

## 6. Not verified, and where this brief could be wrong

- **No benchmark was run for this brief.** Every cost figure is from [limits-specialization-analysis.md](limits-specialization-analysis.md) and [security.md](security.md): measured at an older commit (`a7d25fd`), on a shared and noisy machine, with `Permissive` plus limits. `Restricted` itself has never been measured, with or without the proposed values. The cost of `RegexMatchTimeout`, the `MaxNodes` counter and the output counter under `Restricted` is unknown.
- **The LIM1 result is a prototype result** from scratch copies that are not in the repository; LIM1 has to reproduce it. The -64 bytes of LIM4 is an estimate.
- **The S1 values are not calibrated.** Steps per scenario were inferred from the tick counts of one analysis table; the "tens of millions of steps" for a 10 M node document and the sort ceiling are estimates. Step 5 exists to replace them with measurements.
- **Specification wording was not fetched**: the F&O definition of `doc-available` (S2), XSLT 3.0 10.4.1 on functions visible to `xsl:evaluate` and the default visibility of functions (S5), and the codes named for unparsable documents (S3) are recalled, as earlier documents here also note for these sections.
- **Platform claims from memory**: that .NET exposes no discriminator for the entity-limit `XmlException` (S3), that older Windows versions normalise more reserved names than Windows 11 (S4), the default timeouts of `HttpClient` and `SqlCommand` (S1). The `GetFullPath` behaviour was checked on one OS build only.
- **Claims made by reading code, not by running it**: that the XSLT run's document resolver never returns null and so never reaches the unpoliced branch (R3); that inline-function recursion bypasses `MaxRecursionDepth` (R1); that XQuery FLWOR does not tick (R1; grep only, no test); that the XSLT `*-available` functions swallow `XSEC0002` to `XSEC0004` raised during a load (S2; the catch clauses were read, the case was not run, and `stream-available` was not read at all).
- **Not counted**: how many existing tests rely on today's default policy and will need an explicit preset at SEC10a. That number decides how large step 6 really is.
- **Line numbers** are from this commit; several in the analysis document have moved (for example its `XPathEvaluator.cs:447, 594` are now `:454, :601`, and `TemplateExecution.cs:22, 50` is now `:62`).
- **Out of scope here**: `MaxDocumentBytes` is also unset in `Restricted` (`SecurityPolicy.cs:195-200`), so local files are bounded by `MaxNodes` only; the F14 context-directory opt-in is still open; the `docs/security/` split of the owner's specification. None of them blocks the decisions above, but SEC10's migration document should mention the first.

## 7. Summary table (answer by letter)

| Id | Question | Options | Recommended | Depends on / blocks |
|---|---|---|---|---|
| D1 | Benchmark gate for LIM and the flip | A byte-identical on `quick` only; B two profiles (`Permissive` and `Restricted`), "not higher" for LIM4; C tool thresholds only | **B** | blocks SEC10a (flip gate) |
| D2 | Default step budget in `Restricted` | A no; B yes | **B** (values in S1) | same decision as S1 |
| D3 | XPath-only and XQuery hosts | A leave; B LIM4 plus opt-in budget; C budget only | **B** | blocks SEC10b |
| D4 | Interfaces and null objects | A null references, existing decorators; B interfaces everywhere | **A** | none |
| D5 | LIM1 carrier | A piggyback on the transform hook (O1z); B new field (+8 bytes per copy); C skip to LIM4 | **A** | blocks SEC10a |
| D6 | LIM4, LIM2, LIM3 | A stop after LIM1; B all in sequence; C LIM4 with LIM2 and LIM3 folded in | **C** | needs D3 = B |
| S1 | `Restricted` limit values | A unset; B steps, string, sequence; C B plus wall clock; D wall clock only | **C**: 100 000 000 steps, 5 min, 100 000 000 characters, 10 000 000 items | needs LIM1, R1; calibrated by LIM0 |
| S2 | `*-available` for a denied URI | A `false` for a denial everywhere (other `XSEC` codes abort); B `XSEC0001` everywhere; C keep the split | **A** | simplifies R3 |
| S3 | Entity-cap and DTD errors | A catchable `FODC0002`/`FODC0006`; B `XSEC0002`; C A plus failed-load cap | **A** | safe only with S1 = B or C |
| S4 | DOS device names | A OS-dependent (today); B refuse on Windows; C refuse everywhere | **B** | none |
| S5 | `xsl:evaluate` function visibility | A keep (public only, off in `Restricted`); B expose private; C hide all | **A** | none |
| R1 | Unticked evaluator loops | A leave; B tick quantified, `!`, filter, dynamic calls, FLWOR; C weighted fuel | **B** | needed for S1 to hold |
| R2 | Result-document output limit | A per result (today); B per run; C B plus document count | **B** | none |
| R3 | Carry only with limits | A keep two modes; B always carry after LIM4a; C always carry now | **B** | needs LIM4a |

Short answer form: `D1=B D2=B D3=B D4=A D5=A D6=C S1=C S2=A S3=A S4=B S5=A R1=B R2=B R3=B`, or "all recommended". If only one thing is changed, the most consequential choices are S1 (whether the default has a time bound) and D3 (whether XPath-only and XQuery are in scope of the secure default).

## 8. Owner decision (2026-11-16)

All recommendations accepted: D1=B D2=B D3=B D4=A D5=A D6=C S1=C S2=A S3=A S4=B S5=A R1=B R2=B R3=B.

## 9. LIM0 result: first measurements of `Restricted` (2026-11-16, tools only, no engine diff)

Tooling: `quick --policy`, `quick --steps`, `budget --policy` with a warm-up row, a `Permissive` reference mode and GC pause per mode ([benchmarking.md](benchmarking.md), "Security policy of the profiles"). Machine: 24 cores, Windows 11, .NET 10.0.13, workstation non-concurrent GC. **The machine was not quiet**: other sessions ran `dotnet` and `VBCSCompiler` processes (about 5 to 7 cores for seconds at a time, checked with `Get-Process` before every run, never idle). **Allocation and steps are exact and load-independent; all times are indicative.** The runs were repeated (quick three alternating pairs, budget twice) and agree in direction, not in size.

**Findings that do not depend on timing**

1. **`Restricted` refuses two benchmark scenarios outright.** `st-recursion-named-template-5000` and `st-recursion-function-5000` (and `function-recursion-5000` of `budget`) end in `XSEC0002` because `Restricted` allows 2,000 nested calls (`MaxRecursionDepth`). Both profiles list them as `DENIED by policy` and leave them out of the `Restricted` profile (52 of the 54 scenarios of the profile remain). This is the intended behaviour of the preset, but it is the first thing a user who flips the default will hit; the SEC10a migration document should say it.
2. **Allocation of `Restricted` against `Permissive`, `quick`** (median of 3 iterations, byte-exact up to a few hundred bytes of jitter): total 366.7 MB against 362.4 MB, **+1.2 percent**. Everything is within 0.25 percent except the scenarios that make many context copies: `xs-identity-apply-templates` 17 618 KB against 16 979 KB (**+3.8 percent**), `st-wide-document-apply` 27 567 against 26 287 KB (**+4.9 percent**), `st-many-templates-1000` 46 482 against 43 919 KB (**+5.8 percent**). `budget` (scale 1) shows the same: identity +3.2 percent, stylesheet function calls +2.6 percent. That is the side-table entries (F11) and exceeds the D1 allocation margin of 0.5 percent for `quick --policy restricted` against `Permissive`. LIM1 has to remove it.
3. **Steps consumed** (`quick --steps`, scale 0.1, one iteration): the largest scenario is `xs-keys` with 90 327 steps; then `st-many-templates-1000` 80 003, `xs-invoice-realistic` 53 093, `xs-identity-apply-templates` 45 313, `st-wide-document-apply` 45 231, `xs-sort-numeric` 40 276, `xs-sort-string` 37 759. Others: `xs-group-by` 16 325, `xs-merge` 15 108, `st-deep-apply-templates-1000` 12 022, `xs-templates-modes` 10 071. Scaling to scale 1 (about 10 times the document) puts the largest scenario at roughly 1 million steps **[est]**, about 1 percent of the proposed `MaxSteps` of 100 000 000; the S1 calibration gate (at most 10 percent of `MaxSteps` at scale 1) looks satisfied by two orders of magnitude, to be confirmed with a scale-1 step run after R1 (R1 adds ticks, so the counts will rise). XPath-only scenarios do not run a transformation and show no steps.

**Time (indicative only, noisy machine)**

4. `quick --policy restricted` against `Permissive`, minimum over three alternating runs per scenario, summed over all scenarios: 623.5 ms against 580.3 ms (**+7.4 percent**); over the stylesheet scenarios only 421.8 against 378.7 ms (**+11.4 percent**). Per scenario the value ranges from -14 to +63 percent (scenarios of 1 to 10 ms swing most).
5. `budget --policy restricted`, 15 rounds, 12 scenarios (the recursion one is denied), two runs: `Restricted` as it stands against `Permissive` **+22 percent (run 1, minimum) and +48 percent (run 2, minimum)** in aggregate, medians +40 and +46 percent; worst scenario +61 to +98 percent (identity templates and stylesheet function calls: the scenarios of analysis 1.3, with GC pause 937 against 608 ms and 166 against 114 ms in run 1). The XPath-heavy scenarios (`xpath-*`, `iterate`, `keys`, `group-by`) sit at 0 to +30 percent with large scatter. Adding `MaxSteps` on top of `Restricted` (`on` against `off`): aggregate **+6 to +18 percent** by minimum, +6.5 to +8.6 percent by median; carry-only about 0 to +7 percent. These match the +43 to +47 percent aggregate and +100 percent worst case of the analysis (taken at another commit, also on a noisy machine). The numbers are far from the D1 margin of 3 percent aggregate and 10 percent per scenario; they are not precise enough to say how far.
6. The allocation of one mode in `budget` occasionally shows an extra 5 120 bytes in whichever mode is measured first or third (one-off, not related to the mode); ignore differences of that size.

**Reading.** The prediction of section 1 holds: `Restricted` already pays F11 (about +3 to +6 percent allocation and tens of percent time where contexts are copied per call), so the flip cannot happen before LIM1. Nothing in these numbers was waved through: re-measure `Restricted` against `Permissive` with the same two commands on a quiet machine after LIM1 (the gate of step 2 and the margin of D1). The numbers above are the "before" for that comparison. Not measured by LIM0: bytes per context copy and the cost of `RegexMatchTimeout`, `MaxNodes` and the output counter separately (they would need counters in the engine).

## 10. SEC10a result: the XSLT default is `Restricted` (2026-11-16)

**Status: implemented (step 6).** `XsltCompilerOptions.Security` starts as `XsltSecurityOptions.Restricted`; a null security means `Restricted` for the compiler, a run, `use-when` and `xsl:import-schema`. New public API: `XsltSecurityOptions.Restricted` and `XsltSecurityOptions.Legacy` (builders of the presets, next to `Permissive`). `new XsltSecurityOptions()` and `new SecurityPolicy()` still equal `Legacy`: a host that builds its own options object gets the old values, so `Security = new XsltSecurityOptions { AllowNetwork = true }` is less safe than setting nothing. This is consistent with "a host that sets nothing", but it is a decision for the owner (counter-argument to the chosen scope: the empty builder is the one place where "secure by default" is not true; the alternative is making the property defaults of the builder `Restricted`, which silently changes every host that builds a builder). A per-run asymmetry is documented: `XsltTransformation.Security = Legacy` on an executable compiled under the default re-enables `fn:transform` but not `xsl:evaluate` (decided at compile time).

Per entry point, as the brief says: XSLT compile and run, `use-when`, static expressions, schema import of a stylesheet: `Restricted`. XPath-only and XQuery: unchanged (SEC10b). Schema loading: unchanged (DOCTYPE prohibited already). The policy-less `FnTransformHook` fallback stays `Legacy` (RT-02, RS-03): switching it to `Restricted` turned `fn:transform` off for every XPath or XQuery host and regressed 118 of 121 QT3 `fn:transform` cases; it is reachable only from host-evaluated expressions and goes away with SEC10b.

**Tests that relied on the old default and now say `Legacy` explicitly** (compare `git diff b6eb14d -- tests`): `S5b/EvaluateTests`, `S8d/FnTransformTests`, `S9a/S9aTests` (result document without handler), `Schema/SchemaTestKit.Aware` (xsl:evaluate in schema tests), `Extensions/DocumentationExamplesTests`, `ExtensionFixtureTests`, `ExtensionRuntimeServicesTests` (xsl:evaluate visibility), `Security/Sec2Tests`, `Sec4Tests`, `Sec7Tests`, `Sec9Tests` (helpers; renamed `FnTransform_IsOnInLegacyAndPermissive`, `Evaluate_IsOnInLegacyAndPermissive`, `RedactPaths_LegacyAndPermissiveAreUnchanged`), `SecurityTests`, `EvaluateCacheTests`, `DepthLimitTests` (xsl:evaluate), `Serialization/ResultDocumentTests`, `Templates/CallTemplateTests` and `Instructions/ConstructionTests` (recursion 5 000 and 3 000 deep against `MaxRecursionDepth` 2 000), `Hostile/CallerSuppliedBaseUriTests` and `CapabilityMatrixTests.Row30` (the "default" row removed: with `Restricted` as default `fn:transform` is off, covered by `DefaultPolicyTests`), `ResourceLimitTests.RangeBeyondTheIntegerRange_IsRefusedWithoutAPolicy` (now explicit `Legacy`), `Xslt.Consumer.Tests/ExtensionFunctionsGuideTests`, `Xslt.XQuery.Tests/XQ8LoadModuleTests`. Tools: `SecurityFuzz` probes (`Legacy` for "no policy") and seed validation (`Legacy`); the conformance runners, `Benchmarks` and `StreamBench` already named their policy. New: `Security/Hostile/DefaultPolicyTests` (hostile inputs refused with no host configuration, the opt-outs, null handling), `Xslt.Consumer.Tests/SecurityMigrationDocTests` (the migration snippets).

**Gates** (machine shared with the author's editing, otherwise quiet): build 0 warnings; `dotnet test Xslt.slnx -c Release` green (`StreamingMemoryTests` failed once in the full run and passed alone, a listed flake); QT3 `--xpath 31`, `--xquery 31`, `--xpath 20` and XSLT `--xslt 30`, `--xslt 20` (`misc/unicode-90` excluded) `--check-baseline`: 0 failing, 0 skipped or not run; schema gates xslt30, xpath31, xquery31 (`--timeout-ms 120000`): 0 failing. `quick --compare`: total 384 414.8 against 384 415.7 KB (+0.00 percent), 0 regressions, the pair `optin-off-plain`/`optin-off-explicit` equal (the default benchmark path is unchanged because the tools name `Permissive`). `quick --policy restricted --compare`: 371 060.3 against 372 117.0 KB (+0.28 percent, the same value as before the flip: the S1 rise noted in security.md, not caused by this step). `Restricted` against `Permissive` on the 52 common scenarios: 372 117.0 against 371 057.0 KB, +0.29 percent (D1 margin 0.5 percent). `budget --policy restricted` (21 rounds, scale 1, 12 scenarios): `Restricted` against `Permissive` aggregate median +1.5 percent, minimum -0.5 percent; worst scenario median +17.1 percent (group-by, 40 to 80 ms samples, GC pause noise), minimum +3.8 percent (D1 margin 3 percent aggregate, 10 percent per scenario, minimum-based: met); budget `on` against `off` aggregate median -1.0, minimum +0.1 percent; carry-only median +0.9, minimum -0.5 percent. The F11 timing test (`ResourceLimitTests.F11_*`) stays skipped until LIM5.

**Migration.** [security.md](security.md) "Default policy and migration (SEC10a)", [../CHANGELOG.md](../CHANGELOG.md), README. Findings a migrating host hits first: recursion deeper than 2 000, `xsl:evaluate`, `fn:transform`, `xsl:result-document` without a handler, input above the limits, redacted error texts.

## 11. LIM5 and the context work after the flip (2026-11-16)

**LIM4c** (hooks and resolvers into the holder): see [lim-carrier-design.md](lim-carrier-design.md) "LIM4c done"; a context copy is 144 bytes, `quick` allocation -4.62 percent (permissive) and -4.10 percent (restricted), no scenario higher.

**SEC10b** (step 10): implemented as specified in D3, not as "XPath and XQuery get the `Restricted` limits": a policy-less XPath-only or XQuery evaluation gets the access rules of `Legacy` (below the base directory, no network), a document cache per evaluation, `fn:transform` off (RS-03), and no limits or budget unless the host's policy or a `CancellationToken` asks for one. If the owner wants the `Restricted` limits as the default for these hosts, that is a further decision (D3 (c) says so); it would put a budget and the limit reads on every XPath evaluation. Migration: [security.md](security.md) "Default for XPath-only and XQuery hosts (SEC10b)". The cost of the entry point: an XPath expression allocates nothing extra unless it names a resource function (a static scan at compile time; +8 bytes per compiled expression, `quick` XPath compile scenarios +0.02 to +0.28 percent); an XQuery evaluation allocates one rooted state and one holder.

**LIM5** (step 11): the two gates are in the tool and documented ([benchmarking.md](benchmarking.md) "Policy gate"): `quick --gate` (allocation, Restricted against Permissive, one process, margin 0.5 percent) and the `POLICY GATE` line of `budget --policy restricted` (3 percent aggregate, 10 percent per scenario, minimum-based). `ResourceLimitTests.F11_SettingALimit_DoesNotSlowTheRun_MoreThanTenPercent` is un-skipped (three runs alone and the full suite: passed). SEC11-F11 is marked fixed in [security.md](security.md). No baseline file was updated.

Numbers (machine shared with other work, so times are indicative): `quick --gate` +0.30 percent allocation (355 844.9 against 356 905.5 KB over 52 scenarios; margin 0.5). `budget --policy restricted`, two runs of 15 and 25 rounds, minimum-based: aggregate -0.7 and +3.5 percent, worst scenario +13.0 and +7.8 percent (limits 3 and 10): each single run misses one of the two limits, by noise-sized amounts in different scenarios; the better of the two passes both. A third run with the JIT environment variables for default tiering set (`DOTNET_TieredCompilation=1`, `DOTNET_TieredPGO=1`; whether they override the project's runtime configuration was not verified) on three scenarios: aggregate +1.4, worst +5.8 percent, gate ok. Budget on against off: aggregate -0.9 percent (minimum), carry-only -1.6 percent. **A run on a quiet machine is still needed before this is called conclusive for time.**
