# LIM1 and LIM4 carrier design (review before implementation)

**Implementation status:** LIM4a is merged (`HostServices`, main `96b60a8`). LIM4b is implemented: `XQueryLoader` and `GlobalVariables` are slots of the holder (`HostServices.XQueryLoader`, `.GlobalVariables`), `DynamicContext._hasXQueryLoader`, `_hasGlobals`, both `ConditionalWeakTable`s and the `Clone()` wrapper are deleted (`DynamicContext` has no side table any more, pinned by `HostServicesTests.NoSideTableKeyedByDynamicContext_Remains_LIM4b`), `HostServices.ForRun` takes the loader so a run with the XQuery engine still allocates one holder. A holder that a host replaces by assigning `Host` starts without a loader (the setters keep the other slots). Measured: `quick` allocation of both policies unchanged against the commit before (the quick scenarios run without the XQuery engine); the probe "OFF allocation with `XQueryEngine.Install()` equal to the run without it" was not run (installing the engine changes process-wide registries; not done inside the test suite). LIM4c is implemented (see "LIM4c done" at the end).

Status: design review, documentation only, no engine change. Code read and measured at main `3c58ac7`. Inputs: [security-decision-brief.md](security-decision-brief.md) (owner decision in section 8: D1=B D2=B D3=B D4=A D5=A D6=C S1=C R1=B R2=B R3=B), [limits-specialization-analysis.md](limits-specialization-analysis.md), [benchmarking.md](benchmarking.md).

Evidence labels: **[main]** measured on an unmodified copy of the code, **[proto]** measured on a scratch prototype of the design (real engine code, changed outside the repository, never committed; recipes in the appendix), **[code]** read in the source, **[est]** computed or estimated, not measured.

Machine: 24 cores, Windows 11, .NET 10.0.13, benchmark project settings (workstation non-concurrent GC, `TieredCompilation` and `TieredPGO` off). The machine was shared (about 18 other `dotnet` processes during the runs). Byte counts are exact and repeatable; times are the minimum over rounds and still moved by up to a factor of 1.5 between process runs, so only differences of several nanoseconds per operation are meaningful.

## 0. Decisions in brief

1. **LIM1 carrier.** `FnTransformHook` gets the internal abstract base class `RunCarrier` (fields `State`, `Budget`). `DynamicContext` gets no new field: the flag `bool _hasSecurity` becomes a mode byte `_sec` in the same slot (none, run owner, run carried, side table). A copy of a run costs one byte compare on the default path, no table lookup and no type test. Measured on the prototype: copy size 208 = 208 bytes, hook 48 = 48 bytes, bytes per run identical, `quick` inside the band in which two runs of the unmodified build differ from each other on this loaded machine (up to 1.2 KB in the stylesheet scenarios, section 1.4), and the four test projects that were run pass. The cast to the carrier stays a checked cast; `Unsafe.As` is rejected (section 6).
2. **LIM4a holder.** One immutable `HostServices` object per context lineage, reached through one field `_host` that **replaces** `_transform` (so the copy stays 208 bytes in LIM4a; the brief's "add a holder field" would have been 216). Setters are copy-on-write through `with`; a flag byte `_limited` keeps the tick and limit sites at one byte test on the default path although every copy now sees the policy (R3=B).
3. **Order.** LIM4a (hook slot, security state, `RunLimits`; security table removed), LIM4b (XQuery loader and `GlobalVariables` slots; the last two tables removed), LIM4c (the remaining eight references move; the copy shrinks to 144 bytes). Invariants per step in section 4.
4. **Predictions for the default path** are in section 5. Headline numbers, all against main: LIM1 0 bytes per copy and per run, about 13 to 18 ns less per copy made from the global context; after LIM4a 0 bytes per copy and +32 bytes per global context; after LIM4b 0 and +48; after LIM4c -64 bytes per copy (208 to 144, measured) and +112 per global context, `quick` total -4.6 percent (measured on a prototype of the end state), no scenario higher.
5. **Rejected:** a new field, a sealed wrapper carrier, `Unsafe.As`, a holder that the hook derives from, an ownership bit for in-place setter mutation, a `ForCopies` pointer, thread-static state (section 6).
6. **Riskiest assumption:** that an XSLT run can always carry its state (R3=B) without a visible change, because the holder is shared by all copies and has no cheap way to say "the global context sees it, the copies do not" other than a per-context flag. Tested cheaply here already: with `carry` forced to true on today's side table, four of the five test projects pass (8 884 tests, 0 failures; `XsltRunner.Tests` was not run). The conformance baselines were not run and remain the gate (section 7).

Three findings that change the brief's step list are collected in section 8: the size bookkeeping of step 7, the fact that the per-run delta of LIM4a and LIM4b is a few tens of bytes above zero, and that the holder does not make the entry-point state of SEC10b free.

## 1. What was measured

All numbers of this section come from a probe added to scratch copies of `tools/Benchmarks` (the assembly name `Benchmarks` has access to the internals of `Xslt.XPath`). Variants: `base` (unmodified), `lim1` (section 2), `lim1u` (the same with `Unsafe.As` in place of the checked cast), `lim1s` (a sealed wrapper carrier), `lim4` (the end state of section 3 and 4 in one step).

### 1.1 Layout of `DynamicContext` today **[main]**

Instance size 208 bytes (8 header, then offsets from the object reference):

| Offset | Field | Type | Set in an XSLT run |
|---|---|---|---|
| +8 | `ContextItem` | reference | yes |
| +16 | `Scope` | reference | yes |
| +24, +32, +40 | `_static`, `_functions`, `_namespaces` | references | `_static` |
| +48 | `DocumentResolver` | reference | yes (per run) |
| +56 | `CollectionResolver` | reference | when the host set one |
| +64 | `_serializer` | reference | never |
| +72 | `_unparsedText` | reference | yes (a singleton) |
| +80, +88, +96 | `_environment`, `_xmlParser`, `_functionItems` | references | never |
| +104 | `_transform` | reference | yes (`FnTransformHook`, one per global context) |
| +112 | `TraceHandler` | reference | never |
| +120, +124 | `Position`, `Size` | int | yes |
| +128 to +131 | `_hasXQueryLoader`, `_hasSecurity`, `InDynamicInvocation`, `_hasGlobals` | bool | |
| +132 to +135 | free padding | 4 bytes | |
| +136 | `_now` | `DateTimeOffset?`, 24 bytes | yes |
| +160 | `InvokedThroughItem` | `QName?`, 32 bytes | rarely |
| +192 | `_implicitTimezone` | `int?`, 8 bytes | rarely |

Nine of the fourteen references are per-lineage constants (the two resolvers, six hooks, the trace handler); an XSLT run sets three or four of them (`XsltTransformation.cs:214`) **[code]**. Other sizes **[main]**: `FnTransformHook` 48 bytes (`parent`, `runSecurity`, `budget`, `depth`), `SecurityState` 56, `ExecutionBudget` 72, `VarScope` 56.

### 1.2 Cost of one copy (`WithFocus` from the root context, 1 000 000 copies) **[main]**

| Root context | Bytes per copy | ns per copy (minimum, 3 process runs) | Copy sees the policy |
|---|---|---|---|
| plain (XPath-only, no policy) | 208.0 | 50 to 62 | no |
| XSLT run, `Permissive` (the default path of the gate) | 208.0 | 63 to 69 | no |
| XSLT run, a limit set (carry-only) | 240.8 | 555 to 656 | yes |
| XSLT run, `MaxSteps` (budget) | 240.8 | 624 to 925 | yes |
| XSLT run, `Permissive`, XQuery loader set | 240.8 | 772 to 872 | no |
| host `Security` set (XPath-only) | 240.8 | 789 to 925 | yes |
| `GlobalVariables` set (XQuery function body) | 240.8 | 811 to 947 | no |
| host `Security` and `GlobalVariables` | 273.5 | 1 705 to 1 843 | yes |

The rows from "XQuery loader set" down include process runs of the LIM1 builds, whose code for these modes is the unchanged table path.

Two things the analysis did not have: a side-table entry also costs 32.8 managed bytes per copy (table growth), not only time; and the default path pays 13 to 18 ns per copy for the lookup that only reads `Carry` (63 to 69 against 50 to 62 for a plain context, and 51 after LIM1 below).

### 1.3 Cost at the check sites (on a copy, 20 000 000 calls, ns minimum) **[main]**

| Root context | `TickBudget()` | `LimitChecks.MaxSequence(c)` |
|---|---|---|
| plain, or XSLT run `Permissive` | 0.6 to 1.2 | 6.7 to 10.6 |
| XSLT run, a limit set | 23.0 to 30.1 | 21.4 to 34.1 |
| XSLT run, `MaxSteps` | 14.0 to 30.9 | 16.0 to 30.2 |
| host `Security` set | about 30 | about 33 |

The limit read costs 7 to 10 ns even without a policy (`c.Security?.Limits.MaxSequenceLength` goes through a non-inlined property with a table lookup behind a flag, and returns a `long?`). It is read once per expression, not per item.

### 1.4 Bytes per run and the noise of `quick` **[main]**

A tiny stylesheet on a tiny document allocates 13 252.6 to 13 273.2 bytes per run under `Permissive` (blocks of 1 000 runs; the spread of 20 bytes is table housekeeping of other per-run side tables). Three `quick` runs of the unmodified build: the first two, minutes apart, agree in 51 of 54 scenarios and differ by 0.2 KB in three. The third, taken later in the session under different load, agrees with the first only in the 27 scenarios that run no stylesheet (XPath, parse, compile, serialize); all 27 scenarios that run a stylesheet are lower by about 1 KB (total -25.3 KB of 384 438.5 KB). So on a loaded machine `quick` cannot decide "byte-identical" for stylesheet scenarios below about 1.2 KB; [benchmarking.md](benchmarking.md) states byte-identity for an idle machine. The deterministic evidence in this document is therefore the probe (object sizes, bytes per copy, bytes per run on one thread pattern); `quick` is used as a band. The committed `baseline-quick.json` is from `3a6715e` and was not used as the base.

## 2. LIM1: the carrier (D5=A, O1z)

### 2.1 What it is

The object that every context of an XSLT run already references through `_transform` (`DynamicContext.cs:87`, copied by `CloneCore` at `:238`) carries the security state and the budget of the run. Nothing is added to the context or to the hook.

```csharp
// src/Xslt.XPath/Security/RunCarrier.cs (new, internal)
internal abstract class RunCarrier
{
    private protected RunCarrier(SecurityState? state) { State = state; Budget = state?.Budget; }
    internal readonly SecurityState? State;      // policy, caches, Carry, XsltRun (as today)
    internal readonly ExecutionBudget? Budget;   // the hook's former `budget` field, hoisted: the tick reads it in two loads
}

// src/Xslt.XPath/Security/PolicyAccess.cs: the Carry rule moves here from DynamicContext.cs:131
internal sealed class SecurityState { internal static SecurityState ForRun(SecurityPolicy policy, ExecutionBudget? budget); ... }

// src/Xslt.Transform/Functions/FnTransform.S8d.cs:17
internal sealed class FnTransformHook(XsltExecutable? parent, SecurityState? state = null, int depth = 0) : RunCarrier(state), ITransformHook
//   :26   var policy = State?.Policy ?? c.Security ?? parent?.Policy ?? SecurityPolicy.Legacy;
//   :30   Budget?.Tick();            :156  t.SharedBudget = Budget;

// src/Xslt.XPath/Evaluation/DynamicContext.cs
private byte _sec;                                     // replaces bool _hasSecurity (same byte, +129)
private const byte SecNone = 0, SecOwner = 1, SecRun = 2, SecTable = 3;
internal void SetRunCarrier(RunCarrier carrier);       // replaces SetRunSecurity (only caller: XsltTransformation.cs:215)
internal SecurityState? SecurityState { get; }         // None: null. Owner, Run: ((RunCarrier)_transform!).State. Table: table lookup
internal void TickBudget() { if (_sec >= SecRun) TickBudgetSlow(); }
```

`XsltTransformation.cs:214-215` becomes: build the context with its resolvers, then `c.SetRunCarrier(new FnTransformHook(_executable, SecurityState.ForRun(policy, run.Budget), NestingDepth))`.

Field accounting of the hook: `State`, `Budget`, `parent`, `depth` = 16 + 3 x 8 + 4 = 44, rounded to 48. Today: `parent`, `runSecurity`, `budget`, `depth` = 48. The policy is read from the state, so no field is added. **[proto]**: 48 bytes, measured. (The prototype set `State` from `SetRunSecurity` after construction; the readonly form above has the same fields and is preferred because the carrier is then immutable.)

### 2.2 The mode byte and the precedence of states

| `_sec` | Meaning | State is read from | A copy gets |
|---|---|---|---|
| `SecNone` 0 | no policy visible | (null) | `SecNone` |
| `SecOwner` 1 | global context of a run that does not carry (no limit, no budget) | the carrier | `SecNone` |
| `SecRun` 2 | context of a run that carries | the carrier | `SecRun` (one byte store) |
| `SecTable` 3 | host-set policy (`Security` setter, `EnsureSecurityState`) | the side table, as today | a table entry when `Carry`, as today |

Rules:

- The mode alone decides where the state is. The `Security` setter never writes the carrier: it writes the table and sets `SecTable`, so a policy set on a copy inside a run wins for that copy and its copies, exactly as today. This matters at `XQueryLibrary.cs:72` and `:100` (a loaded XQuery module sets `Security` on a copy when the copy shows none) and `XQueryOutput.cs:141` **[code]**. "Carrier first, table as fallback", as in the analysis prototype, would return the run's state there and ignore the assignment.
- `Security = null` clears the mode of that context only (and removes its table entry when it has one).
- `Clone` (`DynamicContext.cs:225-232`): `byte m = _sec; if (m >= SecRun) { if (m == SecRun) c._sec = SecRun; else <table path of today> }`. On the default path the global context is `SecOwner`, so a copy executes one byte compare and nothing else: no lookup (today: one `TryGetValue` per copy made from the global context), no type test, no load of the carrier.
- `TickBudget` gates on `_sec >= SecRun`. The slow path reads `((RunCarrier)_transform!).Budget` for `SecRun` and the table for `SecTable`.
- **Replaced hook.** The `TransformHook` setter (`:101`) first moves the state to the side table when the mode is `SecOwner` or `SecRun` and the hook changes, then stores the new hook. The hazard named in the brief (a replaced hook drops the state) is closed by construction, not only asserted: such a context falls back to today's mechanism. The invariant "`_sec` is Owner or Run implies `_transform` is the `RunCarrier` that holds the state" has three writers (`SetRunCarrier`, the setter, `Clone`), all in `DynamicContext.cs`.
- Limits (`c.Security?.Limits.X` at `XPathEvaluator.cs:70, 124, 246, 293, 540` and `LimitChecks.cs:13, 16, 21`) are not touched by LIM1. They get cheaper through the getter (table lookup replaced by two loads); flattening them is LIM4a (D6=C). It stays the fallback lever if the LIM1 gate misses.

### 2.3 Measured on the prototype **[proto]**

| | base **[main]** | LIM1 (checked cast) | LIM1 with `Unsafe.As` | sealed wrapper carrier |
|---|---|---|---|---|
| `DynamicContext` / per-run hook object | 208 / 48 | 208 / 48 | 208 / 48 | 208 / 48 (the carrier; the hook becomes a per-call object) |
| bytes per copy: default, limit set, budget | 208.0, 240.8, 240.8 | 208.0, 208.0, 208.0 | same | same |
| ns per copy, default path | 63 to 69 | 47 to 55 | 51 | 52 to 54 |
| ns per copy, limit set / budget | 555 to 656 / 624 to 925 | 51 to 54 / 50 to 54 (one erratic process run: 37 / 88) | 51 / 51 to 59 | 50 to 55 / 50 to 53 |
| `TickBudget` default path | 0.6 to 1.2 | 0.6 to 0.7 | 0.6 to 1.0 | 0.6 to 0.9 |
| `TickBudget`, limit set, no budget | 23.0 to 30.1 | 6.8 to 8.0 | 1.0 to 1.5 | 4.2 to 4.8 |
| `TickBudget`, budget | 14.0 to 30.9 | 5.8 to 8.6 | 4.3 to 5.1 | 4.4 to 6.3 |
| `MaxSequence` read, limit set or budget | 16.0 to 34.1 | 9.7 to 13.0 | 6.0 to 9.1 | 6.4 to 10.2 |
| bytes per tiny run, `Permissive` | 13 252.6 to 13 273.2 | 13 252.6 to 13 273.2 | | 13 260.6 to 13 281.2 |
| `quick` against the first base run | (base runs: 51 of 54 identical, later 27 of 54, see 1.4) | first prototype build: 50 of 54 identical, 4 within 0.5 KB, total -1.3 KB. Final build (the one in this table), later in the session: 27 identical, the 27 stylesheet scenarios 0.1 to 0.4 KB lower, total -3.2 KB; against the base run taken right after it: the same 27 scenarios 0.7 to 1.1 KB higher, total +22.1 KB | | not run |
| existing test suites | pass (main) | Transform 3 690, XPath 4 109, XQuery 339, Schema 746 passed, 0 failed, 7 skipped by attribute | not run | not run |

`budget` profile on the LIM1 prototype (checked cast), five scenarios (identity templates, stylesheet function calls, the three XPath scenarios), 9 rounds, loaded machine: aggregate ON +1.2 percent (median) and +0.4 percent (minimum), carry-only -2.1 and -3.6 percent, allocation ON equal to OFF in every scenario. Single scenarios moved between -22.8 and +17.9 percent (minimum-based), which is the noise of this machine, not a result.

Findings:

- **The byte-identical gate holds** at the resolution the gate has: object sizes, bytes per copy and bytes per run are equal, and `quick` differs from base no more than base differs from itself (the final build lies between two base runs). A true byte-for-byte `quick` comparison needs an idle machine and was not possible here.
- **The existing suites pass on the prototype**, including the tests that reach the precedence rule of 2.2 through the XQuery loader. `XsltRunner.Tests` and the conformance runners were not run.
- **The type test is not free.** `_transform` is typed `ITransformHook`; a cast to an abstract class is a helper call with tiering off. It costs about 5 to 7 ns per evaluator tick of a limited run (6.8 to 8.0 against 1.0 to 1.5). The analysis called it "within noise"; it is, at today's tick counts: 49 000 to 800 000 evaluator ticks per benchmark run (analysis 1.2) give 0.3 to 5 ms on runs of 60 to 700 ms, so below 1 percent in aggregate and at most about 2 percent in the tick-densest scenario **[est]**. R1 adds five tick sites (per item of quantified, filter and `!` expressions), which will raise this share until LIM4a removes the cast (4.9 ns per tick with a budget on the LIM4 prototype).

### 2.4 Tests to write first

All of these go into `tests/Xslt.Transform.Tests/Security/Lim1CarrierTests.cs` (that assembly sees the internals of both `Xslt.XPath` and `Xslt.Transform`). Tests 1 to 10 are expected to pass on main today (by reading the code; they were not written or run for this document) and pin behaviour that must not move; test 11 is red today (240.8 against 208.0 bytes per copy, measured) and is what LIM1 turns green.

1. `RunWithoutLimits_RootSeesPolicy_CopiesDoNot`: root built as `XsltTransformation.cs:214-215` does, with `Legacy` and with `Permissive`; `root.Security` is the policy, `root.WithFocus(...).Security`, `WithVariable`, `CloneWithStatic`, `ForBody` are null.
2. `RunWithLimit_EveryCopySeesTheSameState`: `MaxExpressionDepth = 500`; `ReferenceEquals(root.SecurityState, copy.SecurityState)` for a copy and a copy of a copy; `XsltRun` is true.
3. `RunWithBudget_CopiesTickTheRunBudget_Exactly`: `MaxSteps = 3`; three `TickBudget()` calls on three different copies succeed and `RemainingSteps` goes 2, 1, 0; the fourth throws `XSEC0003`.
4. `HostSetSecurity_IsCarriedByEveryCopy_AndSharesTheDocumentCache` (no hook on the context).
5. `SecurityAssignedOnACopyOfARun_WinsForThatCopyAndItsCopies_AndLeavesTheRunAlone`: for a run with and without limits. This is the precedence rule of 2.2.
6. `SecurityClearedOnACopyOfALimitedRun_ClearsOnlyThatCopy`.
7. `ReplacedTransformHook_KeepsPolicyAndBudget`: on the root of a run with `MaxSteps`, assign another `ITransformHook`; `Security` is unchanged, copies still see it, `TickBudget()` still consumes the same budget. This is the replaced-hook assertion of the brief.
8. `NestedFnTransform_IsBoundByItsOwnLimits_AndSharesTheCallersBudget` (public API, end to end): the outer run has `MaxSteps = N`, the inner stylesheet loops; `XSEC0003` is raised and the outer `RemainingSteps` reflects the inner consumption.
9. `LegacyRun_CannotLeaveItsRoots_ThroughDoc_DocAvailable_JsonDoc` (the R3 pin of the brief): `doc()` and `json-doc()` of a file outside the roots give `XSEC0001`, `doc-available()` gives false, also when the built-in loader fails.
10. `UsedPackage_HasItsOwnCarrier_AndTheSameBudget`: a function of a used package, called in a loop under a small `MaxSteps`, ends in `XSEC0003` (a second global context is built at `XsltTransformation.cs:241`).
11. `CopyOfALimitedRun_AllocatesExactlyAsMuchAsACopyOfAnUnlimitedRun`: `GC.GetAllocatedBytesForCurrentThread()` around 10 000 `WithFocus` calls, for the roots of tests 1, 2 and 3; the three numbers are equal. Today: 208.0 against 240.8 bytes per copy. Deterministic, so it can run in CI, unlike the timing test `F11_*`.

### 2.5 Gate predictions for LIM1

- `quick`: on an idle machine byte-identical in every scenario **[est: sizes, bytes per copy and bytes per run are equal]**; on a loaded machine inside the band of two base runs (up to 1.2 KB in stylesheet scenarios) **[proto]**; the zero-cost pair equal **[proto]**.
- Probe: 208 bytes per copy in the three XSLT modes; hook 48 bytes; bytes per run unchanged. **[proto]**
- `budget`: aggregate ON and carry-only within 3 percent on a quiet machine **[proto, loaded machine: +0.4 and -3.6 percent]**; no scenario above 10 percent **[est]**.
- Default path time: 13 to 18 ns less per copy made from the global context (196 000 and 400 000 such copies in the identity and function-call scenarios, analysis 1.2), so about 3 and 6 ms of 270 and 730 ms, around -1 percent **[est from proto]**.

## 3. LIM4a: the holder

### 3.1 Types

```csharp
// src/Xslt.XPath/Evaluation/HostServices.cs (new, internal)
internal sealed record HostServices                  // record for `with`; compared by reference only
{
    internal static readonly HostServices Empty = new();
    // LIM4a
    public ITransformHook? Transform { get; init; }
    public SecurityState? Security { get; private init; }
    public RunLimits? Limits { get; private init; }
    public HostServices WithSecurity(SecurityState? state, RunLimits? limits) => this with { Security = state, Limits = limits };
    // one allocation for a whole run or entry point (no chain of `with`); gains the parameters of the later steps
    public static HostServices ForRun(ITransformHook? transform, SecurityState? state, RunLimits? limits) => new() { Transform = transform, Security = state, Limits = limits };
    // LIM4b
    public IXQueryModuleLoader? XQueryLoader { get; init; }
    public Func<QName, DynamicContext, ISequence?>? GlobalVariables { get; init; }
    // LIM4c
    public Func<string, INode?>? DocumentResolver { get; init; }
    public Func<string?, ISequence?>? CollectionResolver { get; init; }
    public ISerializerHook? Serializer { get; init; }
    public IUnparsedTextResolver? UnparsedText { get; init; }
    public IEnvironmentProvider? Environment { get; init; }
    public IXmlParserHook? XmlParser { get; init; }
    public IFunctionItemResolver? FunctionItems { get; init; }
    public Action<string, ISequence>? TraceHandler { get; init; }
}

// src/Xslt.XPath/Security/RunLimits.cs (new, internal; the content of LIM3)
internal sealed class RunLimits                      // immutable; null when none of the four is set
{
    public readonly ExecutionBudget? Budget;
    public readonly long? MaxSequenceLength;
    public readonly long? MaxStringLength;
    public readonly TimeSpan? RegexMatchTimeout;     // stored already clamped (LimitChecks.cs:21-23 does it per call today)
    public static RunLimits? For(SecurityLimits limits, ExecutionBudget? budget);
}

// SecurityState after LIM4a: Policy, XsltRun, Documents, Texts. `Carry` and `Budget` are gone.

// DynamicContext
private HostServices? _host;                         // replaces _transform (+104); null means "nothing set"
private bool _limited;                               // replaces _hasSecurity (+129); invariant: _limited == (_host?.Limits != null)
internal HostServices? Host { get => _host; set { _host = value; _limited = value?.Limits != null; } }
internal RunLimits? Limits => _limited ? _host!.Limits : null;
internal SecurityState? SecurityState => _host?.Security;
internal void TickBudget() { if (_limited) TickBudgetSlow(); }      // slow: _host!.Limits!.Budget?.Tick()
public ITransformHook TransformHook
{
    get => _host?.Transform ?? TransformHookRegistry.Default ?? DefaultHooks.Transform;
    set { if (!ReferenceEquals(value, _host?.Transform)) Host = (_host ?? HostServices.Empty) with { Transform = value }; }
}
public SecurityPolicy? Security
{
    get => _host?.Security?.Policy;
    set
    {
        if (value == null) { if (_host?.Security != null) Host = _host.WithSecurity(null, null); }
        else Host = (_host ?? HostServices.Empty).WithSecurity(new SecurityState(value), RunLimits.For(value.Limits, null));   // always a new state: the documented way to start with an empty cache
    }
}
```

Sizes: the holder is 16 + 8 per slot, so 40 bytes in LIM4a (three slots), 56 in LIM4b, 120 in LIM4c **[proto: 120 measured for 13 slots; the prototype used a plain class with `MemberwiseClone`, the record form was not measured and is expected to have the same instance size]**. `RunLimits` is 72 bytes **[proto]**. `SecurityState` goes from 56 to 48 **[est]**. `FnTransformHook` returns to exactly today's shape (sealed, four fields, 48 bytes, no base class): it keeps its own `runSecurity`, so `fn:transform` never depends on what a copy shows as policy. `XsltTransformation.cs:214-216` builds the holder with one `HostServices.ForRun(...)` call and assigns `c.Host`; the per-run figures of section 5 assume that (a `with { Transform }` followed by `WithSecurity` would be two holders, +72 in place of +32).

### 3.2 Why the holder replaces `_transform` in LIM4a

The brief's step 7 adds a holder field and moves the hook fields only in step 9. That is 216 bytes per copy through LIM4a and LIM4b (the +8 bytes that SEC4b and D5 option B rejected), and it fails the step's own gate. LIM1 already made `_transform` the slot of the per-run object; LIM4a retypes that slot. The copy stays at 208 bytes in LIM4a and LIM4b and drops to 144 in LIM4c. The field type is the sealed holder, so no check site casts anything.

### 3.3 Copy-on-write, immutability, thread-safety

- **A holder is never written after construction.** All slots are init-only; every change is `with`, one allocation, and a new reference in the context that was changed. The compiler enforces it, there is no "frozen" bit.
- **A setter changes the context it is called on and the copies made from it afterwards**, never an existing copy and never the context it was copied from. That is today's observable behaviour of fields; the property tests of 3.6 pin it for all eleven public properties before the change.
- **Setting the value a slot already has allocates nothing** (reference comparison), except `Security`, which always starts a new state.
- **`_host == null` stays the representation of "nothing set".** A context without hooks and policy (the XPath-only default path, `XPathExpression.cs:61`) never allocates a holder.
- **Several fields at once is one `with`.** Engine sites use the internal `Host` property; they must not chain public setters. The sites, and how often they run **[code]**:

| Site | Runs | Today | With the holder |
|---|---|---|---|
| `XsltTransformation.cs:214-216` | per global context | 3 or 4 field stores, 1 or 2 table writes | 1 holder |
| `QueryModule.cs:56`, `:378` (`ForBody`) | per XQuery function call, per global initializer | copy plus 1 table write (`GlobalVariables`), plus 1 with a policy | copy only, the holder is shared |
| `XQueryLibrary.cs:98-100` | per call of a function of a loaded module | copy plus 1 or 2 table writes | copy plus 1 holder (`with { GlobalVariables = ..., }`), none when the caller's holder already has both values |
| `XQueryCompiler.cs:147-150` | per `Evaluate` | copy plus up to 3 table writes | copy plus 1 holder |
| `XQueryLibrary.cs:70-72` | per module load | copy plus 1 or 2 table writes | copy plus 1 holder |
| `XQueryCompiler.cs:245`, `:278-279` | per context made from an `XQueryContext` | field stores, 1 table write with a policy | 0 or 1 holder |
| `XQueryOutput.cs:140-142` | per parameter document | 2 copies, 1 table write | 2 copies, 1 holder |
| `UseWhen.cs:41` | per static expression, only with the XQuery engine installed | 1 table write | 1 holder |

  `run.Resolve` is a method group, so each of these sites creates a new delegate today; `QueryRun` should cache it in a field so that the reference comparison can skip the `with` on repeated calls.
- **Public setters used one by one allocate one holder each** (40, 56, then 120 bytes). A host that builds a context with k hooks in an object initializer pays k holders once, at set-up. No public API is added for bulk initialisation (API freeze); section 6 says why there is no ownership bit.
- **Thread-safety.** A holder is immutable, so contexts on different threads may share one. `DynamicContext` itself stays single-threaded as documented (`DynamicContext.cs:16-18`). Two things reachable through the holder are mutable and shared by all copies of a lineage: the caches `SecurityState.Documents` and `Texts` (plain dictionaries) and the `ExecutionBudget` (documented as single-threaded). Both are shared in the same way through the side table today; the holder preserves that and does not make it thread-safe. A host that evaluates copies of one policy-carrying context on several threads races on the caches today and afterwards.
- **A state attached lazily on a copy stays local to that copy** (`EnsureSecurityState`, reached from `PolicyAccess.cs:42`): with copy-on-write, as with the table today, siblings and the parent do not see it. Nothing changes in LIM4a; it is the reason SEC10b must attach at the entry points (section 8).

### 3.4 Nested runs, `fn:transform`, `xsl:evaluate`, modules

| Case | Holder | Security state (caches) | Budget | Limits |
|---|---|---|---|---|
| Top-level XSLT run | new, one per global context (one more per used package) | new, one per global context, as today | `run.Budget` | from the run's policy |
| `fn:transform` (`FnTransform.S8d.cs:153-160`) | the nested run builds its own; never the caller's | new (own document cache) | the **same** `ExecutionBudget` instance (`SharedBudget`) | from the caller's policy narrowed by the nested executable's (`NarrowedBy`) |
| `xsl:evaluate` (`EvaluateInstruction.cs:161`) | the run's (a copy of the global context) | the run's | the run's | the run's |
| `fn:load-xquery-module` in a run (`XQueryLibrary.cs:70`) | the caller's `with { GlobalVariables }` | the caller's | the caller's | the caller's |
| Function item returned by a nested run (`FnTransform.S8d.cs:211-225`) | called in the nested run's global context, so the nested holder | nested | shared instance | nested |
| XPath-only, XQuery | the host context's, or null | host-set, else none until SEC10b | none until SEC10b | from a host-set policy |

Assertion to keep in debug builds and in a unit test: `ReferenceEquals(run.Budget, run.GlobalContext.Limits?.Budget)` (`ExecContext.cs:68` is the XSLT-side home of the same budget).

### 3.5 What `Clone` does

After LIM4a: `CloneCore` copies `_host` and `_limited` with the other fields. No table access for security in any mode. After LIM4b the `Clone` wrapper (`DynamicContext.cs:225-232`) has nothing left and is deleted; `WithFocus`, `WithVariable`, `CloneWithStatic` and `ForBody` are one allocation and field copies.

### 3.6 R3=B inside LIM4a, and what changes with it

Every copy of a run shares the holder, so every copy sees the policy. Consequences to pin as tests (the first clause of LIM1 test 1 is rewritten to assert the opposite):

1. In an XSLT run `c.Security` is the run's policy on every copy, and `SecurityState.XsltRun` is true.
2. The `Security == null` branches at `XQueryLibrary.cs:72` and `:100` stop firing inside XSLT runs: a loaded module then runs under the run's own state, not under a second host-style state with `XsltRun` false. The policy object is the same (`XQueryModuleHost.cs:48`: `NarrowedBy` returns `this` for the same object) **[code]**.
3. `PolicyAccess.Effective(c)` is non-null on copies, so if the run's document resolver ever returned null, the policy-checked loader would run and not the unpoliced legacy branch (`QNameUriFunctions.cs:331-339`). One enforcement path, as R3=B intends.
4. The tick and limit sites must not start paying for this: they gate on `_limited`, which is false for `Permissive` and `Legacy` (no `RunLimits`). The five evaluator sites and `LimitChecks` read `c.Limits?.X`. Any site that still reads `c.Security?.Limits.X` stays correct but costs four loads on the default path; grep for it is part of the gate.
5. `doc-available` (`QNameUriFunctions.cs:128`) reads `XsltRun` from the state; unchanged for runs.

Tests to write first for LIM4a (`tests/Xslt.XPath.Tests/Evaluation/HostServicesTests.cs`; 1 to 3 are expected to pass on main today, by reading the code):

1. For each of the eleven public properties: set on a copy, the original is unchanged; set on the original after copying, the copy is unchanged; set before copying, the copy has it.
2. `Security` assigned twice gives two different states (empty cache each time); `doc('a') is doc('a')` holds across copies of one context with a host-set policy.
3. Nested `fn:transform`: budget instance shared, state instance different, limits narrowed.
4. A copy shares the holder (`ReferenceEquals(copy.Host, root.Host)`); setting a slot to its current value keeps the reference.
5. The allocation test of LIM1 (test 11) extended to "host `Security` set" (240.8 bytes per copy today): equal to a plain copy.
6. The rewritten R3 pin (list above, items 1 to 3).

## 4. LIM4b and LIM4c: order and invariants

| Step | Moves | `DynamicContext` | Holder | Tables left |
|---|---|---|---|---|
| LIM1 | state into the hook object | 208, `_sec` byte | (none) | security (host-set only), loader, globals |
| LIM4a | `_transform` becomes `_host`; state, `RunLimits`; R3=B | 208, `_limited` | 40 | loader, globals |
| LIM4b | `XQueryLoader`, `GlobalVariables` slots; `_hasXQueryLoader`, `_hasGlobals` and `Clone()` deleted | 208 | 56 | none |
| LIM4c | two resolvers, five hooks, `TraceHandler` | 144 | 120 | none |

Why this order. LIM4a is the only step with a semantic change (R3=B) and must be reviewable alone. LIM4b is behaviour-neutral, removes the remaining per-copy table writes (F11b for hosts with the XQuery engine, and every XQuery function call) and is what SEC10b needs for XQuery. LIM4c is a pure layout change that moves the allocation baseline, so it is last and alone: the owner rebases both baselines once.

Invariants, each with its check:

| # | Invariant | From | Check |
|---|---|---|---|
| I1 | A setter changes its own context and later copies only | all steps | property tests (3.6, test 1), green before LIM4a |
| I2 | A holder is never written after construction | LIM4a | init-only slots; no assignment to a holder member outside `HostServices.cs` (grep) |
| I3 | `_limited == (_host?.Limits != null)` | LIM4a | the only writers are the `Host` setter and `CloneCore`; debug assertion in `TickBudgetSlow` |
| I4 | `Security` and `Limits` change together | LIM4a | both slots `private init`, one method `WithSecurity` |
| I5 | One state per lineage, a new one per nested run; one budget instance across nested runs | LIM1 | LIM1 tests 2, 8; LIM4a test 3 |
| I6 | A context with nothing set has `_host == null` | LIM4a | `new DynamicContext(item).Host == null`; XPath `quick` scenarios not higher |
| I7 | No `ConditionalWeakTable` keyed by `DynamicContext` holds security state (LIM4a); none at all (LIM4b) | LIM4a, LIM4b | grep |
| I8 | A copy allocates the same in every mode | LIM1 for runs, LIM4a for host policies, LIM4b for loader and globals | the allocation test, one more mode per step |
| I9 | Public API unchanged: names, types, defaults of the eleven properties; `HostServices`, `RunLimits`, `RunCarrier` internal | all steps | API review listing; no new public member |
| I10 | The conformance baselines do not move | all steps | standing gate; for LIM4a it is also the R3 gate |
| I11 | `DynamicContext` is 208 bytes after LIM4a and LIM4b and 144 after LIM4c | per step | probe (bytes per copy); a unit test compares modes, not absolute numbers |

LIM4b specifics. Gate "with `XQueryEngine.Install()` the OFF allocation equals the run without the engine" holds per copy (208 against 240.8 today **[main]**); per run the engine still adds the loader object the run factory creates (48 bytes **[est]**), which is not a carrying cost.

LIM4c specifics. All eight accessors, `CloneCore` and the three construction sites change in one commit; the prototype needed one file plus three lines. The getters read one more field (`_host?.X ?? default`); all of them are per-call paths of `doc`, `collection`, `serialize`, `parse-xml`, `transform`, `trace`, none per item.

## 5. Predicted deltas on the default path (`Permissive`, no limits)

"Per run" means per global context (one per run, one more per used package). All deltas are totals against main, not increments over the previous step.

| Step | Bytes per copy | Bytes per run | ns per copy | Tick, limit read | `quick` |
|---|---|---|---|---|---|
| LIM1 | 0 (208) **[proto]** | 0 **[proto]** | -13 to -18 for copies made from the global context (63 to 69 down to 47 to 55) **[proto]** | unchanged (one byte test; getter unchanged for copies) **[proto]** | byte-identical on an idle machine **[est]**; inside the base-to-base band here **[proto]** |
| LIM4a | 0 (208) **[est]** | +32: holder +40, state -8 **[est]** | as LIM1 **[est]** | tick unchanged (flag byte); limit read 7 to 10 ns down to about 5 (`c.Limits` is a flag test and two loads) **[proto, end state]** | every stylesheet scenario +32 B (+0.0 KB), XPath and the rest identical **[est]** |
| LIM4b | 0 (208) **[est]** | +48: holder 56 **[est]** | as LIM1 **[est]** | unchanged | every stylesheet scenario +48 B **[est]** |
| LIM4c | -64 (144) **[proto]** | +112: holder 120 **[est]**; measured end to end on a tiny run with about 19 copies: 13 252.6 down to 12 140.6 **[proto]** | 30 to 34 against 50 to 69 **[proto, loaded machine]** | unchanged | total -4.62 percent (384 438.5 to 366 694.9 KB); stylesheet scenarios -1.1 to -18.9 percent (1 to 3 750 KB; all but the smallest scenario, `xs-number-any`, far outside the 1.2 KB band); XPath scenarios -0.1 KB (one context each); 13 scenarios identical (parse, compile, serialize); none higher **[proto]** |

Reasoning:

- LIM1 removes one table lookup per copy made from the global context and one table write per global context; it adds nothing. The mode byte lives in the byte `_hasSecurity` had.
- LIM4a swaps one reference for another in the copy and one flag for another. Per run it allocates the holder (40) and saves 8 in the state. The side-table write per global context was already gone in LIM1.
- LIM4b adds two slots to the holder (16 bytes). With the XQuery engine installed, or inside XQuery function bodies, a copy drops from 240.8 to 208 bytes and from about 800 ns to about 50 **[main for the before value, est for after]**.
- LIM4c removes eight references from the copy and adds them to the holder: break-even at two copies per global context. The smallest real run makes more (the tiny probe run: about 19).
- Time on the default path after LIM4c: a copy is 64 bytes smaller and initialises eight fields fewer; 20 to 35 ns less per copy **[proto]**, with 73 000 to 1 200 000 copies per benchmark run (analysis 1.2) that is 2 to 40 ms per run, about 1 to 5 percent **[est]**. Not gated (time is informational in `quick`).

On the limited path (not the default today, the default after SEC10a) **[proto]**: a copy 208 bytes and about 51 ns after LIM1 (today 240.8 bytes and 555 to 925 ns), 144 and about 31 ns after LIM4c; an evaluator tick 5.8 to 8.6 ns after LIM1 and 4.9 after LIM4a (today 14 to 31); a limit read 10 to 13 ns after LIM1 and about 5 after LIM4a (today 16 to 34). One `RunLimits` (72 bytes) per limited run from LIM4a.

Not on the default path of the gate, but visible to hosts **[est]**: a context configured through public setters allocates one holder per changed property from LIM4a on (for the properties moved so far). After LIM4c a context with one resolver costs 144 + 120 = 264 bytes (208 today), with two set one by one 384; a context with none costs 144.

## 6. Rejected alternatives

| Alternative | Why not |
|---|---|
| A new field for the state in LIM1 (O1) | +8 bytes on every copy of every run (208 to 216), rejected by D5; needed by nothing, since the mode byte fits in existing padding and the carrier is already referenced |
| "Carrier first, table as fallback" without a mode (the analysis prototype) | A `Security` assigned on a copy inside a run would be ignored (`XQueryLibrary.cs:72`, `:100`); also a type test on every `Clone` |
| `Unsafe.As<RunCarrier>(_transform)` under the mode invariant | Fastest (tick 1.0 to 1.5 ns against 6.8 to 8.0 **[proto]**), but a broken invariant becomes type confusion in the code that carries the security state, where the checked cast throws. The 5 to 7 ns are on the limited path only, are below 2 percent of any benchmark scenario **[est]**, and disappear in LIM4a |
| Sealed wrapper `RunCarrier : ITransformHook` that delegates to the hook | Exact-type cast, tick 4.2 to 4.8 ns **[proto]**. Either a second object per global context (+48 bytes per run), or the hook turns into a per-call object behind a delegate, which was prototyped: still +8 bytes per run (measured, not traced to an object) and more code in `FnTransform.S8d.cs`, for 2 to 3 ns on a temporary path |
| LIM4a as "add `_host`, move the hooks later" (the brief's step 7) | 216 bytes per copy through two merges; fails its own gate |
| The hook derives from the holder (unsealed `HostServices`) so that LIM4a allocates no extra object | Keeps the coupling D6 removes; saves 24 bytes per run once |
| Ownership bit so that a setter may write its own unshared holder in place | Needs a write to the source context (or to the shared holder) on every `Clone`; the second is a contended write when contexts on several threads share a holder. Saves at most (k - 1) holders once per host-configured context. Immutability by construction is worth more |
| `ForCopies` pointer in the holder (O2 as written) to keep "copies do not see the policy" | Not needed with R3=B. If R3 has to stay at A, a per-context flag byte in the free padding does the same without a second holder (section 7) |
| Keep `Carry` and the two modes after LIM4a | Two enforcement paths, the weaker one resting on an inference (brief R3); the dry run of section 7 found no dependence on it |
| `RunLimits` already in LIM1 | Would add a field to the hook (56 bytes) or a third load to the state; LIM1 meets its gate without it **[proto]** |
| Read limits and budget through `_host?.Limits` without a flag byte | Two loads and two null tests at every tick site of the default path, where today there is one byte test; "zero by construction" is cheaper to argue than "measured as equal" |
| Thread-static or `AsyncLocal` state, static settings, generic specialisation | Rejected in the analysis (O3, O6, O7); nothing measured here changes that |
| Do LIM4c first (largest gain) | It moves the baseline and touches every accessor; doing it before the semantic step would mix a 4.6 percent allocation change with the R3 change in one review |

## 7. Riskiest assumption, and the cheap test

**Assumption.** An XSLT run can carry its state to every copy (R3=B) without any visible change. LIM4a depends on it: the holder is shared by the global context and all copies, so "only the global context sees the policy" (today's non-carrying mode, kept by LIM1 through `SecOwner`) has no representation in the holder itself. The brief records that the safety of today's non-carrying mode rests on an inference without a test; the same is true in the other direction for what copies do once they see the policy (`PolicyAccess.Effective`, the `Security == null` branches of the XQuery loader, `doc-available`).

**Cheap test, before any holder code.** Change one expression on main: `DynamicContext.cs:131`, pass `true` for `carry`. That is R3=B on the existing side table: slow, but semantically what LIM4a will do. Then run the suites and the conformance runners.

**Done here for four of the five test projects** (scratch copy of the whole repository at `3c58ac7` with that one change) **[proto]**:

| Suite | Passed | Failed | Skipped |
|---|---|---|---|
| `Xslt.Transform.Tests` | 3 690 | 0 | 7 (skipped by attribute: long-running probes and the timing test `F11_*`) |
| `Xslt.XPath.Tests` | 4 109 | 0 | 0 |
| `Xslt.XQuery.Tests` | 339 | 0 | 0 |
| `Xslt.Schema.Tests` | 746 | 0 | 0 |

`XsltRunner.Tests` (the fifth test project) was not run.

**Not done:** the conformance baselines (XSLT 2.0 and 3.0, QT3, XQuery, schema levels). They run under `Legacy` and `Permissive`, the two policies whose copies change from "no policy" to "policy", so they are the real test. LIM4a should start with this dry run as its first commit on the branch (not merged): if a baseline moves and the cause is not a bug, R3 stays at A and LIM4a keeps the visibility per context, as a flag byte in the free padding next to `_limited` (`_seesPolicy`, copied like `_sec` today; zero bytes, the holder design is otherwise unchanged).

**Second risk, already tested.** LIM1's "byte-identical" claim and the cost of the type test were the open points of the analysis prototype (it compared KB, and called the cast noise). Both are measured in 2.3: bytes hold, the cast costs 5 to 7 ns per evaluator tick of a limited run. What is still unproven is the 3 percent time gate on a quiet machine; the one `budget` run here (+0.4 percent minimum-based, five scenarios) had single scenarios off by 20 percent in both directions.

## 8. Corrections to the step list of the brief

1. **Step 7 (LIM4a), size.** "Holder field" must read "the holder replaces `_transform`"; otherwise the copy is 216 bytes until step 9.
2. **Steps 7 and 8, gate wording.** "`quick` not higher in any scenario" cannot hold to the byte: LIM4a adds 32 and LIM4b 16 bytes per global context **[est]**, so every XSLT scenario is reported as changed by +0.0 KB. This is 6 to 35 times below the run-to-run difference of an unchanged build on this machine (0.2 to 1.2 KB, section 1.4) and more than 100 times below the tool's floor (4 KB); on an idle machine it would show as +0.0 KB in every stylesheet scenario. Proposed wording: no scenario above the floor of the tool, bytes per copy unchanged at 208 (probe), bytes per run within +48 of main (probe). Step 9 then is "lower in every scenario that runs a stylesheet".
3. **Step 2 (LIM1), files.** Also `XsltTransformation.cs:214-215` (constructor arguments of the hook) and the `TransformHook` setter; `PolicyAccess.cs` only receives `SecurityState.ForRun`.
4. **Step 10 (SEC10b), cost.** The holder makes carrying a state free; it does not make having one free. Attaching a state at the entry points to a context that has no holder allocates a holder and a state per evaluation: 120 + 48 bytes after LIM4c against a context that shrank by 64, so about +104 bytes per XPath evaluation with a fresh context **[est]**, which fails "XPath quick scenarios not higher" by that amount (the smallest XPath scenario allocates 320 KB). A lazy state cannot be shared from a copy back to its lineage (3.3). SEC10b needs its own design for this; one direction is to attach only when the compiled expression statically contains a resource function or a dynamic function lookup. Not designed here.
5. **Line numbers** in the brief are one or two off at main `3c58ac7`: the run's context is built at `XsltTransformation.cs:214-216`, the nested run at `FnTransform.S8d.cs:153-160`.

## 9. Not measured, and where this could be wrong

- **Times.** Loaded machine; minimum of 7 or 9 rounds; `TieredCompilation` and PGO off as in the benchmark project. With default tiering the cast and the null tests may cost differently. Nothing here replaces the `budget` gate on a quiet machine.
- **LIM4a and LIM4b as separate steps were not prototyped.** The `lim4` prototype is the end state (all thirteen slots, `RunLimits`, R3=B) in one change; the per-step numbers of section 5 for LIM4a and LIM4b are derived from the layout. The prototype keeps `SecurityState` at 56 bytes and uses a plain class with `MemberwiseClone` for the holder.
- **Test coverage of the prototypes.** The LIM1 prototype (checked cast) was run through four test projects (2.3); the `Unsafe.As`, sealed-carrier and `lim4` prototypes were run through the benchmarks and the probe only, so the LIM4 end state is unverified for behaviour. The R3 dry run is a separate one-line variant. `XsltRunner.Tests` and the conformance runners were run for none of them.
- **`quick` byte-identity** could not be established on this machine for stylesheet scenarios (band of about 1.2 KB between base runs); the claim "LIM1 is byte-identical" rests on equal object sizes, equal bytes per copy and equal bytes per run in the probe.
- **The sealed-carrier variant** shows +8 bytes per run that were not traced to an object.
- **Conformance baselines** were not run for any variant.
- **XQuery paths** (`ForBody` per function call, `XQueryLibrary.cs:98-100`) are covered by the probe's `GlobalVariables` and host-`Security` modes, not by an XQuery benchmark; `quick` has no XQuery scenario, so its gate cannot see LIM4b's main benefit or a mistake there. LIM0 or LIM4b should add one.
- **`Restricted` itself** was not measured (LIM0 does that). The limited modes here are `Permissive` plus `MaxExpressionDepth` and `Permissive` plus `MaxSteps`, as in the `budget` profile.
- **Record form of the holder**: instance size and the cost of `with` are expected to equal the prototype's clone (one allocation of the same size); not measured.
- **Evaluator tick counts and run times per scenario** used for the percentage estimates are from analysis 1.1 and 1.2 (older commit), not re-counted.

## Appendix: scratch experiments (not committed)

Session scratchpad, outside the repository: `base` (copy of `src`, `tools/Benchmarks`, `Directory.Build.props` at `3c58ac7`, plus `Probe.cs` and a `probe` command), `lim1`, `lim1u`, `lim1s`, `lim4` (the variants of section 1), `r3` (whole repository with `carry` forced to true), `r3lim1` (whole repository with the `lim1` sources, for the test suites).

- `probe`: sizes by allocating 4 096 uninitialised instances; field offsets through a dynamic method (`ldflda` minus the object reference); bytes and time per `WithFocus` copy for eight kinds of root context (1 000 000 copies, 9 rounds); `TickBudget()` and `LimitChecks.MaxSequence(c)` on a copy (20 000 000 calls, 7 rounds); bytes per run of a tiny transformation (5 blocks of 1 000 runs, `GC.GetTotalAllocatedBytes`).
- `quick --out` per variant, then `compare-quick base.json variant.json`.
- `lim1`: about 25 changed lines in `DynamicContext.cs` (mode byte, `SecurityState`, `SetRunSecurity`, `TickBudget`, `Clone`, the `TransformHook` setter), 5 in `PolicyAccess.cs` (`RunCarrier`), 4 in `FnTransform.S8d.cs`.
- `lim4`: `DynamicContext.cs` (holder class, eleven accessors, `CloneCore`), `LimitChecks.cs` (`RunLimits`, three readers), five sites in `XPathEvaluator.cs`, three lines in `XsltTransformation.cs`.
- `r3`: `DynamicContext.cs:131`, `policy.Limits.HasEvaluationLimits || budget != null` replaced by `true`; `dotnet test` on the three test projects.

## LIM4a done

Implemented on main `ca880e6` (D5=C: LIM1 skipped, LIM4a directly). Branch note: sections 2 (LIM1) is not implemented; the prediction column "LIM4a" of section 5 assumed LIM1 had already removed the per-run side-table write, so it is compared below with that difference named.

**What changed.** `HostServices` (internal sealed record, copy-on-write, reference equality) in the field `_host` of `DynamicContext`, replacing `_transform`; `_limited` replaces `_hasSecurity` (same byte). `SecurityState` lost `Carry` and `Budget` (policy, `XsltRun`, caches remain); `RunLimits` (budget, sequence and string length, clamped regex timeout; null when none is set) is the flat form the five evaluator sites and `LimitChecks` read through `c.Limits`. The security `ConditionalWeakTable` is gone (grep: only the XQuery loader and `GlobalVariables` tables remain, LIM4b). An XSLT run builds one holder (`HostServices.ForRun`) per global context; a nested `fn:transform` run builds its own holder and state and shares the budget instance through `SharedBudget`. The single roots mechanism (`AccessScope`, `RootedSecurityState`) is untouched. No public API change (ApiSurface baseline unchanged).

**Two decisions the design could not make (it predates the roots mechanism of `ca880e6`).**
1. `SetRootedSecurity` and `ShareSecurityOf` keep the budget the context already ticks (the budget used to live in the replaced state, so a replacement dropped it).
2. R3=B made the `Security == null` branches of `XQueryLibrary` (module root, module function) stop firing inside XSLT runs, which would have given module code the weaker static-base-URI scope. They now test `NeedsRoots(c)`: no state, or only the state of an XSLT run. Test `Lim4aXsltModuleTests` pins it; on main the same test fails for contexts that carried a run state (a limited run: module `declare base-uri` outside the roots could read outside them). In a real XSLT run a module cannot reach `doc` or `json-doc` at all (the XSLT variants need the run variables, XTDE1360, unchanged), so this is defence for hand-built contexts and a latent hole closed, not a visible change.

**Tests first.** `Lim4aRunTests` (Transform.Tests, LIM1 list 1 to 11 adapted), `HostServicesTests` (XPath.Tests, properties, state identity, holder sharing, limits), `Lim4aXsltModuleTests` (XQuery.Tests). Run on main before any change: all pass except the intended R3 rewrite of test 1, the allocation tests (host `Security`: 277 against 208 bytes per copy, red; limited run: 269 against 208 when run alone, but green on main when the whole class runs, because the side table reuses freed entries after GCs, so that test is only deterministic after the change) and `Lim4aXsltModuleTests` (2 of 5 policies fail on main). After the change all are green.

**Measured against main (`quick`, 54 scenarios, two rounds each, back to back, quiet machine).**

| | Predicted (section 5) | Measured |
|---|---|---|
| Bytes per copy, default path | 0 (208) | 0: no scenario moves except through per-run bytes; allocation tests equal (host `Security`, limits, budget = plain copy) |
| Bytes per run, `Permissive` | +32 (holder +40, state -8) | **-992** in every stylesheet scenario (-736 `optin-off-*`, -1 520 `xs-keys`), total -0.01 percent. Not +32 because LIM1 was skipped: main still pays the per-global-context side-table write (about 1 KB of table housekeeping), which the holder removes. Favourable and explained, but not the predicted number |
| Bytes per run, `Restricted` | (not predicted) | -920 per run; `st-many-templates-1000` -2 624 816 (-5.5 percent), `xs-identity-apply-templates` -654 704 (-3.6 percent): copies no longer write side-table entries; total -0.86 percent |
| Time, default path (`Permissive`) | not higher | sum of minimum times -0.4 percent (stylesheet scenarios -0.3 percent); single scenarios move -36 to +24 percent between two runs of the same build, noise |
| Time, `Restricted` | (not predicted) | sum of minimum times -13.0 percent (stylesheet scenarios -21.2 percent) |
| Zero-cost pair | equal | equal (6 255.7 KB both, `permissive`) |
| `budget --policy restricted` (SEC11-F11) | aggregate near 0 | main: ON +7.8 percent median, carry-only +4.5, worst scenario +22.7 (+40.2 minimum), `Restricted` against `Permissive` +38.8; LIM4a: ON -1.9, carry-only -1.6, worst +2.6, `Restricted` against `Permissive` +1.3 percent (D1 margin 3 percent aggregate, 10 per scenario: met) |

Gates: build `-warnaserror` 0 warnings; `dotnet test Xslt.slnx` all green (Transform 3 896 passed 7 skipped, XPath 4 126, XQuery 387, Schema 746, ApiSurface 5, Consumer 57 passed 5 skipped, XsltRunner.Tests 230); XSLT 3.0 and 2.0 (`--exclude-set misc/unicode-90`), QT3 XPath 3.1 and 2.0, XQuery 3.1 `--check-baseline`: 0 regressions in the clean sequential run (an earlier run with two gate scripts in parallel showed `si-choose-012` and `app-Demos/currencysvg` as timeouts under load; both pass alone).

## LIM4c done

The two resolvers (`DocumentResolver`, `CollectionResolver`), five hooks (`Serializer`, `UnparsedTextResolver`, `EnvironmentProvider`, `XmlParser`, `FunctionItemResolver`) and `TraceHandler` are slots of `HostServices`; `DynamicContext` has exactly one reference field for host services (`_host`), no hook, resolver or table field. A setter that is given the value the slot already has allocates nothing. `HostServices.ForRun` takes the document resolver, the collection resolver and the unparsed-text resolver, so an XSLT run still allocates one holder per global context (`XsltTransformation.NewGlobalContext`). Pinned by `HostServicesTests.AllHooksAndResolversLiveInTheHolder_NoHookFieldOnTheContext_LIM4c` (reflection), `CopyOfAContextWithEveryHookAndResolverSet_AllocatesAsMuchAsACopyOfAPlainContext_LIM4c` and two setter tests.

Measured (`quick`, allocation exact): a context copy is 144 bytes (208 before). `quick` permissive 384 440.1 KB to 366 695.7 KB (-4.62 percent, the predicted value), `quick --policy restricted` 372 140.1 to 356 898.0 KB (-4.10 percent); 0 regressions, no scenario higher, 13 scenarios identical, zero-cost pair equal (5 940.6 KB both). Every XPath evaluation in `UntypedAllocationTests` allocates 128 bytes less (two contexts); the expected numbers there were lowered by 128. The ApiSurface baseline gained three lines (`TraceHandler`, `DocumentResolver`, `CollectionResolver` of `DynamicContext`): the signatures are unchanged; the dump skips compiler-generated auto-properties and now sees these three because they have explicit accessors. The owner rebases both quick baselines (`baseline-quick.json`, `baseline-quick-restricted.json`).
