# Packaging

Four NuGet packages are produced, in lockstep versions (owner decision, [api-review.md](api-review.md) Q1): `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` (each in `src/<id>`). Tools and tests are not packable.

Dependency graph (taken from the project references, so it appears in the nuspec files):

```
Xslt.XPath      <- (no package dependencies)
Xslt.Schema     -> Xslt.XPath
Xslt.XQuery     -> Xslt.XPath
Xslt.Transform  -> Xslt.XPath, Xslt.Schema
```

`Xslt.Transform` does not depend on `Xslt.XQuery`; `XQueryEngine.Install()` is the host opt-in for `fn:load-xquery-module`.

## Pack

```
dotnet pack Xslt.slnx -c Release -p:IncludeToolFriends=false -o <dir outside the repository>
```

`IncludeToolFriends` (default `true`, set in `Directory.Build.props`) controls the temporary `InternalsVisibleTo` grants to the tools `Qt3Runner`, `XsltRunner`, `Benchmarks` and `SecurityFuzz` (owner decision Q8, [api-review.md](api-review.md)). They exist so the solution builds and the tools run against internal types, and they must **not** ship: pack with `-p:IncludeToolFriends=false`, which recompiles the four `src` projects without them (do not combine it with `--no-build`). A condition on `Configuration` was not used because `dotnet build -c Release` of the whole solution must still build the tools. The test-project grants (`Xslt.*.Tests`) are not conditional; they only add assembly names to the metadata. Check a pack output with `unzip -p <pkg>.nupkg lib/net10.0/<id>.dll | grep -a -E 'Qt3Runner|Benchmarks|SecurityFuzz'` (no match expected; the CI workflow does this) or by reading the `InternalsVisibleTo` attributes through reflection.

Exact dependency ranges: the four packages are released in lockstep and the later ones use internals of the earlier ones, so every dependency between them is `[x.y.z]` in the nuspec (`Directory.Build.targets`, target `PinExactProjectReferenceVersions`, rewrites the version NuGet takes from the project reference). Check: `unzip -p Xslt.Transform.<version>.nupkg Xslt.Transform.nuspec` shows `<dependency id="Xslt.Schema" version="[0.1.0-preview.1]" ...>`.

Result: `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` as `<id>.<version>.nupkg` and the matching `.snupkg` symbol packages. Each package contains the dll, the XML documentation, `README.md` (from `README.nuget.md` of the project), `EULA.md` (the license file, `PackageLicenseFile`) and `THIRD-PARTY-NOTICES.md`.

## Metadata

Shared metadata is in `Directory.Build.props` (version, authors, copyright, license and readme files, deterministic build, symbol packages). Per-package id, description and tags are in the project files. `RepositoryUrl` is not set yet (no remote): an open item.

SourceLink and deterministic builds: the .NET 10 SDK includes `Microsoft.SourceLink.GitHub`, so no package reference is needed (checked: a pack in a clone whose `origin` is a github URL, with no PackageReference, has the source link map in the pdb and the repository element in the nuspec). It works when the checkout has an `origin` remote, which a GitHub Actions checkout has; a clone without a remote packs fine but has no map, and `-p:RepositoryUrl=...` alone does not help without a remote. An explicit `Microsoft.SourceLink.GitHub` reference was tried and dropped: it fails a build without a remote ("Source control information is not available") and 8.0.0, 10.0.103 and the versions between pull `Microsoft.Build.Tasks.Git` with advisory GHSA-23fw-v26w-5fgq (NU1902, an error under `-warnaserror`); 10.0.404 restored clean but adds nothing. The SourceLink version is therefore the SDK's, and the CI workflow pins the SDK exactly (`dotnet-version: '10.0.404'`, no `global.json`, raise it deliberately). `PublishRepositoryUrl`, `EmbedUntrackedSources`, `Deterministic` and `ContinuousIntegrationBuild` (normalises the source paths in the pdb) are set in `Directory.Build.props`. The nuspec dependencies are unchanged (the four packages only). To check a package: `unzip -p Xslt.XPath.<version>.snupkg lib/net10.0/Xslt.XPath.pdb | grep -a raw.githubusercontent.com`; `tools/ci/check-packages.ps1 -RequireSourceLink` does it in CI.

## Trimming and native AOT

All four projects set `IsTrimmable` and `IsAotCompatible` (TRIM1). The analyzers give 0 warnings (`dotnet build -c Release -warnaserror`). Not trim-safe and not AOT-compatible: **host extension function registration** (`ExtensionFunctionSetBuilder.Function(...)` in all overloads, `Type`, `Type<T>`, `AddAssembly`, the same on `ExtensionNamespaceBuilder`): they carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, so a trimmed or AOT publish that calls them gets a warning at the call. There is no AOT-safe alternative registration; see [extension-functions.md](extension-functions.md#trimming-and-native-aot). XPath, XQuery, XSLT and schema processing without host extension functions use no reflection over host types. Checked: analyzers, and one trimmed self-contained publish and run on Windows x64 with `pwsh samples/trim-smoke.ps1` (not in CI). Not checked: native AOT publish, trimmed run with extension functions, other platforms.

## Version policy

A single `Version` property in `Directory.Build.props` is used by all four packages. Preview versions are `0.x.y-preview.n`; the public API is not frozen until the API review in the roadmap (Release) is done. Bump the version in one place only.

## What is checked

`dotnet build Xslt.slnx -c Release` with zero warnings (XML documentation is generated for the four packages and CS1591, a missing XML comment on a public type or member, is an error in them, so every public member is documented; the xml files are packed next to the dlls), `dotnet test Xslt.slnx -c Release`, and `dotnet pack -p:IncludeToolFriends=false` producing exactly four `.nupkg` and four `.snupkg` files, whose nuspec dependencies match the graph above (the CI workflow checks the file counts and ids). The CI workflow (`.github/workflows/ci.yml`) runs build, tests and pack on `windows-latest` and `ubuntu-latest` and the package checks as one script, `tools/ci/check-packages.ps1` (PowerShell 7, the same on both systems: four plus four packages, no tool `InternalsVisibleTo`, exact dependency ranges and no other dependency, the xml documentation, readme, license and notices in each package, and with `-RequireSourceLink` the repository element and the source link map), builds and runs the four sample hosts from the packed packages (each must print its `<name> OK` line) (`samples/run-samples.ps1`, [samples/README.md](../samples/README.md); a console application per host scenario that references the nupkg files through a local feed and nothing else), uploads the packages, and in a second job runs the W3C conformance gates (see [testing.md](testing.md) and [process.md](process.md) section 8).
