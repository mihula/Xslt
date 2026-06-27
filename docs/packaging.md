# Packaging

Two NuGet packages are produced, in lockstep versions: `Xslt.XPath` (`src/Xslt.XPath`) and `Xslt.Transform` (`src/Xslt.Transform`, depends on `Xslt.XPath`). Tools and tests are not packable.

## Pack

```
dotnet pack Xslt.slnx -c Release -o <dir outside the repository>
```

Result: `Xslt.XPath.<version>.nupkg`, `Xslt.Transform.<version>.nupkg` and the matching `.snupkg` symbol packages. Each package contains the dll, the XML documentation, `README.md` (from `README.nuget.md` of the project), `EULA.md` (the license file, `PackageLicenseFile`) and `THIRD-PARTY-NOTICES.md`.

## Metadata

Shared metadata is in `Directory.Build.props` (version, authors, copyright, license and readme files, deterministic build, symbol packages). Per-package id, description and tags are in the project files. `RepositoryUrl` is not set yet (no remote); SourceLink is not referenced because `Microsoft.SourceLink.*` was not available offline. Both are open items. `THIRD-PARTY-NOTICES.md` is a draft awaiting the owner's legal review.

## Version policy

A single `Version` property in `Directory.Build.props` is used by both packages. Preview versions are `0.x.y-preview.n`; the public API is not frozen until the API review in the roadmap (Release) is done. Bump the version in one place only.

## What is checked

`dotnet build Xslt.slnx -c Release` with zero warnings (XML documentation is generated; CS1591 is suppressed until missing docs are written), `dotnet test Xslt.slnx -c Release`, and `dotnet pack` producing exactly the two packages. The CI workflow (`.github/workflows/ci.yml`) runs these and uploads the packages; it does not run the W3C conformance gates (they need external suites, see [testing.md](testing.md)).
