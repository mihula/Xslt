# Security analysis and default-policy review (SEC1)

Design and analysis only; no engine code changed. Baseline: `docs/security.md` and the code at main `18529ba`. Findings marked
"verified" were reproduced with a throw-away console probe outside the repo (Windows, .NET 10, default `XsltSecurityOptions`).
Specification claims that could not be fetched (the W3C pages are too large for the fetch tool; only XSLT 3.0 section 2.3.2 and F&O 1.7.3/1.7.4 were read)
are marked *(unverified)*.

## Decisions (owner, 2026-11-13)

1. **Target:** an embeddable library that may process untrusted stylesheets and documents, so the defaults are secure: the `Restricted` preset is the default for new users, `Permissive` (used by the conformance runners) is an explicit opt-in, with a documented migration switch for existing users.
2. **Dynamic code:** `xsl:evaluate` and `fn:transform` are OFF in `Restricted` and ON in `Permissive`.
3. **URI policy:** network access OFF by default; when enabled it needs a host/port allow-list, per-hop redirect checks, and blocked private/loopback/metadata ranges (opt-out for intranet); symlinks are resolved and re-checked; XPath-only `doc()` without configuration reads only below the base directory.
4. **Limit errors:** limit and policy violations (XSEC*) abort the run and are NOT catchable by `xsl:try`/`xsl:catch`; host extension function errors (XEXT0001) stay catchable.
5. Cost principle: checks sit at boundaries and must not add measurable cost on the default path (`quick --compare` gate).

**Naming note (SEC4):** the owner's "Secure" preset is named `SecurityPolicy.Restricted` in code (see the amended SEC4 row). `SecurityPolicy.Legacy` is the behaviour before the policy existed (the defaults of `new XsltSecurityOptions()`), `Permissive` the old `XsltSecurityOptions.Permissive`.

**Status note (SEC10a):** the "Current default" column below describes the code before SEC10a. Since SEC10a `XsltCompilerOptions.Security` starts as `Restricted` for XSLT (migration: [security.md](security.md), "Default policy and migration (SEC10a)"); XPath-only and XQuery defaults are still as listed (SEC10b).

## 1. Threat model and trust boundaries

| Actor | In scope | Notes |
|---|---|---|
| Hostile stylesheet (also packages, `xsl:include/import` targets) | yes | Primary case: a SaaS or plug-in host runs customer stylesheets. |
| Hostile source / secondary documents (`doc`, `document`, `collection`, parse-xml input) | yes | XXE, entity expansion, deep nesting, huge size. |
| Hostile expression string (`xsl:evaluate`, `fn:transform` with `stylesheet-text`, host `XPathEvaluator.Evaluate(string)`) | yes | Same capabilities as a hostile stylesheet; parse-time stack depth matters. |
| Hostile schema / DTD (`xsl:import-schema`, external DTD subset) | yes, design only | Schema loading does not exist yet (`is-schema-aware` = no); must use the same policy when added. |
| Hostile host extension author | out of scope | Extension functions and host resolvers are trusted code (`extension-functions-design.md`); the policy is not applied to what they return. |
| Remote servers contacted when the network is on | yes | Redirects, slow-loris, huge bodies, internal addresses (SSRF). |
| Same-process multi-tenant (several hosts' runs in one process) | yes | Static caches must not leak across runs. |

Trust boundaries: (a) host code to engine (options, resolvers: trusted); (b) stylesheet/expression/document text to engine (untrusted);
(c) engine to file system / network / environment / clock (every crossing must go through one policy object); (d) engine to host output
(handlers, error messages, `xsl:message`). Out of scope stays: side channels, JIT/CLR bugs, the host's own resolvers.

## 2. Capability matrix

Legend: Risk = SSRF, FILE (local read/disclosure), PATH (write/traversal), XXE, DOS, CODE (dynamic code), LEAK (error text), DET (determinism).
"Spec" = what the specifications require or allow.

| # | Capability | Entry point | Current default | Risk | Spec | Recommended default / policy shape |
|---|---|---|---|---|---|---|
| 1 | `document()`, XSLT `doc()`, `doc-available` | `Security/DefaultDocumentLoader.cs:16`, `XsltTransformation.cs:112` | file under base dirs, no network; checked | FILE, SSRF | Doc set is implementation-dependent (XSLT 2.3.2); a processor may refuse any URI (FODC0002) | ON, allow-list (base dirs, schemes); network OFF |
| 2 | `fn:doc` in **XPath-only / XQuery use** | `Xslt.XPath/Functions/QNameUriFunctions.cs:320-335` (`LoadDocument`) | **any local file, no policy, static `DocCache`** | FILE, LEAK | as above | OFF without a host policy or resolver (see F2) |
| 3 | `unparsed-text*` (XSLT) | `Functions/Xslt/UnparsedTextFunctions.cs:58-70` | policy checked, file + http(s) | FILE, SSRF | Encoding rules mandatory; access is implementation-defined *(unverified)* | ON, allow-list; size cap |
| 4 | `json-doc` | `Xslt.XPath/Functions/Json/JsonFunctions.cs:36,53` (`ReadLocal`) | **any local file, bypasses `AccessScope`** (verified) | FILE | like unparsed-text | route through policy (F1) |
| 5 | `fn:collection`, `uri-collection` | `QNameUriFunctions.cs:144`, `Misc31/ResourceFunctions.cs:112` | no built-in loader, FODC0002 without resolver | none | default collection is implementation-defined | keep OFF; optional allow-listed directory collection later |
| 6 | `xsl:include`, `xsl:import`, `xsl:use-package`, `xsl:import-schema` | `Compilation/ModuleLoader.cs:70-80`, `Packages/PackageCompiler.cs:111,128` | include/import policy-checked; packages only via host `PackageResolver` | FILE | static resolution required; XTSE0165 on failure | ON with allow-list; packages stay host-resolved |
| 7 | `xsl:result-document` | `Serialization/ResultDocument.cs:162,177`, `XsltTransformation.T11.cs:99` | writes under dir of `BaseOutputUri`, **else under the process working directory**; overwrites | PATH, DOS | secondary results are required; where they go is implementation-defined | Deny to files unless the host sets a handler or an output root (F4) |
| 8 | `fn:transform` | `Functions/FnTransform.S8d.cs:149,265-273` | on; inherits `Security`, **not** `AllowDynamicEvaluation`; no depth limit (verified bypass; closed by SEC2 and SEC9) | CODE, DOS | optional feature, `FOXT0004` if unsupported; spec allows disabling *(unverified)* | follows `AllowDynamicEvaluation`; inherits the policy and the limits (F3) |
| 9 | `xsl:evaluate` | `Evaluate/EvaluateInstruction.cs:91,160` | on; `AllowDynamicEvaluation=false` gives XTDE3175 | CODE, DOS | XSLT 3.0 10.4: may be disabled, `system-property('xsl:supports-dynamic-evaluation')` | ON in trusted profile, OFF in secure profile; parse limits |
| 10 | `parse-xml`, `parse-xml-fragment` | `Functions/XsltXmlParserHook.S8d.cs:22` | DTD parsed, resolver null, **entity limit is the .NET default, not the policy** (verified: errored at 1e7 chars) | XXE-DoS | FODC0006 on error | use `AccessScope.ReaderSettings()` |
| 11 | Source loading `XdmTreeBuilder` | `Xslt.XPath/Xdm/Nodes/XdmTreeBuilder.cs:87` | DTD prohibited, resolver null | XXE | n/a | keep |
| 12 | Streaming sources | `Streaming/Execution/StreamedSourceDocument.cs:90`, `XsltTransformation.T3.cs:20-27` | policy via `Access.Open`; DTD prohibited | FILE | n/a | keep; limits apply to the token stream |
| 13 | `stream-available` | `Functions/Xslt/XsltFunctionSet.S8d.cs:60` | policy checked; `DtdProcessing.Parse`, no entity limit | DOS | n/a | use `ReaderSettings()` |
| 14 | `unparsed-entity-uri` | `Functions/Xslt/UnparsedEntities.cs:90` | re-reads the document file without `DenyRead` | FILE (minor) | n/a | go through `Access.Open` |
| 15 | HTTP(S) client | `Security/AccessScope.cs:23,104-123` | OFF; 30 s, 50 MB; **auto-redirect on, no host allow-list, private ranges allowed once on** | SSRF | n/a | OFF; allow-list hosts/ports; no redirect to other host; block private/link-local by default |
| 16 | `available-environment-variables`, `environment-variable` | `Evaluation/Hooks.cs:101` | empty set (verified: 0) | LEAK | implementation-defined; stable within a run | keep OFF; host supplies an allow-listed provider |
| 17 | `system-property` | `Functions/Xslt/SystemFunctions.cs:35` | static strings | none | required | keep (vendor-url is a placeholder; do not leak host data) |
| 18 | `current-dateTime`, `random-number-generator` | `XsltTransformation.cs:152` (clock fixed per run); `Misc31/RandomNumberGenerator.cs` | stable per run; RNG seedable | DET | stable within a run; RNG deterministic given seed | keep; allow `FixedClock`/seed in policy for reproducible builds |
| 19 | Regex (`matches`, `replace`, `tokenize`, `analyze-string`, `xsl:analyze-string`) | `Functions/RegexTranslator.cs:80-86` | .NET backtracking, **no timeout** (verified hang >25 s) | DOS | XSD/F&O regex semantics; step limits implementation-defined *(unverified)* | ON with `MatchTimeout` and optional NonBacktracking when pattern has no back-references |
| 20 | Sequence/range allocation | `XPathEvaluator.cs:213-228` | `to` capped at int.MaxValue (1e12 gives XPDY0130, verified); `(1 to 2e9) ! 'x'` string-join hangs, 2^40 string gives OutOfMemory (verified) | DOS | limits implementation-defined (XSLT 4.7 Limits) | max string/sequence/node limits in policy |
| 21 | Recursion / nesting | `Errors.cs:35` (`RecursionGuard`, XSLT templates/functions only) | XSLT recursion guarded, but a 24 s run (verified); **XPath parser overflows the stack at nesting depth 2000 and kills the process** (verified) | DOS | n/a | depth counters in parser and evaluator, not only stack probe |
| 22 | Deep trees | `XdmTreeBuilder`, copy, serialization | 100 000-deep document works but `copy-of` + serialize took 28 s (verified) | DOS | n/a | node-count and depth limits; investigate quadratic path |
| 23 | Unbounded loops, `xsl:iterate`, accumulators, sort, keys, `xsl:number` | `Iterate/`, `Accumulators/`, `Sorting/`, `Keys/` | no budget | DOS | n/a | fuel/step counter and wall-clock + `CancellationToken` |
| 24 | Output size | `Output/`, `Serialization/` | unlimited | DOS | n/a | `MaxOutputCharacters` per result tree and per run |
| 25 | `xsl:message`, `fn:trace` | `Instructions/Message.cs` | to host handler | LEAK/DOS | `terminate` required | cap message count/size; do not include absolute host paths in codes |
| 26 | Error messages | e.g. `AccessScope.cs:75-79` | full absolute file URI in text | LEAK | message text implementation-defined | `RedactPaths` option in secure profile |
| 27 | Extension functions | `extension-functions-design.md` | not yet implemented | CODE | n/a | disabled until the host registers them; registration is the trust grant |
| 28 | Schema loading | `schema-design.md` | not implemented | XXE, SSRF | `xs:import` resolution implementation-defined | same `AccessScope` with the schema `xs:include/import/redefine` |
| 29 | `xsl:source-document`, `xsl:merge-source`, `ParameterDocuments` | `ParameterDocuments.cs:30`, `XsltTransformation.cs:112` | via the policy-checked document resolver | FILE | n/a | covered by row 1 |
| 30 | Caller-supplied base URI: options of `fn:transform` (`stylesheet-base-uri`, `stylesheet-location`, `base-output-uri`, the base URIs of `stylesheet-node`, `source-node`, `global-context-item`), `xml:base`, `xsl:evaluate base-uri`, XQuery `declare base-uri`, location hints of `import module` and `fn:load-xquery-module`, static expressions | `Security/AccessScope.cs` (constructor from a caller), `Functions/FnTransform.S8d.cs`, `XsltTransformation.cs` (`RunCore`), `Security/PolicyAccess.cs` (`ScopeFor`) | until the stop-ship fix after the solution review: the URI became a readable root (a nested run read any directory it named) | FILE | the specifications say what the URI resolves, not what may be read | such a URI resolves references and never creates or widens a root: a nested run or compilation has the roots of its caller, an XQuery run those of the host's base URI (docs/security.md, "Nested runs") |

## 3. Proposed unified policy model

### 3.1 Shape

Replace the scattered switches by one immutable `SecurityPolicy` (extend, not rename: `XsltSecurityOptions` stays as a mutable builder that produces
a frozen `SecurityPolicy` via `Build()`; `Clone()` becomes `ToBuilder()`). The policy lives in `Xslt.XPath` (namespace `Xslt.XPath.Security`, since NS1 `Xslt.XPath`) so XPath-only,
XQuery and XSLT use the same type; the loaders (`AccessScope`) move there too.

- `UriPolicy Read`, `UriPolicy Write`: `Schemes` (default `file`), `Hosts` + `Ports` (network only; exact or `*.suffix`), `BaseDirectories`,
  `DenyPrivateAddresses` (default true: loopback, link-local, RFC1918, ULA, metadata 169.254.169.254; checked after DNS resolution on the connected address),
  `FollowRedirects` (default same-host only, max 3, each hop re-checked), `MaxBytes` (default 50 MB), `Timeout` (default 30 s),
  `Custom: Func<Uri, AccessDecision>` for hosts that need arbitrary rules (evaluated last, can only narrow).
- Path rules: canonicalise (`GetFullPath`, `\\?\` and 8.3 normalised), reject `..` after normalisation, reject UNC and device paths (`\\.\`, NTFS streams `:`),
  compare with OS case rules, require trailing separator on roots (already done), and resolve symlinks/junctions (`FileSystemInfo.ResolveLinkTarget(true)`)
  on the final path and on every existing parent before the prefix test; open with the resolved path (narrow the TOCTOU window by `FileShare.Read` and re-check
  `ResolveLinkTarget` after open). Write: create directories only below the root; never overwrite unless `Overwrite = true`.
- `Limits`: `MaxRecursionDepth` (default 2000 XSLT calls, 1000 expression nesting at parse), `MaxNodes` (per document and per run), `MaxOutputCharacters`,
  `MaxStringLength`, `MaxSequenceLength`, `MaxEntityCharacters` (existing), `MaxDocumentBytes`, `RegexMatchTimeout`, `MaxSteps` (fuel counted in the
  evaluator loop, iterate, apply-templates), `WallClockTimeout`, `CancellationToken` (checked at every fuel tick; also passed to HTTP).
- `Features`: flags `DynamicEvaluation` (xsl:evaluate), `FnTransform`, `Network`, `ExternalDtd`, `ResultDocumentFiles`, `Environment`, `ExtensionFunctions`.
- `Redaction`: `RedactPaths`.
- `Profile`: `SecurityPolicy.Secure` and `SecurityPolicy.Permissive` (named presets); both are just values of the above.

### 3.2 Profiles

| Setting | Secure (new default) | Permissive (test runners, trusted use) |
|---|---|---|
| DTD | `InternalSubset`, entity cap 1M chars | `ExternalSubset` |
| Read | `file` below stylesheet dir, source dir, `AllowedDirectories`; no network | any file; network still off |
| Write | no files (handler required) or only `AllowedOutputDirectories`; no overwrite | any |
| `xsl:evaluate` / `fn:transform` | OFF | ON |
| Limits | depth 2000, 10M nodes, 100M output chars, regex timeout 2 s, wall clock off but token honoured | none (as today) |
| Env vars / extension functions | OFF | OFF until host provides |
| Error paths | redacted | full |

Today's `XsltSecurityOptions.Permissive` remains the object used by the conformance runners; its meaning is unchanged (limits unset).

### 3.3 Flow of the policy

- XPath-only: `DynamicContext.Security` (new, default `Secure`). `LoadDocument` (row 2) and `json-doc` call `Security.Open(uri)`; with no policy supplied by a host the
  XPath library has no base directory, so the Secure default is "no file access" unless a `DocumentResolver` is set. This breaks today's `doc('file.xml')` for XPath-only users (see 5).
- XSLT: `XsltCompilerOptions.Security` and `XsltTransformation.Security` as now, frozen at `CreateTransformation`, per-run override may only narrow
  (`policy.Intersect(override)`) when the executable was created from untrusted text (opt-in flag `Narrowing`).
- `fn:transform`/`xsl:evaluate`: child policy = parent policy minus consumed budget (fuel, depth, output are shared, not reset per nested run).
- XQuery: `XQueryCompiler` takes the same policy; `doc`/`collection`/`unparsed-text` use it.
- Schema loading, packages, extension functions, streaming: all obtain readers only from `policy.Open*`; extension functions get `IExtensionContext.Policy` read-only and are denied
  I/O unless registered with `Trusted`. Streaming token sources use `policy.ReaderSettings()` and count nodes/characters as they read.
- Resolvers supplied by the host stay trusted but their result is subject to `MaxNodes`/`MaxDocumentBytes`.

### 3.4 Error codes

Keep `XSEC0001` (access denied). Add `XSEC0002` limit exceeded (depth, nodes, string, sequence, output; an entity-cap or DTD failure of a document is not one, it stays the catchable `FODC0002`/`FODC0006`, decision S3 = A in [security-decision-brief.md](security-decision-brief.md)), `XSEC0003` time or step budget exhausted, `XSEC0004` cancelled
(`OperationCanceledException` mapped), `XSEC0005` feature disabled by policy (replaces XTDE3175 for `fn:transform`; `xsl:evaluate` keeps XTDE3175 because the spec names it),
`XSEC0006` regex budget exceeded (spec maps to `FORX0002` only for syntax; use a dedicated code and let `try/catch` see it). Existing XTDE9001 (recursion) becomes `XSEC0002`
with the old text. All are non-recoverable by `xsl:try` unless `Features.RecoverLimits`; recovering resource errors is itself an attack vector.

## 4. Prioritised findings

| ID | Sev | Finding (verified unless noted) | Location | Fix |
|---|---|---|---|---|
| F1 | High | `json-doc()` in XSLT reads any local file, ignoring `FileAccess`: `json-doc('file:///.../secret.json')` returned the content under default options. `unparsed-text` on the same URI is denied. | `JsonFunctions.cs:36,53` | Install an `IUnparsedTextResolver` backed by `Access.Open` in every XSLT run (as for unparsed-text); XPath-only default denies. |
| F2 | High | XPath-only `fn:doc` reads any file with no policy and caches in a process-wide static dictionary (cross-tenant disclosure). `XPathEvaluator.Evaluate("doc('file:///...')")` returned the secret. | `QNameUriFunctions.cs:317-335` | Policy or resolver required; per-context cache; remove static `DocCache`. |
| F3 | High | Hostile expression kills the process: XPath parser recursion overflows the stack at nesting depth 2000 (`((((...1...))))`), and an unhandled stack overflow cannot be caught. Applies to every stylesheet, `xsl:evaluate`, `fn:transform`. | `Xslt.XPath/Parsing/` `ParserCore` (ParsePath/ParseArrow/ParseCastable chain) | Depth counter in `ParserCore` (limit 500, `XPST0003`/`XSEC0002`); same for XML element nesting in stylesheet compile and for evaluator recursion. |
| F4 | High | Catastrophic regex hangs: `matches(('a' x 40) || 'b', '^(a+)+$')` ran over 25 s (killed). No `MatchTimeout` anywhere. | `RegexTranslator.cs:80,86` | `MatchTimeout` from policy; map `RegexMatchTimeoutException` to `XSEC0006`; NonBacktracking when pattern allows. |
| F5 | High | No resource limits: `string-join((1 to 2000000000) ! 'x')` hung over 60 s with growing memory; 2^40-char string gives `OutOfMemoryException` (not an XPath error); no output, node, step or wall-clock limit; no `CancellationToken` anywhere in `src`. | evaluator, `Output/`, `Sorting/` | Limits and fuel as in 3.1; map OOM-prone ops (string concat, repeat, join) to pre-checked limits. |
| F6 | Med | `fn:transform` ignores `AllowDynamicEvaluation=false`: a nested stylesheet from `stylesheet-text` ran `xsl:evaluate` (returned 2) although the host disabled it. The new `XsltCompilerOptions` at line 269 does not copy the flag, `StaticParameters` are the only carry-over. | `FnTransform.S8d.cs:269-274` | Copy options (`AllowDynamicEvaluation`, future limits); gate `fn:transform` by the same feature switch. |
| F7 | Med | Result documents default to the working directory when `BaseOutputUri` is unset, so a stylesheet can create or overwrite files below the process cwd (verified: `cwdwrite.txt` written). Traversal itself is blocked (`../secret/pwn.txt` gave XSEC0001, verified). | `ResultDocument.cs:134,167`, `XsltTransformation.cs:102` | Secure profile: no file writes without explicit `AllowedOutputDirectories` or handler; no overwrite. |
| F8 | Med | Network, once enabled: automatic redirects, no host or port allow-list, loopback and metadata addresses reachable (SSRF), shared static `HttpClient` with no per-run timeout or cancellation. | `AccessScope.cs:23,104-123` | Section 3.1 `UriPolicy`; `SocketsHttpHandler.ConnectCallback` validates the resolved IP; `AllowAutoRedirect=false` plus manual hops. |
| F9 | Med | `parse-xml` and `stream-available` use bare `XmlReaderSettings` (DTD parse, no policy limit): the entity cap is whatever .NET defaults to (errored only at about 1e7 characters) instead of `MaxCharactersFromEntities`; `Dtd=Prohibit` is ignored by `parse-xml`. | `XsltXmlParserHook.S8d.cs:22`, `XsltFunctionSet.S8d.cs:60` | Use `AccessScope.ReaderSettings()` (no resolver for strings). |
| F10 | Med | Deep or large trees are slow: 100 000-deep document, `copy-of` and serialize took 28 s (likely quadratic path/ancestor work). Recursion guard works but a hostile recursion took 24 s to hit it. | tree builder, copy, `RecursionGuard` | Profile, add `MaxNodes`/depth; guard by counter (fast fail) before stack probe. |
| F11 | Low | Paths are compared lexically: symlinks, junctions, 8.3 names, `\\?\` prefixes and NTFS streams can escape or alias a root (documented as out of scope; should be fixed because the secure profile claims containment). | `AccessScope.cs:63-67` | Section 3.1 path rules. |
| F12 | Low | `UnparsedEntities.LoadEntities` reads the source file with `File.ReadAllText` and `DenyRead` is applied only to the DTD file; DTD regex runs over the whole document text (regex DoS on `DoctypeRegex`). | `UnparsedEntities.cs:90` | Use `Access.Open`, bound the text length. |
| F13 | Low | Error text exposes absolute local paths and the policy internals. | `AccessScope.cs:75-95` | `RedactPaths`. |
| F14 | Low | `AccessScope` grants every `ReadRoot` from the *stylesheet and initial-context directories* even when the context document came from an untrusted upload path; a source in a shared directory exposes its siblings. | `AccessScope.cs:36-39` | Secure profile: only stylesheet directory by default; context-document directory opt-in. |
| F15 | Info | Verified OK: DOCTYPE external entities not loaded by default; `document()` outside roots denied; network denied by default; env vars empty; range over `int.MaxValue` rejected; `xsl:evaluate` honours the file policy. | | keep as regression tests |

## 5. Implementation tasks (SEC2..SEC11)

Gates for every task: `dotnet build` warning-free; the existing unit tests; all conformance baselines unchanged (QT3, XSLT 2.0, XSLT 3.0, XQuery, streaming)
because runners use the Permissive profile; new tests in `tests/Xslt.Transform.Tests/Security/` and `tests/Xslt.XPath.Tests`; update `docs/security.md`.

| Task | Goal | Files | Depends | Wave |
|---|---|---|---|---|
| SEC2 | Quick fixes F1, F9, F12, F6 (copy flags into nested fn:transform): json-doc via policy, parse-xml settings, unparsed-entities via `Access.Open`. Pure bug fixes, defaults unchanged for the policy-conforming cases. | `JsonFunctions.cs`, `XsltXmlParserHook.S8d.cs`, `XsltFunctionSet.S8d.cs`, `UnparsedEntities.cs`, `FnTransform.S8d.cs`, XSLT hook registration | none | 1 |
| SEC3 | Parser and evaluator depth limits (F3): depth counters in `ParserCore`, XML nesting in the stylesheet reader, evaluator; `XSEC0002`. Tests: nesting 100 000 gives an error not a crash (run in a subprocess test). | `Xslt.XPath/Parsing/**`, `Evaluation/*`, `Errors.cs` | none | 1 |
| SEC4 (**done**: data model, presets `Restricted`/`Permissive`/`Legacy`, `DynamicContext.Security`, XSEC0002..0006, XSEC non-catchable; limits and features other than entity cap and `DynamicEvaluation` are carried but enforced by SEC5-SEC10) | `SecurityPolicy` type + `Limits`, move `AccessScope` to `Xslt.XPath`, keep `XsltSecurityOptions` as builder, `DynamicContext.Security`, error codes, `Secure`/`Permissive` presets (defaults not yet flipped). | `Security/*`, `DynamicContext.cs`, `XsltCompiler*`, `XsltTransformation*` | SEC2, SEC3 (touch same files) | 2 |
| SEC7 (**done**: scheme/host/port allow-list, manual redirects with per-hop checks, private-address block on the connected address, `Timeout`/`MaxBytes`, path canonicalisation, symlink/junction resolution with re-check after open, `Write.Overwrite`, Deny plus explicit output roots; F14 context-directory opt-in not done) | URI policy: host/port/scheme allow-list, redirects, private-address block, size/timeout from policy, path canonicalisation and symlink resolution (F8, F11, F14), write rules and no-overwrite (F7). | `Security/AccessScope.cs`, `ResultDocument.cs`, `T11` | SEC4 | 3 |
| SEC6 (**done**: `ExecutionBudget` in `Xslt.XPath.Security`, ticks at template, function, for-each, iterate, for-each-group, apply-templates, sort, key and accumulator steps; `XsltTransformation.Transform(CancellationToken)` and `CancellationToken`; measured about 1 ns per tick, default path one null check; XPath evaluator loop not ticked, see docs/security.md) | Fuel counter, wall-clock timeout, `CancellationToken` (F5 rest): tick in function calls, templates, iterate, loops, sort comparer; `Transform(CancellationToken)`; `XSEC0003/4`. | `Runtime/*`, `Iterate/`, `Sorting/`, `Keys/`, `Accumulators/` | SEC4 | 3 |
| SEC5 (**done**: regex `MatchTimeout` to XSEC0006 in all regex functions and `xsl:analyze-string`; `MaxStringLength` in concat/string-join/replace, `MaxSequenceLength` in range/tokenize, `MaxOutputCharacters` in the principal final sink, all XSEC0002; `DynamicContext` copies keep a policy that sets limits; NonBacktracking not used; `xsl:result-document` sinks not yet limited, see docs/security.md) | Regex budget (F4) and string/sequence/output limits (F5 part): `MatchTimeout`, pre-checks in concat, `string-join`, `replicate`-like ops, `MaxOutputCharacters` in sinks. | `RegexTranslator.cs`, string functions, `Output/*` | SEC4 | 3 (parallel with SEC6, SEC7) |
| SEC8 (**done**: `DynamicContext.Security` governs `fn:doc`/`doc-available`/`unparsed-text*`/`json-doc` in XPath-only and XQuery through `AccessScope` (`PolicyAccess`, `DefaultDocumentLoader` moved to `Xslt.XPath`); per-run cache in a side-table `SecurityState`, static `DocCache` replaced; `XQueryCompiler.Security`, `XQueryContext.Security`; no policy and no resolver is unchanged behind the switch `PolicyAccess.PolicyRequiredWithoutHost` for SEC10 (a small `LegacyDocCache` stays for that branch); evaluator-loop budget tick NOT done, open for SEC9/SEC11, see docs/security.md) | XPath-only and XQuery integration (F2): policy in `DynamicContext`, per-context doc cache, remove static `DocCache`, XQuery compiler uses policy; resolvers for `unparsed-text`, `json-doc`. | `QNameUriFunctions.cs`, `ResourceFunctions.cs`, `Xslt.XQuery/*` | SEC4 (XQuery work from the XQuery agent merged first) | 3 |
| SEC9 (**done**: `FnTransform` feature enforced (`XSEC0005`), `DynamicEvaluation` also checked against the run policy (`XTDE3175` kept); nested `fn:transform` shares the caller's `ExecutionBudget`, inherits `MaxExpressionDepth` and the policy (`SecurityPolicy.NarrowedBy`, narrowing only), new `MaxNestedTransforms`; `RedactPaths` implemented (`PathRedactor`); `MaxMessages`/`MaxMessageCharacters`; `xsl:result-document` sinks limited; XPath evaluator ticks the budget at function calls, path steps and `for` iterations via the side-table state, no field added, quick `--compare` unchanged; see docs/security.md) | Dynamic evaluation switches: `Features.DynamicEvaluation`/`FnTransform`, shared budget for nested runs, child policy narrowing, `RedactPaths`, message caps (F6 rest, F13). | `Evaluate/*`, `FnTransform.S8d.cs`, `Instructions/Message.cs` | SEC5, SEC6 | 4 |
| SEC10 | Flip defaults: the Secure profile becomes default for `XsltCompilerOptions`/`XPathEvaluator`; `SecurityPolicy.Legacy` compatibility preset; migration doc; update runners to Permissive explicitly (they already are). | options, docs, tools | SEC5..SEC9 | 5 (serial) |
| SEC12 (**partly done**: fixes of SEC11 findings F4 (`MaxNodes`/`MaxDocumentBytes` at the built-in loaders), F6 (`MaxRecursionDepth` counted in `ExecutionBudget`, XSEC0002), F7/F8 (huge integers), F9 (token and wall clock linked into HTTP reads); F11, the carry cost of a policy with limits, is left for a separate design analysis, so the 3 percent goal is still open) | See docs/security.md section SEC12. | `Xslt.XPath/Security`, `Xslt.Transform` call sites | SEC11 | done except F11 |
| SEC11 (**started, first wave done**: `tests/Xslt.Transform.Tests/Security/Hostile/` (nesting bombs in a child process, entities, limits, network with a local `HttpListener`, file system, nested runs, redaction, the capability matrix that reads section 2 of this file), `tests/Xslt.XPath.Tests/HostileXPathXQueryTests.cs`, `tools/SecurityFuzz` (probes and seeded fuzzer), `tools/Benchmarks budget` (opt-in overhead profile); findings `SEC11-F1` to `F11` with skipped failing tests, see docs/security.md "Hostile-input tests and fuzzing". Still open: SEC13 corpus work (URI/path normalisation fuzz target, minimised crashes as tests), tests for the findings' fixes, XPath-only/XQuery budget) | Hostile-input test suite and fuzz harness (nesting, entities, regex, recursion, big strings, redirects with a local test server, symlink/junction on Windows) plus benchmarks showing fuel overhead below 3 percent. | `tests/*`, `tools/*` | SEC4 onwards, grows per wave | continuous |

Streaming, schema and extension-function designs consume the policy through SEC4; they need no separate tasks, only an acceptance line "all I/O through `SecurityPolicy`" in their task lists.

### Compatibility impact of changing defaults

| Change | Breaks | Migration |
|---|---|---|
| Limits on by default (depth, nodes, output, regex timeout) | very large legitimate transforms | `Limits = Limits.None` or `SecurityPolicy.Legacy`; limits are generous (10M nodes) |
| Result-document files off without roots | hosts that rely on cwd writes | set `AllowedOutputDirectories` or `ResultDocumentHandler` |
| XPath-only `doc()` needs policy or resolver | embedders using `doc('relative.xml')` | `DynamicContext.Security = SecurityPolicy.Permissive` or a `DocumentResolver` |
| `xsl:evaluate`/`fn:transform` off | stylesheets using them | `Features.DynamicEvaluation = true` (compiler option `AllowDynamicEvaluation = true` still wins) |
| Context-document directory no longer readable | stylesheets reading siblings of the source | `AllowedDirectories` |
| Network redirects/private IPs blocked | internal-service use | `Hosts` allow-list and `DenyPrivateAddresses=false` |
| Migration switch | one: `SecurityPolicy.Legacy` (today's behaviour exactly, marked `[Obsolete]` after one release) and an env var `XSLT_SECURITY_PROFILE=legacy` is deliberately **not** offered (ambient configuration defeats the purpose) | |

## 6. Open questions for the owner

1. Is the primary product use a trusted batch tool (secure defaults mostly friction) or a multi-tenant service (secure defaults essential)? It decides whether SEC10 flips defaults in one release or after a deprecation cycle.
2. Should `xsl:evaluate` and `fn:transform` be ON or OFF by default? The XSLT 3.0 test suite needs them; the Permissive runner profile covers that, but real users of 3.0 may not expect a switch.
3. XPath-only: is `doc('file.xml')` without any configuration a supported scenario (README examples)? If yes, keep file access relative to the process cwd as a documented exception, or require the one-line opt-in?
4. Network: allow-list only (hosts) or also a global ON flag as today? Is blocking private IP ranges by default acceptable for intranet deployments?
5. Fuel/timeout: acceptable overhead budget in the evaluator hot path (proposed below 3 percent)? Is `CancellationToken` plus wall-clock enough, or do you want deterministic step limits for reproducible rejection?
6. Symlinks: resolve and re-check (secure, small cost, behaviour change for symlinked content trees) or keep lexical comparison?
7. Should limit errors be catchable by `xsl:try`/`fn:error` handlers (convenient, but lets a stylesheet suppress DoS protection)?
8. Is the host-extension author really out of scope, or should extension functions run with a restricted `IExtensionContext` (no raw `File`/`HttpClient` guarantees are possible in .NET anyway)?
9. Which spec sections should be re-verified before release? Unverified here: XSLT 3.0 10.4/27.6/4.7 wording, F&O 14.6 (fn:doc, unparsed-text), 16.3 (fn:transform), 5.6 regex limits; the fetch tool could not reach them.
10. The spec asks for deliverables in `docs/security/`; is splitting this file there (SEC12) acceptable, or should it stay one document?

## 7. Alignment with the owner's specification (`security-task-suggestion.md`)

This file is the SEC1 baseline for the specification's sections 1-9. SEC12 later splits it into the four `docs/security/` documents once the code facts have settled. "Out of scope" means design only.

| Spec section | Status | Evidence / task |
|---|---|---|
| 1 Assessment | done (1, 2) | No cancellation or timeout exists (no `CancellationToken` in `src`); only `RecursionGuard` (`Errors.cs:35`). Trusted vs untrusted stylesheet/source: profiles in 3.2. |
| 2 Policy, common authorization | designed (3) | Choke point is `AccessScope.Open` plus the XML reader settings; every bypass found (F1, F2, F9, F12) skips it. SEC4, SEC7, SEC8; nested runs F6/SEC9; SEC11 adds an inventory test failing on any `File.*`, `XmlReader.Create`, `HttpClient` use outside the policy classes. |
| 3 XML parser | covered | External DTD/entities safe by default (F15), entity cap verified but `parse-xml` has its own settings (F9). `XmlReader` nesting is iterative (100 000 deep loads, F10); the XPath parser is not (F3). Input size limit: SEC5. |
| 4 SSRF / filesystem | covered (matrix 1-15; F1, F2, F7, F8, F11, F14) | Redirects, private ranges, metadata address, URI normalisation, alternate schemes (only file/http/https handled), indirect loading through included stylesheets (same `AccessScope`, `ModuleLoader.cs:75`). `xsl:stream` is the old draft name; the engine has `xsl:source-document` (row 29). SEC7. |
| 5 Extension functions / code execution | satisfied by design | `XsltCompilerOptions.ExtensionFunctions` (`XsltCompilerOptions.EX0.cs`) is null by default, an immutable explicitly registered set. No `Assembly.Load`, `Activator`, `Reflection.Emit`, `Process`, method lookup or script support in `src` (grep). Registration by delegate or explicit type, never by implicit scan (`AddAssembly` is host-called). As implemented (EX3/EX4): `xsl:evaluate` sees only functions marked `VisibleInDynamicEvaluation`; nested `fn:transform` runs do **not** inherit the set or `Services` (stricter than the original SEC9 proposal, see [security.md](security.md)). |
| 6 DoS | covered (matrix 19-25; F3-F5, F10) | Reliable in the runtime: depth counters, entity cap, regex timeout, pre-checks, output counter, cooperative token/deadline. Not reliable: a hard memory cap and preemption of blocking host calls; documented, process isolation recommended for hostile tenants. |
| 7 Test suite | planned (SEC11) | Subfolders as the spec; each finding a test with threat/context/expected/observed/mechanism; mock HTTP via loopback `HttpListener`; crash tests (F3) in a child process. |
| 8 Fuzzing | planned (SEC13) | XPath parser, stylesheet compile, URI/path normalisation; conformance corpora as seeds. |
| 9 CVE review | SEC12; identifiers **unverified** (recollection only) | See 7.1. |
| 10 Deliverables | A/B/F: SEC12 (+SEC10); C: SEC12; D: SEC11; E: SEC2..SEC10 | |

### 7.1 CVE applicability (verify against advisories in SEC12)

| CVE | Root cause as recalled | Applicability | Test |
|---|---|---|---|
| CVE-2022-34169 Xalan-J | XSLTC bytecode generation, integer truncation | Not applicable: interpreted model, no IL; keep (grep gate for `Reflection.Emit`) | gate |
| CVE-2019-11068 libxslt | read/write security checks bypassed by another URI form | Potentially applicable: lexical path checks (F11), check on string rather than opened resource | SEC7 alias tests (`..`, `%2e`, junction, 8.3, `\\?\`, UNC, redirect) |
| CVE-2025-24855, CVE-2024-55549, CVE-2021-30560 | native use-after-free | Not applicable to managed code; lesson: caches outliving their tree (F2 static cache) | none |
| CVE-2026-58400 GeoNetwork/Saxon | unsafe integration, dynamic features on untrusted input | Potentially applicable: `xsl:evaluate`, `fn:transform`, `ExtensionFunctions` enabled by the host | SEC9 gates |

## 8. Cost principle (docs/architecture.md "Goal and cost principle")

Checks sit at boundaries and add nothing to the default path of a stylesheet that does not cross them.

- Always on, once per resource or compile: document open, result-document, HTTP, reader settings, parse-time nesting counter.
- Per-item enforcement (fuel tick, deadline poll, output and node counters, string pre-checks) is the only measurable cost, so it is **opt-in**: active only when a limit or `CancellationToken` is set (the evaluator reads one nullable `Run.Budget`; null means no tick). SEC6 compares (a) a local counter checked at call/iteration boundaries every 1024 ticks with (b) a separate budgeted evaluator chosen at construction (zero cost unused, duplicated code, rejected unless (a) regresses). The output counter piggybacks on the sink's chunk flush.
- Amends 3.2: fuel, node and output limits belong to the `Restricted` preset, not to the library default. The default stays boundary-only (today's defaults plus F1, F2, F9 fixes), which is allocation-neutral. `Regex.MatchTimeout` is measured before becoming default.
- Gate of every task: `tools/Benchmarks compare --metric alloc` shows no regression on the default scenarios without a policy (and is reported with `Restricted`), plus unchanged conformance gates.

### 8.1 Added and amended tasks

| Task | Goal | Depends | Wave |
|---|---|---|---|
| SEC4 (amended) | API follows existing conventions: `XsltCompilerOptions.Security` stays; presets `Restricted`/`Permissive`; spec flags map: `AllowFileAccess`/`AllowNetworkAccess` to `Read.Schemes`, `AllowExtensionFunctions` to `Features`, `MaxExecutionTime` to `WallClockTimeout`, `MaxOutputBytes` to `MaxOutputCharacters` (bytes are known only after encoding; documented) | SEC2, SEC3 | 2 |
| SEC6 (amended) | Budget opt-in per section 8; alloc benchmark is the acceptance gate | SEC4 | 3 |
| SEC9 (amended) | Also: nested runs inherit the budget (`ExtensionFunctions` are deliberately not inherited, see [security.md](security.md)) | SEC5, SEC6 | 4 |
| SEC11 (amended) | Spec layout, positive tests (authorised access still works), bypass-inventory test | SEC4.. | continuous |
| SEC12 | Split docs into `docs/security/` (assessment, policy, CVE review verified against advisories, summary) | SEC10 | 5 |
| SEC13 | Fuzzing harness (XPath parser, stylesheet compile, URI/path normalisation); minimised crashes become SEC11 tests | SEC3, SEC4 | 3-4, parallel |

Out of scope: preemptive time and hard memory guarantees (not achievable in managed code), reflection hardening (no reflection exists; only a regression gate), script execution (not implemented, stays so).
