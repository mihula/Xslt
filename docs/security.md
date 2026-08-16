# Security model

The processor is safe by default: it never reads or writes outside the directories it was given and never touches the network
unless the host opts in. All knobs live in one public class, `XsltSecurityOptions`
(`XsltCompilerOptions.Security`, copied into the `XsltExecutable`, overridable per run with `XsltTransformation.Security`).

See [security-analysis.md](security-analysis.md) for the threat model review, known gaps and the planned unified policy.

## Threat model

Untrusted stylesheets and/or untrusted source documents. Attacks considered: XXE (external entities / external DTD subset reading
local files or URLs), entity expansion ("billion laughs"), `document()`/`doc()`/`unparsed-text()`/`xsl:include`/`xsl:import`
reading arbitrary files or doing SSRF, and `xsl:result-document` overwriting arbitrary files. Out of scope: CPU/memory exhaustion by
the stylesheet logic itself and resolvers supplied by the host.

## Defaults and options

| Option | Default | Meaning |
|---|---|---|
| `Dtd` | `InternalSubset` | `Prohibit`: a DOCTYPE is an error. `InternalSubset`: the internal subset is parsed (entities, ID attributes), no external DTD/entity is ever loaded. `ExternalSubset`: external DTD subset and external entities are loaded through the access policy below (`file:` only unless `AllowNetwork`). |
| `MaxCharactersFromEntities` | 1 000 000 | Cap on characters produced by entity expansion per document (billion-laughs guard). |
| `FileAccess` | `BaseRelative` | Read access to `file:` resources for `doc()`, `document()`, `unparsed-text*()`, `json-doc()`, `unparsed-entity-uri()` (the document is re-read), `xsl:include`/`xsl:import`, external DTDs. `Deny`: no file reads. `BaseRelative`: only files under the stylesheet's directory, the directory of the initial context document and `AllowedDirectories`. `Unrestricted`: any local file. UNC/remote-host file URIs only with `Unrestricted`. |
| `AllowedDirectories` | empty | Extra read roots for `BaseRelative`. |
| `AllowNetwork` | `false` | Permit `http:`/`https:` reads (30 s timeout, 50 MB cap) for the same inputs. Other schemes are never loaded by the built-in loaders. |
| `ResultDocumentAccess` | `BaseRelative` | Where `xsl:result-document` may write when no `ResultDocumentHandler` is set. `Deny`, `BaseRelative` (under the directory of `BaseOutputUri`, or of the working directory when unset, plus `AllowedOutputDirectories`) or `Unrestricted`. |
| `AllowedOutputDirectories` | empty | Extra write roots. |

`XsltSecurityOptions.Permissive` returns `Dtd = ExternalSubset`, `FileAccess = Unrestricted`, `ResultDocumentAccess = Unrestricted`
(network stays off); the W3C conformance runner opts in to it.

## The policy object (SEC4)

`XsltSecurityOptions` is a mutable builder; `Build()` freezes it into an immutable `SecurityPolicy` (`Xslt.XPath.Security`, in the `Xslt.XPath` assembly) with `Dtd`, `Read`/`Write` (`UriPolicy`), `Limits`, `Features` and `Redaction`;
`XsltSecurityOptions.From(policy)` / `ToBuilder()` go back (`Clone()` stays as a compatibility alias). `DtdMode` and `FileAccessMode` moved to the `Xslt.XPath` assembly but keep the namespace `Xslt.Transform`.
Presets: `SecurityPolicy.Legacy` (today's defaults, still what you get without configuration), `SecurityPolicy.Permissive` (trusted input and conformance runners, `XsltSecurityOptions.Permissive`)
and `SecurityPolicy.Restricted` (the secure preset: internal DTD subset, reads below the base directories, no result-document files, `xsl:evaluate` and `fn:transform` off, limits and redaction set).
The defaults are not flipped yet. Today the policy enforces the DTD mode, the entity cap, file and network access, the `Custom` URI rule, `MaxBytes` and `Features.DynamicEvaluation` (together with `AllowDynamicEvaluation`);
`MaxSteps`, `WallClockTimeout` and cancellation are enforced since SEC6 (see "Execution budget"); regex timeout, string, sequence and output limits are enforced since SEC5 (see "Resource limits"); `Features.FnTransform`, `Features.DynamicEvaluation`, `RedactPaths`, `MaxExpressionDepth`, `MaxMessages`, `MaxMessageCharacters` and `MaxNestedTransforms` are enforced since SEC9 (see "Nested runs, redaction and messages (SEC9)"). `DynamicContext.Security` is null unless a host or the XSLT run sets it; since SEC8 it also governs `fn:doc`, `unparsed-text*` and `json-doc` outside XSLT (see "XPath-only and XQuery use").

## URI and path policy (SEC7)

Applies at the open boundaries only (`AccessScope.Open`, `AccessScope.OpenWrite`); there is no per-node cost. `Unrestricted` file access is unchanged. The defaults are not flipped yet (SEC10).

**Local paths** (`BaseRelative` read and write). The path is canonicalised (`Path.GetFullPath`: `.`/`..` removed, 8.3 names expanded), UNC and device paths (`\server\share`, `\?\`, `\.\`, `CON`/`NUL`) and NTFS streams (`file.xml:stream`) are refused, then every symbolic link and junction on the final path and on each existing parent is followed (`FileSystemInfo.ResolveLinkTarget(true)`) and the physical path is tested against the likewise resolved roots with the OS case rule. A link that leaves the roots is `XSEC0001`; a link that stays inside is followed. Files are opened by the resolved path with `FileShare.Read` and the resolution is repeated after the open (a swapped link gives `XSEC0001`). Roots are resolved lazily on the first check.

**Writing** (`xsl:result-document` to a file, also the streamed variant). Directories are created only below the allowed root. `UriPolicy.Overwrite` (default `true`, `Restricted` sets `false`) controls replacing an existing file; with `false` the file is created with `FileMode.CreateNew` and an existing one is `XSEC0001`. With `ResultDocumentAccess = Deny` (the `Restricted` shape) nothing is written to files unless `AllowedOutputDirectories` names an output root (only those roots, not the directory of `BaseOutputUri`) or a `ResultDocumentHandler` is set.

**Network** (needs `AllowNetwork`, i.e. `http`/`https` in `Read.Schemes`):

| Rule | Behaviour |
|---|---|
| Host allow-list | `UriPolicy.Hosts`, exact or `*.suffix` (subdomains only). Empty means no host is allowed: enabling the network alone reads nothing. Credentials in the URI are refused. |
| Ports | `UriPolicy.Ports`; empty means the scheme default only. |
| Private addresses | `DenyPrivateAddresses` (default `true`) refuses loopback, unspecified, RFC 1918, 100.64/10, link-local (including 169.254.169.254), multicast/reserved, IPv6 ULA/link-local/site-local, IPv4-mapped, 6to4 and NAT64 forms. Checked after DNS resolution on the address actually connected (`SocketsHttpHandler.ConnectCallback`); set `false` for an intranet or a local test server. No proxy is used. |
| Redirects | Handled manually, at most `MaxRedirects` (default 3, 0 = none); every hop runs the full check again (scheme, host, port, `Custom`). Same host only unless `FollowCrossHostRedirects`; never to a non-http(s) URI or from https to http. A violation is `XSEC0001`. |
| Size and time | `MaxBytes` (a larger body is treated as not retrievable, `FODC0002`) and `Timeout` (whole read including redirects and body; expiry is `FODC0002`). |

Builder access: `XsltSecurityOptions.ReadRules` / `WriteRules` carry `Hosts`, `Ports`, `DenyPrivateAddresses`, `MaxRedirects`, `FollowCrossHostRedirects`, `MaxBytes`, `Timeout`, `Overwrite`, `Custom` (the file mode, schemes and directories stay on the builder properties).
Behaviour change of this package: with `AllowNetwork = true` and no `Hosts` the network used to be open to every host; it now reads nothing until a host is allowed.

## Resource limits (SEC5)

Limits come from the active policy (`DynamicContext.Security`, set by the XSLT run; a host evaluating XPath sets it itself). With no policy, `Legacy` or `Permissive` nothing is checked and nothing is allocated for the checks: each site reads the limit once (a null test, hoisted out of loops) and only then measures. Violations are `SecurityPolicyException` and abort the run (`xsl:try`/`xsl:catch` do not catch them).

| Limit | Enforced in | Error |
|---|---|---|
| `RegexMatchTimeout` | `fn:matches`, `replace`, `tokenize`, `analyze-string` (2.0 and 3.x syntax) and `xsl:analyze-string`: the regex is compiled with the timeout (cached per timeout) and a `RegexMatchTimeoutException` becomes `XSEC0006` | `XSEC0006` |
| `MaxStringLength` | `concat` and `\|\|` and `string-join` (total length computed before the string is built), `replace` (result checked as it grows) | `XSEC0002` |
| `MaxSequenceLength` | the range `a to b` (checked before the policy-independent XPDY0130 and before allocation), `tokenize`, and the aggregating expressions comma, `for` and `!` (the running length is compared after each addition; the limit is read once before the loop) | `XSEC0002` |
| `MaxOutputCharacters` | the principal result of an XSLT run: text, attribute values, comments and processing-instruction data written to it, plus an approximation of the markup (twice an element's local name + 5, an attribute's name + 4, a namespace's prefix and URI + 8), so empty elements are counted too; a node copied into the result counts its string value + 8 | `XSEC0002` |

Notes. NonBacktracking is not used: `RegexOptions.NonBacktracking` changes capture-group results and cannot be proved identical, so the timeout is the only budget. `MaxOutputCharacters` is counted per final result: the principal result and, since SEC9, every `xsl:result-document` result (also the streamed variant), each with its own counter. `DynamicContext` copies (focus, variables, function bodies) of an XSLT run carry the policy only when it sets a limit other than the entity cap (`SecurityLimits.HasEvaluationLimits`), because a copy then costs a side-table entry; XSLT runs under `Legacy` or `Permissive` allocate nothing extra. Since SEC8 a policy that a host assigns to `DynamicContext.Security` (XPath-only, XQuery) is always carried to the copies, with or without limits, so it costs one side-table entry per copy; only contexts with no policy are free.

## Dynamic evaluation

`xsl:evaluate` and `fn:transform` execute text supplied at run time. `XsltCompilerOptions.AllowDynamicEvaluation = false` switches `xsl:evaluate` off (evaluating it is XTDE3175 and `system-property('xsl:supports-dynamic-evaluation')` is `no`); the default is `true`. `fn:transform` runs through `ITransformHook` and takes the security options of the calling run (`XsltSecurityOptions`), so file and network access stay under the same policy; a nested stylesheet also inherits `AllowDynamicEvaluation` (it cannot run `xsl:evaluate` when the caller may not). `parse-xml()` and `stream-available()` use the DTD mode and the entity expansion limit of the policy. Executing untrusted stylesheets additionally requires the defaults above; CPU and memory exhaustion by stylesheet logic is out of scope. The policy switches are described next.

## Nested runs, redaction and messages (SEC9)

**Switches.** `SecurityFeatures.FnTransform` off: `fn:transform` raises `XSEC0005` before it looks at its options (also in XPath-only and XQuery use, where the policy on the `DynamicContext` decides; not catchable by `xsl:try`). `SecurityFeatures.DynamicEvaluation` off, or `AllowDynamicEvaluation = false`: `xsl:evaluate` raises `XTDE3175` (the spec names it, so it is kept and stays catchable) and `system-property('xsl:supports-dynamic-evaluation')` is `no`; this is checked against the policy of the run as well as the compiler's, so a per-run policy can switch it off. `Restricted` has both off; `Permissive` and `Legacy` have both on.

**`fn:load-xquery-module` (XQ8).** The function compiles and runs query text found at run time, so it is dynamic code with its own switch: `SecurityFeatures.LoadXQueryModule` (value 128; a separate flag rather than `DynamicEvaluation`, which means `xsl:evaluate`, so a host can allow one and not the other). Off (`Restricted`): `XSEC0005` before the arguments are looked at, not catchable by `xsl:try` or XQuery `try/catch`. On in `Legacy`, `Permissive` and the `XsltSecurityOptions` defaults. Without an installed engine (`XQueryEngine.Install()`, opt-in; `Xslt.Transform` has no reference to `Xslt.XQuery`) the function raises FOQM0006 and the flag is never consulted. The policy in force is that of the calling context narrowed (`NarrowedBy`) by the policy of the XSLT run, so a loaded module can only narrow it. The module is found by a host `IModuleResolver` (trusted, outside the policy, like `DocumentResolver`) or, without one, by its `location-hints` read through the policy (`FileModuleResolver`, `XSEC0001` on denial, not catchable); with no resolver and no policy no module is found (FOQM0002). The imports of the loaded module are resolved the same way. The module runs in a copy of the caller's context: it shares the `ExecutionBudget` (each load is also one step) and the document and text caches of the policy state. Nesting of loads is bounded (64, `XQDY9001`).

**Nested runs.** `xsl:evaluate` runs inside the calling run (same policy, same budget, same limits). `fn:transform` compiles and runs a new stylesheet, which inherits from the caller:

| Inherited | How |
|---|---|
| Policy | the caller's policy object (`policy.NarrowedBy(executable.Policy)`): a nested run can only narrow, never widen. `SecurityPolicy.NarrowedBy(other)` is public: it intersects features, file modes, schemes, hosts, ports and directories, takes the smaller limit and the more restrictive DTD mode, combines `Custom` rules with "and", and keeps redaction if either asks |
| Budget | the SAME `ExecutionBudget` (fuel, deadline, cancellation token), not reset; each `fn:transform` call is also one step |
| Expression depth | `MaxExpressionDepth` of the caller's compiler options, narrowed by the policy limit; since SEC9 the policy's `Limits.MaxExpressionDepth` also applies to ordinary stylesheet compilation (the smaller of option and policy). This closes the known bypass in which a nested stylesheet got the default 500 |
| Nesting | `Limits.MaxNestedTransforms`: how many `fn:transform` runs may sit inside one another (`XSEC0002`); `Restricted` sets 8. Each nested run is a thread with a large stack, so a stylesheet that transforms itself needs this bound (or a step budget) |
| Output limit | the same `MaxOutputCharacters` applies to every final result, with a counter per result (not shared: what a nested result contributes to its parent is counted again there when copied) |
| `AllowDynamicEvaluation`, `PackageResolver`, document and collection resolvers | as before |

Not inherited: host extension functions and `Services` (EX4). The nested stylesheet is compiled without a function set, so nothing there could use the services; a host that wants dynamic code to call host functions must register them with `VisibleInDynamicEvaluation()` for `xsl:evaluate` (the nested `fn:transform` stylesheet does not get them).

**`RedactPaths`.** With `Redaction.RedactPaths` the engine removes absolute host paths from the texts it hands out: errors raised by a run (`XsltDynamicException`, the code and any `ErrorName` are kept), static errors from `XsltCompiler.Compile`, the texts of policy-governed `fn:doc`, `unparsed-text*` and `json-doc` errors in XPath-only use, and the text of `xsl:message` (including extension function messages) and warnings that go to `MessageHandler`. Replaced are `file:` URIs, Windows drive paths and UNC paths (by `[redacted]/<last segment>`, trailing sentence punctuation stays) and the directories the run was bound to (base directories, allowed directories, output directory) wherever they occur. Unix paths elsewhere are not guessed at, since they look like XPath expressions. The matching is text based and best effort: a path with spaces is cut at the first space; `MessageNodeHandler` receives the message content node unchanged. The default is off (`Restricted` turns it on), the default path never calls the redactor.

**Message caps.** `Limits.MaxMessages` (count) and `Limits.MaxMessageCharacters` (total characters) bound what a run may send to the message sink, including `ExtensionContext.Message`; exceeding either is `XSEC0002` and ends the run. Default unlimited; `Restricted` sets 10 000 and 10 000 000. A nested `fn:transform` run counts its own messages (it has no message handler).

**Result documents.** Every `xsl:result-document` result (also the streamed variant) is wrapped with the `MaxOutputCharacters` limit, like the principal result; no wrapper without the limit.

**Evaluator ticks.** An XSLT run with a budget ticks it in the XPath evaluator at every function call, path step and `for` iteration (see "Execution budget"). Without a budget the cost is one flag test per site (`quick --compare` shows the default path unchanged).

Tests: `Security/Sec9Tests.cs` (hostile loops and depth bombs through `fn:transform` and `xsl:evaluate`, a stylesheet that transforms itself, disabled switches, narrowing, redaction, message caps, result-document limit).

## Resolvers supplied by the host

`StylesheetResolver`, `DocumentResolver`, `UnparsedTextResolver`, `CollectionResolver` and `ResultDocumentHandler` are trusted: the
host decides what they return, the policy is not applied to what they load. When `DocumentResolver` returns null the built-in,
policy-checked loader is used (never an unchecked file read). `collection()` has no built-in loader: without a resolver it fails with
`FODC0002`.

## XPath-only and XQuery use (SEC8)

Outside XSLT the same policy applies through `DynamicContext.Security` (XQuery: `XQueryCompiler.Security`, overridable per run with `XQueryContext.Security`; a policy on a `DynamicContext` passed to `XQueryExecutable.Evaluate` wins over both).
With a policy on the context:

| Function | Behaviour |
|---|---|
| `fn:doc`, `fn:doc-available` | A host `DocumentResolver` is asked first (trusted, not checked). Otherwise the built-in loader reads through `AccessScope` (`PolicyAccess.LoadDocument`, the loader also used by XSLT): local files only where the policy allows (`BaseRelative` = below the directory of the static base URI plus `AllowedDirectories`), network per the allow-list, DTD per `Dtd`. Denied: `XSEC0001`, not catchable and not turned into `false` by `doc-available`; missing or not well-formed: `FODC0002` (`doc-available` false). |
| `fn:unparsed-text`, `-lines`, `-available` | A host `UnparsedTextResolver` first; otherwise the built-in reader through `AccessScope` (UTF-8, BOM detection, `encoding` argument). Denied: `XSEC0001`; unreadable: `FOUT1170`; encoding or non-XML characters: `FOUT1190`. |
| `fn:json-doc` | Same reader as `unparsed-text` (no XML character check). Denied: `XSEC0001`. |
| `fn:collection`, `fn:uri-collection` | Unchanged: no built-in loader, only the host `CollectionResolver` (trusted), else `FODC0002`. |

The documents and texts a policy-governed run reads are cached in the security state of the context (`SecurityState`, kept in a side table, so contexts without a policy do not grow). Copies of the context (focus, variables, function bodies, `for`) share it, which keeps `doc('a') is doc('a')` true within a run. A new state, and an empty cache, starts when the host assigns `DynamicContext.Security` again, for every `XQueryExecutable.Evaluate` that applies the compiler policy, and for every new context. The old process-wide `DocCache` is gone from this path; set a policy per run (or per tenant) and nothing is shared between runs.
Because a host-assigned policy must hold in every copy of the context, such contexts carry it to their copies (a side-table entry per copy; contexts without a policy pay nothing). An XSLT run keeps its previous rule: copies carry the policy only when it sets limits, and the run applies the access rules in its own loaders.

**Module imports (XQ6).** `import module ... at` is a file/URI boundary decided at compile time. A host `XQueryCompiler.ModuleResolver` is trusted (not checked against the policy, like `DocumentResolver`). Otherwise the default `FileModuleResolver` reads the location hints (relative ones against the base URI of the importing module) through `AccessScope` with `XQueryCompiler.Security`, so the same file/network rules apply and a denial is the static error `XSEC0001`; with no policy and no resolver the default loader is off and every import is `XQST0059` (stricter than `doc()` before SEC10). A hint that cannot be read is skipped; an import left without a module is `XQST0059`.

**Switch for SEC10.** With no policy and no resolver the behaviour is still the one before SEC8: `doc()` and `json-doc()` read any local file, `unparsed-text*` fail with `FOUT1170` (no text resolver), and a small legacy cache (`QNameUriFunctions.LegacyDocCache`, process-wide, weak references) remains for exactly that case; it holds only what the caller could read anyway. `PolicyAccess.PolicyRequiredWithoutHost` (internal, `false`) is the single switch: set to `true` such contexts behave as if they carried `SecurityPolicy.Legacy` (files below the base directory only, no network, `XSEC0001` otherwise) and the legacy branch and `LegacyDocCache` can be deleted. The `true` branch is NOT yet exercised by a test and is not flip-ready as it stands: without a host policy the state is created lazily on the context copy that first calls `doc()`, so sibling and parent copies do not share it and `doc('a') is doc('a')` may then be false across copies. SEC10 must attach the state (a policy and its cache) at the entry points (`XPathEvaluator`, `XPathExpression.Evaluate`, `XQueryExecutable.Evaluate`) instead of relying on this fallback.

Not covered: `MaxNodes` and `MaxDocumentBytes` are not enforced yet for any loader, so the results of host resolvers are not limited either. The XPath/XQuery evaluator ticks the `ExecutionBudget` only inside an XSLT run (SEC9, see "Execution budget"); an XPath-only or XQuery host has no budget, so `MaxSteps` and `WallClockTimeout` do not bound its evaluation. Still open (SEC11): a budget object that XPath-only and XQuery hosts opt into. The `instance of` helper `QueryModule.Matches` builds its own context without a policy; it cannot load resources.

## Error codes

| Code | When |
|---|---|
| `XSEC0001` | The security policy denied an access (file outside the allowed roots, network not enabled, unsupported scheme, result-document path outside the allowed roots). Static error for `xsl:include`/`xsl:import`, dynamic otherwise; never recovered by `document()` (unlike `FODC0002`). Every `XSEC*` error aborts the run: `xsl:try`/`xsl:catch` and XQuery `try/catch` do not catch it (host extension errors, `XEXT0001`, stay catchable). |
| `XSEC0002` to `XSEC0006` | Limit exceeded (0002, also depth), time or step budget (0003), cancelled (0004), feature disabled by policy (0005), regex budget (0006); see `SecurityErrorCodes` and `SecurityPolicyException`. |
| `XTSE0010` | A stylesheet module is not well-formed, including a prohibited DOCTYPE or an exceeded entity limit. |
| `FODC0002` | `doc()`/`document()`/source resource not found, not well-formed, or DTD prohibited/limit exceeded. |

## Tests

`tests/Xslt.Transform.Tests/Security/` covers each row above.

## Execution budget (SEC6)

Stylesheet logic can loop or recurse without bound, so a run can be given an execution budget. It has three independent parts, all opt-in:

| Part | How to set | Error |
|---|---|---|
| Step budget ("fuel") | `SecurityLimits.MaxSteps` (policy `Limits`, `XsltSecurityOptions.Limits`) | `XSEC0003` when exhausted |
| Wall-clock timeout | `SecurityLimits.WallClockTimeout`; the clock starts when the run starts | `XSEC0003` |
| Cancellation | `XsltTransformation.Transform(CancellationToken)` or the `CancellationToken` property (also used by `TransformTo`) | `XSEC0004` (an `OperationCanceledException` from a host callback is mapped to it too) |

Neither error can be caught by `xsl:try`/`xsl:catch`. The `Restricted` preset sets no step or time limit (the host chooses them); `Legacy` and `Permissive` have none.

What counts as a step: a template rule invocation, a stylesheet function call, each item processed by `xsl:apply-templates`, `xsl:for-each`, `xsl:iterate` and `xsl:for-each-group` (per group), each sort key evaluation plus the comparisons of the sort (charged as n log n up front), each node visited while building a key index, and each node visited by an accumulator. The step counter is exact; the clock and the token are polled every 1024 steps, so cancellation and timeout take effect at that granularity and only between steps. Since SEC9 the XPath evaluator also ticks: one step per function call, per path step and per iteration of a `for` expression, so a single long XPath expression is bounded too (it reaches the budget through the side-table security state of its `DynamicContext`, behind the existing "has a policy" flag: contexts without a budget pay one flag test, no field was added). A host callback is still not interrupted. Infinite recursion of functions and templates is covered because every call is a step.

`ExecutionBudget` (`Xslt.XPath.Security`) is the shareable object: `ExecutionBudget.Create(limits, token)` returns null when nothing is limited, and a run without a budget executes `run.Budget?.Tick()` as one null check and allocates nothing. A budget is shared by nested runs: `xsl:evaluate` runs inside the run, `fn:transform` hands its budget to the nested run (internal `XsltTransformation.SharedBudget`), so both consume the same fuel, deadline and token (SEC9).

Cost: one `Tick` is about 1 ns with all three parts on (a decrement, a mask test and a poll every 1024 steps), against 1 to 2 microseconds of engine work per template or function call; the quick benchmark gate shows the default path byte-identical in allocations.

## Host extension functions (EX4)

Extension functions registered by the host (`XsltCompilerOptions.ExtensionFunctions`, see [extension-functions-design.md](extension-functions-design.md)) run as trusted host code: the file and network policy does not constrain what a function does on its own, and a stylesheet author can call anything registered, so an untrusted stylesheet should only run with a set the host is willing to expose. The engine gives the host these controls:

- **Dynamic code.** `xsl:evaluate` sees only functions registered with `VisibleInDynamicEvaluation()` (default false); anything else is XTDE3160, also through `function-lookup`.
- **Reads through the policy.** `ExtensionContext.ResolveReadAccess` and `OpenRead` apply the transformation's `FileAccess`, `AllowedDirectories`, network and redirect rules, but only for functions registered `Trusted()`. An untrusted function is denied with `XEXT0003` (catchable); a policy denial is `XSEC0001` (not catchable).
- **Cancellation and time.** The run token and budget (`XsltTransformation.CancellationToken`, `MaxSteps`, `WallClockTimeout`) are checked before every extension call and reach the function as `ExtensionContext.CancellationToken`. `CallTimeout(TimeSpan)` adds a per-call cooperative limit; expiry is `XSEC0003`. Synchronous host code that ignores the token cannot be interrupted.
- **Services.** `XsltTransformation.Services` supplies the host objects a function may use (kept once per run); the engine never creates instances or uses reflection to find them.
- **Error classes.** `XSEC*` errors raised inside host code abort the run (not caught by `xsl:try`); `XEXT0001` (host exception) stays catchable. `ExtensionContext.Message` writes to the `xsl:message` sink.

With no function set the run is unchanged and binds nothing.
