# Trimming and native AOT: evaluation

Date 2026-11-20, main = b517acf, .NET SDK 10.0.404, Windows x64, 24 logical cores, loaded developer machine. Question: should the assemblies be declared trimmable and AOT compatible (`IsTrimmable`, `IsAotCompatible`, `EnableTrimAnalyzer`), and does that help speed (startup, steady state, size)? Owner criterion: do it only if it has a positive effect on speed and no significant negative one.

## Result in one paragraph

The premise is out of date: TRIM1 (commit 9688c8a) already set `IsTrimmable` and `IsAotCompatible` on all four projects, and the analyzers give 0 warnings (re-verified here). The declaration itself has **no effect on speed, size or allocation**: it adds two `AssemblyMetadata` attributes and turns the analyzers on. What helps speed is the publish mode the consumer chooses, and that already works with the current code: native AOT publish compiles, links and runs the XSLT and XPath host (first transform 31 ms against 350 to 700 ms on the JIT), and trimming plus ReadyToRun halves the size at no startup cost. Recommendation: **drop as a code task**, keep the current state, optionally spend a small documentation and smoke-script task (section 5).

## 1. Analyzer warnings

Current state with the shipped annotations: 0 warnings in all four projects (`dotnet build -c Release` with the trim, AOT and single-file analyzers that `IsAotCompatible` enables).

To see what the annotations hide, all `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` lines were removed temporarily (88 lines in six files, reverted afterwards) and the projects rebuilt. 17 distinct warnings, all in `Xslt.XPath`; `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` add none of their own (they show the same 17 only because they reference XPath).

| Cause | Rules | Sites | Fixable? |
|---|---|---|---|
| `MakeGenericType` / `MakeGenericMethod` over host types, closing the converter structs | IL2055 x3, IL2060 x2, IL2076 x1, IL3050 x8 | `Extensions/Mapping/TypeMapper.cs:209, 229, 231, 248, 252, 256`; `Extensions/Invoker/DelegatePlan.cs:54` | No. Generic instantiation over a type known only at run time is the feature. Only a source generator (host-side) removes it. |
| `Expression.GetDelegateType` for method-based registration | IL3050 | `DelegatePlan.cs:96` | No (same reason). |
| Reflection over host members (`GetInterfaces`, `GetMethods` via `this` Type) | IL2070 x2 | `TypeMapper.cs:278`, `Extensions/Discovery/ExtensionDiscovery.cs:15` | Only by pushing `[DynamicallyAccessedMembers]` onto the public `Type` parameters (API change, and the consumer still needs to keep the members). |
| `Assembly.GetTypes()` for `AddAssembly` | IL2026 | `Extensions/Discovery/ExtensionFunctionSetBuilder.Discovery.cs:77` | No. |

Not present anywhere in `src`: `Activator.CreateInstance`, `Type.GetType`, `Assembly.Load`, `XmlSerializer`, `ResourceManager`, enum reflection. The expression-tree compile (`Expression.Lambda`) sits behind the same annotated entry points.

Public entry points: 27 registration methods carry `[RequiresDynamicCode]` and/or `[RequiresUnreferencedCode]` (88 attribute lines in total across six files; `ExtensionFunctionSetBuilder.Typed.cs` 36, `.Discovery.cs` 18, `DelegatePlan.cs` 14, `TypeMapper.cs` 12, `ExtensionFunctionSetBuilder.cs` 6, `ExtensionDiscovery.cs` 2). Nothing further is needed there; the API surface does not change from here.

Verdict: the 17 internal warnings are unfixable by small code changes and are correctly handled by annotation at the public entry points. A consumer that never registers host extension functions sees no warning.

## 2. Measurements

Host: a console app referencing the four projects, compiling and running a stylesheet (xsl:for-each, upper-case, format-number, replace over a loaded document) and one XPath, self-contained `win-x64`. Output verified correct in every variant that ran. Startup numbers are 12 interleaved cold process runs, median (min) in ms; machine was loaded, so treat differences under about 15 percent as noise. "First transform" is the in-process time from the start of compile to the end of the first serialize.

| Variant | Size | Wall | First transform | Runs correctly |
|---|---|---|---|---|
| Self-contained, no trim | 81.3 MB, 204 files | 974 (854) | 704 (628) | yes |
| + ReadyToRun | 84.9 MB | 627 (538) | 350 (330) | yes |
| PublishTrimmed (default `TrimMode=full`), with attributes | 27.1 MB, 67 files | 1481 (1401) | 1202 (1117) | yes, 0 ILLink warnings |
| PublishTrimmed, `-p:IsTrimmable=false -p:IsAotCompatible=false` | 27.1 MB | 1431 (1367) | 1122 (1079) | yes |
| PublishTrimmed + ReadyToRun | 39.0 MB | 557 (530) | 342 (310) | yes |
| Native AOT (`PublishAot`) | 15.2 MB single exe (plus pdb/xml next to it) | 491 (463) | 31 (29) | yes, 0 warnings |
| TrimMode=partial, with attributes | 27.2 MB | crash: `FileNotFoundException System.Runtime` | n/a | no |
| TrimMode=partial, without attributes | 28.3 MB (library kept whole, 2441 KB against 1996 KB) | same crash | n/a | no |

Findings:

- **Attributes vs no attributes: identical** in the default mode. Since .NET 8 `PublishTrimmed` defaults to `TrimMode=full`, which trims every assembly regardless of `IsTrimmable`; sizes are byte-identical and the time difference is noise. The attribute only matters in `TrimMode=partial` (library kept whole without it: +445 KB for our four dlls) and for the analyzers.
- **Plain trimming makes startup worse** (about +500 ms first transform): the trimmer rewrites the framework assemblies and drops their ReadyToRun code, so everything is JITted. Trimming must be combined with ReadyToRun to be neutral (557 against 627 wall, within noise) while cutting the size from 85 to 39 MB. This is a consumer publish setting, not something the library can influence.
- **Native AOT works for the host** that does not register extension functions: ILC and link give 0 warnings, the binary runs correctly, 15.2 MB, first transform 31 ms against 350 to 700 ms. This is the one real speed win, and it needs no change in the library (the analyzer cleanliness is what lets the consumer see that it is safe). The first attempt under the session scratchpad was quarantined by the antivirus (the linked exe vanished or access was denied); the numbers above come from a rebuild in the excluded directory. Note that the SDK link step needs `vswhere.exe` on `PATH` (`C:\Program Files (x86)\Microsoft Visual Studio\Installer`).
- **Trimmed run with an extension function registered** (a lambda `string -> string` through `ExtensionNamespaceBuilder.Function`): publishes with the expected IL2026 at the call site and runs correctly (`hello-big-world`), because the lambda's types are all preserved by the root assembly's own usage. Not tried: AOT with extension functions (documented as unsupported), host types that are only reachable through reflection.
- **TrimMode=partial crash** (missing `System.Runtime` facade) happens with and without our attributes, while an empty console app in partial mode works. Not diagnosed further; it is a non-default mode, but it is worth one line in the packaging notes if a consumer asks. Not verified whether it is an SDK 10.0.404 issue or something specific to the reference chain.
- Steady state and allocation: `IsTrimmable` and `IsAotCompatible` add metadata only (two `AssemblyMetadataAttribute` entries seen by reflection), no IL changes, so steady-state time and allocation are unchanged by definition; the quick benchmark was therefore not run. The only code that could be rewritten (the reflection and `MakeGenericType` chain) runs once at `Build()` of an extension function set, not on the transform or XPath path; the call-time invoker is already an expression-tree delegate (docs/extension-functions.md), so replacing the mapper with static code would not change the default path. Any such rewrite would need a source generator and a new public API.

## 3. API impact

None of the options here changes the API. A source generator for extension functions (the only way to make registration trim- and AOT-safe) would add public surface and a package; it is not justified: the owner criterion is not met, and docs/extension-functions.md already lists it as not a target.

## 4. Recommendation

1. **Do not schedule further trimming or AOT work as a code task.** The declaration is done; it has no measurable speed or size effect by itself and is not negative.
2. Keep `IsTrimmable` and `IsAotCompatible` (they gate the analyzers and let consumers publish AOT/trimmed without warnings for the XPath, XQuery and XSLT path).
3. Optional, size S, no API impact, no risk to shipped behaviour: extend `samples/trim-smoke.ps1` and the notes in `docs/packaging.md` and `docs/extension-functions.md` with the measured facts (AOT works for the no-extension path, 15 MB and 31 ms first transform; trim without ReadyToRun regresses startup; combine with ReadyToRun; TrimMode=partial caveat; `vswhere` on PATH).
4. Rejected: source generator for extension functions (L, new public API, no default-path speed effect).

## 5. Task description if the optional step is taken

"TRIM2: document and script the publish modes. (a) `samples/trim-smoke.ps1`: add a native AOT variant (needs the ILCompiler package and the VC tools; skip with a message when `vswhere` or the package is absent) and a trimmed plus ReadyToRun variant; print size and first-transform time; keep it out of CI. (b) `docs/packaging.md` section Trimming and native AOT: add the table of section 2 (sizes, first transform), the statements that native AOT works without host extension functions (verified: compile, link, run), that plain `PublishTrimmed` slows startup by about 500 ms unless combined with `PublishReadyToRun`, and the `TrimMode=partial` crash with its status. (c) Do not change any project file or public API. Acceptance: script runs on Windows x64 and reports OK for AOT and trim plus R2R; docs match the measured numbers; the quick benchmark gate is not needed because no code changes."

## Reproducing

The test host source is four lines of setup around `XsltCompiler.Compile`, `Transform` and `XPathExpression.Compile`; publish with `dotnet publish -c Release -r win-x64 --self-contained -p:PublishTrimmed=true` (add `-p:PublishReadyToRun=true` or `-p:PublishAot=true`; `-p:IsTrimmable=false -p:IsAotCompatible=false` as global properties disable the declaration for the project references). All temporary project and source edits were reverted; nothing under `src` or the project files changed.
