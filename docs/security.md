# Security model

Since SEC10a the XSLT processor is safe by default: a host that configures nothing gets the `Restricted` preset (reads below the stylesheet directory only, no network,
no result-document files, `xsl:evaluate` and `fn:transform` off, resource limits, redacted paths). All knobs live in one public class, `SecurityPolicyBuilder`
(`XsltCompilerOptions.Security`, copied into the `XsltExecutable`, overridable per run with `XsltTransformation.Security`). Trusted input opts out explicitly,
see "Default policy and migration (SEC10a)". XPath-only and XQuery hosts get their own default since SEC10b, see "Default for XPath-only and XQuery hosts (SEC10b)".

See [security-analysis.md](security-analysis.md) for the threat model review, known gaps and the planned unified policy.

## Threat model

Untrusted stylesheets and/or untrusted source documents. Attacks considered: XXE (external entities / external DTD subset reading
local files or URLs), entity expansion ("billion laughs"), `document()`/`doc()`/`unparsed-text()`/`xsl:include`/`xsl:import`
reading arbitrary files or doing SSRF, and `xsl:result-document` overwriting arbitrary files. Out of scope: CPU/memory exhaustion by
the stylesheet logic itself and resolvers supplied by the host.

## Default policy and migration (SEC10a)

**What changed.** `XsltCompilerOptions.Security` used to start as the `Legacy` policy (what `new SecurityPolicyBuilder()` still is); it now starts as `SecurityPolicyBuilder.Restricted`
(`SecurityPolicy.Restricted`, decision brief S1 and SEC10a). A `null` security (compiler options, a run's `Security`, `use-when`, `xsl:import-schema`) also means `Restricted`. Concretely, a stylesheet compiled with
`new XsltCompiler()` and run with no further setup now has:

| Capability | Default now | Was |
|---|---|---|
| Local files (`doc`, `document`, `unparsed-text*`, `json-doc`, `xsl:include/import`, DTDs) | below the directory of the stylesheet and of the initial context document, plus `AllowedDirectories` | same |
| Network | off | off |
| `xsl:result-document` to files | denied (`XSEC0001`) unless a `ResultDocumentHandler` is set or `AllowedOutputDirectories` names a root; existing files are never overwritten | below `BaseOutputUri` (or the working directory), overwriting allowed |
| `xsl:evaluate` | off (`XTDE3175`, catchable; `system-property('xsl:supports-dynamic-evaluation')` is `no`) | on |
| `fn:transform`, `fn:load-xquery-module` | off (`XSEC0005`) | on |
| Limits | 100 000 000 steps, 5 minutes, 2 000 nested calls (`XSEC0002`), 10 M nodes, 100 M output and string characters, 10 M sequence items, 500 expression depth, regex timeout 2 s, 10 000 messages, 8 nested transforms | none (except the 1 000 000 entity characters) |
| Error and message texts | host paths removed (`RedactPaths`) | full paths |

**Opting out.** Choose the preset that matches how much you trust the input, and assign it where the stylesheet is compiled:

```csharp
// Trusted stylesheets and documents, the behaviour of every version before SEC10a:
var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };

// Trusted, any local file, external DTD subsets, the conformance runners' setting (the network stays off):
var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };

// Restricted with two things changed: start from the default and edit it
var options = new XsltCompilerOptions();
options.Security.AllowedDirectories.Add("/data/shared");
options.Security.Features |= SecurityFeatures.DynamicEvaluation;   // xsl:evaluate on, everything else as Restricted
```

`SecurityPolicyBuilder.Legacy`, `.Permissive` and `.Restricted` return a fresh builder each time. `Legacy` is the exact old default (the property defaults of `new SecurityPolicyBuilder()` are unchanged and equal
`Legacy`, so code that builds its own `SecurityPolicyBuilder` is not affected; only the starting value of `XsltCompilerOptions.Security` moved). Set the preset on `XsltCompilerOptions.Security` rather than only on the run:
`xsl:evaluate` and static expressions are decided at compile time, so `XsltTransformation.Security = Legacy` on an executable compiled under the default does not switch `xsl:evaluate` back on.

**What migrating hosts will hit first** (found while moving the repository's own tests and tools):

- **Deep recursion is refused (corpus finding CF3).** `MaxRecursionDepth` is 2 000: a named template or stylesheet function that recurses 5 000 deep ends in `XSEC0002`. The `quick` benchmark scenarios `st-recursion-named-template-5000` and `st-recursion-function-5000` are refused by `Restricted` for this reason. Raise `Limits.MaxRecursionDepth` or use `Legacy`.
- **`xsl:evaluate` and `fn:transform` stop working** (`XTDE3175`, `XSEC0005`). Switch the feature on (`Features |= ...`); a function called from `xsl:evaluate` needs `visibility="public"` (decision S5).
- **`xsl:result-document` without a handler fails.** Set a `ResultDocumentHandler` (trusted), or name an output root in `AllowedOutputDirectories`.
- **Large inputs meet the limits.** 10 M nodes, 100 M steps and so on. A transform that legitimately needs more raises the limit it hits (`XSEC0002` / `XSEC0003`); `MaxDocumentBytes` is not set by `Restricted`.
- **Error texts no longer show host paths**; code that parses them needs `Redaction = new SecurityRedaction { RedactPaths = false }`.
- **A carried policy costs time.** Because `Restricted` sets limits, every context copy of a run carries the policy (LIM4a made that cheap: `quick --policy restricted` against `Permissive` +0.001 percent allocation, `budget --policy restricted` aggregate median +1.1 percent; the BL1 notes and the SEC10a numbers in [benchmarking.md](benchmarking.md) and the decision brief section 10). Hosts that process trusted input and want the old speed choose `Legacy` or `Permissive`.

**XPath-only and XQuery in SEC10a.** The flip of SEC10a covered XSLT only; XPath-only and XQuery got their default with SEC10b (next section).

**Repository tools and tests.** The conformance runners (`XsltRunner`, `Qt3Runner`, `XsdTestRunner`), `tools/Benchmarks` (`--policy`, default `permissive`) and `StreamBench` name their policy explicitly; `SecurityFuzz` treats "no policy" as `Legacy` for probes and `Permissive` for seed validation. Tests that relied on the old default (several dozen in `Xslt.Transform.Tests`, one in `Xslt.Consumer.Tests`, three in `Xslt.XQuery.Tests`: `xsl:evaluate`, `fn:transform`, result documents without a handler, deep recursion, file-system rule tests) now compile under an explicit `SecurityPolicyBuilder.Legacy`. New tests: `Security/Hostile/DefaultPolicyTests.cs` (hostile inputs refused with no host configuration, and the opt-outs).


## Default for XPath-only and XQuery hosts (SEC10b)

What a host that evaluates XPath or XQuery without XSLT, and without setting a policy, gets since SEC10b. It is **not** the `Restricted` preset: the access rules are those of `Legacy`, the limits and the budget stay opt-in (decision D3 of [security-decision-brief.md](security-decision-brief.md)), and the dynamic-code functions are off.

| | Before SEC10b | Since SEC10b |
|---|---|---|
| `fn:doc`, `fn:json-doc`, `fn:unparsed-text*` without a policy | `doc()` and `json-doc()` read any local file, `unparsed-text*` failed with `FOUT1170` (no text resolver) | Read below the directory of the static base URI only (`Legacy` access rules), no network, `XSEC0001` otherwise; `unparsed-text*` and `json-doc` read files too. A host `DocumentResolver` or `UnparsedTextResolver` stays trusted and is asked first |
| `fn:doc-available` of a denied URI without a policy | `false` | `false` (unchanged; with a host policy a denial still aborts, S2 is a separate step) |
| Document cache | process-wide, weak (`LegacyDocCache`) | one cache per evaluation (`doc('a') is doc('a')` holds inside one evaluation, nothing is shared between evaluations or hosts); `LegacyDocCache` and the unpoliced branch of `fn:doc` are deleted |
| `fn:transform` without a policy | the process-wide hook (installed by `new XsltCompiler()` or `XsltFnTransform.Register()`) ran under `Legacy` | `Restricted` unless the host registers another fallback: `XSEC0005`. RS-03 closed |
| Budget (`MaxSteps`, `WallClockTimeout`, `MaxRecursionDepth`) and cancellation | none at all | opt-in: a policy on the context (`DynamicContext.Security`) or compiler (`XQueryCompiler.Security`) with one of the three limits gets a fresh budget per evaluation (`XSEC0003`); a `CancellationToken` passed to the new overloads cancels (`XSEC0004`) |
| Limits (`MaxSequenceLength`, `MaxStringLength`, regular-expression time) | opt-in through the policy | opt-in through the policy (unchanged) |

**Where the state is attached.** `XPathExpression.Evaluate`, `XPathEvaluator.Evaluate(string, ...)` and `XQueryExecutable.Evaluate` work on a copy of the caller's context; the caller's context is not changed. XQuery always attaches the state (a query can call `doc` in any module or function body); XPath only when the compiled expression names `fn:doc`, `fn:doc-available`, `fn:unparsed-text*`, `fn:json-doc`, `fn:function-lookup`, `fn:transform` or `fn:load-xquery-module` (a static scan at compile time), so an ordinary expression allocates nothing for this. The state is flagged "default": `DynamicContext.Security` stays `null` (it is not a host policy), so the feature switches see no policy. A function item that is called later, outside the evaluation that made it, still falls back to a state attached lazily to the copy that calls it (policy enforced, cache per copy).

**New API.** `XPathExpression.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(XQueryContext, CancellationToken)`, `XsltFnTransform.Register(SecurityPolicy)`.

**Migration.**

```csharp
// trusted XPath: read any local file as before
var ctx = new DynamicContext(item) { Security = SecurityPolicy.Permissive };
// fn:transform for hosts that evaluate XPath/XQuery without a policy (conformance runners, applications that use only the XPath package)
XsltFnTransform.Register(SecurityPolicy.Permissive);
// bound an untrusted evaluation
var restricted = new DynamicContext(item) { Security = SecurityPolicy.Restricted };
var result = expression.Evaluate(restricted, cancellationToken);   // XSEC0003 after 100 000 000 steps or 5 minutes, XSEC0004 on cancellation
```

`XsltFnTransform.Register()` (no argument) still installs the hook but an evaluation without a policy then gets `XSEC0005`; an evaluation with its own policy keeps it. `fn:load-xquery-module` without a policy is unchanged (it needs an `IModuleResolver` or a policy; RS-03 named it too and it is still open). Tests: `Sec8AccessTests` (`*_SEC10b`), `XQuerySecurityTests` (`*_SEC10b`), `Xslt.Transform.Tests/Security/Sec10bTests`, `CapabilityMatrixTests.Row02`.

## Defaults and options

The "Default" column is the value of the property on a fresh `new SecurityPolicyBuilder()` builder, which equals `Legacy`; `XsltCompilerOptions.Security` starts from `Restricted` instead (see above).

| Option | Default | Meaning |
|---|---|---|
| `Dtd` | `InternalSubset` | `Prohibit`: a DOCTYPE is an error. `InternalSubset`: the internal subset is parsed (entities, ID attributes), no external DTD/entity is ever loaded. `ExternalSubset`: external DTD subset and external entities are loaded through the access policy below (`file:` only unless `AllowNetwork`). |
| `MaxCharactersFromEntities` | 1 000 000 | Cap on characters produced by entity expansion per document (billion-laughs guard). |
| `FileAccess` | `BaseRelative` | Read access to `file:` resources for `doc()`, `document()`, `unparsed-text*()`, `json-doc()`, `unparsed-entity-uri()` (the document is re-read), `xsl:include`/`xsl:import`, schema documents of `xsl:import-schema` (SC8: the policy of the compilation is copied into `SchemaSecurityOptions` and the reads go through the same access scope, a denial is XSEC0001), external DTDs. `Deny`: no file reads. `BaseRelative`: only files under the stylesheet's directory, the directory of the initial context document and `AllowedDirectories`. `Unrestricted`: any local file. UNC/remote-host file URIs only with `Unrestricted`. |
| `AllowedDirectories` | empty | Extra read roots for `BaseRelative`. |
| `AllowNetwork` | `false` | Permit `http:`/`https:` reads (30 s timeout, 50 MB cap) for the same inputs. Other schemes are never loaded by the built-in loaders. |
| `ResultDocumentAccess` | `BaseRelative` | Where `xsl:result-document` may write when no `ResultDocumentHandler` is set. `Deny`, `BaseRelative` (under the directory of `BaseOutputUri`, or of the working directory when unset, plus `AllowedOutputDirectories`) or `Unrestricted`. |
| `AllowedOutputDirectories` | empty | Extra write roots. |

`SecurityPolicyBuilder.Permissive` returns `Dtd = ExternalSubset`, `FileAccess = Unrestricted`, `ResultDocumentAccess = Unrestricted`
(network stays off); the W3C conformance runner opts in to it.

## The policy object (SEC4)

`SecurityPolicyBuilder` is a mutable builder; `Build()` freezes it into an immutable `SecurityPolicy` (namespace `Xslt.XPath`, formerly `Xslt.XPath.Security`) with `Dtd`, `Read`/`Write` (`UriPolicy`), `Limits`, `Features` and `Redaction`;

`SecurityPolicyBuilder` (formerly `XsltSecurityOptions`, in `Xslt.XPath`, usable by XSLT, XQuery and schema loading alike) keeps the semantics of its predecessor: an empty `new SecurityPolicyBuilder()` equals `SecurityPolicy.Legacy`, not `Restricted`. Start from `SecurityPolicyBuilder.Restricted` (equivalent to `SecurityPolicyBuilder.From(SecurityPolicy.Restricted)`) for untrusted input. Whether an empty builder should start from `Restricted` is an open owner decision (SECREV2-7); the behaviour is kept and documented, see "An empty builder is Legacy (SECREV2-7)" below.
`SecurityPolicyBuilder.From(policy)` / `ToBuilder()` go back (`Clone()` stays as a compatibility alias). `DtdMode` and `FileAccessMode` live in the `Xslt.XPath` assembly and, since the naming pass (api-review step 10), in the namespace `Xslt.XPath` like the rest of the policy (they were in `Xslt.Transform` before the naming pass and in `Xslt.XPath.Security` before NS1).
Presets: `SecurityPolicy.Legacy` (the defaults before SEC10a; the migration preset), `SecurityPolicy.Permissive` (trusted input and conformance runners, `SecurityPolicyBuilder.Permissive`)
and `SecurityPolicy.Restricted` (the secure preset: internal DTD subset, reads below the base directories, no result-document files, `xsl:evaluate` and `fn:transform` off, limits and redaction set; limits include `MaxSteps`, `WallClockTimeout`, `MaxStringLength` and `MaxSequenceLength` since S1).
Since SEC10a `XsltCompilerOptions.Security` starts as `Restricted` (XPath-only and XQuery: the default access rules of SEC10b). The policy enforces the DTD mode, the entity cap, file and network access, the `Custom` URI rule, `MaxBytes` and `Features.DynamicEvaluation` (together with `AllowDynamicEvaluation`);
`MaxSteps`, `WallClockTimeout` and cancellation are enforced since SEC6 (see "Execution budget"); regex timeout, string, sequence and output limits are enforced since SEC5 (see "Resource limits"); `Features.FnTransform`, `Features.DynamicEvaluation`, `RedactPaths`, `MaxExpressionDepth`, `MaxMessages`, `MaxMessageCharacters` and `MaxNestedTransforms` are enforced since SEC9 (see "Nested runs, redaction and messages (SEC9)"). `DynamicContext.Security` is null unless a host or the XSLT run sets it; since SEC8 it also governs `fn:doc`, `unparsed-text*` and `json-doc` outside XSLT (see "XPath-only and XQuery use").

## Compile-time cancellation and value equality (API step 10)

Every compile entry point has a `CancellationToken` variant (RT-05, partly): `XsltCompiler.Compile(..., token)`, `XQueryCompiler.Compile(string|TextReader, token)`, `XQueryCompiler.CompileLibrary(..., token)` and `XPathExpression.Compile(xpath, sc, token)`. A cancelled token ends the compilation with `SecurityPolicyException` `XSEC0004` (not catchable by `xsl:try`). The XSLT compiler polls it between modules and before every declaration and attaches it, together with the step and time limits of the compilation's policy, to the budget of static expressions (`use-when`, static variables and parameters), so a long-running static expression is stopped too. The XPath and XQuery compilers poll it before and after parsing, and the parsers poll it themselves every 256 tokens (and in the character loops of XQuery direct constructors); an XQuery import chain polls it between modules and parses the imported modules with it, and the XSLT compiler hands the token of the compilation to the parser of every XPath expression of the stylesheet. A cancel stops with `XSEC0004` at most a few hundred tokens later. The cost is one branch per token and only when the token can be cancelled (`CancellationToken.None` takes no extra work; allocations of `quick --compare` are unchanged). A time bound on compilation is a token with `CancelAfter`; a parse is also bounded by the expression depth and chain limits (the chain budget, 4 000 applied operator links, is per top-level expression: each prolog declaration, function body and the main expression start afresh, so a long prolog or a long flat sequence is not limited by it). The chain of `import module` declarations is bounded as well: a chain nested deeper than 500 modules (or a stack that runs low) is `XSEC0002`; before, 20 000 modules that import each other in a row overflowed the stack and ended the process. A step and time limit of the policy now also bounds static expressions (they ran without a budget before).

`XsltCompiler` compiles with a snapshot of the `XsltCompilerOptions` taken when `Compile` is called, and the executable keeps that snapshot, so changing the options object afterwards changes neither a compilation nor an executable. `XQueryCompiler` and `XPathExpression.Compile` already worked on values (the policy is immutable, the static context and the extension function set are immutable).

The policy records have value equality: two policies built separately with the same settings are equal (`UriPolicy` compares its lists element by element in order, and `Custom` by delegate equality). The engine never relies on it (it compares policies by reference), so it costs nothing on the run path.

## Long operator chains and the stack (RT-13)

A single left-associative chain that the parser lets through (`1+1+1+...`, `a or b or ...`, `'a' || 'a' || ...`, `a | a | ...`, `x ! y ! ...`, `f()()()...`, `a?b?c...`; the parser's chain budget is 4 000 applied links) builds a left-deep tree of that many nodes, and every recursive pass over the tree costs stack in proportion. Before RT-13 a chain of 1 000 links in an XPath or XQuery expression ended the process with a stack overflow (uncatchable, reachable under `Restricted`) on a 1 MB stack, which is the stack of the caller's thread for the XPath and XQuery entry points; 600 links worked. The overflowing pass was the static check of the expression (`XPathExpression.Checker.Check`, about 2.3 KB of stack per level, 441 levels on 1 MB); it runs for XPath, XQuery (main expression, prolog variable initialisers, function bodies) and every XPath expression of a stylesheet (`select`, `test`, attribute value templates, `use-when`, global variables). A second family was found while testing: the opt-in streamability analysis (`StreamabilityAnalysis = true`) overflowed at 1 000 links in `PostureSweepAnalyzer.Walk`, `StaticTypes.Infer`, `PathExprInfo`, `InstructionAnalyzer.ContainsCurrentGroup`, the pattern analysers and `StreamSelect.CollectFilter`.

Fix, in two layers:

1. The static check walks a long chain iteratively: a node that continues through its first operand (binary operators including `||`, `!`, filters, dynamic and partial calls, lookups, `cast`/`treat`/`instance of`, path starts) is followed in a loop when the chain is longer than 16 links, in the same order as the recursive walk (innermost first), so the errors reported do not change. Chains of 4 000 links compile with one frame for the whole chain.
2. Every recursive pass over an expression tree has a stack probe: `XPathExpression.Checker.Check` (static error `XSEC0002`), the streamability analysis and the pattern analysers (`CompileGuard.Check()` in `Xslt.Transform/Errors.cs`, static error `XSEC0002`), `StreamSelect.CollectFilter` (`StackGuard.CheckExpression()`). The evaluator already probed (SEC3, `XPathEvaluator.Eval`). The probe is `RuntimeHelpers.TryEnsureSufficientExecutionStack()`, a stack-pointer comparison; it is only in compile-time passes, never in a per-item loop.

Result by entry point (probes `rt13-*` in `tools/SecurityFuzz`, 1 000 and 3 900 links, 20 families, run in a child process on a 1 MB thread and on the main thread, under `restricted` and `legacy`; no crash in any):

| Entry point | Stack | 300 links | 600 links | 1 000 to 3 900 links |
|---|---|---|---|---|
| XSLT run: `select`, `test`, AVT, global variable, patterns, sort and key expressions | 256 MB worker | works | works | works |
| `use-when` and static expressions (compile time, caller thread) | caller, 1 MB | works | works | `XSEC0002` |
| `XPathExpression.Compile` + `Evaluate`, XQuery main expression, prolog initialisers and function bodies | caller, 1 MB | works | works for `+ - * or and \|\| !` and set operators | compiles; `XSEC0002` from the evaluator probe |
| Streamability analysis (opt-in) | caller, 1 MB | works | works | `XSEC0002` or accepted, never a crash |

Left-deep chains of about 600 links evaluate on a 1 MB stack (measured: `+` works at 500 and fails at 700, `||` works at 600 after the check became iterative for it); a host that needs longer chains on its own threads runs the call on a thread with a bigger stack (the XSLT worker has 256 MB and takes all 4 000). Residual risks are listed in the red-team document under RT-13: the AST node types are records, so a `ToString()`, `Equals` or `GetHashCode` on a deep tree would recurse (nothing in the library calls them on a whole tree; the probes include a chain that ends in an error); a new recursive pass over `Expr` must call one of the guards (`CompileGuard.Check()`, `StackGuard.CheckExpression()`).

## URI and path policy (SEC7)

Applies at the open boundaries only (`AccessScope.Open`, `AccessScope.OpenWrite`); there is no per-node cost. `Unrestricted` file access is unchanged. The XSLT default is flipped (SEC10a); XPath-only and XQuery have the default access rules of SEC10b.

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

Builder access: `SecurityPolicyBuilder.ReadRules` / `WriteRules` carry `Hosts`, `Ports`, `DenyPrivateAddresses`, `MaxRedirects`, `FollowCrossHostRedirects`, `MaxBytes`, `Timeout`, `Overwrite`, `Custom` (the file mode, schemes and directories stay on the builder properties).
Behaviour change of this package: with `AllowNetwork = true` and no `Hosts` the network used to be open to every host; it now reads nothing until a host is allowed.

## Resource limits (SEC5)

Limits come from the active policy (`DynamicContext.Security`, set by the XSLT run; a host evaluating XPath sets it itself). With no policy, `Legacy` or `Permissive` nothing is checked and nothing is allocated for the checks: each site reads the limit once (a null test, hoisted out of loops) and only then measures. Violations are `SecurityPolicyException` and abort the run (`xsl:try`/`xsl:catch` do not catch them).

| Limit | Enforced in | Error |
|---|---|---|
| `RegexMatchTimeout` | `fn:matches`, `replace`, `tokenize`, `analyze-string` (2.0 and 3.x syntax) and `xsl:analyze-string`: the regex is compiled with the timeout (cached per timeout) and a `RegexMatchTimeoutException` becomes `XSEC0006`; since RT-09 also the `pattern` facets of schemas compiled under the policy (`SchemaSecurityOptions.RegexMatchTimeout`; `castable as` and the union member loop do not swallow the error) | `XSEC0006` |
| `MaxStringLength` | `concat` and `\|\|` and `string-join` (total length computed before the string is built), `replace` (result checked as it grows); since RT-11 the text given to `parse-xml` and `parse-xml-fragment` (which also honour `MaxNodes` and `MaxDocumentBytes`); the product of two integers, one beyond 64 bits, is refused above the smaller of `MaxStringLength` and 1 000 000 digits (RT-08, S1) | `XSEC0002` |
| `MaxSequenceLength` | (RT-07) `array:join` (checked while the result grows), `array:append`, `array:insert-before`; the result of an XQuery FLWOR expression; the range `a to b` (checked before the policy-independent XPDY0130 and before allocation), `tokenize`, and the aggregating expressions comma, `for` and `!` (the running length is compared after each addition; the limit is read once before the loop) | `XSEC0002` |
| `MaxOutputCharacters` | every final result of an XSLT run (the principal result and every `xsl:result-document`, one counter per run): text, attribute values, comments and processing-instruction data written to it, plus an approximation of the markup (twice an element's local name + 5, an attribute's name + 4, a namespace's prefix and URI + 8), so empty elements are counted too; a node copied into the result counts its string value + 8 ; characters replaced by a character map count at their replacement length | `XSEC0002` |
| Modules | `Limits.MaxModuleCount` (SECTEST1-F4): how many stylesheet modules one compilation may load through `xsl:include` and `xsl:import`, counting every occurrence (a module included twice counts twice, an include diamond of depth n is 2^n); `XSEC0002`; `Restricted` sets 1 000. Compile time only; a nested `fn:transform` stylesheet has its own count |

Notes. NonBacktracking is not used: `RegexOptions.NonBacktracking` changes capture-group results and cannot be proved identical, so the timeout is the only budget. `MaxOutputCharacters` is counted per run since step 4d (R2): the principal result and every `xsl:result-document` result (also the streamed variant) share one counter; a nested `fn:transform` run has its own. Characters that a character map replaces count at their replacement length (RT-10). `DynamicContext` copies (focus, variables, function bodies) of an XSLT run carry the policy only when it sets a limit other than the entity cap (`SecurityLimits.HasEvaluationLimits`), because a copy then costs a side-table entry; XSLT runs under `Legacy` or `Permissive` allocate nothing extra. Since SEC8 a policy that a host assigns to `DynamicContext.Security` (XPath-only, XQuery) is always carried to the copies, with or without limits, so it costs one side-table entry per copy; only contexts with no policy are free.

## Dynamic evaluation

`xsl:evaluate` and `fn:transform` execute text supplied at run time. `XsltCompilerOptions.AllowDynamicEvaluation = false` switches `xsl:evaluate` off (evaluating it is XTDE3175 and `system-property('xsl:supports-dynamic-evaluation')` is `no`); the option itself defaults to `true`, but the default policy (`Restricted`, SEC10a) switches both instructions off, so a host turns them on with `Security = SecurityPolicyBuilder.Legacy` or `Features |= SecurityFeatures.DynamicEvaluation` / `FnTransform`. `fn:transform` runs through `ITransformHook` and takes the security options of the calling run (`SecurityPolicyBuilder`), so file and network access stay under the same policy; a nested stylesheet also inherits `AllowDynamicEvaluation` (it cannot run `xsl:evaluate` when the caller may not). `parse-xml()` and `stream-available()` use the DTD mode and the entity expansion limit of the policy. Executing untrusted stylesheets additionally requires the defaults above; CPU and memory exhaustion by stylesheet logic is out of scope. The policy switches are described next.

## Nested runs, redaction and messages (SEC9)

**Switches.** `SecurityFeatures.FnTransform` off: `fn:transform` raises `XSEC0005` before it looks at its options (also in XPath-only and XQuery use, where the policy on the `DynamicContext` decides; not catchable by `xsl:try`). `SecurityFeatures.DynamicEvaluation` off, or `AllowDynamicEvaluation = false`: `xsl:evaluate` raises `XTDE3175` (the spec names it, so it is kept and stays catchable) and `system-property('xsl:supports-dynamic-evaluation')` is `no`; this is checked against the policy of the run as well as the compiler's, so a per-run policy can switch it off. `Restricted` has both off; `Permissive` and `Legacy` have both on.

**`fn:load-xquery-module` (XQ8).** The function compiles and runs query text found at run time, so it is dynamic code with its own switch: `SecurityFeatures.LoadXQueryModule` (value 128; a separate flag rather than `DynamicEvaluation`, which means `xsl:evaluate`, so a host can allow one and not the other). Off (`Restricted`): `XSEC0005` before the arguments are looked at, not catchable by `xsl:try` or XQuery `try/catch`. On in `Legacy`, `Permissive` and the `SecurityPolicyBuilder` defaults. Without an installed engine (`XQueryEngine.Install()`, opt-in; `Xslt.Transform` has no reference to `Xslt.XQuery`) the function raises FOQM0006 and the flag is never consulted. The policy in force is that of the calling context narrowed (`NarrowedBy`) by the policy of the XSLT run, so a loaded module can only narrow it. The module is found by a host `IModuleResolver` (trusted, outside the policy, like `DocumentResolver`) or, without one, by its `location-hints` read through the policy (`FileModuleResolver`, `XSEC0001` on denial, not catchable); with no resolver and no policy no module is found (FOQM0002). The imports of the loaded module are resolved the same way. The module runs in a copy of the caller's context: it shares the `ExecutionBudget` (each load is also one step) and the document and text caches of the policy state. Nesting of loads is bounded (64, `XQDY9001`).

**Nested runs.** `xsl:evaluate` runs inside the calling run (same policy, same budget, same limits). `fn:transform` compiles and runs a new stylesheet, which inherits from the caller:

| Inherited | How |
|---|---|
| Roots | the readable and writable directories of the caller, see "The nested-run rule" below. A nested run adds none |
| Policy | the caller's policy object (`policy.NarrowedBy(executable.Policy)`): a nested run can only narrow, never widen. `SecurityPolicy.NarrowedBy(other)` is public: it intersects features, file modes, schemes, hosts, ports and directories, takes the smaller limit and the more restrictive DTD mode, combines `Custom` rules with "and", and keeps redaction if either asks |
| Budget | the SAME `ExecutionBudget` (fuel, deadline, cancellation token), not reset; each `fn:transform` call is also one step |
| Expression depth | `MaxExpressionDepth` of the caller's compiler options, narrowed by the policy limit; since SEC9 the policy's `Limits.MaxExpressionDepth` also applies to ordinary stylesheet compilation (the smaller of option and policy). This closes the known bypass in which a nested stylesheet got the default 500 |
| Nesting | `Limits.MaxNestedTransforms`: how many `fn:transform` runs may sit inside one another (`XSEC0002`); `Restricted` sets 8. Each nested run is a thread with a large stack, so a stylesheet that transforms itself needs this bound (or a step budget) |
| Output limit | one `MaxOutputCharacters` counter per run, shared by the principal result and every `xsl:result-document` (R2); a nested `fn:transform` run has its own, and what a nested result contributes to its parent is counted again there when copied |
| `AllowDynamicEvaluation`, `PackageResolver`, document and collection resolvers | as before |

**The nested-run rule: a URI that the stylesheet or query supplies never creates or widens a root.** Under `BaseRelative` the readable roots of a top-level run are the directory of the stylesheet the host compiled, the directory of the initial context document the host supplied and `AllowedDirectories`; the writable root is the directory of the host's `BaseOutputUri` plus `AllowedOutputDirectories`. Everything that runs inside that run has exactly those roots, under the caller's policy or a narrowing of it (`AccessScope(caller, policy)`; no constructor of a nested scope takes a URI):

| Carrier of a URI | What the URI does | What it does not do |
|---|---|---|
| `fn:transform`: `stylesheet-base-uri`, the base URI of `stylesheet-node`, `stylesheet-location`, `package-location` | base URI of the nested stylesheet: resolves its relative references (`xsl:include`, `doc('x.xml')`, `static-base-uri()`); a location is opened only if the caller may read it | make the directory readable for the nested run, its `xsl:include`/`xsl:import`, its external entities, its `xsl:import-schema` or its static expressions |
| `fn:transform`: the base URI of `source-node`, `initial-match-selection`, `global-context-item` | base URI of those nodes | become a root (the initial context document is a root only for the run the host starts) |
| `fn:transform`: `base-output-uri` | names the principal result in the result map and resolves `xsl:result-document href` | make a directory writable: a nested run writes no file, its secondary results come back in the map |
| `xml:base` in a stylesheet, `base-uri` of `xsl:evaluate` | static base URI of the expressions below it | move the roots of the run, of a `fn:transform` called there or of a module loaded there |
| XQuery `declare base-uri`, location hints of `import module` and of `fn:load-xquery-module` | resolve relative references and hints | move the roots of the query: they are the directory of the base URI the host gave the compiler (`XQueryCompiler.StaticBaseUri`) and `AllowedDirectories`; a module loaded inside an XSLT run has the roots of that run |
| Static expressions (`use-when`, static variables, shadow attributes) | evaluated under the policy of the compiler since this fix (before it they ran under no policy: `doc()` read any local file) | read outside the directory of the module (an `xml:base` does not count) and `AllowedDirectories`; in the stylesheet of a nested run, outside the roots of the caller |

A read that is refused directly is refused through every one of these (`XSEC0001`; a `stylesheet-location` that may not be read is "cannot be loaded", `FOXT0002`); under `Permissive` (unrestricted reads) all of them read, as the direct read does. Consequences for hosts: a nested stylesheet given as text now reads below the caller's roots even without a base URI (before, it had no roots at all), and a nested stylesheet loaded from one of the `AllowedDirectories` reads below the caller's roots, not below its own directory, unless that directory is itself a root. A host that wants nested stylesheets to read somewhere names the directory in `AllowedDirectories`. The rule is row 30 of the capability matrix; one test per carrier in `Security/Hostile/CallerSuppliedBaseUriTests.cs` (XSLT) and `Xslt.XQuery.Tests/XQueryCallerSuppliedBaseUriTests.cs` (XQuery, `fn:load-xquery-module`), under `Legacy`, `Restricted` with the dynamic features on and `Permissive` (the library default is `Restricted` since SEC10a, tested in `DefaultPolicyTests`).

**Host-built `FileModuleResolver` (decision: the safer behaviour).** A `FileModuleResolver` that a host constructs itself reads below the directory of the base URI it was constructed with (`FileModuleResolver(policy, baseUri)`) and the directories of the policy (`FileModuleResolver(policy)`: only those); it does NOT follow the static base URI of the importing module, so a `declare base-uri` in an imported module can resolve hints but never moves the root. An earlier version of this fix followed the importing module's base URI for host-built instances; a host that relied on that passes the base URI to the constructor. Tests: `Xslt.XQuery.Tests/RedTeamRegressionTests.cs`. **Static `fn:transform` and the policy-less fallback (RT-02).** A static `fn:transform` runs under the policy of the compilation and follows its feature switch (`Restricted`: `XSEC0005`; tests `RT02_*`); it no longer falls back to `Legacy`. The fallback of the hook itself stays `Legacy` for an XPath or XQuery context that carries no policy at all (a host that calls `XsltFnTransform.Register()` and evaluates XPath without a policy has asked for `fn:transform`; making it `Restricted` there turns off `fn:transform` for every such host and 118 QT3 baseline cases); it is reachable only from host-evaluated expressions, never from an untrusted stylesheet or query that runs under the policy of its host, and it goes away with the SEC10b default (RS-03). Not covered by the rule: the roots of a top-level run are still implied by locations (stylesheet, context document) rather than named by the host (solution review A4).

**`xsl:evaluate` expression cache.** Each `xsl:evaluate` instruction caches the expressions it compiled, keyed by text, base URI, namespace context and parameter names. The cache belongs to the compiled stylesheet and its keys come from the input, so it holds at most 512 entries (`EvaluateInstruction.MaxCachedExpressions`) and is emptied when full; expressions are compiled outside its lock, so a slow compilation in one run does not block the other runs of the same executable.

Not inherited: host extension functions and `Services` (EX4). The nested stylesheet is compiled without a function set, so nothing there could use the services; a host that wants dynamic code to call host functions must register them with `VisibleInDynamicEvaluation()` for `xsl:evaluate` (the nested `fn:transform` stylesheet does not get them).

**`RedactPaths`.** With `Redaction.RedactPaths` the engine removes absolute host paths from the texts it hands out: errors raised by a run (`XsltDynamicException`, the code and any `ErrorName` are kept), static errors from `XsltCompiler.Compile`, the texts of policy-governed `fn:doc`, `unparsed-text*` and `json-doc` errors in XPath-only use, and the text of `xsl:message` (including extension function messages) and warnings that go to `MessageHandler`. Replaced are `file:` URIs, Windows drive paths and UNC paths (by `[redacted]/<last segment>`, trailing sentence punctuation stays) and the directories the run was bound to (base directories, allowed directories, output directory) wherever they occur. A bare Unix path is replaced only where the text says it is a path: after a marker word (`file`, `path`, `directory`, `open`, `read`, `find`, `retrieve`, `load`, `access`, `denied`, ...) with at most a few filler words and quotes ("Could not find file '/home/x/a.xml'", "Access to the path '/etc/passwd' is denied", "cannot open /var/app/x.xsl"), and the path an exception names (`FileNotFoundException.FileName` and similar, `AccessScope.Redact(text, exception)`) wherever it occurs. An expression, a QName or a division is left alone: a path followed by `[`, `(`, `@`, `::`, `=` or a word character is not a path, an unquoted single segment (`/etc`) is not a path, and a slash text without a marker word is never touched. Since RT-12 the bound directories are replaced first, as `file:` URIs (escaped or unescaped), as native paths and with forward slashes, case-insensitively, so a directory name with spaces is hidden completely (static errors use the directory of the stylesheet as such a root); a path that is not below a bound directory is still cut at its first space. The matching is text based and best effort. Redaction covers texts that leave the engine as errors and messages, not values: `static-base-uri()`, `document-uri()`, `base-uri()` and `resolve-uri()` return the real URIs (a stylesheet needs them to address resources, and a redacted value would break `doc(resolve-uri(...))`), so under `Restricted` a stylesheet can write the host path of its own directory into the result; a host that minds compiles with a virtual base URI and supplies the documents through resolvers.   `MessageNodeHandler` receives the message content node unchanged. The builder default (`Legacy`, `Permissive`) is off and `Restricted` turns it on, so the XSLT default (`Restricted`, SEC10a) redacts; under `Legacy` and `Permissive` the redactor is never called.

**Message caps.** `Limits.MaxMessages` (count) and `Limits.MaxMessageCharacters` (total characters) bound what a run may send to the message sink, including `ExtensionContext.Message`; exceeding either is `XSEC0002` and ends the run. Unlimited under `Legacy` and `Permissive`; `Restricted` (the XSLT default since SEC10a) sets 10 000 and 10 000 000. A nested `fn:transform` run counts its own messages (it has no message handler).

**Result documents.** Every `xsl:result-document` result (also the streamed variant) is wrapped with the `MaxOutputCharacters` limit, like the principal result, and shares the per-run counter with it; no wrapper and no counter without the limit.

**Evaluator ticks.** An XSLT run with a budget ticks it in the XPath evaluator at every function call, path step and `for` iteration, and (R1, step 4c) at every iteration of a quantified expression, every item of the left operand of `!`, every item a predicate is tested on, every call of an inline function (a dynamic call, or a call made by a higher-order function; it also passes `ExecutionBudget.Enter`, so `MaxRecursionDepth` now sees inline-function recursion) and, in XQuery, every `for` iteration, window candidate and tuple of a FLWOR expression (see "Execution budget"). Without a budget the cost is one flag test per site (`quick --compare` shows the default path unchanged).

Tests: `Security/Sec9Tests.cs` (hostile loops and depth bombs through `fn:transform` and `xsl:evaluate`, a stylesheet that transforms itself, disabled switches, narrowing, redaction, message caps, result-document limit).

## Resolvers supplied by the host

`StylesheetResolver`, `DocumentResolver`, `UnparsedTextResolver`, `CollectionResolver` and `ResultDocumentHandler` are trusted: the
host decides what they return, the policy is not applied to what they load. When `DocumentResolver` returns null the built-in,
policy-checked loader is used (never an unchecked file read). `collection()` has no built-in loader: without a resolver it fails with
`FODC0002`.

## Red-team fixes RT-01, RT-03, RT-06

See [security-redteam.md](security-redteam.md) for the findings.

- **Static expressions (RT-01).** `use-when`, static variables and parameters and shadow attributes are evaluated under the policy of the compilation (`XsltCompilerOptions.Security`): the same file and network rules, feature switches, regex timeout, string and sequence limits and entity cap as a run. The readable root under base-relative access is the directory of the stylesheet module that contains the expression (plus `AllowedDirectories`; in the stylesheet of a nested run the roots of its caller); `xml:base` does not move it. RT-01 and the nested-run rule share one mechanism, `AccessScope` (see "The nested-run rule"). A denied read is the static error `XSEC0001`. Documents read at compile time are cached per static evaluation (the process-wide cache is no longer reachable from a compilation). `doc-available` and `unparsed-text-available` still answer `false` in static expressions. This also holds for the default options (`Legacy`): a static `doc('../other/x.xml')` that worked before is now `XSEC0001`; add the directory to `AllowedDirectories` or compile with `Permissive`.
- **Read roots come from the host (RT-03).** In XQuery the readable root under base-relative access is the directory of the base URI the host gave the compiler (`XQueryCompiler.StaticBaseUri`, for `CompileLibrary` also the `location`), taken before the prolog is applied. `declare base-uri`, in the main module or in an imported or loaded module, only resolves relative URIs. Module imports and `fn:load-xquery-module` location hints are read below the same roots. Without a host base URI there is no base-relative root at all. `FileModuleResolver(policy)` reads only the directories of the policy; `FileModuleResolver(policy, baseUri)` adds the directory of a base the host names. XPath-only hosts are unchanged (the expression text cannot change the static base URI). `fn:load-xquery-module` called from a stylesheet is covered by the nested-run rule (the roots of the calling run; `xml:base` and `declare base-uri` only resolve).
- **DTD attribute defaults (RT-06).** Attribute values supplied by `<!ATTLIST>` defaults count against the cap on characters from entities (`MaxCharactersFromEntities` / `SecurityLimits.MaxEntityCharacters`, 1 000 000 in every preset; the XML parser's own 10 000 000 for `XdmTreeBuilder` with `AllowDtd` and no policy) in every tree the engine builds from XML: `doc()`, `document()`, `xsl:source-document`, `parse-xml`, XQuery and XPath-only `doc()`. A document over the cap is the ordinary, catchable `FODC0002` (`FODC0006` for `parse-xml`), per decision S3 = A, not an `OutOfMemoryException`. Attributes written in the document are not counted. Streamed sources prohibit DTDs and are not affected. Outside a run `parse-xml` now takes DTD mode, entity cap and `MaxNodes` from the policy of the context.

## XPath-only and XQuery use (SEC8)

Outside XSLT the same policy applies through `DynamicContext.Security` (XQuery: `XQueryCompiler.Security`, overridable per run with `XQueryContext.Security`; a policy on a `DynamicContext` passed to `XQueryExecutable.Evaluate` wins over both).
With a policy on the context:

| Function | Behaviour |
|---|---|
| `fn:doc`, `fn:doc-available` | A host `DocumentResolver` is asked first (trusted, not checked). Otherwise the built-in loader reads through `AccessScope` (`PolicyAccess.LoadDocument`, the loader also used by XSLT): local files only where the policy allows (`BaseRelative` = below the directory of the static base URI plus `AllowedDirectories`), network per the allow-list, DTD per `Dtd`. Denied: `XSEC0001`, not catchable and not turned into `false` by `doc-available`; missing or not well-formed: `FODC0002` (`doc-available` false). |
| `fn:unparsed-text`, `-lines`, `-available` | A host `UnparsedTextResolver` first; otherwise the built-in reader through `AccessScope` (UTF-8, BOM detection, `encoding` argument). Denied: `XSEC0001`; unreadable: `FOUT1170`; encoding or non-XML characters: `FOUT1190`. |
| `fn:json-doc` | Same reader as `unparsed-text` (no XML character check). Denied: `XSEC0001`. |
| `fn:collection`, `fn:uri-collection` | Unchanged: no built-in loader, only the host `CollectionResolver` (trusted), else `FODC0002`. |

The documents and texts a policy-governed run reads are cached in the security state of the context (`SecurityState`, held by the immutable `HostServices` object that the context and its copies share, so contexts without a policy do not grow). Copies of the context (focus, variables, function bodies, `for`) share it, which keeps `doc('a') is doc('a')` true within a run. A new state, and an empty cache, starts when the host assigns `DynamicContext.Security` again, for every `XQueryExecutable.Evaluate` that applies the compiler policy, and for every new context. The old process-wide `DocCache` is gone from this path; set a policy per run (or per tenant) and nothing is shared between runs.
Every copy of a context shares the holder, so every copy sees the policy of its context at no cost per copy (LIM4a; a context without a policy has no holder and pays nothing). This includes the copies of an XSLT run, which used to see a policy only when it set limits: the run still applies the access rules in its own loaders (a copy of a run shows the run's policy, `Security` is the run's policy, and `fn:doc-available` keeps answering false for a denied document there). A module loaded by `fn:load-xquery-module` in a context that shows only the state of an XSLT run is put under the roots of the load, as before. A setter changes the context it is called on and the copies made from it afterwards, never an existing copy.

**Module imports (XQ6).** `import module ... at` is a file/URI boundary decided at compile time. A host `XQueryCompiler.ModuleResolver` is trusted (not checked against the policy, like `DocumentResolver`). Otherwise the default `FileModuleResolver` reads the location hints (relative ones against the base URI of the importing module) through `AccessScope` with `XQueryCompiler.Security`, so the same file/network rules apply and a denial is the static error `XSEC0001`; with no policy and no resolver the default loader is off and every import is `XQST0059` (stricter than `doc()` before SEC10). A hint that cannot be read is skipped; an import left without a module is `XQST0059`.

**Switch for SEC10 (removed in SEC10b).** `PolicyAccess.PolicyRequiredWithoutHost` and `QNameUriFunctions.LegacyDocCache` no longer exist; see "Default for XPath-only and XQuery hosts (SEC10b)".

Limits `MaxNodes` and `MaxDocumentBytes` are enforced by the built-in loaders since SEC12 (see SEC11-F4); the results of host resolvers are not limited. The XPath/XQuery evaluator ticks the `ExecutionBudget` only inside an XSLT run (SEC9, see "Execution budget"); an XPath-only or XQuery host has no budget, so `MaxSteps` and `WallClockTimeout` do not bound its evaluation. Still open (SEC11): a budget object that XPath-only and XQuery hosts opt into. The `instance of` helper `QueryModule.Matches` builds its own context without a policy; it cannot load resources.

## Error codes

| Code | When |
|---|---|
| `XSEC0001` | The security policy denied an access (file outside the allowed roots, network not enabled, unsupported scheme, result-document path outside the allowed roots). Static error for `xsl:include`/`xsl:import`, dynamic otherwise; never recovered by `document()` (unlike `FODC0002`). Every `XSEC*` error aborts the run: `xsl:try`/`xsl:catch` and XQuery `try/catch` do not catch it (host extension errors, `XEXT0001`, stay catchable). |
| `XEXT0001` to `XEXT0003`, `XEXT0016` | Host extension function errors at run time (host exception, result not convertible, denied by policy or in `use-when`, no instance); catchable by `xsl:try`. `XEXT0010` to `XEXT0015` are registration errors thrown by the builder as `ExtensionRegistrationException`. Table with causes: [extension-functions.md](extension-functions.md#the-xext-error-codes). |
| `XSEC0002` to `XSEC0006` | Limit exceeded (0002, also depth), time or step budget (0003), cancelled (0004), feature disabled by policy (0005), regex budget (0006); see `SecurityErrorCodes` and `SecurityPolicyException`. |
| `XTSE0010` | A stylesheet module is not well-formed, including a prohibited DOCTYPE or an exceeded entity limit. |
| `FODC0002` | `doc()`/`document()`/source resource not found, not well-formed, or DTD prohibited/limit exceeded. |

## Tests

`tests/Xslt.Transform.Tests/Security/` covers each row above. The hostile-input suite (SEC11) is described next.

## Hostile-input tests and fuzzing (SEC11)

Tests and tools only: nothing in the engine changed for this package except the one-line stack-probe interval in `XPathParser.EnterDepth` (see "Findings" below). The suite assumes the `Restricted` preset where it tests a limit and states in each test which preset it uses.

**Where.**

| What | Where |
|---|---|
| Hostile-input tests, XSLT side | `tests/Xslt.Transform.Tests/Security/Hostile/` (`NestingBombTests`, `EntityExpansionTests`, `ResourceLimitTests`, `NetworkHostileTests`, `FileSystemHostileTests`, `NestedRunHostileTests`, `CallerSuppliedBaseUriTests`, `RedactionTests`, `CapabilityMatrixTests`) |
| XPath-only and XQuery side (module imports, `doc()` under Restricted, limits, try/catch) | `tests/Xslt.XPath.Tests/HostileXPathXQueryTests.cs` |
| Depth bombs and the process-killing cases | `tools/SecurityFuzz` (`probe`), run by `NestingBombTests` in a child process |
| Fuzz harness | `tools/SecurityFuzz` (`fuzz`) |
| ExecutionBudget overhead | `tools/Benchmarks` command `budget` (opt-in, not part of `quick`) |

**Running.** The normal run includes everything that takes a few seconds per test:

```
dotnet test Xslt.slnx -c Release                                              # hostile suite included (about 25 s in total)
dotnet test tests/Xslt.Transform.Tests -c Release --filter "FullyQualifiedName~Security.Hostile"
XSLT_SLOW_TESTS=1 dotnet test tests/Xslt.Transform.Tests -c Release --filter "FullyQualifiedName~Security.Hostile"   # adds the [SlowFact] tests
```

`[SlowFact]` (in `HostileSupport.cs`) is a `[Fact]` that is skipped unless `XSLT_SLOW_TESTS=1`: the full probe set of `NestingBombTests.AllProbes_Full` (adds the 3000-variable chains, the 1 000 000-deep recursion and the 1M-level array probe, about 15 s per policy), the three "infinite recursion under plain Restricted" tests (8 to 27 s each, see F6), `EvaluateSelfRecursion_WithoutABudget...` (about 50 s) and `FuzzHarness_Seed1_IsClean` (4000 fuzz cases in a child process). Tests that document a known vulnerability are `[Fact(Skip = "SEC11-Fn: ...")]`: the skip text names the finding, and removing the `Skip` shows the failure.

**Subprocess tests.** A stack overflow ends the process, so every depth bomb runs in `dotnet SecurityFuzz.dll probe --policy restricted|legacy --quick --stack-kb N` (the test project references the tool; the build copies `SecurityFuzz.dll` and its runtime configuration next to the tests). `ProbeRun` in `HostileSupport.cs` starts it, reads the flushed `BEGIN name` / `END name PASS|FAIL result=CODE` lines, and when the child dies or hangs it records CRASH or HANG for the last `BEGIN` and restarts the child without that probe (so one crash does not hide the others). `TheRunnerSurvivesAStackOverflowInTheChild` proves the mechanism with a probe that overflows on purpose. The probes run on the main thread (the process default stack) with `Restricted` and `Legacy`, and on a 1 MB thread with `Restricted` (the typical stack of a host's worker thread). `probe` can be run by hand: `dotnet run -c Release --project tools/SecurityFuzz -- probe --policy restricted [--only name] [--include-known] [--quick]`; `list` prints the probes.

**What the suite covers** (each test asserts the `XSEC` code, and where the code must not be recoverable it runs the same body inside `xsl:try` or XQuery `try/catch` and asserts that the code still comes out):

| Area | Cases |
|---|---|
| Nesting | about 60 probes, plus about 270 `rt13-*` probes (RT-13: 20 families of long left-deep chains at 1 000 and 3 900 links through XPath, XQuery, prolog initialisers, stylesheet `select`/AVT/global variables/patterns/`use-when` and the streamability analysis; a representative 84 in the quick run, all in the slow run): XPath parser (parentheses, calls, predicates, `if`, unary, inline functions, sequence types, maps, arrays, `for`, quantified, comments, left-deep operator chains), XQuery (constructors, FLWOR, comments, enclosed expressions), stylesheet XML nesting, source XML (load, `copy-of`, serialization, identity templates, wide attributes), `parse-xml`, `parse-json`, regex groups/classes/alternations, deep arrays and maps (`deep-equal`, flatten, atomize, serialize), variable chains, recursion in XPath/XQuery/XSLT |
| Entities | billion laughs and quadratic blowup through `doc()`, `parse-xml`, the stylesheet text; external entity and external DTD (file and http, never contacted); `Dtd = Prohibit`; configurable cap |
| Resources | catastrophic regex in `matches/replace/tokenize/xsl:analyze-string` (`XSEC0006`), huge strings and sequences, infinite function/template recursion, iterate, nested loops, huge sort, wall clock, `CancellationToken`, message flood (count and size), output flood (principal and result documents) |
| Network | local `HttpListener`: default off (server never contacted), host and port allow-list, loopback and private/metadata address block in every spelling (`127.1`, decimal, hex, octal, IPv6 and mapped forms), redirect to metadata/file/ftp/data/credentials/other host, redirect loops, endless body, trickled body, hanging server |
| File system | traversal spellings (`%2e`, `%2f`, `%5c`, double encoding, 8.3 names, `::$DATA`, `:stream`, case, trailing dot), UNC and device paths, directory junctions (also chained, to the parent, loops, retargeted), file symlinks (skipped where not permitted), result-document writes (Deny, output root, no overwrite, junction, ADS, `NUL`), the same denial through `unparsed-text`, `json-doc`, `document`, `xsl:include/import`, `xsl:source-document` |
| Nested runs | `fn:transform` that transforms itself (nesting limit, shared step budget, wall clock, fan-out), inherited file and network policy, depth bomb in nested text, `xsl:evaluate` of bombs and of reads, `xsl:evaluate` calling itself through a public stylesheet function (`XSEC0003` under a step budget, passes through `xsl:try`; a private function gives `XTDE3160`) |
| XQuery/XPath-only | module imports (traversal, http, cycles, 150-module chain, 2000 hints, host resolver, no policy), `doc/doc-available/unparsed-text/json-doc` denial and non-catchability, no shared cache between policies, limits and regex timeout without XSLT |
| Redaction | error and message texts under `Restricted` carry no host path (access denied, missing file, static errors, `xsl:message`) |
| Matrix | `CapabilityMatrixTests`: one test per capability row (1 to 29) of `security-analysis.md` section 2 asserting Restricted, Permissive and, where the document says so, Legacy; `EveryRowOfTheDocumentIsCovered` reads that table and fails when a row has no test |

**Fuzz harness** (`tools/SecurityFuzz`, `fuzz`):

```
dotnet run -c Release --project tools/SecurityFuzz -- fuzz --seed 1 --seconds 60            # time box
dotnet run -c Release --project tools/SecurityFuzz -- fuzz --seed 3 --iterations 17000      # same seed and count: same cases
```

Run it under a hard timeout (`timeout 200 dotnet ...`); the harness has its own per-case timeout (`--case-timeout`, default 15 s) but cannot catch a stack overflow or a native hang. Seeds are the string literals of `tests/**/*.cs` that compile as XPath, XQuery, a stylesheet (full, declarations or template body) or XML (about 4000/1500/1100/600 after filtering), plus built-in hostile seeds and any files in `--corpus <dir>` (`.xsl`, `.xq`, `.xml`, `.xpath`). Mutations (all from the seeded `Random`): delete/insert/replace spans, token dictionary (limits, URIs, XXE, oversize numbers), span duplication, deep wrapping in brackets/elements (up to 5000 levels), number boundary values, swap, truncate, splice of two seeds. Four targets: `xpath`, `xquery`, `xslt` (compile and run with a source document), `xml` (parse, identity transform, serialize). Every case runs on a 128 MB-stack worker thread under one of three policies with limits (Permissive without file writes, Restricted with the dynamic features on, Restricted as shipped), a no-op `ResultDocumentHandler` and `MessageHandler`, so nothing is written. The oracle: success or an `XPathErrorException` (any code); a raw `XmlException` from the source reader counts for the `xml` target. Anything else (NullReference, InvalidCast, InvalidOperation, OutOfMemory, ...) or a hang beyond the case timeout is a finding, deduplicated by target, exception type and top engine frame, and written to `--crash-dir` (default `%TEMP%/securityfuzz-crashes`). A stack overflow kills the process; the case that was running is in `current-case.txt` (UTF-16, so lone surrogates survive). The process runs with a 3 GB heap limit so that runaway allocation shows up as `OutOfMemoryException` instead of a swapping machine. Exit code 0 is clean, 1 has findings. XPath-only and XQuery cases have no step budget (open item below), so a hang there is reported as such. Limits of the harness: the corpus is the live test source tree, so a seed reproduces its cases only on the same tree (a finding is also written out as its input, which is what to keep); `FuzzHarness_Seed1_IsClean` can turn red when tests are added or while F7/F8 stay unfixed, in which case pick another seed or re-baseline; the Permissive-based policy reads local files without restriction (no network, no writes; the UNC tokens were removed from the dictionary so the fuzzer does not start SMB lookups, but `file://host/` spellings can still arise from mutation of seeds).

**Findings.** The findings of the first wave have ids `SEC11-Fn`; the failing-then-skipped tests carry them. See the report of the package and the table in [security-analysis.md](security-analysis.md) section 5 (SEC11 row).

| Id | Severity | Finding | Test |
|---|---|---|---|
| SEC11-F1 | Fixed (SEC13) | Nested arrays or maps (about 2300 levels, built by `fold-left`) overflowed the stack in `deep-equal` (also under a collation), `array:flatten`, `data()` and atomization, `serialize` (json, adaptive, xml-family flattening), element content construction, `parse-json` conversion and the XSLT array flattening (`ItemRules.Flatten`); inside an XSLT run 1 000 000 levels overflowed. Every one of these walkers now calls `StackGuard.Check()` (Xslt.XPath, `RuntimeHelpers.TryEnsureSufficientExecutionStack`, once per nesting level) or `RecursionGuard.Check()` and ends in `XSEC0002`. No depth counter, no cost on the default path. | `NestingBombTests.F1_*`, `Sec13DepthGuardTests` |
| SEC11-F2 | Fixed (SEC13) | `RegexTranslator.Parser` recursed once per group. `Enter()` counts the nesting of groups and class subtractions (limit 500, far above real patterns) and probes the stack; both end in `XSEC0002`. Valid patterns are unchanged (the .NET `Regex` is built from the same translation). | `F2_*`, `Sec13DepthGuardTests` |
| SEC11-F3 | Fixed (SEC13) | Memory and time were quadratic in the number of sibling local variables: every scope built its own `StaticContext` with a `HashSet` of all variables in scope (20 000 variables: more than 3 GB). The variables are now one persistent structure: `Scope` passes `LocalNameSet` (the linked `VarChain` on top of a base set of globals and reserved names that `CompileContext.StaticVariableBase()` shares between scopes) to the new `StaticContext.Builder.VariableNames(IReadOnlySet<QName>)`, and the static checker extends sets with `ExtendedNameSet` instead of copying. The 20 000-variable stylesheet now runs in under a second. | `F3_VariableChainMemory` |
| SEC11-F4 | Fixed in SEC12 | `Limits.MaxNodes` and `MaxDocumentBytes` are carried by the policy (`Restricted`: 10 000 000 nodes) but no loader enforces them. | SEC12: MaxNodes is checked while the loader builds the tree (`XdmTreeBuilderOptions.MaxNodes`, XSEC0002) for `doc()`, `document()` and source documents read by the built-in loader, and for `parse-xml`; `MaxDocumentBytes` is checked in `AccessScope.Open` (file size, or the buffered network body) for every built-in read (documents, `unparsed-text*`, `json-doc`, stylesheet modules) and for the text of `parse-xml`. Nothing is counted without the limit. Not covered: host resolvers (trusted), documents the host builds itself, the streaming token counter. | `CapabilityMatrixTests.F4_MaxNodes_IsEnforced` (SEC12: enabled) |
| SEC11-F5 | Fixed (SEC13) | `JsonParser.Value` now probes the stack (`StackGuard.Check()`) next to the fixed 2000-level limit, so a small thread stack gives `XSEC0002` instead of an overflow; the 2000-level behaviour (`FOJS0001`) is unchanged on a normal stack. `JsonFunctions.ToXdm` is guarded too. | `F5_JsonObjectNesting_SmallStack` |
| SEC11-F6 | Fixed in SEC12 | `Limits.MaxRecursionDepth` (2000 in `Restricted`) is not enforced; infinite XSLT recursion ends after 8 to 27 s when the stack probe fires (F10 of the analysis). | SEC12: `ExecutionBudget` also carries the nesting counter (`Enter`/`Leave` at `TemplateRule.Invoke` and `UserFunction.Invoke`, only when the run has a budget; a budget now also exists when only `MaxRecursionDepth` is set, so `Restricted` has one). More than `MaxRecursionDepth` calls inside the outermost one is XSEC0002 at once (no 8 to 27 s stack probe); `xsl:evaluate` self-recursion goes through the same calls. Permissive and Legacy keep the stack-probe XSEC0002. | `ResourceLimitTests.F6_MaxRecursionDepth_IsEnforced` (SEC12: enabled) |
| SEC11-F7 | Fixed in SEC12 | `substring('12345', 10^39)`: `InvalidOperationException` in `Conv.ToDouble` instead of an XPath error (fuzz seed 3). | `HostileXPathXQueryTests.F7_*` (SEC12: enabled) |
| SEC11-F8 | Fixed in SEC12 | `xs:dayTimeDuration('P1D') div 10^50`: `InvalidCastException` in `Atomics.ScaleDuration` (fuzz seed 6). | `F8_*` (SEC12: enabled) |
| SEC11-F9 | Fixed in SEC12 | The `CancellationToken` and the wall clock do not interrupt an HTTP read that is already in flight; only `UriPolicy.Timeout` (30 s) bounds it. | `NetworkHostileTests.F9_*` (SEC12: enabled) |
| SEC11-F10 | Fixed (one line) | The parser's stack probe ran every 16 nesting levels; for call and XQuery constructor nesting 16 levels use more than the 64 KB reserve, so `abs(` x 100 000 and `<a>{` x 100 000 overflowed the 1 MB stack of a worker or main thread two runs out of three. `XPathParser.EnterDepth` now probes every 4 levels. | `NestingBombTests` (`xpath-calls`, `xquery-enclosed-expressions`) |

| SEC11-F11 | Medium (performance, any policy with a limit; **fixed**: LIM4a put the policy into the shared host-services holder, LIM5 gates it, see [security-decision-brief.md](security-decision-brief.md) section 11; the text below is the finding as it was) | Setting any limit (`MaxSteps`, or just `MaxExpressionDepth`) makes the run carry the policy through the side table of every `DynamicContext` copy (SEC8/SEC9 design). A template- and function-heavy transform runs 20 to 130 percent slower (aggregate +44 percent over 13 stylesheets, three runs: +40 to +45 percent minimum-based); a policy that sets only `MaxExpressionDepth` is just as slow (carry-only +52 percent), so the cost is the carrying (lookups of the side table at the check sites), not the budget tick. Allocation barely moves (0 to 8 percent), so it is CPU, not memory. `Restricted` sets limits, so it should pay it (inferred: the profile uses `Permissive` plus limits, not `Restricted` itself). Far above the 3 percent goal. | `ResourceLimitTests.F11_*` (skipped, timing; fails with +46 percent) |

Observations (decisions for the owner, not findings of this package):

- `*-available` functions (`doc-available`, `unparsed-text-available`, `stream-available`) answer `false` for a URI the policy denies in an XSLT run (no oracle: the same answer as for a missing file), while the XPath-only reader raises `XSEC0001` and the text above says "not turned into `false`". The tests pin the XSLT behaviour; one of the two should change.
- **Decision S3 = A (step 4e).** Entity-cap and DTD errors are ordinary, catchable `FODC0002` / `FODC0006` errors: an explicit, reasoned exception to "XSEC errors are not catchable". The cap is a property of the document, not a budget of the run; each attempt is bounded by the entity cap (1 000 000 characters) and a retry loop consumes steps, so it ends in `XSEC0003` when a step budget is set (this makes S1 a precondition: without `MaxSteps` or a clock a stylesheet may retry forever; pinned by `RedTeamStep4Tests.S3_RetryingAHostileDocument_InsideTry_EndsInXSEC0003`). A trusted stylesheet can skip one bad upload and continue the batch, and a hostile document cannot abort the run by itself. Analysis 3.4 no longer lists "entity" among the `XSEC0002` errors.
- `xsl:result-document` accepts the DOS device names `CON`, `PRN`, `AUX`, `COM1`, `LPT1` as ordinary file names below an output root (.NET opens extended-length paths, so no device is touched; only `NUL` is refused).
- **S1 values of `Restricted` (step 5).** `MaxSteps` 100 000 000, `WallClockTimeout` 5 minutes, `MaxStringLength` 100 000 000 characters (equal to `MaxOutputCharacters`), `MaxSequenceLength` 10 000 000 items (equal to `MaxNodes`); `Legacy` and `Permissive` keep all four unset. Calibration: the largest scenario of `quick --steps` (xs-keys) consumes 90 327 steps at scale 0.1, about 0.9 million at scale 1 (extrapolated, no scale-1 step run), under 1 percent of `MaxSteps` (the gate was 10 percent). Honest limits: the string and sequence limits are checked at a handful of sites, they bound neither memory nor a single long step, and the wall clock is polled every 16 steps and at function calls, so one step that runs long overruns it. Large integers are such steps. Measured on the development machine (.NET 10, one core): `BigInteger` multiplication grows by about n^1.6 (squaring 5 M digits 6.8 s, 10 M digits 21 s, 25 M digits 84 s, so a 50 M-digit pair, what `MaxStringLength` alone would allow, about four minutes), but `ToString` is quadratic (100 000 digits 0.46 s, 300 000 digits 4 s, 1 000 000 digits 47 s, 10 M digits would take over an hour) and every integer is eventually printed. Under a policy a product is therefore refused above the smaller of `MaxStringLength` and 1 000 000 digits (`LimitChecks.MaxProductDigits`, not configurable): at that size the slowest operation on a permitted value, printing it, takes about 47 s. Not capped: division (SECREV2-2 closed the `xs:integer($string)` parse: a string above 1 M characters is refused; parsing 1 M digits takes 0.7 s and grows by about n^1.5), and division (2 M by 1 M digits 1.6 s). Open item for the owner: parse guard and a smaller `MaxStringLength`-independent integer limit as public API (`MaxIntegerDigits`) if hosts need to tune it. `Restricted` now carries a budget and counting sinks on every run (RT-07: `LimitedTreeSink`, `LimitedSequenceSink`), which is the likely cause of the allocation rise of `quick --policy restricted` against the pre-S1 baseline (+0.28 percent in total, xs-keys +3.9, xs-maps-arrays +2.6, xs-regex-replace +1.5 percent; the cause was not isolated).
- **Decision S5 = A (step 4e), no engine change.** A stylesheet function is visible to `xsl:evaluate` only when its visibility is `public` or `final` (the functions of the package that are not private; `IsPublic` covers both, pinned by `EvaluateTests.FinalStylesheetFunctions_AreVisible_AndPrivateOrAbstractAreNot` and `RedTeamStep4Tests.S5_*`); with the default (private) the dynamic expression gets `XTDE3160`. Under `Restricted` the instruction is off (`XTDE3175`, spec-named, catchable); when a host enables it, only public functions and host functions flagged `VisibleInDynamicEvaluation` are visible. Migration note: a function that dynamic code calls needs `visibility="public"` (or `final`).

**Overhead of the budget.** `dotnet run -c Release --project tools/Benchmarks -- budget` (opt-in; not part of `quick`) runs thirteen stylesheets (templates, for-each, functions, recursion, XPath calls, sort, group, keys, iterate, an invoice report) with the same compiled executable, OFF (no limits) against ON (`MaxSteps` set, and again with a wall-clock deadline), in alternating rounds. Run it on a quiet machine; the number printed at the end is the aggregate and the worst scenario, median-based and minimum-based, against the 3 percent target. A third variant ("carry-only") sets only `MaxExpressionDepth`: a limit exists, so the context copies carry the policy, but there is no budget and nothing is checked per item; it separates the carrying cost from the tick.

Result (24 cores, shared with other agents' builds and test runs, so indicative only; the minimum over the rounds is the more reliable figure, the OFF medians varied by up to a factor of two between rounds). Three runs agreed:

| Run | Aggregate ON vs OFF (median / minimum) | Carry-only (median / minimum) | Worst scenario (minimum) |
|---|---|---|---|
| 15 rounds, with deadline variant | +46 % / +42 % (deadline: +53 % / +44 %) | not measured | stylesheet function calls +89 %, identity templates +90 % |
| 9 rounds | +48 % / +40 % | +57 % / +54 % | stylesheet function calls +101 % |
| 7 rounds, with allocation | +44 % / +45 % | +52 % / +52 % | stylesheet function calls +113 % |

Per scenario (third run, minimum-based, ON; allocated bytes of one run ON against OFF in brackets, a load-independent check): for-each +28 % (+6 %), identity apply-templates +41 % (+3 %), template modes +29 % (+8 %), stylesheet function calls +113 % (+3 %), function recursion +24 % (+4 %), XPath function calls -3 % (0 %), XPath path steps +2 % (0 %), XPath `for` loop +7 % (0 %), sort +28 % (0 %), group-by +21 % (0 %), keys +21 % (0 %), iterate +41 % (0 %), invoice report +20 % (0 %). The goal of below 3 percent is **not met** when a limit is set: the cost sits in the carried policy (F11), not in the budget (carry-only is as slow as the full budget), and it is CPU time, since allocation is almost unchanged. The pure-XPath scenarios (path steps, function calls, `for`) are the only ones near the goal (-3 to +7 percent, the evaluator ticks). This contradicts the "about 1 ns per tick" argument of the SEC6 note for the whole run: the tick is cheap, the lookups around it are not. Without limits (`Legacy`, `Permissive`) the default path is unchanged (`quick --compare`).

## An empty builder is Legacy (SECREV2-7)

**Behaviour (unchanged, by recommendation of the review; the owner has not decided otherwise).** `new SecurityPolicyBuilder()` is `Legacy`: every protection off (no limits, no redaction, `xsl:evaluate`, `fn:transform` and result-document files on). Only `XsltCompilerOptions.Security` and a `null` policy start from `Restricted`. So the obvious "configure one thing" pattern is the unsafe one:

```text
// UNSAFE: replaces the Restricted default by an empty (= Legacy) builder with one tweak
var bad = new XsltCompilerOptions { Security = new SecurityPolicyBuilder { AllowNetwork = true } };

// SAFE: start from the preset (or edit the default in place)
var good = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Restricted };
good.Security.AllowedDirectories.Add("/data/shared");      // the default already is Restricted
```

Rule of thumb: assigning `new SecurityPolicyBuilder(...)` to `Security` means "I take over everything"; for untrusted input always begin with `SecurityPolicyBuilder.Restricted`. The same warning is in the XML documentation of `SecurityPolicyBuilder`, in the CHANGELOG and in [security-review-2.md](security-review-2.md). A change of this default (obsoleting the constructor or starting from `Restricted`) would be a breaking change and remains an owner decision.

## Edge-case catalogue and enforced limits (SECTEST1)

Tests: `tests/Xslt.Transform.Tests/Security/Hostile/EdgeCaseCatalogueTests.cs`, `PlatformHostilePathTests.cs`, `RepeatedRunStressTests.cs`. All rows are measured on Windows, .NET 10, Release, under the `Restricted` preset unless stated; times are for the test machine.

| Case | Setting / limit | Outcome | Test |
|---|---|---|---|
| Catastrophic regex (`^(a+)+$`, `^(a\|aa)+$`, `(a*)*b?c`, nested quantifier groups) in `matches`, `replace`, `tokenize`, `analyze-string`, `xsl:analyze-string` | `Limits.RegexMatchTimeout` (2 s in `Restricted`) | `XSEC0006`, not catchable | `Regex_CatastrophicBacktracking_IsXSEC0006` |
| Same regex under `Legacy`/`Permissive` | none | unbounded by design (the run lasts as long as the backtracking) | not tested |
| Invalid quantifier `a{99999999999}` | | `FORX0002` | `Regex_InvalidQuantifier_IsFORX0002` |
| Pattern with 200 000 nested groups | translator depth and stack check | `XSEC0002` in 40 ms, no stack overflow | `Regex_PatternNestedTooDeeply_IsXSEC0002_NotAStackOverflow` |
| `format-integer(10^12, 'I')`, `xsl:number value="1e300" format="I"`, 400 digit integers as `a` / `w` | | Roman numerals above the table fall back to decimal; no gigantic string | `Number_*` |
| `xsl:number level="any"` without `count` on 4 000 sibling elements | | 2 s after the fix (SECTEST1-F2); with `count` it is linear (running counts) | `Number_LevelAny_WithoutCount_OnFourThousandSiblings_IsFast` |
| `xsl:number level="any"` on 20 000 nodes, no count pattern | `WallClockTimeout` | quadratic by nature; ends in `XSEC0003` at the deadline at worst | `Number_LevelAny_ManyNodes_StaysUnderTheWallClock` |
| Include/import chain of 100 modules | | works | `Chain_OfOneHundredModules_Works` |
| Include/import chain deeper than the stack allows (about 1 500 modules on a 1.5 MB stack, about 130 per 256 KB) | stack probe per module | static `XSEC0002`; before SECTEST1-F3 a process-killing stack overflow | `Chain_TooDeepForTheStack_IsXSEC0002_NotAStackOverflow` |
| Circular include / import | | `XTSE0180` / `XTSE0210` | `Chain_Circular_IsAStaticError` |
| Include of a module outside the stylesheet directory | `AllowedDirectories` | `XSEC0001` | `Chain_ModuleOutsideTheRoot_IsXSEC0001` |
| Include "diamond" (every module includes the next twice: 2^n loads) | `Limits.MaxModuleCount` (`Restricted` 1 000; `Legacy`/`Permissive` unset) | static `XSEC0002` after 1 000 module occurrences (n = 10 would take 5 s unbounded, the doubling per level is extrapolated); SECTEST1-F4, fixed | `Chain_Diamond_IsBounded`, `Chain_Diamond_ModuleCountLimit_*` |
| `sort` of 1 000 000 integers / strings | | 1 to 2 s | `Sort_OneMillion*` |
| `sort` of 2 000 000 items with `MaxSequenceLength` 1 000 000 | `Limits.MaxSequenceLength` | `XSEC0002` (checked at the range) | `Sort_BeyondMaxSequenceLength_IsXSEC0002` |
| `sort` with a key function over 1 000 000 items | `MaxSteps` 100 000 / `WallClockTimeout` 0.5 s | `XSEC0003` | `Sort_WithExpensiveKey_*` |
| `xsl:sort` of 200 000 nodes | | under 1 s | `XslSort_TwoHundredThousandNodes_Completes` |
| Hostile paths: look-alike sibling directories, UNC and device names, alternate data streams, symbolic links, `/proc`, `/dev`, case | roots | `XSEC0001` (reasons in "URI and path policy (SEC7)"); a backslash URI is refused earlier as an invalid URI (`FODC0005` for `doc`, `FOUT1170` for the text readers); reserved device names other than `NUL` are "cannot retrieve" (`FODC0002` / `FOUT1170`): the device is never opened | `PlatformHostilePathTests` |

**Enforced limits, as a statement.** Under `Restricted` the engine enforces, per run: 100 000 000 steps (`XSEC0003`), 5 minutes wall clock (`XSEC0003`), recursion depth 2 000, 10 000 000 nodes, 100 000 000 output characters, 100 000 000 string characters, 10 000 000 sequence items, expression depth 500 (all `XSEC0002`), a regex match budget of 2 s (`XSEC0006`), 10 000 messages, 8 nested transforms, 1 000 stylesheet modules (include/import occurrences, `XSEC0002`, F4). Not limited: compile time (the compiler honours a `CancellationToken` only), blocking opens of non-regular files (F1, suspected), and everything under `Legacy`/`Permissive`. The static caches that were reviewed are bounded (regex 512 entries, number formats 1 000, schema word sets 1 024). Native stack use is protected by stack probes (RT-13, and the module chain since F3), so a hostile nesting ends in `XSEC0002` rather than killing the process.

**Stress and leak check.** `RepeatedRunStressTests`: one compiled `XsltExecutable` is run on 8 threads (40 runs each as warm-up), then 4 rounds of 8 x 100 further runs (3 200), every run with its own regex (the parameter is part of the pattern, so no pattern repeats) and one of 50 picture strings, and the results checked against each other. The managed heap, measured after forced collections, must grow by less than 16 MB over those 3 200 runs (the assertion); failing runs (`XSEC0003`, 8 threads x 100) leave the executable usable and the heap flat. `SameExecutable_LongRun_MemoryDoesNotTrend` (8 x 2 500 runs, ten samples, behind `XSLT_SLOW_TESTS=1`) looks for a trend. The sharing model is the documented one: the executable is shared, each thread has its own `XsltTransformation`.

### Findings of SECTEST1

| Id | Finding | Status |
|---|---|---|
| SECTEST1-F1 | A named pipe (FIFO) below the readable root passes the root check; opening it blocks until a writer appears and no wall clock reaches into `File.Open`. Suspected from the code (Linux only, not run). Fix idea: refuse non-regular files in `AccessScope.Open` | Open, unverified; skipped test `Fifo_BelowTheRoot_DoesNotBlockTheRun` |
| SECTEST1-F2 | `xsl:number level="any"` without `count` was cubic (`PreviousInDocumentOrder` rescanned the siblings per step): 500 nodes 2 s, 2 000 24 s, 4 000 204 s (20 000 nodes would only end at the 5 minute wall clock) | Fixed (`NumberInstruction.cs`: previous node by index, skipping attributes); 4 000 nodes 2 s |
| SECTEST1-F3 | A chain of about 3 000 `xsl:include` / `xsl:import` files killed the process with a stack overflow (compile-time recursion in `ModuleLoader`) | Fixed (stack probe per module, static `XSEC0002`) |
| SECTEST1-F4 | An include/import diamond loads 2^n modules; nothing bounds it (n = 10: 5 s, doubling per level) | Fixed: `SecurityLimits.MaxModuleCount` (new, `Restricted` 1 000, otherwise unset): every module occurrence the compiler parses (principal, each `xsl:include` and `xsl:import`) counts, the 1 001st is `XSEC0002`. Not cached or de-duplicated: a module reached by two paths is legal and its declarations are repeated (duplicated declarations can be static errors, for example two variables of one name at one precedence, which de-duplication would hide, and the declarations are repeated in the flattened stylesheet), so the loads are real work. Test `Chain_Diamond_IsBounded` |

## SECREV2: fixes of the second independent review

Findings SECREV2-1 to SECREV2-6 of [security-review-2.md](security-review-2.md) are fixed. Every check runs only when a policy limit is active (`DynamicContext.Limits`, the policy of the run); a run without limits (`Permissive`, `Legacy`) takes the old code with one null or flag test at the sites that were already limit sites, and no new allocation.

| Id | Fix |
|---|---|
| SECREV2-1 | The pair loop of a general comparison (XPath and XQuery, also XPath 1.0 compatibility mode) charges one row of pairs to the `ExecutionBudget` (`Tick(n)`, which also polls the clock and the token), so a quadratic comparison ends in `XSEC0003` (steps or wall clock) instead of running to completion in one step. Indexed equality and the single-item scans are unchanged (linear). |
| SECREV2-2 | `xs:integer`, `xs:decimal` and the derived integer types constructed or cast from a string (`CastAtomic`, so constructors, `cast as`, `castable as` and function conversion) refuse a string longer than the smaller of `MaxStringLength` (when set) and 1 000 000 characters (`LimitChecks.MaxProductDigits`, the bound of the product limit) with `XSEC0002`. This closes the open `xs:integer($string)` item of S1. Numbers below the bound parse as before. |
| SECREV2-3 | Indentation is counted: a result of a run with `MaxOutputCharacters` carries the limit, and `XdmResult.Serialize` of an indented result writes through a counting writer that throws `XSEC0002` when the text produced passes the limit (the tree count of `LimitedFinalSink` cannot see indentation, 1430 times the counted size in the review). `fn:serialize` stops at `MaxStringLength` characters while it writes (`MarkupWriter` checks at every indentation and node), and its result is checked against `MaxStringLength` for every method and every host serializer. Output that is not indented is not wrapped (no allocation). |
| SECREV2-4 | `fn:analyze-string` (both implementations) and `fn:json-to-xml` build their tree with `XdmTreeBuilderOptions.MaxNodes` of the policy (checked where the node arrays grow, so at most twice over, and at `Complete`); `JsonParser` (`parse-json`, `json-to-xml`, `json-doc`) counts the JSON values against `MaxNodes` and the members of one array or object against `MaxSequenceLength`; `fn:string-to-codepoints` stops at `MaxSequenceLength`; the trees built by XQuery element, document and direct constructors are charged to a per-run node counter on the `ExecutionBudget` (`MaxNodes`, run wide: ten million small elements are caught, not only one big tree; a policy that sets `MaxNodes` now gets a budget object even when no step, time or depth limit is set). All end in `XSEC0002`. |
| SECREV2-5 | The width modifier of `format-date`, `format-dateTime` and `format-time` (also the second operand `[Y0001,N]` and `[f001,N]`) and the running length of the result are checked against `MaxStringLength` before the padding is allocated (`XSEC0002`), in both date formatters. |
| SECREV2-6 | `unparsed-text`, `unparsed-text-lines`, `unparsed-text-available` and `json-doc` redact the text of an error where it is created (`AccessScope.Redact`), not only when it leaves the engine, so `$err:description` of a caught error carries no host path under `RedactPaths`. |

Also fixed (suspected item): the process-wide `WordSets` cache of the schema compiler is cleared at 1024 entries. Two items that were open here are fixed since: `UnparsedEntities.EntityCache` (see "Entity cache per run" below) and the standalone `XsdSchemaCompiler.Load` / `SchemaLoadOptions` (RS-02, below). SECREV2-7 (a bare `new SecurityPolicyBuilder()` is `Legacy`) is an owner decision and is unchanged. Tests: `Security/Hostile/SecurityReview2Tests.cs` (XSLT) and `Xslt.XQuery.Tests/SecurityReview2Tests.cs`, each bounded to a few seconds.

## RS-02: standalone schema loaders read through `AccessScope`

`XsdSchemaCompiler.Load(Uri)` (root documents), the `include`/`import`/`redefine` references of `Compile`, and the schema-location hints of `SchemaValidator` no longer have a second, weaker access check. `SchemaSecurityOptions` is converted to a `SecurityPolicy` and every decision and read is `AccessScope`'s: links and junctions are resolved, the file is re-checked after it is opened, a network read goes through `NetworkFetcher` (manual redirects, private/loopback/link-local addresses refused, size and time caps). Default (`new SchemaSecurityOptions()`, also when `Security` is not set): files below the directory of the referring document (and the root documents, and `AllowedDirectories`), no network, DOCTYPE prohibited, a denied read is `XSEC0001`, and absolute host paths are redacted from the message (`RedactPaths`, true by default).

Behaviour changes for hosts of the standalone loader: (1) `Load(Uri)` of a root document is checked like any other read: `FileAccessMode.Deny` denies it, a `http:`/`https:` root needs `AllowNetwork` and an allowed host (before, the root was opened unchecked, over an unguarded `HttpClient`); (2) `AllowNetwork = true` alone reads nothing: add hosts to the new `SchemaSecurityOptions.AllowedHosts` (exact names or `*.example.org`), as for `Read.Hosts` of the XSLT policy; loopback and private addresses stay refused whatever the list says; (3) the scheme and the path checks are the stricter ones of `AccessScope` (links resolved, not a prefix test of the text).

Opt out for trusted input: `SchemaSecurityOptions.Permissive` (any local file, internal DTD subset, no redaction; the network stays off) or set `FileAccess`, `AllowedDirectories`, `AllowNetwork` + `AllowedHosts` and `RedactPaths` explicitly. A `Resolver` supplied by the host stays trusted and is tried first. `xsl:import-schema` is unchanged except for RS-01: its copied options no longer carry `AllowNetwork`, so a `null` from the resolver (404, size cap) means "not found" and is never retried over a second network path. The W3C runners name `SchemaSecurityOptions.Permissive` explicitly. `SchemaCatalog.Load(Uri)` still reads the catalog file itself with `XDocument.Load`: a catalog is host configuration (trusted), not a schema document. Tests: `Xslt.Schema.Tests/SchemaStandaloneAccessTests.cs` (a local listener proves that no connection is made; a junction escape; redaction; `Permissive` opt-out).

**One policy for the transformation and its schemas (3.3).** `SchemaSecurityOptions.From(SecurityPolicy)` builds the loader options from the policy the host already built, so the two cannot drift apart:

```csharp
// the policy of the transformation ...
var policy = SecurityPolicy.Restricted with { Read = new UriPolicy { BaseDirectories = ["/data/schemas"] } };
// ... and the options of the standalone schema loader, from the same object
var compiler = new XsdSchemaCompiler { Security = SchemaSecurityOptions.From(policy) };
```

Mapping (the loader has no equivalent of the rest): `Dtd` (`ExternalSubset` becomes `InternalSubset`: the loader never loads external subsets or entities, so that is what it always did with it), `Read.Files` to `FileAccess`, `Read.BaseDirectories` to `AllowedDirectories`, `Read.AllowsNetwork` to `AllowNetwork`, `Read.Hosts` to `AllowedHosts` (only when the network is on), `Redaction.RedactPaths` to `RedactPaths`, `Limits.MaxEntityCharacters` to `MaxCharactersFromEntities` (null, unlimited, becomes 0), `Limits.RegexMatchTimeout` to `RegexMatchTimeout`. Not mapped: `Write` (the loader writes nothing), `Features`, the other limits (`MaxDocumentBytes`, `MaxNodes`, `MaxSteps`, `WallClockTimeout`, ...) and the finer read rules (`Ports`, `MaxRedirects`, `MaxBytes`, `Timeout`, `DenyPrivateAddresses`, `FollowCrossHostRedirects`, `Custom`), which keep the loader's own defaults. The defaults of `SchemaSecurityOptions` itself are unchanged. Tests: `SchemaSecurityFromPolicyTests`.

## Entity cache per run

`unparsed-entity-uri` and `unparsed-entity-public-id` read the DOCTYPE of the file a document came from. The declarations were cached per document only, so the access rules of the first run that asked decided for every later run on the same tree (a permitted run leaked its result to a denied one, a denied run hid the entities from a permitted one). The cache is now two weak levels: the access scope of the run, then the document. A run only ever sees what its own policy lets it read; a document used by many runs is re-read once per run. Tests: `Security/Hostile/EntityCacheScopeTests.cs` (both orders and interleaved runs of `Deny`, `BaseRelative`, `Unrestricted`).

## Execution budget (SEC6)

Stylesheet logic can loop or recurse without bound, so a run can be given an execution budget. It has three independent parts, all opt-in:

| Part | How to set | Error |
|---|---|---|
| Step budget ("fuel") | `SecurityLimits.MaxSteps` (policy `Limits`, `SecurityPolicyBuilder.Limits`) | `XSEC0003` when exhausted |
| Wall-clock timeout | `SecurityLimits.WallClockTimeout`; the clock starts when the run starts | `XSEC0003` |
| Cancellation | `XsltTransformation.Transform(CancellationToken)` or the `CancellationToken` property (also used by `TransformTo`) | `XSEC0004` (an `OperationCanceledException` from a host callback is mapped to it too) |

Neither error can be caught by `xsl:try`/`xsl:catch`. The `Restricted` preset sets 100 000 000 steps and a 5 minute wall clock since S1 (so the XSLT default has them since SEC10a); `Legacy` and `Permissive` have none.

What counts as a step: a template rule invocation, a stylesheet function call, each item processed by `xsl:apply-templates`, `xsl:for-each`, `xsl:iterate` and `xsl:for-each-group` (per group), each sort key evaluation plus the comparisons of the sort (charged as n log n up front), each node visited while building a key index, and each node visited by an accumulator. The step counter is exact; the clock and the token are polled every 16 steps (`ExecutionBudget.PollInterval`; it was 1024 before RT-08) and at every XPath function call and bulk charge, so cancellation and timeout take effect at that granularity and only between steps. A single step that itself runs long (one regex, one `translate` of a very large string, one multiplication of two huge integers) is still not interrupted: a run of a few such steps ends after the step that is running when the time is up, not at the deadline. Since SEC9 the XPath evaluator also ticks: one step per function call, per path step and per iteration of a `for` expression, so a single long XPath expression is bounded too (it reaches the budget through the side-table security state of its `DynamicContext`, behind the existing "has a policy" flag: contexts without a budget pay one flag test, no field was added). A host callback is still not interrupted. Infinite recursion of functions and templates is covered because every call is a step.

`ExecutionBudget` (internal, `Xslt.XPath.Security`) is the shareable object: `ExecutionBudget.Create(limits, token)` returns null when nothing is limited, and a run without a budget executes `run.Budget?.Tick()` as one null check and allocates nothing. A budget is shared by nested runs: `xsl:evaluate` runs inside the run, `fn:transform` hands its budget to the nested run (internal `XsltTransformation.SharedBudget`), so both consume the same fuel, deadline and token (SEC9).

Cost: one `Tick` is about 1 ns with all three parts on (a decrement, a mask test and a poll every 1024 steps), against 1 to 2 microseconds of engine work per template or function call; the quick benchmark gate shows the default path byte-identical in allocations. That is the cost of the tick; the cost of having any limit set (the policy carried by the context copies) is much larger, see SEC11-F11 and the `budget` profile below.

## Host extension functions (EX4)

Extension functions registered by the host (`XsltCompilerOptions.ExtensionFunctions`; user guide with tested examples: [extension-functions.md](extension-functions.md), design: [extension-functions-design.md](extension-functions-design.md)) run as trusted host code: the file and network policy does not constrain what a function does on its own, and a stylesheet author can call anything registered, so an untrusted stylesheet should only run with a set the host is willing to expose. The engine gives the host these controls:

- **Dynamic code.** `xsl:evaluate` sees only functions registered with `VisibleInDynamicEvaluation()` (default false); a direct call of anything else is XTDE3160, and `function-lookup` and `function-available` inside dynamic code do not find it (the lookup is the empty sequence). `fn:transform` nested runs get no host functions at all.
- **Compile-time calls.** A call in `use-when` or a static variable is allowed only for functions that are `Deterministic()` and do not declare an `ExtensionContext` (or are marked `AvailableInUseWhen(true)`); any other registered function is available but a call is `XEXT0003`.
- **Reads through the policy.** `ExtensionContext.ResolveReadAccess` and `OpenRead` apply the transformation's `FileAccess`, `AllowedDirectories`, network and redirect rules, but only for functions registered `Trusted()`. An untrusted function is denied with `XEXT0003` (catchable); a policy denial is `XSEC0001` (not catchable).
- **Cancellation and time.** The run token and budget (`XsltTransformation.CancellationToken`, `MaxSteps`, `WallClockTimeout`) are checked before every extension call and reach the function as `ExtensionContext.CancellationToken`. `CallTimeout(TimeSpan)` adds a per-call cooperative limit; expiry is `XSEC0003`. Synchronous host code that ignores the token cannot be interrupted.
- **Services.** `XsltTransformation.Services` supplies the host objects a function may use (kept once per run); the engine never creates instances or uses reflection to find them.
- **Error classes.** `XSEC*` errors raised inside host code abort the run (not caught by `xsl:try`); `XEXT0001` (host exception) stays catchable. `ExtensionContext.Message` writes to the `xsl:message` sink.
- **What a host exception reveals.** The default `XEXT0001` text names the function and the exception type only: no exception message, no stack trace, also not in `$err:description`. `ExtensionExceptionDetail.TypeAndMessage` and `Full` (stack trace, a debugging aid) are the host's explicit choice.
- **No policy switch.** The switch is the set itself: `ExtensionFunctions == null` (default) or an empty set exposes nothing. `SecurityFeatures.ExtensionFunctions` (value 64) is carried by the policy builder but the engine does not read it; do not rely on it.

With no function set the run is unchanged and binds nothing.

## SEC12: fixes of SEC11 findings

F4 (node and byte limits at the loaders), F6 (recursion depth), F7/F8 (huge integers raise XPath errors or values, not .NET exceptions: `Conv.ToDouble` and `Atomics.ScaleDuration` handle `XsBigInteger`) and F9 (the run token and the remaining wall-clock time are linked into the HTTP read: `AccessScope.Budget` is set by the run, `NetworkFetcher` links `ExecutionBudget.Token`, caps the read at the time left, and maps a cancelled or expired read to XSEC0004/XSEC0003 through `ExecutionBudget.Poll`). Without a budget or limit nothing is allocated or counted; the budget object and run state gained no field. `MaxRecursionDepth` counting: the entry template or function of the run is free, so `MaxRecursionDepth = 100` allows 100 nested calls inside it. Two SEC6/SEC9 tests that expected `XSEC0003` from an unbounded recursion under `Restricted` with 5000 and 20 000 steps now use 3000 steps, because the depth limit of 2000 fires first at about 2.4 steps per level. F11 (the cost of carrying a policy that sets limits) is deliberately not changed.
