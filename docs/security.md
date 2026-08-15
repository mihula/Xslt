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
`MaxSteps`, `WallClockTimeout` and cancellation are enforced since SEC6 (see "Execution budget"); regex timeout, string, sequence and output limits are enforced since SEC5 (see "Resource limits"); `Features.FnTransform` and redaction are carried for SEC9/SEC10. `DynamicContext.Security` is null unless a host or the XSLT run sets it.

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

Notes. NonBacktracking is not used: `RegexOptions.NonBacktracking` changes capture-group results and cannot be proved identical, so the timeout is the only budget. `MaxOutputCharacters` is counted per final result and is not yet applied to `xsl:result-document` results (that sink is created in `ResultDocument.cs`; the hook is `FinalSinks.Limit`). `DynamicContext` copies (focus, variables, function bodies) carry the policy only when it sets a limit other than the entity cap (`SecurityLimits.HasEvaluationLimits`), because a copy then costs a side-table entry; policies without such limits (`Legacy`, `Permissive`) allocate nothing extra.

## Dynamic evaluation

`xsl:evaluate` and `fn:transform` execute text supplied at run time. `XsltCompilerOptions.AllowDynamicEvaluation = false` switches `xsl:evaluate` off (evaluating it is XTDE3175 and `system-property('xsl:supports-dynamic-evaluation')` is `no`); the default is `true`. `fn:transform` runs through `ITransformHook` and takes the security options of the calling run (`XsltSecurityOptions`), so file and network access stay under the same policy; a nested stylesheet also inherits `AllowDynamicEvaluation` (it cannot run `xsl:evaluate` when the caller may not). `parse-xml()` and `stream-available()` use the DTD mode and the entity expansion limit of the policy. Executing untrusted stylesheets additionally requires the defaults above; CPU and memory exhaustion by stylesheet logic is out of scope.

## Resolvers supplied by the host

`StylesheetResolver`, `DocumentResolver`, `UnparsedTextResolver`, `CollectionResolver` and `ResultDocumentHandler` are trusted: the
host decides what they return, the policy is not applied to what they load. When `DocumentResolver` returns null the built-in,
policy-checked loader is used (never an unchecked file read). `collection()` has no built-in loader: without a resolver it fails with
`FODC0002`.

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

What counts as a step: a template rule invocation, a stylesheet function call, each item processed by `xsl:apply-templates`, `xsl:for-each`, `xsl:iterate` and `xsl:for-each-group` (per group), each sort key evaluation plus the comparisons of the sort (charged as n log n up front), each node visited while building a key index, and each node visited by an accumulator. The step counter is exact; the clock and the token are polled every 1024 steps, so cancellation and timeout take effect at that granularity and only between steps. A single long-running XPath expression or a host callback is not interrupted (the XPath evaluator loop is not ticked: the engine's `DynamicContext` has no per-run slot, adding one would cost the default path). Infinite recursion of functions and templates is covered because every call is a step.

`ExecutionBudget` (`Xslt.XPath.Security`) is the shareable object: `ExecutionBudget.Create(limits, token)` returns null when nothing is limited, and a run without a budget executes `run.Budget?.Tick()` as one null check and allocates nothing. A budget may be shared by nested runs (`fn:transform`, `xsl:evaluate`, SEC9) so that they consume the same fuel and deadline (internal `XsltTransformation.SharedBudget`).

Cost: one `Tick` is about 1 ns with all three parts on (a decrement, a mask test and a poll every 1024 steps), against 1 to 2 microseconds of engine work per template or function call; the quick benchmark gate shows the default path byte-identical in allocations.

## Host extension functions (EX4)

Extension functions registered by the host (`XsltCompilerOptions.ExtensionFunctions`, see [extension-functions-design.md](extension-functions-design.md)) run as trusted host code: the file and network policy does not constrain what a function does on its own, and a stylesheet author can call anything registered, so an untrusted stylesheet should only run with a set the host is willing to expose. The engine gives the host these controls:

- **Dynamic code.** `xsl:evaluate` sees only functions registered with `VisibleInDynamicEvaluation()` (default false); anything else is XTDE3160, also through `function-lookup`.
- **Reads through the policy.** `ExtensionContext.ResolveReadAccess` and `OpenRead` apply the transformation's `FileAccess`, `AllowedDirectories`, network and redirect rules, but only for functions registered `Trusted()`. An untrusted function is denied with `XEXT0003` (catchable); a policy denial is `XSEC0001` (not catchable).
- **Cancellation and time.** The run token and budget (`XsltTransformation.CancellationToken`, `MaxSteps`, `WallClockTimeout`) are checked before every extension call and reach the function as `ExtensionContext.CancellationToken`. `CallTimeout(TimeSpan)` adds a per-call cooperative limit; expiry is `XSEC0003`. Synchronous host code that ignores the token cannot be interrupted.
- **Services.** `XsltTransformation.Services` supplies the host objects a function may use (kept once per run); the engine never creates instances or uses reflection to find them.
- **Error classes.** `XSEC*` errors raised inside host code abort the run (not caught by `xsl:try`); `XEXT0001` (host exception) stays catchable. `ExtensionContext.Message` writes to the `xsl:message` sink.

With no function set the run is unchanged and binds nothing.
