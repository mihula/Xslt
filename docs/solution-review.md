# Solution review (independent, 2026-11-16)

Status: review for the owner. No code changed. Base: commit `d134c9b` (main is one commit ahead, `c4c4742` "R2d: internalize Xslt.XPath.Ast"; where a finding concerns that commit it says so). Scope: the solution (architecture, public API plan, quality gates) and the way the work is done, then advice. It is deliberately critical: what works is named briefly in each section, the space goes to risks.

**Evidence tags.** Every finding carries one:

| Tag | Meaning |
| --- | --- |
| **V** | Verified by reading code or documents at `d134c9b` (path and line given) |
| **M** | Measured or reproduced by me with a scratch program against a Release build of `d134c9b`, public API only ([appendix A](#appendix-a-experiments)); one machine, so sizes are indicative, directions are not |
| **D** | Taken from the project's own documents, not re-measured |
| **S** | Suspicion: reasoning from the code, not confirmed |

Paths without a `src/`, `tests/`, `tools/` or `docs/` prefix are relative to the `src` project that contains the file (`Xslt.XPath`, `Xslt.Transform`, `Xslt.Schema` or `Xslt.XQuery`); line numbers are those of `d134c9b`.

What I ran: `dotnet build Xslt.slnx -c Release -warnaserror` (0 warnings, 19 s) and `dotnet test Xslt.slnx -c Release --no-build` (9,094 passed, 0 failed, 7 skipped, 70 s: XsltRunner 210, XQuery 339, Schema 746, XPath 4,109, Transform 3,690 plus the 7 skips). No conformance runner was run. What I did not review is listed in [appendix C](#appendix-c-limits-of-this-review).

## 0. Verdict in brief

1. **The engine is real and the measurement culture is good.** Baselines, a generated conformance report that classifies every non-passing test, a hostile-input suite, an allocation gate and honest "not met" statements in the documents are better than most projects have. The build is clean and the unit tests are green at the reviewed commit (M).
2. **The security model has a containment bypass under the default policy.** A stylesheet that is denied a file read gets the same file through `fn:transform` with a caller-chosen `stylesheet-base-uri`; it also works under `Restricted` when a host enables only `fn:transform` (M, 1.2 A1). Thirteen security packages, a 29-row capability matrix with one test per row and a fuzzer did not find it. My reading (S): the tests enumerate the rows of the matrix, the matrix has no row for caller-supplied base URIs, and a fuzzer has no oracle for a read that succeeds.
3. **The library is not secure by default today, and the documents say so.** Default options let a stylesheet create and replace files in the process working directory; XPath and XQuery without a policy read any local file; the secure preset bounds neither time nor memory (M, V). The flip of the defaults (SEC10) is blocked behind a cost problem whose cause is known and whose clean fix is designed but not chosen.
4. **Several costs are structural, not tuning.** Variables and the run state are found by a linear walk of a linked list (a stylesheet function call is 19 times slower with 4,000 global variables, M); every transformation starts an operating system thread (about 0.35 of 0.46 ms for a trivial run, M); sequences are fully materialised (`exists(//item)` over a million elements allocates 54 MB, M). None of the benchmark scenarios sees these.
5. **The pattern "attach state through a static side table instead of a field" is everywhere** (24 `ConditionalWeakTable` fields, 5 thread-statics, 1 `AsyncLocal`, V). It is the root of the measured 45 percent cost of limits (D). For the tables of `DynamicContext` the code comments give the reason, the byte-identical allocation rule (V, `Evaluation/DynamicContext.cs:105, 158`); for the others my reading is that parallel packages avoid touching shared files (S, 4.3).
6. **The API plan is sound in direction and wrong in order.** It internalises bottom-up before the intended surface is designed, and it freezes type shapes that pending security decisions will change. One recorded decision cannot compile as written (`ISequence` internal while `public interface IItem : ISequence`, V), and the first internalisation step on main removed a documented public feature while the test that is meant to keep the documented samples honest can still compile, through `InternalsVisibleTo` (V, by reading the commit).
7. **The gates measure a lot and guarantee less than it looks.** A baseline pass that becomes a skip is not a regression; `--update-baseline` drops regressions silently; the performance gate checks allocation only, under the permissive policy only; the W3C suites are not pinned; CI has never had a remote to run on (V).
8. **The process produces volume faster than it produces review.** 558 commits and 167 merges in 8 days (V), about 63,000 lines of engine code. Decisions meant to be frozen for 1.0 were recorded within 40 minutes of the document that asked for them (V). Root README, roadmap and API documentation comments already contradict the code (V, appendix B).
9. **Order I recommend:** stop-ship security fixes and gate hardening first (days), then the context refactor that unblocks the secure defaults, then the defaults, then the API freeze with all renames in one serialised pass, then release hardening. Cut XSD 1.1 (SC12); defer streaming validation (SC10) and further streaming shapes until a host needs them.

## 1. Architecture

### 1.1 What is sound

- One-way dependencies (`Xslt.XPath` never references `Xslt.Transform`), compile-once objects, a struct-of-arrays node tree with integer document order, items as singleton sequences. These are good, measured choices (D, architecture.md).
- One immutable `SecurityPolicy` with narrowing, checks at open boundaries, policy errors that `xsl:try` cannot catch, path canonicalisation with link resolution and a re-check after open (V, `Security/AccessScope.cs:157-203`).
- The XSD content model is a counter automaton without unfolding (V, `ContentModels/CompiledContentModel.cs:32`), which avoids the classic `maxOccurs` blow-up at validation time.
- Compiled instructions that cache at run time do take locks (V, `Evaluate/EvaluateInstruction.cs:152`, `Formatting/NumberInstruction.cs:312`).
- The documents state limits honestly: streaming tests "run the stylesheet in memory", the 3 percent budget goal is "not met", `Restricted` sets no step budget.

### 1.2 Structural risks

Ranked by what they cost the owner's goal (embeddable, secure by default, untrusted input, default path cheap).

#### A. Security model

| # | Finding | Evidence | Consequence |
| --- | --- | --- | --- |
| A1 | **`fn:transform` relocates the readable roots.** The nested run builds its own `AccessScope` from the nested executable's base URI (`XsltTransformation.cs:154`), and that base URI is the caller-supplied option `stylesheet-base-uri` (`Functions/FnTransform.S8d.cs:109, 317`). The policy is narrowed (`:155`), the roots are not inherited | **M**: under default options a direct `unparsed-text` of a sibling directory is `XSEC0001`; the same read inside `fn:transform` with `stylesheet-base-uri` pointing into that directory returns the file. Same result with `Restricted` plus only `SecurityFeatures.FnTransform`. `Restricted` as shipped is not affected (`XSEC0005`) | "A nested run can only narrow, never widen" (security.md) is false for `BaseRelative`. Under the current defaults (`Legacy`, `fn:transform` on) an untrusted stylesheet reads any local file the process can read, as text or as XML. No test or document mentions `stylesheet-base-uri` (V, grep over `tests/` and `docs/security*.md`). **Fixed** (commit "Fix nested-run containment (stop-ship)"): a nested run or compilation has the roots of its caller, no caller-supplied URI creates one; matrix row 30, `docs/security.md` "The nested-run rule" |
| A2 | **Defaults write to the working directory.** Without `BaseOutputUri` and without a handler, `xsl:result-document` resolves against the process working directory (`Serialization/ResultDocument.cs:185`), `UriPolicy.Overwrite` defaults to true (`Security/SecurityPolicy.cs:81`) | **M**: default options created a new file in the working directory and replaced an existing `existing.config` there | A host that runs a customer stylesheet with default options lets it replace files next to the application |
| A3 | **XPath and XQuery without a policy read any local file.** `PolicyAccess.PolicyRequiredWithoutHost = false` (`Security/PolicyAccess.cs:37`), legacy branch `File.OpenRead` (`Functions/QNameUriFunctions.cs:332-339`); `XQueryCompiler.Security` is null by default (`XQueryCompiler.cs:43`) | **M**: `doc()` of a file outside any base directory returned its content with no configuration | The most likely first use of the library (`XPathExpression.Compile(userText)`) is the least protected |
| A4 | **Implicit roots.** `BaseRelative` makes the directory of the stylesheet and the directory of the initial context document readable (`XsltTransformation.cs:154`) | V | A host that stores uploads of several tenants in one directory exposes every upload to every stylesheet. Roots should be what the host names, not what a document's location implies. A1 is the same mistake one level down |
| A5 | **The secure preset does not bound time or memory.** `Restricted` sets no `MaxSteps`, `WallClockTimeout`, `MaxStringLength`, `MaxSequenceLength` (`Security/SecurityPolicy.cs:190-203`); XPath-only and XQuery evaluation has no budget at all, not even opt-in (security.md, "XPath-only and XQuery use": "an XPath-only or XQuery host has no budget") | V, D | "May process untrusted stylesheets" needs a bound on CPU and memory by default. Today a host cannot bound an untrusted XQuery even if it wants to; the API review nevertheless internalises `ExecutionBudget` with the note that hosts get timeouts "through the public security limits" (api-review.md section 6), which is not true outside XSLT |
| A6 | **Any limit costs about 45 percent** on template- and function-heavy runs, because the policy is carried by a `ConditionalWeakTable` entry per context copy (`Evaluation/DynamicContext.cs:155-160, 230`) | D (limits-specialization-analysis.md, four reproductions and two A/B builds) | Blocks the secure default. Cause and cure are known; see 1.3 for my view of the chosen cure |
| A7 | **Process-wide switches.** `new XsltCompiler()` registers process-wide `fn:transform` and `fn:parse-xml` hooks (`XsltCompiler.cs:40`, `Evaluation/Hooks.cs:69, 76`); `XQueryEngine.Install(resolver)` sets two statics non-atomically and "calling it again replaces the previous installation" (`XQueryEngine.cs:16-20`); `Atomics.ImplicitTimezoneMinutes` is a public static setter (`Xdm/Atomics/Atomics.cs:14`) | **M**: a pure XPath evaluation of `transform(...)` fails with FOXT0004 in a fresh process and succeeds after an unrelated `new XsltCompiler()`; V for the rest | Behaviour of one component depends on what another component in the same process did. With `Install`, the trusted module resolver of one tenant serves another. Hard to test (state survives between tests) |
| A8 | **Process-lifetime caches fed by input.** `xsl:evaluate` caches every distinct expression text in a `Dictionary` on the compiled instruction, no bound, and compiles under the lock (`Evaluate/EvaluateInstruction.cs:42, 150-158`). The regex cache is process-wide and cleared wholesale above 512 entries (`Functions/RegexTranslator.cs:26, 54`). `LegacyDocCache` never removes entries (`Functions/QNameUriFunctions.cs:319`) | V | A long-lived `XsltExecutable` that evaluates expressions taken from documents grows without limit and no per-run limit sees it. One tenant generating patterns evicts every other tenant's compiled regexes |
| A9 | **Windows-only evidence.** The hostile file-system tests return early when not on Windows (under `tests/Xslt.Transform.Tests/Security/`: `Sec7Tests.cs:72, 83`, `Hostile/FileSystemHostileTests.cs:87, 109`); symlink tests have "nothing to test" without privilege (`Hostile/HostileSupport.cs:115-137`); the path guard reasons about UNC, device names and NTFS streams (D) | V | The usual deployment target of an embedded library is a Linux container. No run of anything on Linux is recorded |

#### B. Evaluator and data model

| # | Finding | Evidence | Consequence |
| --- | --- | --- | --- |
| B1 | **`DynamicContext` is three things at once**: the public option bag of a host (about 15 settable hooks and resolvers), the mutable focus of the evaluator, and the carrier of per-run state through three side tables (`Evaluation/DynamicContext.cs:20-281`). A copy copies about 20 fields by name plus the tables (`:225-239`) and is made per template rule, function call and pattern test | V; 73,000 to 1,200,000 copies per benchmark run (D) | Every new per-run need (policy, XQuery loader, global hook) had to be squeezed in sideways. The public shape is about to be frozen in this form |
| B2 | **Variables are resolved by name at run time by a linear walk** (`Evaluation/XPathEvaluator.cs:103-109`, `QName` equality compares strings, `Xdm/QName.cs:15`). Globals are pushed onto the same list (`XsltTransformation.cs:332-345`), and the run state itself is a "reserved variable" bound before them, so at the far end (`:218-223`); a stylesheet function call fetches it on every call (`Functions/User/UserFunctions.cs:145`), as do `current()`, `key()`, `current-group()`, `regex-group()` | **M**: per iteration, 1 / 250 / 1,000 / 4,000 global variables: function call 1.3 / 2.8 / 6.3 / 24.1 us; reference to the first global 0.13 / 0.88 / 5.5 / 31.0 us; `current()` 0.76 / 0.88 / 6.5 / 26.0 us; the control cases stay flat | Linear in the number of globals, about 6 to 8 ns per global per lookup. Real stylesheet libraries have hundreds to thousands of global parameters. The roadmap exit criterion "no known O(N^2) hot path" does not hold for N = globals times calls |
| B3 | **Sequences are materialised; nothing exits early.** `ISequence` is `Count` plus an indexer (`Xdm/Items.cs:6-10`), built into arrays (`Xdm/Sequences.cs:32-50`) | **M**, one million `<item/>`: `exists(//item)` 159 ms and 54 MB, the same allocation as `count(//item)`; `(//item)[1]` 172 ms and 62 MB; `//item[1]` 339 ms and 185 MB; `some $x in //item satisfies true()` 159 ms | Memory and time of `exists`, `[1]`, `some`, `head` grow with the document. It is also why streaming needed a separate executor (E) |
| B4 | **One operating system thread per transformation.** `Transform()` starts a thread with a 256 MB stack and joins it (`XsltTransformation.cs:84, 104-117`; also `XsltTransformation.T11.cs:64`); every nested `fn:transform` does the same. XPath and XQuery run on the caller's stack (the only `new Thread(` in `src`) | V; **M**: 5 runs used 5 different threads; a trivial transformation costs 461 us and 11 KB, a bare thread start and join 325 to 363 us, a trivial XPath evaluation 0.5 us | A floor of about 0.4 ms and one blocked caller thread per call; the project's own number is 1.2 to 2 ms per 2 KB document (D, benchmarking.md). Recursion depth differs between XSLT (256 MB) and XQuery (whatever the host thread has). A runaway recursion can commit up to 256 MB per concurrent run before the stack probe fires (S for the committed size) |
| B5 | **Per-call cost is high**: about 2 KB and 2.5 us per stylesheet function call, about 1.2 KB per template application, no tail calls (20 us and 2 KB per call at depth 100,000) | D (benchmarking.md) | The roadmap goal is "the best available processor"; there is no measurement against any other processor, so nobody knows how far that is |
| B6 | **The error model drops the namespace of an error code.** `ErrorCode` is the local name; the namespace, the "not catchable" mark and the error value are attached to exception objects through three static side tables in another assembly, with a regex heuristic for "looks like a standard code" (`Instructions/Message.cs:19-53`) | V | `fn:error(QName)` with a user namespace is only approximately right; the public exception type is about to be frozen with a string code |
| B7 | **Side tables as a habit**: 24 `ConditionalWeakTable` fields in 18 files, 5 `[ThreadStatic]`, 1 `AsyncLocal` | V (grep) | Each is hidden state with its own lifetime: invisible in a debugger, absent from copies unless someone remembers, a GC handle per entry. See 4.3 for why the process breeds them |
| B8 | **`XsltExecutable` is "immutable, thread-safe" by declaration.** It keeps the caller's mutable `XsltCompilerOptions` object (`XsltCompiler.cs:57`) and reads it at run time (`Functions/FnTransform.S8d.cs:279-281`). Concurrency evidence is one 4-thread benchmark scenario and one 8-thread XPath test (D) | V, D | Thin evidence for the central claim of the compile-once API; see section 6, item 2 |

#### C. Assembly split and packaging

- **XQuery inside `Xslt.XPath`.** The measured decision (steady state free, about 120 to 150 KB) is defensible (D). My own measurement of first use in a fresh process is 80 to 85 ms for the first XPath compile and evaluation and 320 to 375 ms for the first stylesheet compile, run and serialisation (M), so cold start is not a reason to split either. The consequence that was not drawn: **the four packages are one unit.** `Xslt.Transform`, `Xslt.XQuery` and `Xslt.Schema` are friend assemblies of `Xslt.XPath` (V, `src/Xslt.XPath/Xslt.XPath.csproj`; `Xslt.Transform` also of `Xslt.Schema`), and the API plan moves more of what they use behind that line, yet the packed nuspec declares minimum-version dependencies (M: `<dependency id="Xslt.XPath" version="0.1.0-preview.1" />`). NuGet may then unify `Xslt.Transform` 1.0.0 with `Xslt.XPath` 1.0.1, and any internal change becomes a `MissingMethodException` at run time. "Lockstep" must be enforced with exact ranges (`[x.y.z]`), or the split reduced.
- **`InternalsVisibleTo` ships tool names.** The release assembly grants its internals to assemblies named `Qt3Runner`, `XsltRunner`, `Benchmarks`, `SecurityFuzz` and the four test assemblies, unsigned (V, same file). Any assembly with one of those names is a friend. This is not a security boundary in .NET, but it makes "internal" a public contract for whoever uses the trick.
- **The name.** `Xslt.XPath` contains the data model, XPath, the XQuery engine, the security policy, the extension framework and the streaming cursor. If everything is renamed now (Q2), this is the moment to ask whether the core assembly should carry a neutral name; afterwards it cannot change.
- **Trimming and native AOT are undeclared.** No `IsTrimmable` or `IsAotCompatible` (V, the four project files), while the extension invoker compiles expression trees and reflects over host types (V, `Extensions/Invoker/DelegatePlan.cs`, `Extensions/Mapping/TypeMapper.cs:209`). The attributes that tell a consumer which entry points need dynamic code are part of the API contract and belong before the freeze.

#### D. Schema seam

The seam (twelve types in namespace `Xslt.XPath.Schema`, the interfaces among them implemented by `Xslt.Schema`) is a clean inversion and keeps untyped documents free (D). Risks: `Xslt.Transform` has a hard reference to `Xslt.Schema`, so every XSLT user installs the schema package although schema awareness is opt-in (V); security options exist a third time with duplicate enums (D, api-review.md 3.3); the XSD gate compares a count of agreeing tests per test set, so a lost test hidden by a gained one in the same set is invisible (V, `tools/XsdTestRunner/Program.cs:97-106`); compiling an untrusted schema has no budget, and the unique-particle-attribution check "explores the reachable states of the counter automaton" (`ContentModels/ContentModelAnalyzer.cs:35`), which may be large for big `maxOccurs` (S).

#### E. Streaming

The design is "windows, not a streaming evaluator": a plan builder recognises a list of instruction shapes, a textual guard refuses bodies it does not like, and everything else falls back to memory (D, streaming-execution.md). That is an honest consequence of B3, and the measured memory for the recognised shapes is good (peak working set grows 1.04 to 1.25 times for 16 times the input, D). Risks:

- **Coverage is 101 of 2,494 runnable W3C streaming tests, 4 percent** (D, streaming-execution.md section 10). The remaining refusals are "a long tail of one-off expressions". Recognising shape after shape does not converge on the roadmap row "end-to-end streaming capability".
- **Fallback is silent.** `StreamingExecution` is a `bool` (`XsltCompilerOptions.E2.cs:12`); the host learns of a fallback only after the run from `StreamingStats` or `FallbackReason` (V). For a 10 GB input a silent fallback is an out-of-memory failure in production. There is no "must stream or fail" mode and no compile-time answer.
- **The cursor is to be frozen as public API** (Q5) while roadmap rows for streaming are partial or open. Its surface exposes handle generations and XTDE3365 lifetimes (V, `Xdm/Streaming/StreamingCursor.cs:157-547`), which is implementation detail of today's executor.

#### F. Extension model

The most carefully designed public surface (typed mapping, allow-list by registration, compile-time and dynamic visibility, measured per-call cost, D). Risks: the regression of section 2.2 item 2; two public flags without effect, `SecurityFeatures.ExtensionFunctions` ("the engine does not read it", security.md) and `SecurityFeatures.Environment` ("not yet provided by the engine", `Security/SecurityPolicy.cs:46-49`) (V); reflection and expression trees (C above).

#### G. Summary by risk class

| Class | Where |
| --- | --- |
| Correctness | A1; B6; engine-evaluated assertions (3.2 hole 4); 38 places in `src` that justify behaviour by a W3C test name rather than a specification clause (V, grep), a few explicitly "relaxed for the suite" (`Streaming/Analysis/PostureSweepAnalyzer.Expressions.cs:184`) |
| Performance cliffs | B2 (globals), B3 (no early exit), B4 (small documents), A6 (limits), A8 (lock held while compiling) |
| Memory | B3, B4 (stack), A8 (unbounded cache), about 16 bytes allocated per input byte when parsing and about 1 GB peak for a 100 MB file (D) |
| API stability | B1, B6, C, E, section 2 |
| Hidden global state | A7, A8, B7 |
| Thread safety | B8, A7; five thread-statics that are correct only because a run owns its thread (B4) |
| Testability | A7 (statics between tests), B7, `InternalsVisibleTo` everywhere (2.2) |

### 1.3 On the limits cost (SEC11-F11)

The analysis document is the best piece of engineering writing in the repository: counts, unit costs, two A/B builds, stated unknowns. I disagree with its recommendation. It prefers O1z (let the `fn:transform` hook object double as the per-run carrier) over O2 (one immutable host-services object per context lineage) because O1z keeps the default path "byte-identical in allocations". That gate has become the goal. The side table was itself chosen to save 8 bytes per copy, and it costs about 45 percent of run time, 60 to 70 percent of that as GC pause (D). O2 is estimated to make every copy 64 bytes smaller, removes all three side tables of `DynamicContext`, brings XPath-only and XQuery hosts onto the fast path, and gives the evaluator one hop to per-run state, which is also the cure for the run-state lookups of B2. Do O2 directly, change the gate from "byte-identical" to "not higher", and move the run state (`RunHolder`, `CurrentHolder`, regex groups, grouping state) into the same object.

## 2. Public API plan

### 2.1 What the plan gets right

The inventory is thorough, the finding "about 75 percent of public types are accidental" is correct, fixing the friend-assembly plumbing first was the right first step, and the list of inconsistencies in its section 3 (four shapes of security options, five spellings of "result sequence", three parameter-bag styles, the exception hierarchy) is the real work.

Is "rename everything now" (Q2 = A) sound? In principle yes, and more than the document says: the library is not published ("Not published to NuGet", README.md:11; no git remote, V), so there are no users to break and the changelog deprecation notes of step 10 are ceremony. The risk of renaming is not users; it is renaming **before the shapes are settled** and then renaming again, and mass renames colliding with parallel packages.

### 2.2 Defects and risks

| # | Finding | Evidence |
| --- | --- | --- |
| 1 | **Q3 cannot compile as recorded.** "`XdmSequence` public, `ISequence` internal" while `public interface IItem : ISequence` (`Xdm/Items.cs:14`) is CS0061; `IItem` is classified Keep. Likewise "`ItemBase`: Internalize" while every public value class and `XdmNode` derive from it (`Xdm/Items.cs:64`, `Xdm/Atomics/XsValues.cs:5-174`) is CS0060. The Keep surface is full of `ISequence`: `DynamicContext.SetVariable`, `XdmMap`, `XdmArray`, `XdmFunctionItem.Invoke`, `XsltTransformation.Parameters` (a rough grep finds about 200 `public` member declarations in 63 files that mention it, members of internal types included). Replacing it with the struct `XdmSequence` boxes on every hand-over to the engine, on the default path | V |
| 2 | **Step 3 on main removed a documented feature.** `c4c4742` made `ExtensionFunctionSetBuilder.RawFunction` and `ExtensionNamespaceBuilder.RawFunction` internal (their signature exposed the AST type `SequenceType` through `FunctionSignature`, which the review had classified Keep and which is now internal). `docs/extension-functions.md:110-114` on main still documents raw functions with `new FunctionSignature([new SequenceType(...)])`, and `DocumentationExamplesTests` ("every code sample ... is compiled and run here"), unchanged by that commit, can only compile because the test assembly sees internals (`using SequenceType = Xslt.XPath.Ast.SequenceType;`, line 3). I did not run the tests at `c4c4742` | V at `c4c4742` (by reading the diff) |
| 3 | **The surface is pinned last.** The API snapshot test is scheduled "after steps 3 to 9" (api-review.md 4.2). Item 2 is what that ordering costs: no step has a reviewable public diff | V |
| 4 | **No test compiles against the public surface only**, except one README example in `XsltRunner.Tests` (the only test project without friend access, V). 68 C# blocks in 11 documents; only the extension guide is mirrored by tests, by hand and through internals | V |
| 5 | **Security type shapes are frozen before the security decisions.** Pending and shape-changing: default preset (SEC10), limit values of `Restricted`, the carrier (D1 to D6), whether XPath and XQuery get a budget and a cancellation token (A5), implicit roots (A4), the dead feature flags, the namespace of `DtdMode` and `FileAccessMode`, the builder name, the Schema duplicates. Stale API comments already ship: four members of `SecurityLimits` say "not yet enforced" (`Security/SecurityPolicy.cs:101-113`) although security.md names the tests that pin their enforcement | V |
| 6 | **Open or closed data model is undecided.** `IItem`, `INode`, `IAtomicValue` are public interfaces a host can implement, while the engine dispatches on its own sealed classes. A host node type passed as context item is neither supported nor rejected | V (interfaces), S (behaviour) |
| 7 | **Decisions were taken at the speed of the pipeline.** Review committed 10:37, plumbing 11:06, packaging 11:12, decisions for Q2 to Q7 recorded 11:12 to 11:17, AST internalised 11:23 (V, commit times). Items 1 and 2 are what that speed produces | V |
| 8 | **Q5 freezes a moving target** (E above); **Q8 keeps tool friend-assemblies in the shipped binary** (C above); `XdmFunctionItem` is now a public abstract class nobody outside can derive from (`Signature` is `internal abstract` on main), which should be said in the API rather than discovered | V |
| 9 | Smaller, all cheap now and breaking later: the executable aliases mutable options (B8); `ErrorCode` as string (B6); public records (`SecurityPolicy`, `UriPolicy`, `SecurityLimits`) get value equality that is reference equality on their list members, so two policies built separately with the same hosts or directories should compare unequal (S, not tested); `XQueryCompiler` mutates itself while `XsltCompiler` takes options (api-review.md 3.1) | V, S where stated |

Hidden reflection, serialisation: I found no reflection over the library's own types in `src` outside the extension framework, no serialisation attributes and no serialiser use (V, grep). testing.md still describes a "reflection seam (`EngineBinding.ApplySchema`)" in the runner; the code is statically typed now (V, `tools/XsltRunner/EngineBinding.cs:100`). String coupling exists in the conformance tooling (skip reasons and failure rows are matched as text) but fails closed with exit status 2 (D).

### 2.3 What I would do differently

1. **Write the target, then cut towards it.** A specification of the intended surface (the roughly 15 entry types plus the data model) with signatures and three end-to-end samples per language, decided top-down. The 10 steps then become mechanical, and section 3 of the review stops being "step 10".
2. **Pin before cutting.** Commit an API baseline (a reflection dump in a unit test is enough offline) today, and review its diff in every later step.
3. **Add a consumer test project without friend access** that builds against the packed packages and compiles every README and guide sample. It would have caught item 2.
4. **Revisit Q3.** Keep `ISequence` public as the type of the data model ("every item is a sequence" is XDM, not an implementation detail), close the hierarchy to outside implementations (an `internal` abstract member on the interface does it), and make entry points consistent: accept `ISequence`, return `XdmSequence`. Keep `ItemBase` public with a `private protected` constructor.
5. **Order by dependency:** security defaults and shapes, the context refactor (1.3), the error model and cancellation for XPath and XQuery first; internalisation steps 4 to 9 and all renames after, in one serialised pass with nothing else in flight.
6. **Do not call it frozen until someone has used it.** Three sample hosts built only from the packages (a command-line transformer, a web endpoint that runs an untrusted stylesheet under the secure preset with a time limit, a batch job over a large file) are a better API review than any inventory. Ship `0.x` previews until then.

## 3. Quality gates and conformance

### 3.1 What the gates do well

Per-test baselines in nine files (five QT3 levels, four XSLT levels) plus a count-based one for the XSD suite, a report that refuses to build when a non-passing test has no classification, three pass rates with exact denominators, `misc/unicode-90` reported separately instead of hidden, crash isolation in child processes for stack overflows, a deterministic allocation metric. Unit tests are green and fast at the reviewed commit (M).

### 3.2 Where a regression can slip through

| # | Hole | Evidence |
| --- | --- | --- |
| 1 | **Pass to skip is not a regression.** Only fail, crash and timeout of a baseline pass count (`tools/Qt3Runner/Reporting.cs:192-197`, `tools/XsltRunner/Reporting.cs:188-193`). A test that leaves the run through the support table, the skip list, a changed dependency rule or a "runner fix" only raises a printed "not run/skipped" number; exit code 0. A test set that fails to load becomes one crash row under a synthetic name, and all its baseline passes vanish the same way (`tools/Qt3Runner/Program.cs:139-142`) | V |
| 2 | **`--update-baseline` forgets regressions.** It replaces the entries of every set that ran with the new passes (`tools/Qt3Runner/Reporting.cs:181-190`, the same code in `tools/XsltRunner/Reporting.cs:177-186`); with both flags the update runs before the check (`tools/Qt3Runner/Program.cs:185-201`, `tools/XsltRunner/Program.cs:231-247`), so the check cannot fail. Refresh commits quote a total ("30,329"); a refresh that gains 70 and loses 5 looks like progress | V |
| 3 | **The same change edits engine, runner and expectations.** `tools/XsltRunner/Execution.cs` has 29 commits, `Assertions.cs` 21, `tools/Qt3Runner/Applicability.cs` 21 (V, git log). History shows a runner tolerance added by a feature package and reverted later (`b070e4b`, `cee4d13`) and "test: accept static exceptions after merge" (`83709d2`) | V |
| 4 | **The engine judges itself.** `assert`, `assert-eq`, `assert-deep-eq` and `assert-type` are evaluated by the engine under test (D, testing.md). A comparison or `deep-equal` that is too lenient produces passes | D |
| 5 | **Suites are not pinned.** testing.md clones `--depth 1`; baselines record a date and a count, not the suite commit (V, baseline file headers). A catalog change moves the gate silently | V |
| 6 | **Flakes are normalised.** The working procedure is "re-run the set alone" for a known list (`number-250*`, `si-iterate`, `sf-avg`, `regex-syntax`, `si-choose-012`, two `app-Demos` tests, `StreamingMemoryTests`) (D, orchestrator handoff notes, outside the repository). Qt3Runner retries a timeout alone with six times the budget (`tools/Qt3Runner/Program.cs:159-170`). A genuine race or a sixfold slowdown passes as load | V, D |
| 7 | **The documented gate list is four runs** (testing.md "Regression gates"); `--xquery 31`, the four schema-level baselines, the XSD suite and the benchmark gate live in other places or only in the orchestrator's notes. The schema baselines were refreshed in commits separate from the change that moved them (`ddffb0c`, `41d05c7`) | V |
| 8 | **The performance gate is an allocation gate.** Time is a warning above 2x and "informational only"; a missing scenario prints a line and passes (`tools/Benchmarks/Baseline.cs:72-101`). Every scenario runs under `Permissive` (`tools/Benchmarks/Harness.cs:129, 139`, `tools/Benchmarks/Quick.cs:63`), which is neither today's default nor the planned one. No scenario has many globals, small documents in bulk, or `Restricted`. A 45 percent CPU regression passed for that reason; B2 and B4 were never visible | V |
| 9 | **CI has nowhere to run.** No remote is configured (V, `git remote -v` prints nothing; `Directory.Build.props:10`). The workflow targets `ubuntu-latest` and excludes the conformance gates by design (`.github/workflows/ci.yml:1-4`). All gates are run by hand on one Windows machine that is often loaded by other agents (D) | V, D |
| 10 | **Tests that pass without testing.** Windows-only branches (A9); suite-dependent tests return when the suite is absent (`tests/Xslt.Transform.Tests/Streaming/FunctionCallRulesTests.cs:633-635`); six slow hostile tests (the fuzz run among them) are off unless `XSLT_SLOW_TESTS=1`, and the F11 timing test is skipped unconditionally; together they are the 7 skips of 9,101, which is honest, but nothing runs them on a schedule | V, M |
| 11 | **Friend access hides API breaks** (2.2 items 2 and 4) | V |
| 12 | **`misc/unicode-90`** (1,460 tests) is outside every gate; 8 known engine defects and 307 unresolved timeouts (D). Excluding it is right; nothing replaces it | D |

Counted as pass although not what the name suggests, all disclosed in the documents: streaming tests that run in memory (bucket G), XQuery-only error tests that pass "by accident" at the XPath levels because the XPath grammar rejects the construct, and skips removed from the "required" denominator. The headline 99.9 percent figures are therefore correct for what they define, and they say nothing about streaming, real stylesheets or performance.

### 3.3 Gaps that matter for a release

1. No real-world corpus. The one real stylesheet in the W3C suite, DocBook, is a documented failure (`tools/XsltRunner/known-failures.csv`: needs `exsl:document`). Conformance suites are thousands of ten-line cases; they do not exercise 1,500 global parameters, 200 imported modules or 50 MB inputs.
2. No reference processor. Neither results nor timings are ever compared with another implementation.
3. No Linux run of anything; no hostile-path tests for Linux.
4. No test of the public surface (2.2), no soak test (A8 would show within minutes), thin concurrency evidence (B8).
5. Holes 1, 2 and 5 above: cheap to close and they protect every later step.

## 4. Process

### 4.1 Facts

558 commits between 2026-11-09 and 2026-11-16, 187 on the busiest day, 167 merge commits, one author identity (V, git log). About 63,000 lines of engine code in 450 files, 45,000 lines of tests, 7,800 lines of tools (V). Work is cut into packages (SEC1..13, SC0..13, XQ0..10, EX0..9, T1..11, R2a..d), each given to an agent in its own worktree with a brief (design documents, files it owns, parallel packages, the cost rule, the gates); an orchestrator merges, runs the gates, refreshes baselines and keeps the handoff notes; cheaper models read, mid-size models write code, the strongest model is reserved for design documents (D).

### 4.2 What works

Small packages with written designs and task tables; "only the orchestrator updates baselines"; gates that are commands, not opinions; a stop rule in the streaming design; measured decisions (annotation storage, XQuery placement, the limits analysis). The speed is real and so is most of the output.

### 4.3 What wastes effort or risks quality

1. **Parallelism shapes the code (the causal link is S).** Packages run in parallel worktrees and are told which files they own (D). Shared hot files (`Evaluation/DynamicContext.cs` 28 commits, `XPathEvaluator.cs` 36, `XsltTransformation.cs` 37, V) are where merges hurt. What the code shows is state added around shared types instead of in them: side tables keyed by the shared object (B7), reserved variables (B2), one partial-class file per sprint (56 files with sprint tags, D). For the three tables inside `DynamicContext` the comments give a different reason, the 8 bytes (V). But several tables in `Xslt.Transform` are keyed on the assembly's own internal classes, `RunState` and `CompileContext` (V, `Accumulators/AccumulatorState.cs:17`, `Grouping/DynamicState.cs:19`, `Maps/FunctionMemo.cs:19`, `Accumulators/AccumulatorDefinition.cs:35`, `Modes/ModeDeclarations.cs:18`), where a field costs nothing; the only motive I can see is not editing the shared file. The limits plan itself says its packages "must run one after another". If this reading is right, the architecture is paying for the merge strategy.
2. **One metric became the design rule.** "Byte-identical allocations" was meant to protect the default path. It produced a choice that saves 8 bytes and costs 45 percent (1.3), and it cannot see CPU, GC handles, thread creation or lookups.
3. **Gates are re-run by everyone on a machine saturated by everyone.** The documents apologise for it repeatedly (medians vary by a factor of two; first-scenario instability; flake list). Each package runs the full conformance sets; the orchestrator runs them again; under load results flake and get re-run. This is where most of the wasted compute and most of the "noise, ignore" habits come from.
4. **Main is not always green.** "Fix build after EX4 merge" (`2ba20d7`), "fix CA2264 after merge" (`350ba7d`), a duplicate method after two merged packages, analyzer errors that appear only after semantic merges (V, D). Bisecting across those points does not work.
5. **Author, test writer, runner editor and reviewer are the same kind of mind with the same brief.** The security tests enumerate the rows of the capability matrix (one test fails when a row has no test, D), and the matrix has no row for caller-supplied base URIs; I read A1 as that blind spot carried over (S). The API review recommended, the orchestrator applied the recommendation when the owner said "do the best", and the same pipeline implemented it within minutes (2.2 item 7). Nothing in the loop is independent.
6. **Sweeps fit the suite.** The long-tail packages (XQ9a..c, SC11a..c, S8..S9) are driven by failing test names. 38 engine comments cite a test as the reason for a behaviour (V). Most are legitimate; the mechanism rewards "make this test pass" over "implement this clause", and a sweep is the kind of package that gets the least review. The handoff notes record two changes of default-path behaviour that came in with a schema sweep (D).
7. **Documents drift because they are hand-maintained per package** (appendix B). The root README still says schema awareness, extension functions and XQuery are not supported. The roadmap, "the single plan", has rows that are several packages behind.
8. **The procedure lives outside the repository.** Gate order, flake list, baseline rules and open decisions are in the orchestrator's handoff notes. A new contributor, human or agent, cannot reproduce the process from the repository.

### 4.4 A better workflow

1. **One scripted gate, one runner, one queue.** A single command (`tools/gate`) that builds, tests, runs every baseline level against pinned suites, the benchmark gate and the documentation checks, and writes a machine-readable summary. Packages run only a fast scoped subset (their unit tests and the W3C sets they touch). A merge is: rebase the package on main, run the full gate once on a quiet machine, fast-forward. Main is always green; the summary is committed with the merge so every baseline change is attributable to one package.
2. **Serialise the hot files.** Declare the five most-churned files as single-writer; packages that need them queue. Forbid new static side tables and thread-statics without a line in the design document saying why a field is impossible.
3. **Independent review as a step, not a hope.** Before each merge a reviewer with fresh context gets the diff, the public API diff and the gate summary, not the package's design conclusions. For anything that touches files, URIs, limits or dynamic code, an adversarial pass whose brief is "break it" with no access to the capability matrix. Periodically, an outsider pass like this one.
4. **A "new user" agent.** Given only the packed packages and the README, it must build the three sample hosts of 2.3. Its confusion is the API review.
5. **Decision records with a cooling period.** One short record per owner decision: options, evidence, what would change it, and for API or security defaults at least one independent objection before it is recorded. "Do the best" should produce a recommendation plus its strongest counter-argument, not an applied default.
6. **Change the cost rule's metric.** Default path: time (minimum of N on the quiet gate machine) and allocation "not higher"; opt-in feature on: a stated budget (the 3 percent of the limits work is a good one) that is gated, not just reported.
7. **Generate or lint the documents.** Status tables from data files; a check in the gate for dead links, for counts that disagree with baselines, and for XML documentation comments containing "not yet".
8. **Put the procedure in the repository** (`docs/process.md`): gate order, who may refresh which baseline, the flake list with an owner and an expiry per entry.
9. **Model allocation.** Keep cheap models for mechanical sweeps, but require a specification citation for every behaviour change in a sweep, and give security-relevant and API-shaping packages to the strongest model with an independent reviewer.

### 4.5 Order of the remaining tracks

| Order | Track | Why here |
| --- | --- | --- |
| 1 | **Stop-ship fix**: nested-run roots (A1, recommendation 1). The bound on the `xsl:evaluate` cache (A8, part of recommendation 9) is an hour of work and can ride along; the result-document default (A2) belongs to step 4 as one behaviour change | Verified, small, and A1 invalidates a documented guarantee |
| 2 | **Gate hardening**: section 3.2 holes 1, 2, 5; API baseline and consumer tests (2.3); the scripted gate | Days of work that make every later step safer; do it before more merges |
| 3 | **Context refactor**: host-services object (O2), run state out of the variable chain, globals by slot (1.3, B1, B2) | Unblocks the secure default at no cost; changes the internals of a type about to be frozen |
| 4 | **Security decisions and SEC10**: secure preset as default with time and size budgets, policy required for XPath and XQuery, explicit roots, budget and cancellation outside XSLT | All are breaking behaviour changes; they belong in the same breaking release as the renames |
| 5 | **API freeze**: target surface, steps 4 to 9, renames, error model, exact package versions, trimming attributes | Only now are the shapes known; one serialised pass |
| 6 | **Performance with product impact**: thread per run (B4), early exit for `exists`, `[1]`, `some`, `head` (B3), per-call allocation (B5); a reference comparison | After the freeze, except B4 if it changes the API (stack-size option) |
| 7 | **Release**: Linux and Windows CI with the conformance gates, real-world corpus, XML documentation, truthful README | |

**Cut or defer.** SC12 (XSD 1.1): "large", 8 XSLT and 22 XQuery tests depend on it (D, schema-design.md): cut from 1.0. SC10 (streaming validation): depends on a streaming track that covers 4 percent: defer. Streaming T5 to T7 and the default-on decision: defer; instead add a "must stream or fail" option and a compile-time report for the shapes that exist, and describe the feature as what it is. The 307 `unicode-90` timeouts, XML 1.1, HTML5 serialisation, static typing, the "remaining performance streams" (compiled evaluation, persistent maps): defer. The roadmap sentence "the best available processor in memory, throughput and robustness" should be replaced by measurable release criteria.

## 5. Top 10 recommendations

Effort: S up to two days, M up to two weeks, L more, for the current way of working.

| # | Recommendation | Expected impact | Effort | Basis |
| --- | --- | --- | --- | --- |
| 1 | **Fix nested-run containment.** A nested run (`fn:transform`, and check `xsl:evaluate` base URIs and `fn:load-xquery-module` location hints the same way) inherits the caller's resolved roots; caller-supplied URIs never create roots. Add a regression test per option that carries a URI. Then make roots explicit: only what the host names (A4) | Closes a verified read of arbitrary files under the default policy; restores "can only narrow" | S | A1 (M) |
| 2 | **Harden the baseline gates before the next merge**: pass to skip or not-run fails unless the test is on a reviewed allow-list; `--update-baseline` refuses while regressions exist (explicit accept per test); never update and check in one run; record suite commits in the baselines and pin the clones; XSD baseline per test | Regressions can no longer disappear into skips or refreshes | S | 3.2 holes 1, 2, 5 (V) |
| 3 | **Pin and test the public surface now**: API baseline file, a consumer test project without friend access that compiles the documented samples against the packed packages; restore or redesign raw extension functions | Every internalisation step gets a reviewable diff; ends false-green documentation tests | S | 2.2 items 2 to 4 (V) |
| 4 | **Replace the side tables of `DynamicContext` with one per-run host-services object (O2), move the run state into it, resolve globals by slot or dictionary.** Change the allocation gate to "not higher" | Removes the 45 percent cost of limits (D), the linear lookups (up to 19x per function call at 4,000 globals, M), three side tables; makes copies smaller; unblocks SEC10 | M to L | A6, B1, B2 |
| 5 | **Make the defaults secure in the same breaking release as the renames**: secure preset by default, with default step, time, string and sequence budgets; no file output without a handler or output root; XPath and XQuery contexts without a policy behave as restricted; a public budget and `CancellationToken` for XPath and XQuery | Delivers the owner's stated goal; today it is not met | M (after 4) | A2, A3, A5 (M, V) |
| 6 | **Re-decide the API items that do not hold and reorder the plan**: Q3 (`ISequence`), `ItemBase`, closed data model, error code with namespace, options snapshot, exact-version package dependencies, friend assemblies of tools out of the shipped build or behind a signing key, trimming attributes; steps 4 to 9 and renames after recommendations 4 and 5 | Avoids freezing shapes that are known to change and one that cannot compile | M | 2.2 (V), C (M) |
| 7 | **Make the performance gate measure what users run**: time on the quiet gate machine, the secure preset, a stylesheet with 1,000 globals, bulk small documents, first-item and existence queries; one comparison against `XslCompiledTransform` on an XSLT 1.0 subset to calibrate | CPU regressions become visible; "fast" gets a reference point | S to M | 3.2 hole 8 (V), B2 to B5 |
| 8 | **Stop creating a thread per transformation**: reuse large-stack worker threads as a first step; then run on the caller's thread with an explicit depth limit and make the large stack an option; apply one rule to XSLT and XQuery | About 0.35 ms per run and one blocked thread less; predictable recursion limits; fewer thread-statics relied upon | S (pool) to M | B4 (M) |
| 9 | **Bound or scope every cache and switch that outlives a run**: size-bounded `xsl:evaluate` cache compiled outside the lock, an LRU instead of clear-all for regexes, no `LegacyDocCache`, hooks and the XQuery engine installed per compiler or per run instead of per process. The cache bound alone is small and can ride with recommendation 1; the hooks change public shape and belong to the API pass | Removes a memory-growth path fed by documents, cross-tenant interference and order-dependent behaviour | S to M | A7, A8 (V, M) |
| 10 | **Release realism**: CI on Linux and Windows that runs the scripted gate with pinned suites; Linux hostile-path tests; a corpus of real stylesheets as smoke tests; documents generated or linted; cut SC12, defer SC10 and further streaming shapes, add "must stream or fail" | Evidence for the platforms and inputs users have; less drift; effort moved from long tails to the goal | M | 3.3, 4.3, 4.5 |

## 6. Five things I would verify first

Suspected, not confirmed. Each is cheap to check and expensive to learn from a customer.

1. **Linux.** Path containment and its tests assume Windows semantics (A9). Check on a case-sensitive file system: symlinks, `/proc/self/...`, device files, paths that differ only in case, `file://host/` forms; and whether the unit tests pass on Linux at all (the workflow has never run).
2. **One executable on many threads under stress.** The claim is by declaration (B8). Static tables keyed by `XElement` and `TemplateRule` (`Streaming/Execution/StreamPlan.cs:16, 22`), per-document caches shared between runs (`Formatting/NumberInstruction.cs:299`), lazily built key indexes and accumulator tables, `FunctionLibrary` instances that are mutable classes: run 32 threads over one executable and one shared source document for minutes, with streaming, keys, `xsl:number`, accumulators, `xsl:evaluate` and memoised functions, and compare every result.
3. **Values that outlive the run thread.** A run executes on its own thread with thread-static ambient state (implicit timezone, `xsl:iterate` stack, regex groups) and a large stack. Results handed to the host (`XdmResult.ResultSequence`, raw `fn:transform` results wrapped by `ClosedOver`, function items, lazily evaluated globals) may be evaluated later on the host's thread: without that state and on a 1 MB stack. I did not find a failing case; I did not find a guarantee either.
4. **Schema compilation as an attack surface.** No budget applies while a schema is loaded and compiled; the unique-particle-attribution check explores automaton states (`ContentModels/ContentModelAnalyzer.cs:35`), XSD patterns become .NET regexes, and schema location hints are followed "when the security options permit". Try nested particles with large `maxOccurs`, deep derivation chains and pathological patterns under `Restricted`.
5. **False passes from self-judged assertions.** Take a random sample of a few hundred baseline passes whose verdict comes from `assert`, `assert-eq` or `assert-deep-eq` and re-judge the engine's serialised result with an independent XPath implementation. A systematic leniency in comparison or `deep-equal` would show at once. The same sample gives a first comparison of results against another processor, which the project has never had.

## Appendix A: experiments

Scratch console program outside the repository, referencing the Release assemblies of `d134c9b` by path, assembly name without friend access, default JIT settings, workstation GC. Machine: 24 cores, Windows 11 (10.0.26200), .NET 10.0.13, other work possibly running. Times are the minimum of 3 to 5 rounds after 2 warm-up rounds, except the first-use numbers.

**Security defaults** (one fresh process; three sibling temp directories `site`, `secret`, `cwd`; stylesheet base URI in `site`):

| Case | Result |
| --- | --- |
| XPath 3.1 `transform(map{'stylesheet-text': ...})`, no policy, before any `XsltCompiler` exists | `FOXT0004` |
| The same after `new XsltCompiler()` elsewhere in the process | nested stylesheet ran |
| `string(doc('<secret>/secret.xml'))`, default static context, no policy | content returned |
| Default options, `xsl:result-document href='written-by-stylesheet.txt'` and `href='existing.config'`, working directory `cwd`, no `BaseOutputUri`, no handler | new file created; existing file content replaced |
| Default options, `unparsed-text('<secret>/secret.txt')` directly | `XSEC0001` |
| The same read inside `fn:transform` with `stylesheet-text`, no base option | `XSEC0001` |
| The same with `'stylesheet-base-uri': '<secret>/x.xsl'` | content returned |
| `Restricted` plus `SecurityFeatures.FnTransform`, same call | content returned |
| `Restricted` as shipped, same call | `XSEC0005` |

**Cost of a trivial transformation** (2,000 runs of a stylesheet whose named template writes one empty element):

| Measurement | Per run |
| --- | --- |
| `CreateTransformation()` plus `Transform()` | 460.9 us, 11,249 bytes |
| `new Thread(..., 256 MB)`, start, join, empty body | 362.5 us |
| The same with the default stack size | 324.8 us |
| `XPathExpression.Evaluate` of `1 + 1` | 0.49 us, 208 bytes |
| Managed thread ids seen inside five consecutive runs | five different ids, none the caller's |

**Lookups against the number of global variables** (ns per iteration; 200,000 iterations inside one XPath `for`; G globals `g0` to `gG-1`, each `select` a number, none evaluated unless referenced):

| Case | G = 1 | G = 250 | G = 1,000 | G = 4,000 |
| --- | ---: | ---: | ---: | ---: |
| Stylesheet function call `f:inc($i)` | 1,266 | 2,782 | 6,309 | 24,076 |
| Reference to the first-declared global | 127 | 879 | 5,527 | 30,964 |
| Reference to the last-declared global | 161 | 166 | 149 | 188 |
| `current()` | 759 | 875 | 6,468 | 25,957 |
| Control: `$i + 1` | 416 | 435 | 403 | 473 |

**Early exit** (document `<r>` with N empty `<item/>` children; XPath 2.0 default context; time and bytes allocated per evaluation):

| Expression | N = 100,000 | N = 1,000,000 |
| --- | --- | --- |
| `exists(//item)` | 10.0 ms, 5.8 MB | 159 ms, 54 MB |
| `(//item)[1]` | 11.5 ms, 6.6 MB | 172 ms, 62 MB |
| `//item[1]` | 47.7 ms, 19.3 MB | 339 ms, 185 MB |
| `count(//item)` | 4.1 ms, 5.8 MB | 108 ms, 54 MB |
| `some $x in //item satisfies true()` | 4.4 ms, 5.8 MB | 159 ms, 54 MB |
| `exists(/r/item)` | 4.5 ms, 5.8 MB | 208 ms, 54 MB |

**First use in a fresh process** (four processes): first XPath compile and evaluate 80 to 85 ms, second 0.15 to 0.25 ms; first stylesheet compile, run and serialise 320 to 375 ms, second 2.1 to 2.4 ms.

**Packaging**: `dotnet pack src/Xslt.Transform -c Release --no-build`; the nuspec lists `<dependency id="Xslt.Schema" version="0.1.0-preview.1" />` and `<dependency id="Xslt.XPath" version="0.1.0-preview.1" />` (minimum-version ranges).

## Appendix B: document drift found on the way

All verified at `d134c9b` unless stated.

| Where | Says | Is |
| --- | --- | --- |
| `README.md:9` | Schema awareness, host extension functions and XQuery are "not supported today" | All three are done according to the roadmap |
| `README.md:13` | "three xunit projects" | Five |
| `docs/roadmap.md:15` | "runner wiring (SC7) open" | SC7 merged (`9aff69e`) |
| `docs/roadmap.md:79-80` | Security analysis "in design", implementation "open" | SEC2 to SEC13 merged |
| `docs/roadmap.md:95, 102` | "`xsl:import-schema` raises XTSE1650"; validation step "open" | SC5, SC8, SC9 merged |
| `src/Xslt.XPath/Security/SecurityPolicy.cs:101-113`, `src/Xslt.Transform/Security/XsltSecurityOptions.cs:32` | Limits "not yet enforced" | Enforced since SEC9 and SEC12 according to security.md and its tests |
| `docs/README.md` | Index of the documents | `api-review.md` has no row |
| `docs/testing.md` (`--schema` row) | "a reflection seam ... that is a no-op until SC8" | Statically typed call; SC8 merged |
| `docs/testing.md` "Regression gates" | Four baselines | Ten baseline files in `tools/` plus the benchmark gate |
| `docs/limits-specialization-analysis.md:227` | XQuery baseline 30,195 | 30,329 |
| `docs/api-review.md:37` and `:260` | 96 AST types; 92 AST types | One of them |
| `docs/api-review.md` 1.1 | `FunctionSignature`: Keep | Internal on main (`c4c4742`) |
| `docs/extension-functions.md:110-114` (main) | Raw functions with `FunctionSignature` and `SequenceType` | Both internal, `RawFunction` internal on main |
| Six files (`Evaluation/Hooks.cs:5`, `Evaluation/LanguageFeatures.cs:4`, `Functions/FunctionModules.cs:15`, `Compilation/Scope.cs:252`, `tests/Xslt.XPath.Tests/VersionModeTests.cs:10`, `tools/Qt3Runner/Applicability.cs:99`) | Refer to `docs/xpath31-plan.md` | The file does not exist |

## Appendix C: limits of this review

- One reviewer, one working session, mostly reading. About 40 source files read in full or in the relevant part, the rest searched. Not read in depth: the schema loader and validator, the serializers, formatting, the XQuery module system, the network fetcher and the path guard, the streamability analysis, the runners' assertion code.
- No conformance runner was executed; every conformance number is the project's (D).
- The performance numbers are from one loaded Windows machine. I trust the ratios and scaling, not the absolute values.
- I did not see the security decision brief that is being written in parallel; section 1.2 A and recommendation 5 may overlap with it.
- Process facts that are not in the repository (procedure, flake list, how decisions were taken) come from the orchestrator's handoff notes and are marked D.
