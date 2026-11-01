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

SourceLink and deterministic builds: `Directory.Build.targets` references `Microsoft.SourceLink.GitHub` (10.0.404, `PrivateAssets=All`, so no package dependency) in the four packable projects. It is referenced only when the repository URL is known, that is in a CI build (`ContinuousIntegrationBuild`, set from the `CI` environment variable, which GitHub Actions sets; the checkout has the `origin` remote) or when `-p:RepositoryUrl=...` is passed, because SourceLink fails a build of a clone without a remote ("Source control information is not available") and local builds must keep working. Versions 8.0.0 to 10.0.103 of the package pull `Microsoft.Build.Tasks.Git` with advisory GHSA-23fw-v26w-5fgq (NU1902, an error under `-warnaserror`), so 10.0.404 is the lowest version that restores clean. With it the nuspec carries `<repository type="git" url=... commit=...>` and the `.snupkg` pdb carries the source link map to `raw.githubusercontent.com`; `PublishRepositoryUrl`, `EmbedUntrackedSources`, `Deterministic` and `ContinuousIntegrationBuild` (normalises the source paths in the pdb) are set in `Directory.Build.props`. A pack outside CI (no remote) produces the same four packages and four symbol packages without a source link. To check a package: `unzip -p Xslt.XPath.<version>.snupkg lib/net10.0/Xslt.XPath.pdb | grep -a raw.githubusercontent.com`. `THIRD-PARTY-NOTICES.md` is a draft awaiting the owner's legal review.

## Version policy

A single `Version` property in `Directory.Build.props` is used by all four packages. Preview versions are `0.x.y-preview.n`; the public API is not frozen until the API review in the roadmap (Release) is done. Bump the version in one place only.

## What is checked

`dotnet build Xslt.slnx -c Release` with zero warnings (XML documentation is generated for the four packages and CS1591, a missing XML comment on a public type or member, is an error in them, so every public member is documented; the xml files are packed next to the dlls), `dotnet test Xslt.slnx -c Release`, and `dotnet pack -p:IncludeToolFriends=false` producing exactly four `.nupkg` and four `.snupkg` files, whose nuspec dependencies match the graph above (the CI workflow checks the file counts and ids). The CI workflow (`.github/workflows/ci.yml`) runs build, tests and pack on `windows-latest` and `ubuntu-latest` and the package checks as one script, `tools/ci/check-packages.ps1` (PowerShell 7, the same on both systems: four plus four packages, no tool `InternalsVisibleTo`, exact dependency ranges and no other dependency, the xml documentation, readme, license and notices in each package, and with `-RequireSourceLink` the repository element and the source link map), builds and runs the three sample hosts from the packed packages (`samples/run-samples.ps1`, [samples/README.md](../samples/README.md); a console application per host scenario that references the nupkg files through a local feed and nothing else), uploads the packages, and in a second job runs the W3C conformance gates (see [testing.md](testing.md) and [process.md](process.md) section 8).
