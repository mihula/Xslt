# Packaging

Four NuGet packages are produced, in lockstep versions: `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` (each in `src/<id>`). Tools and tests are not packable.

Dependency graph (taken from the project references, so it appears in the nuspec files):

```
Xslt.XPath      <- (no package dependencies)
Xslt.Schema     -> Xslt.XPath
Xslt.XQuery     -> Xslt.XPath
Xslt.Transform  -> Xslt.XPath, Xslt.Schema
```

`Xslt.Transform` does not depend on `Xslt.XQuery`; `XQueryEngine.Install()` is the host opt-in for `fn:load-xquery-module`.

Which types a package provides: `Xslt.XPath` the XPath, data model, security policy and extension function types; `Xslt.Schema` the schema loader and validator; `Xslt.XQuery` the XQuery compiler; `Xslt.Transform` the XSLT compiler and transformation. The tables in the package READMEs (`src/<id>/README.nuget.md`) list the packages and what they contain; all public types are in the namespaces `Xslt` and `Xslt.Xdm` whichever package provides them ([api-design.md](api-design.md) section 2), so a "type not found" error for a type of `Xslt` can mean that the package providing it is not referenced.

## Pack

```
dotnet pack Xslt.slnx -c Release -p:IncludeToolFriends=false -o <dir outside the repository>
```

`IncludeToolFriends` (default `true`, set in `Directory.Build.props`) controls the `InternalsVisibleTo` grants to the tools `Qt3Runner`, `XsltRunner`, `Benchmarks` and `SecurityFuzz`. They exist so the solution builds and the tools run against internal types, and they must **not** ship: pack with `-p:IncludeToolFriends=false`, which recompiles the four `src` projects without them (do not combine it with `--no-build`). The grant is conditional on this property and not on `Configuration`, because `dotnet build -c Release` of the whole solution must still build the tools. The test-project grants (`Xslt.*.Tests`) are not conditional; they only add assembly names to the metadata. Check a pack output with `unzip -p <pkg>.nupkg lib/net10.0/<id>.dll | grep -a -E 'Qt3Runner|Benchmarks|SecurityFuzz'` (no match expected; the CI workflow does this) or by reading the `InternalsVisibleTo` attributes through reflection.

Exact dependency ranges: the four packages are released in lockstep and the later ones use internals of the earlier ones, so every dependency between them is `[x.y.z]` in the nuspec (`Directory.Build.targets`, target `PinExactProjectReferenceVersions`, rewrites the version NuGet takes from the project reference). Check: `unzip -p Xslt.Transform.<version>.nupkg Xslt.Transform.nuspec` shows `<dependency id="Xslt.Schema" version="[<version>]" ...>`.

Result: `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` as `<id>.<version>.nupkg` and the matching `.snupkg` symbol packages. Each package contains the dll, the XML documentation, `README.md` (from `README.nuget.md` of the project), `EULA.md` (the license file, `PackageLicenseFile`) and `THIRD-PARTY-NOTICES.md`.

## Metadata

Shared metadata is in `Directory.Build.props` (version, authors, copyright, license and readme files, deterministic build, symbol packages). Per-package id, description and tags are in the project files. `RepositoryUrl` and `PackageProjectUrl` are `https://github.com/mihula/Xslt`.

SourceLink and deterministic builds: the .NET 10 SDK includes `Microsoft.SourceLink.GitHub`, so no package reference is needed. It works when the checkout has an `origin` remote, which a GitHub Actions checkout has; a clone without a remote packs fine but has no source link map, and `-p:RepositoryUrl=...` alone does not help without a remote. An explicit `Microsoft.SourceLink.GitHub` reference is not used: it fails a build without a remote ("Source control information is not available") and several versions pull `Microsoft.Build.Tasks.Git` with an advisory (NU1902, an error under `-warnaserror`). The SourceLink version is therefore the SDK's, and the CI workflow pins the SDK exactly (`dotnet-version` in `.github/workflows/ci.yml`, no `global.json`; raise it deliberately). `PublishRepositoryUrl`, `EmbedUntrackedSources`, `Deterministic` and `ContinuousIntegrationBuild` (normalises the source paths in the pdb) are set in `Directory.Build.props`. To check a package: `unzip -p Xslt.XPath.<version>.snupkg lib/net10.0/Xslt.XPath.pdb | grep -a raw.githubusercontent.com`; `tools/ci/check-packages.ps1 -RequireSourceLink` does it in CI.

## Trimming and native AOT

All four projects set `IsTrimmable` and `IsAotCompatible`, and the trim, AOT and single-file analyzers report 0 warnings (`dotnet build -c Release -warnaserror`). The declaration changes no size, speed or allocation: it adds two assembly metadata attributes and turns the analyzers on. What helps startup is the publish mode the consumer chooses, and every mode below works with the current code.

**What is not trim-safe and not AOT-compatible: host extension function registration** (`ExtensionFunctionSetBuilder.Function(...)` in all overloads, `Type`, `Type<T>`, `AddAssembly`, and the same on `ExtensionNamespaceBuilder`). They use `MakeGenericType`, `Expression.GetDelegateType` and reflection over host types by design, carry `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]`, and a trimmed or AOT publish that calls them gets a warning at the call. There is no AOT-safe registration (only a host-side source generator would give one; it is not planned). A trimmed run with an extension function registered through a lambda publishes with the expected IL2026 at the call site and runs correctly, because the lambda's types are preserved by the host's own usage; AOT with extension functions is unsupported, and host types reachable only through reflection are not tried. XPath, XQuery, XSLT and schema processing without host extension functions use no reflection over host types. Details: [extension-functions.md](extension-functions.md).

**Measured publish modes.** A console host that compiles and runs a stylesheet (`xsl:for-each`, `upper-case`, `format-number`, `replace`) and one XPath, self-contained `win-x64`, .NET SDK 10.0.404, a loaded developer machine; startup is the median of 12 interleaved cold process runs, differences below about 15 percent are noise; "first transform" is the in-process time from the start of compile to the end of the first serialize. The output was correct in every variant that ran.

| Variant | Size | Wall (ms) | First transform (ms) |
| --- | --- | --- | --- |
| Self-contained, no trim | 81.3 MB, 204 files | 974 | 704 |
| + ReadyToRun | 84.9 MB | 627 | 350 |
| `PublishTrimmed` (default `TrimMode=full`) | 27.1 MB, 67 files | 1481 | 1202 |
| `PublishTrimmed` + ReadyToRun | 39.0 MB | 557 | 342 |
| Native AOT (`PublishAot`) | 15.2 MB single exe | 491 | 31 |

- **Plain trimming makes startup worse** (about 500 ms on the first transform): the trimmer rewrites the framework assemblies and drops their ReadyToRun code, so everything is JIT compiled. Combine `PublishTrimmed` with `PublishReadyToRun` to cut the size from 85 to 39 MB at no startup cost. This is a consumer publish setting.
- **Native AOT works** for a host that does not register extension functions: ILC and link give 0 warnings, the binary runs correctly, first transform 31 ms against 350 to 700 ms on the JIT. This is the one large startup win and it needs no library change. The SDK link step needs `vswhere.exe` on `PATH` (`C:\Program Files (x86)\Microsoft Visual Studio\Installer` on Windows); an antivirus may quarantine a freshly linked exe, so publish into a directory that is excluded from scanning.
- **`TrimMode=full` ignores the attributes.** Since .NET 8 `PublishTrimmed` trims every assembly regardless of `IsTrimmable`; sizes with and without the attributes are identical. The attributes matter for the analyzers and for `TrimMode=partial`.
- **Known anomaly: `TrimMode=partial`** publishes but crashes at run time with `FileNotFoundException System.Runtime`, with and without the library's attributes, while an empty console application in that mode works. Not diagnosed (SDK issue or specific to the reference chain); use the default mode (planned: TRIM3 in [roadmap.md](roadmap.md)).

Checked: analyzers, a trimmed self-contained publish and run on Windows x64 with `pwsh samples/trim-smoke.ps1` (not in CI), and the variants above by hand. Not checked: other platforms. Planned optional documentation task TRIM2 ([roadmap.md](roadmap.md)): extend `samples/trim-smoke.ps1` with native AOT and trimmed plus ReadyToRun variants that print size and first-transform time, skipped with a message when `vswhere` or the ILCompiler package is absent, kept out of CI.

## Version policy

A single `Version` property in `Directory.Build.props` is used by all four packages; bump it in one place only. The first release is `1.0.0`; the public API is pinned by the API baseline test ([api-design.md](api-design.md) section 8).

## What is checked

`dotnet build Xslt.slnx -c Release` with zero warnings (XML documentation is generated for the four packages and CS1591, a missing XML comment on a public type or member, is an error in them, so every public member is documented; the xml files are packed next to the dlls), `dotnet test Xslt.slnx -c Release`, and `dotnet pack -p:IncludeToolFriends=false` producing exactly four `.nupkg` and four `.snupkg` files, whose nuspec dependencies match the graph above. The CI workflow (`.github/workflows/ci.yml`) runs build, tests and pack on `windows-latest` and `ubuntu-latest` and the package checks as one script, `tools/ci/check-packages.ps1` (PowerShell 7, the same on both systems: four plus four packages, no tool `InternalsVisibleTo`, exact dependency ranges and no other dependency, the xml documentation, readme, license and notices in each package, and with `-RequireSourceLink` the repository element and the source link map). It builds and runs the four sample hosts from the packed packages (`samples/run-samples.ps1`, [samples/README.md](../samples/README.md); a console application per host scenario that references the nupkg files through a local feed and nothing else; each must print its `<name> OK` line), uploads the packages, and in a second job runs the W3C conformance gates (see [testing.md](testing.md) and [process.md](process.md)).

## Release to nuget.org

`.github/workflows/release.yml` runs on a pushed tag `v<version>` (for example `v0.1.0-preview.1`). The tag must equal `Version` in `Directory.Build.props`, so the version is bumped there (and `XsltPackagesVersion` in `samples/Directory.Build.props`) in a commit before the tag. The `pack` job builds, tests, packs and checks the packages as the CI workflow does; the `publish` job runs in the GitHub environment `release` (which can require an approval), logs in to nuget.org with Trusted Publishing (`NuGet/login`, policy on nuget.org: owner `mihula`, repository `Xslt`, workflow `release.yml`, environment `release`; no API key is stored), pushes the four `.nupkg` with their `.snupkg` and creates a GitHub release (a prerelease when the version has a suffix). A version pushed to nuget.org cannot be deleted, only unlisted.
