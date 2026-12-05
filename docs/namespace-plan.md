# Namespace consolidation, second pass (NS2): target layout and work plan

Status: **planned, to be executed now by a later step** (owner decision 2026-11-20: no release exists yet, so do it before one does). This document is the brief for that step; it changes no code. Roadmap task: NS2 in [roadmap.md](roadmap.md), section "Next / deferred". It continues NS1 (2026-11-18, [api-review.md](api-review.md) section 10), which reduced the public namespaces to one entry namespace per package.

## 1. Where the public namespaces stand today

Measured from `tests/Xslt.ApiSurface.Tests/api-baseline/*.txt` (public top-level types; nested types not counted; 134 types in all):

| Assembly (package) | Public namespace | Public types |
| --- | --- | ---: |
| `Xslt.XPath` | `Xslt.XPath` (evaluation, security, extensions, errors, `StaticNamespaces`) | 42 |
| | `Xslt.XPath.Xdm` (data model, `XdmTreeBuilder`, atomic `Xs*` types) | 41 |
| | `Xslt.XPath.Xdm.Streaming` | 3 |
| | `Xslt.XPath.Serialization31` | 1 (`SerializationParameters`) |
| `Xslt.XQuery` | `Xslt.XQuery` | 10 |
| `Xslt.Transform` | `Xslt.Transform` | 18 |
| `Xslt.Schema` | `Xslt.Schema` | 19 |

Seven public namespaces. No two public types of the four assemblies share a simple name (the only duplicates are the nested `Builder` types of `StaticContext`, `XdmMap`, `XdmSequence`), and no public type is named like a namespace segment (`Xslt`, `XPath`, `XQuery`, `Transform`, `Schema`, `Xdm`, `Streaming`).

Number of `using` lines a typical host needs (measured from the four sample hosts, which compile against the packed packages only):

| Host | Today (lines) | Namespaces |
| --- | ---: | --- |
| XSLT: run a stylesheet on a file, read the text | 3 | `Xslt.Transform`, `Xslt.XPath` (error type, policy), `Xslt.XPath.Xdm` (input document) |
| XPath only | 2 | `Xslt.XPath`, `Xslt.XPath.Xdm` |
| XQuery | 3 | `Xslt.XPath`, `Xslt.XPath.Xdm`, `Xslt.XQuery` |
| Schema validation plus XSLT plus streaming (`SchemaHost`) | 4 | `Xslt.Schema`, `Xslt.Transform`, `Xslt.XPath.Xdm`, `Xslt.XPath.Xdm.Streaming` |

## 2. Target layout

Principle: the namespace names what a host does, not which assembly or which internal layer a type lives in (a namespace may span assemblies; NS1 already dropped "namespace equals folder"). Two public namespaces:

| Namespace | Contents | Public types after |
| --- | --- | ---: |
| `Xslt` | everything a host calls or configures, from all four packages: compilers, executables, options, transformation, result, contexts, `XPathExpression`, security policy and builder, limits, features, extension function builders, the error family (`XPathErrorException` and children, `XsltStaticException`, `XsltDynamicException`, `SecurityPolicyException`), `SerializationParameters`, schema loading and validation (`XsdSchemaCompiler`, `XsdSchemaSet`, `XsdValidator`, ...), `XQueryCompiler` and friends | 90 (42 + 1 + 18 + 10 + 19) |
| `Xslt.Xdm` | the data model a host reads and builds: `INode`, `IItem`, `ISequence`, `XdmSequence`, `XdmMap`, `XdmArray`, `XdmTreeBuilder`, `XdmDocument`, `XdmNode`, `QName` and the atomic `Xs*` types, plus the three streaming cursor types (`Xslt.XPath.Xdm.Streaming`) | 44 (41 + 3) |

What moves where (public types only; the internal types of every old namespace stay exactly where they are, so `InternalsVisibleTo` tests, the folders and the git history are untouched, as in NS1):

| Old namespace | New namespace |
| --- | --- |
| `Xslt.XPath` | `Xslt` |
| `Xslt.XPath.Serialization31` | `Xslt` (`SerializationParameters`; the clash that kept it apart in NS1 is gone because the XSLT record is internal `OutputParameters`) |
| `Xslt.Transform` | `Xslt` |
| `Xslt.XQuery` | `Xslt` |
| `Xslt.Schema` | `Xslt` |
| `Xslt.XPath.Xdm` | `Xslt.Xdm` |
| `Xslt.XPath.Xdm.Streaming` | `Xslt.Xdm` |

What stays: the assembly and package names (`Xslt.XPath.dll`, `Xslt.Transform.dll`, ...), the folders, all internal namespaces (`Xslt.XPath.Functions...`, `Xslt.Transform.Static...`, `Xslt.Schema.ContentModels`, ...), the test project namespaces.

**Rule of thumb after the pass:** `using Xslt;` is enough for a host that compiles, runs and serializes (`XsltCompiler`, `XsltExecutable.Transform(Uri | Stream)`, `XdmResult.Serialize()`, policy, errors, schema loading, XQuery, XPath evaluation); add `using Xslt.Xdm;` when the host reads or builds nodes and typed values (`XdmTreeBuilder.Load`, `INode`, `XdmSequence` items, streaming cursor). A host needs **1 or 2 `using` lines in every case**, against 2 to 4 today:

| Host | After |
| --- | --- |
| XSLT: run and serialize | 1 (`Xslt`), 2 with an explicit input document |
| XPath only | 2 (`Xslt`, `Xslt.Xdm`) when it reads result items, else 1 |
| XQuery | 2 or 1, as XPath |
| Schema validation plus XSLT plus streaming | 2 |

**Why two namespaces and not one.** The data model alone has 44 types, 25 of them the `Xs*` atomic value classes and `QName`; merged with the 90 host types the root namespace would list 134 types and the value classes would crowd the entry types in IntelliSense. A host that only runs transformations never needs the second namespace. Options considered: (A) keep NS1 (7 namespaces; rejected: 3 to 4 usings for ordinary hosts and the namespace still mirrors the assembly split the user should not need to know); (B) this layout; (C) everything in `Xslt` (134 types, always one using; the strongest counter-argument is discoverability: it is a mechanical revert of one table row to split `Xslt.Xdm` back off, or the reverse merge, and the plan's checks apply to either). Owner can choose C before the step starts; the rest of the plan is the same.

**Strongest counter-argument to B.** A namespace that spans four assemblies hides which package a type needs (a host that references only `Xslt.XPath` sees `Xslt` with fewer types than one that also references `Xslt.Transform`; the compiler error says "type not found" rather than "add the package"). Mitigation: the package READMEs and [packaging.md](packaging.md) carry a table "type family to package" and the XML docs name the package in the `<summary>` of each entry point.

## 3. Risks

| Risk | Why | Mitigation |
| --- | --- | --- |
| **Silent shadowing by an internal type with the same simple name.** C# resolves a simple name in the innermost enclosing namespace first: code in `namespace Xslt.Transform.Static` that says `Foo` meant for the public `Xslt.Foo` would silently bind to an internal `Xslt.Transform.Static.Foo` if one exists, and the reverse for moved code | First step of the pass: a script lists every type name (public and internal) of the four assemblies and the test and tool projects, and reports each simple name that exists as a public target type and as another type in any `Xslt.*` namespace. Resolve each by renaming the internal type before the move |
| Broken `using` lines: after the move, `using Xslt.XPath;` no longer provides the public types (it still compiles while the internal namespace has types) | Code that sits in an `Xslt.*` namespace sees `Xslt` for free (enclosing namespace), so most files need no change; `Xslt.Xdm` is not a parent of anything and needs `using Xslt.Xdm;` | add `<Using Include="Xslt.Xdm" />` to the `src`, `tests` and `tools` projects (one line in `Directory.Build.props` for non-sample projects) instead of editing the 424 files that import `Xslt.XPath.Xdm`; keep the old usings, they are valid as long as the namespace has internal types; remove only usings the compiler reports as unnecessary (CS8019 is hidden, so leave them) |
| Mixed files: a file that declares a public and an internal type in one namespace | the namespace statement is per file | move the type to its own file (a pure move) or use a block-scoped second namespace; never move the internal type |
| Reflection and strings that name namespaces (6 files with `"Xslt.X.Y..."` literals: the XSLT engine seam to the schema assembly, type-name based hooks, `ApiDump`, the documentation tests) | a renamed namespace changes a type's full name | grep for `"Xslt.` and `typeof`/`GetType(` in `src`, `tests`, `tools`; run the full test suite; the seam loads by assembly-qualified name and must be updated, not guessed |
| Qualified names in code, `///` `cref`s and Markdown (`Xslt.XPath.Xdm.INode`, `Xslt.XPath.SecurityPolicy`, ...) | compile errors in code (CS0234), silent staleness in prose | compiler for code; grep for each old public-type full name in docs and `.nuget.md` |
| The doc samples are compiled and fingerprinted (`tests/Xslt.Consumer.Tests`, `doc-samples.txt`) | the fingerprints change with every `using` line | refresh with `XSLT_SAMPLES_UPDATE=1`, review that only `using` lines and qualified names differ |
| API baseline churn | every line of the four baseline files changes | `XSLT_API_UPDATE=1`, then the equivalence check of NS1: the old baseline with the namespace prefix stripped must equal the new one as a multiset of lines; nothing else may differ |
| Merge conflicts | the pass touches the namespace line of about 85 source files, usings in tests and tools, all samples, 24 documents | run it as one serialised pass with nothing else in flight, as [roadmap.md](roadmap.md) requires for the API freeze |
| Behaviour | a namespace change must not change behaviour | nothing but namespace text and usings is edited; the quick benchmark allocation compare must be byte-identical for both policies |

## 4. Work, in order (one serialised pass)

1. **Preconditions.** Main is green, nothing else in flight, baselines current. Record the gate numbers before the pass.
2. **Collision check** (risk 1): script over all type declarations; fix collisions by renaming the internal type (a separate commit, internal rename only).
3. **Source, assembly by assembly in dependency order** `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery`, `Xslt.Transform`: for each file that declares a public top-level type (about 85 files in `src`), change the namespace statement of the public type to `Xslt` or `Xslt.Xdm` (table in section 2), splitting mixed files first. Add `<Using Include="Xslt.Xdm" />` to the project files. Build after each assembly. One commit per assembly.
4. **Tests and tools**: fix compile errors (CS0246 for a type that needs `Xslt.Xdm`, CS0234 for a qualified name). The test namespaces stay as they are. `tools/` (Qt3Runner, XsltRunner, XsdTestRunner, Benchmarks, StreamBench, SecurityFuzz, Shared) the same. One commit.
5. **Reflection and string sites** (risk 4), then the full unit test run.
6. **Samples and doc samples**: the four sample hosts (`samples/`), `tests/Xslt.Consumer.Tests` code and `doc-samples.txt`, the `GuideSamplesTests` and `SecurityMigrationDocTests` blocks; their `using` lines become `using Xslt;` and `using Xslt.Xdm;`. Rebuild the samples from the packed packages (`samples/run-samples.ps1`).
7. **API baseline**: `XSLT_API_UPDATE=1`, equivalence script (risk 6), commit the four `api-baseline/*.txt` files (only the orchestrator commits baselines after a package, per [process.md](process.md); here it is the pass itself and the owner or orchestrator confirms).
8. **Documents**: the namespace statements and sample code of every document that names an old public namespace (section 5), plus a new section in [api-review.md](api-review.md) ("11b. Namespace consolidation, second pass") with the decision record in the format of [process.md](process.md) section 6, and the breaking-change table in the CHANGELOG (old to new namespace, one row per old namespace; pre-1.0, no shims).
9. **Gates**: `dotnet build Xslt.slnx -c Release -warnaserror`, `dotnet test Xslt.slnx -c Release`, ApiSurface and Consumer tests, `quick --compare` for both policies (allocation must be byte-identical), the runner baselines are not expected to move (they list test ids, not type names); run one of each (`Qt3Runner --xpath 31`, `XsltRunner --xslt 30`, `XsdTestRunner`) with `--check-baseline` as the confirmation.

Effort: **medium, about 1.5 to 2 agent-days** (the work is mechanical; the time goes into the collision check, mixed files, the doc samples and the verification). Not parallelisable.

## 5. Files that must change

Counts measured on main `b517acf`; the compiler and grep find the exact list.

| Area | What changes | Size |
| --- | --- | --- |
| `src/Xslt.XPath`, `src/Xslt.Schema`, `src/Xslt.XQuery`, `src/Xslt.Transform` | namespace statement of the files that declare a public type (85 files with public top-level types); mixed files split; `<Using Include>` lines in the four `.csproj`/`Directory.Build.props`; `///` crefs that name an old full name | about 85 files plus a few |
| `tests/*` | files with qualified old names; usings only where the compiler asks (files with `using Xslt.XPath.Xdm;`: 149, `using Xslt.XPath;`: 104, `Xslt.Transform`: 14, `Xslt.XQuery`: 7, `Xslt.Schema`: 8, streaming 7, serialization 6; most keep compiling through the global using and the enclosing namespace) | a few dozen |
| `tests/Xslt.ApiSurface.Tests/api-baseline/*.txt` | regenerated | 4 files |
| `tests/Xslt.Consumer.Tests` (`doc-samples.txt`, guide tests) | fingerprints and `using` lines | 3 to 5 files |
| `tools/*` | qualified names, usings (about 55 files with the old usings) | few |
| `samples/` (four hosts, `samples/README.md`) | usings | 5 files |
| Package READMEs (`src/*/README.nuget.md`), `README.md` | namespaces in prose and code, the "type family to package" table | 5 files |
| Documents that name an old public namespace or show `using` lines (24 files found by grep, among them [api-review.md](api-review.md), [architecture.md](architecture.md), [xdm.md](xdm.md), [extension-functions.md](extension-functions.md), [security.md](security.md), [packaging.md](packaging.md), [xslt-architecture.md](xslt-architecture.md), [xquery-support.md](xquery-support.md), [streaming.md](streaming.md), [testing.md](testing.md), [process.md](process.md), CHANGELOG) | namespace names and sample code; history records ("NS1 moved ... to ...") stay as written | about 24 |
| [roadmap.md](roadmap.md) | NS2 status | 1 |

## 6. Decisions the executing step must not take alone

1. Layout B (two namespaces) versus C (one), section 2. Default: B.
2. Whether `Xslt.Xdm.Streaming` types go to `Xslt.Xdm` (default: yes, opt-in but only three types) or stay in a third namespace.
3. Whether the shared error base type and the security types stay in the root `Xslt` (default: yes; they are what every host catches or configures).
