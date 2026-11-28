# Design note: the two kept values of PERF3

Required by [process.md](process.md) section 3 (no new static without a design note), because `src/Xslt.XPath/Security/AccessScope.cs` is a single-writer security file. Reviewed by an independent adversarial pass (branch `t3/perf3-review`).

## What is kept

| Static | Where | Key | Value |
|---|---|---|---|
| `_defaultBase` | `ResultDocumentInstruction.DefaultBase` | the current directory string (ordinal equality) | the base output `Uri` built from it |
| `_lastOutputRoot` | `AccessScope.OutputRootOf` | the `Uri` instance (reference equality) | the writable root derived from it |

Both are one immutable object behind a `volatile` reference, replaced as a whole. A reader takes a local copy of the reference and uses both of its fields from that copy, so there is no torn read and no lock. Neither entry holds a policy, a scope, a run or anything the stylesheet supplied.

## Why a static and not a field

The cost removed is the copying of the current directory (about ten copies per run, 20 bytes per character) that happens once per run. A field on the per-run object or on `XsltTransformation` (created per run by the host in the benchmark and in typical hosts) saves nothing. The one owner that outlives a run is `XsltExecutable`, and a field there would work for the default base; it was not chosen because (1) `OutputRootOf` lives in `Xslt.XPath`, which does not know the executable, so the constructor of `AccessScope` would need a new parameter in a security file for a saving of a few hundred bytes per run, and (2) the key of the default base is the current directory, which is itself process-wide mutable state: a memo of a pure function of process-wide state has the same scope as its input. This is the strongest counter-argument and it is a preference, not an impossibility: if the context refactor (roadmap item 3) gives the run a home for such values, move both entries there and delete the statics.

## Why it cannot leak or go stale

- **The values are pure functions of the key.** The default base is `new Uri(new Uri(dir + separator), "result")`; the root is `DirectoryOf(uri.AbsoluteUri)`. `System.Uri` is immutable (no setter; its string members are non-virtual), so equal by reference means equal by value. Because the directory is read on every call and only the construction of the `Uri` is skipped, a change of the current directory between runs or threads is picked up on the next call (tests `DefaultOutputBaseTests`).
- **The root of a path that depends on process or file-system state is never kept.** `file:///foo/out.xml` has the local path `/foo/out.xml` on Windows, and its root is the current drive plus `\foo\`. The guard `Path.IsPathFullyQualified(LocalPath)` keeps only the paths that are a function of the URI (test `AFileUriWithoutADrive_HasTheRootOfTheCurrentDriveOfEachRun`; without the guard this test fails). A path with a `~` is not kept either: `Path.GetFullPath` expands a short (8.3) name against the file system, so the root of `file:///C:/.../LONGDI~1/out.xml` changes when another directory takes that short name (found by the review: reproduced, test `ABaseOutputUriWithAShortName_IsNotKept_...`; the first version of PERF3 kept it). The cost is that a working directory or output URI given in short form is recomputed on every run, as before PERF3.
- **Links are not part of the key or the value.** The root kept is the lexical directory; `AccessScope` resolves symbolic links and junctions of the roots on the first check of each scope (`RealWrite`), so a link retargeted between runs is followed (test `AKeptRootIsNotResolved_...`).
- **Policy independence.** The root does not depend on the `SecurityPolicy`: the constructor adds it for every policy and `DenyWrite` decides by the mode (`Deny` looks only at the roots after `_writeExtraStart`). A run under one policy cannot receive a root that another policy would not have computed. A nested run (`fn:transform`, `xsl:evaluate`) takes no URI at all (`AccessScope(AccessScope caller, SecurityPolicy policy)`), so the kept values are not on its path.
- **The write root is still the current directory at the start of the run.** `RunCore` builds the scope once. The href of `xsl:result-document` is resolved against the default base again when the instruction runs; if the directory changed in between (another thread, an extension function), the target is outside the root and is denied (XSEC0001), as before PERF3.

## Accepted residual risks

- **Single entry, so a host that alternates between several `BaseOutputUri` instances (or between a default run and an explicit one) on several threads gets a miss on most scopes.** A miss costs the work of before PERF3 plus one small entry; the result is always correct (stress tests `ParallelScopesWithDifferentBaseOutputUris_...`, `ParallelDefaultBases_...`). Hosts that reuse one instance (the common case) hit.
- **Retention.** The two statics keep one `Uri` and one directory string alive, including a host's `BaseOutputUri` after the host has dropped it (a path in a memory dump, nothing else).
- **Case.** The key of the default base is compared ordinally: two directories that differ only in case are different on Linux and just a miss on Windows. Never `OrdinalIgnoreCase` (test `TheDefaultBase_IsKeyedByTheExactDirectory_...`, effective on case-sensitive file systems).

## Rules for a change here

Keep the key a value that fully determines the result; keep the entry free of policy and run state; never key by a `Uri` string for the root (the instance is cheaper and exact); a new reason to read process state (current drive, environment) in `DirectoryOf` or `FullDirectory` means the guard of `OutputRootOf` must exclude it.
