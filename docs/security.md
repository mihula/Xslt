# Security model

The library is meant to be embedded in a host that processes untrusted stylesheets, queries, schemas and documents. It is safe by default: a host that configures nothing gets a policy that reads
below the stylesheet directory only, uses no network, writes no result-document files, switches `xsl:evaluate` and `fn:transform` off, bounds resource use and hides host paths in error texts.
Every knob lives in one policy type, `SecurityPolicy` (immutable, namespace `Xslt`), built with the mutable `SecurityPolicyBuilder` and shared by XSLT, XPath, XQuery and schema loading.

API reference: [SecurityPolicy](api/Xslt.SecurityPolicy.md), [SecurityPolicyBuilder](api/Xslt.SecurityPolicyBuilder.md), [SecurityLimits](api/Xslt.SecurityLimits.md), [SecurityFeatures](api/Xslt.SecurityFeatures.md), [UriPolicy](api/Xslt.UriPolicy.md), [SecurityRedaction](api/Xslt.SecurityRedaction.md), [SecurityPolicyException](api/Xslt.SecurityPolicyException.md), [SecurityErrorCodes](api/Xslt.SecurityErrorCodes.md); the area is listed in [api/README.md](api/README.md#security).

This document is the single description of the model: the threat model, the defaults and presets, the individual rules (files, network, limits, budget, cancellation, regular expressions, nested runs,
redaction), how a host configures them, the error codes, the capability matrix and the test strategy that keep the rules honest, and the known limitations and planned work.

## Threat model

Attackers considered:

| Actor | In scope | Notes |
|---|---|---|
| Hostile stylesheet, including `xsl:include` / `xsl:import` targets and packages | yes | A SaaS or plug-in host runs customer stylesheets. |
| Hostile source or secondary document (`doc`, `document`, `collection`, `parse-xml` input) | yes | XXE, entity expansion, deep nesting, huge size, amplification through DTD attribute defaults. |
| Hostile expression string (`xsl:evaluate`, `fn:transform` with `stylesheet-text`, `XPathEvaluator.Evaluate(string)`, an XQuery text) | yes | The same capabilities as a hostile stylesheet; parse-time stack depth and compile time matter. |
| Hostile schema or DTD (`xsl:import-schema`, standalone `XsdSchemaCompiler`) | yes | Read through the same access scope; pattern facets run under the regex timeout. |
| Remote servers contacted when the network is on | yes | Redirects, slow or endless bodies, internal addresses (SSRF). |
| Several tenants in one process | yes | Caches are per run or bounded; nothing leaks between runs with different policies. |
| Host extension functions and host resolvers | out of scope | They are trusted code; the policy is not applied to what they return. |

Trust boundaries: (a) host code to engine (options, resolvers, extension functions: trusted); (b) stylesheet, expression, query and document text to engine (untrusted); (c) engine to file system,
network, environment and clock (every crossing goes through one policy object); (d) engine to host output (handlers, error texts, `xsl:message`).

Attacks the policy addresses: XXE (external entities and external DTD subsets), entity expansion, `doc()`, `document()`, `unparsed-text()`, `json-doc()`, `xsl:include`, `xsl:import`, `xsl:import-schema`
and module imports reading arbitrary files or doing SSRF, `xsl:result-document` overwriting files, dynamic code (`xsl:evaluate`, `fn:transform`, `fn:load-xquery-module`), and resource exhaustion (time, memory,
stack depth, output size, regular expressions, compile time).

Not provided: a hard memory cap and preemption of blocking host calls are not achievable in managed code. A host that must survive hostile tenants without sharing fate runs them in a separate process
with a heap limit; an `OutOfMemoryException` can leave the engine where a single operation allocates more than the process can give. Side channels and defects of the runtime are out of scope.

## What a host gets with no configuration

| Entry point | Default |
|---|---|
| XSLT compile and run (`XsltCompiler`, `XsltCompilerOptions.Security`), `use-when`, static expressions, `xsl:import-schema` | the `Restricted` preset (below). A `null` security means `Restricted` too. |
| XPath-only (`XPathExpression`, `XPathEvaluator`) and XQuery without a policy | the access rules of `Legacy` (reads below the base directory of the static base URI, no network), `fn:transform` off, no limits and no budget; limits are opt-in through `DynamicContext.Security` or `XQueryCompiler.Security`. See "XPath-only and XQuery use". |
| Standalone schema loading (`XsdSchemaCompiler`, `SchemaValidator`) | `SchemaSecurityOptions` defaults: files below the directory of the referring document, no network, DOCTYPE prohibited, paths redacted. See "Schema loading". |
| `new SecurityPolicyBuilder()` | `Legacy`: every protection off. See "An empty builder is Legacy". |

## Presets

| | `Restricted` (default for XSLT) | `Permissive` | `Legacy` (also `new SecurityPolicyBuilder()`) |
|---|---|---|---|
| Intended use | untrusted input | trusted input, conformance runners | trusted input that wants the old defaults; the exact property defaults of an empty builder |
| DTD | internal subset only | external subset allowed (through the access rules, `file:` only unless the network is on) | internal subset only |
| Local reads | below the stylesheet directory, the directory of the initial context document and `AllowedDirectories` | any local file | as `Restricted` |
| Network | off | off | off |
| `xsl:result-document` to files | denied unless a `ResultDocumentHandler` is set or `AllowedOutputDirectories` names a root; an existing file is never overwritten | any path, overwriting allowed | below the directory of `BaseOutputUri` (else the working directory), overwriting allowed |
| `xsl:evaluate`, `fn:transform`, `fn:load-xquery-module` | off (`XTDE3175`, `XSEC0005`, `XSEC0005`) | on | on |
| Limits | see "Resource limits" | none except the entity cap | none except the entity cap |
| Redaction of host paths in error and message texts | on | off | off |

`SecurityPolicy.Restricted`, `.Permissive` and `.Legacy` are the immutable presets; `SecurityPolicyBuilder.Restricted`, `.Permissive` and `.Legacy` return a fresh builder each time.
Opt out by choosing the preset that matches how much you trust the input and assign it where the stylesheet is compiled:

```csharp
// Trusted stylesheets and documents, every protection off:
var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };

// Trusted, any local file, external DTD subsets, the conformance runners' setting (the network stays off):
var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };

// Restricted with two things changed: start from the default and edit it
var options = new XsltCompilerOptions();
options.Security.AllowedDirectories.Add("/data/shared");
options.Security.Features |= SecurityFeatures.DynamicEvaluation;   // xsl:evaluate on, everything else as Restricted
```

Set the preset on `XsltCompilerOptions.Security` rather than only on the run: `xsl:evaluate` and static expressions are decided at compile time, so
`XsltTransformation.Security = Legacy` on an executable compiled under the default does not switch `xsl:evaluate` back on.

What the default refuses, and how to allow it:

- **Recursion deeper than 2 000** (`MaxRecursionDepth`) ends in `XSEC0002`. Raise `Limits.MaxRecursionDepth`.
- **`xsl:evaluate` and `fn:transform`** do not run (`XTDE3175`, `XSEC0005`). Switch the feature on (`Features |= ...`). A stylesheet function called from `xsl:evaluate` needs `visibility="public"` (or `final`).
- **`xsl:result-document` without a handler** fails with `XSEC0001`. Set a `ResultDocumentHandler` (trusted) or name an output root in `AllowedOutputDirectories`.
- **Large inputs** meet the limits (10 million nodes, 100 million steps, and so on); the limit that is hit is named by `XSEC0002` or `XSEC0003`. `MaxDocumentBytes` is not set by `Restricted`.
- **Error texts carry no host paths.** Code that parses them needs `Redaction = new SecurityRedaction { RedactPaths = false }`.
- **Cost.** Because `Restricted` sets limits, every run carries a budget and the limit checks. The gate that keeps this cheap is stated in [benchmarking.md](benchmarking.md) (the policy gate: `Restricted` against `Permissive`);
  hosts that process trusted input and want the minimum cost choose `Legacy` or `Permissive`.

## The policy object

`SecurityPolicyBuilder.Build()` freezes a builder into an immutable `SecurityPolicy` with `Dtd`, `Read` and `Write` (`UriPolicy`), `Limits` (`SecurityLimits`), `Features` (`SecurityFeatures`) and `Redaction`.
`SecurityPolicyBuilder.From(policy)` and `ToBuilder()` go back. The policy records have value equality (two policies built separately with the same settings are equal; the engine compares by reference,
so equality costs nothing on the run path). `SecurityPolicy.NarrowedBy(other)` is public: it intersects features, file modes, schemes, hosts, ports and directories, takes the smaller limit and the more restrictive
DTD mode, combines `Custom` rules with "and" and keeps redaction if either asks. `DtdMode` and `FileAccessMode` are in `Xslt.XPath`.

Where a host assigns a policy:

| Where | Meaning |
|---|---|
| `XsltCompilerOptions.Security` (a builder) | the policy of the compilation and the default of every run of the executable; the options are copied when `Compile` is called, so later changes to the options object change neither a compilation nor an executable |
| `XsltTransformation.Security` | overrides the policy for one run (feature switches that are decided at compile time stay as compiled) |
| `XQueryCompiler.Security`, `XQueryContext.Security` | XQuery compilation and run; a policy on a `DynamicContext` passed to `XQueryExecutable.Evaluate` wins over both |
| `DynamicContext.Security` | XPath-only evaluation, and the per-evaluation policy of XQuery |
| `SchemaSecurityOptions` (`XsdSchemaCompiler.Security`) | standalone schema loading; `SchemaSecurityOptions.From(policy)` derives it from a policy |
| `XsltFnTransform.Register(SecurityPolicy)` | the fallback policy of `fn:transform` for hosts that evaluate XPath or XQuery without a policy |

### An empty builder is Legacy

`new SecurityPolicyBuilder()` has the `Legacy` values: every protection off (no limits, no redaction, `xsl:evaluate`, `fn:transform` and result-document files on). Only `XsltCompilerOptions.Security` and a `null`
policy start from `Restricted`. This is a deliberate decision (a change would be an API break), pinned by tests, and it makes the obvious "configure one thing" pattern the unsafe one:

```text
// UNSAFE: replaces the Restricted default by an empty (= Legacy) builder with one tweak
var bad = new XsltCompilerOptions { Security = new SecurityPolicyBuilder { AllowNetwork = true } };

// SAFE: start from the preset (or edit the default in place)
var good = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Restricted };
good.Security.AllowedDirectories.Add("/data/shared");      // the default already is Restricted
```

Rule of thumb: assigning `new SecurityPolicyBuilder(...)` to `Security` means "I take over everything"; for untrusted input always begin with `SecurityPolicyBuilder.Restricted`. The same warning is in the XML documentation
of `SecurityPolicyBuilder`.

## Defaults and options

The "Default" column is the value of the property on a fresh `new SecurityPolicyBuilder()` (that is `Legacy`); `XsltCompilerOptions.Security` starts from `Restricted` instead.

| Option | Default | Meaning |
|---|---|---|
| `Dtd` | `InternalSubset` | `Prohibit`: a DOCTYPE is an error. `InternalSubset`: the internal subset is parsed (entities, ID attributes, attribute defaults), no external DTD or entity is ever loaded. `ExternalSubset`: the external DTD subset and external entities are loaded through the access rules below. |
| `MaxCharactersFromEntities` | 1 000 000 | Cap on characters one document gets from entity expansion and from DTD attribute defaults. |
| `FileAccess` | `BaseRelative` | Read access to `file:` resources for `doc()`, `document()`, `unparsed-text*()`, `json-doc()`, `unparsed-entity-uri()`, `xsl:include`, `xsl:import`, the schema documents of `xsl:import-schema` and external DTDs. `Deny`: no reads. `BaseRelative`: only below the stylesheet's directory, the directory of the initial context document and `AllowedDirectories`. `Unrestricted`: any local file. UNC and remote-host file URIs only with `Unrestricted`. |
| `AllowedDirectories` | empty | Extra read roots for `BaseRelative`. |
| `AllowNetwork` | `false` | Permit `http:` and `https:` reads for the same inputs (needs a host allow-list, see "Network"). Other schemes are never loaded by the built-in loaders. |
| `ResultDocumentAccess` | `BaseRelative` | Where `xsl:result-document` may write when no `ResultDocumentHandler` is set: `Deny`, `BaseRelative` (below the directory of `BaseOutputUri`, or of the working directory when unset, plus `AllowedOutputDirectories`) or `Unrestricted`. |
| `AllowedOutputDirectories` | empty | Extra write roots. |
| `Limits`, `Features`, `Redaction` | see the sections below | |

`SecurityPolicyBuilder.ReadRules` and `WriteRules` carry the finer rules: `Hosts`, `Ports`, `DenyPrivateAddresses`, `MaxRedirects`, `FollowCrossHostRedirects`, `MaxBytes`, `Timeout`, `Overwrite`, `Custom`
(a `Func<Uri, AccessDecision>` evaluated last, which can only narrow).

## URI and path policy

Applies at the open boundaries only (`AccessScope.Open`, `AccessScope.OpenWrite`); there is no per-node cost. `Unrestricted` file access performs no containment check, only the refusal of reserved device names below.

**Local paths** (`BaseRelative` read and write). The path is canonicalised (`Path.GetFullPath`: `.` and `..` removed, 8.3 names expanded); UNC and device paths (`\\server\share`, `\\?\`, `\\.\`) and NTFS streams
(`file.xml:stream`) are refused; then every symbolic link and junction on the final path and on each existing parent is followed (`FileSystemInfo.ResolveLinkTarget(true)`) and the physical path is tested against the
likewise resolved roots with the OS case rule. A link that leaves the roots is `XSEC0001`; a link that stays inside is followed. Files are opened by the resolved path with `FileShare.Read`, and the resolution is repeated
after the open (a swapped link gives `XSEC0001`). Roots are resolved lazily on the first check. Under a restricted file policy only regular files are opened: a device, FIFO or socket is `XSEC0001` ("is not a regular file";
on Windows the device names are refused by the path check, on Linux by one `statx`).

**Reserved DOS device names** (Windows). A path with a segment that names `CON`, `PRN`, `AUX`, `NUL`, `COM0` to `COM9`, `LPT0` to `LPT9` (also with the superscript digits 1 to 3), `CONIN$` or `CONOUT$`, in any
letter case, is `XSEC0001` for reading and for writing, in every file mode including `Unrestricted` (`Permissive`). The test is by name and does not depend on how the operating system build normalises the path: an extension
(`NUL.txt`, `AUX.tar.gz`), a stream suffix, trailing dots or spaces (`NUL.`, `NUL `, `NUL .txt`) and a device name as a directory (`CON/x.xml`) are covered. Names that only contain one (`console.xml`, `COM10`, `.nul`) are ordinary files.

**Writing** (`xsl:result-document` to a file, also the streamed variant). Directories are created only below the allowed root. `UriPolicy.Overwrite` (`true` by default, `false` in `Restricted`) controls replacing an existing
file; with `false` the file is created with `FileMode.CreateNew` and an existing one is `XSEC0001`. With `ResultDocumentAccess = Deny` (the `Restricted` shape) nothing is written to files unless
`AllowedOutputDirectories` names an output root (only those roots, not the directory of `BaseOutputUri`) or a `ResultDocumentHandler` is set.

**Network** (needs `AllowNetwork`, that is `http` and `https` in `Read.Schemes`):

| Rule | Behaviour |
|---|---|
| Host allow-list | `UriPolicy.Hosts`, exact or `*.suffix` (subdomains only). Empty means no host is allowed: enabling the network alone reads nothing. Credentials in the URI are refused. |
| Ports | `UriPolicy.Ports`; empty means the scheme default only. |
| Private addresses | `DenyPrivateAddresses` (default `true`) refuses loopback, unspecified, RFC 1918, 100.64/10, link-local (including 169.254.169.254), multicast and reserved, IPv6 unique-local, link-local and site-local, IPv4-mapped, 6to4 and NAT64 forms. Checked after DNS resolution on the address actually connected (`SocketsHttpHandler.ConnectCallback`); set `false` for an intranet or a local test server. No proxy is used. |
| Redirects | Handled manually, at most `MaxRedirects` (default 3, 0 = none); every hop runs the full check again (scheme, host, port, `Custom`). Same host only unless `FollowCrossHostRedirects`; never to a non-http(s) URI or from https to http. A violation is `XSEC0001`. |
| Size and time | `MaxBytes` (a larger body is treated as not retrievable, `FODC0002`) and `Timeout` (30 s by default; the whole read including redirects and body; expiry is `FODC0002`). The run's cancellation token and the remaining wall-clock time are linked into the read, so a cancel or the deadline ends it (`XSEC0004`, `XSEC0003`). |

**Resolvers supplied by the host.** `StylesheetResolver`, `DocumentResolver`, `UnparsedTextResolver`, `CollectionResolver`, `PackageResolver`, `XQueryCompiler.ModuleResolver` and `ResultDocumentHandler` are trusted:
the host decides what they return and the policy is not applied to it. When `DocumentResolver` returns null the built-in, policy-checked loader is used (never an unchecked file read). `collection()` has no built-in
loader: without a resolver it fails with `FODC0002`.

**Standalone schema loading.** `XsdSchemaCompiler.Load(Uri)`, the `include`, `import` and `redefine` references of `Compile`, and the schema-location hints of `SchemaValidator` read through `AccessScope` like everything
else: links and junctions are resolved, the file is re-checked after it is opened, a network read goes through the same fetcher. `SchemaSecurityOptions` defaults: files below the directory of the referring document (and the root
documents, and `AllowedDirectories`), no network, DOCTYPE prohibited, a denied read is `XSEC0001`, absolute host paths redacted (`RedactPaths`, true by default). `AllowNetwork = true` alone reads nothing: add hosts to
`AllowedHosts` (exact names or `*.example.org`; loopback and private addresses stay refused). A `Resolver` supplied by the host is trusted and tried first; a `null` from it means "not found" and is never retried over a second
network path. `SchemaSecurityOptions.Permissive` is the trusted-input opt-out (any local file, internal DTD subset, no redaction; the network stays off). `SchemaCatalog.Load(Uri)` reads the catalog file itself: a catalog is host
configuration. `SchemaSecurityOptions.From(SecurityPolicy)` builds the options from the policy the host already built, so the transformation and its schemas cannot drift apart:

```csharp
// the policy of the transformation ...
var policy = SecurityPolicy.Restricted with { Read = new UriPolicy { BaseDirectories = ["/data/schemas"] } };
// ... and the options of the standalone schema loader, from the same object
var compiler = new XsdSchemaCompiler { Security = SchemaSecurityOptions.From(policy) };
```

Mapping: `Dtd` (`ExternalSubset` becomes `InternalSubset`: the loader never loads external subsets), `Read.Files` to `FileAccess`, `Read.BaseDirectories` to `AllowedDirectories`, `Read.AllowsNetwork` to `AllowNetwork`,
`Read.Hosts` to `AllowedHosts` (only when the network is on), `Redaction.RedactPaths` to `RedactPaths`, `Limits.MaxEntityCharacters` to `MaxCharactersFromEntities`, `Limits.RegexMatchTimeout` to `RegexMatchTimeout`.
Not mapped (the loader has no equivalent): `Write`, `Features`, the other limits and the finer read rules (`Ports`, `MaxRedirects`, `MaxBytes`, `Timeout`, `DenyPrivateAddresses`, `FollowCrossHostRedirects`, `Custom`), which keep
the loader's own defaults.

## Resource limits

Limits come from the active policy (`DynamicContext.Security`, set by the XSLT run; a host evaluating XPath or XQuery sets it itself). With no policy, `Legacy` or `Permissive` nothing is checked and nothing is allocated for
the checks: each site reads the limit once (a null test, hoisted out of loops) and only then measures. Violations are `SecurityPolicyException` and abort the run (`xsl:try` and `xsl:catch` do not catch them).

Values of the `Restricted` preset:

| Limit | `Restricted` | Meaning |
|---|---|---|
| `MaxEntityCharacters` | 1 000 000 | entity and attribute-default characters per document (also the value of `Legacy` and `Permissive`) |
| `MaxExpressionDepth` | 500 | nesting of expressions and stylesheet elements (the compiler uses the smaller of this and `XsltCompilerOptions.MaxExpressionDepth`) |
| `MaxRecursionDepth` | 2 000 | nested template and function calls (the entry call of a run is free) |
| `MaxNodes` | 10 000 000 | nodes per loaded or constructed tree and, for XQuery constructors, per run |
| `MaxOutputCharacters` | 100 000 000 | output characters per run |
| `MaxStringLength` | 100 000 000 | length of one string |
| `MaxSequenceLength` | 10 000 000 | length of one sequence |
| `MaxSteps` | 100 000 000 | execution steps |
| `WallClockTimeout` | 5 minutes | time per run (and per compilation) |
| `RegexMatchTimeout` | 2 s | one regular-expression match |
| `MaxMessages`, `MaxMessageCharacters` | 10 000, 10 000 000 | `xsl:message` outputs and their text per run |
| `MaxNestedTransforms` | 8 | `fn:transform` runs inside one another |
| `MaxModuleCount` | 1 000 | stylesheet modules one compilation loads (every `xsl:include` and `xsl:import` occurrence counts) |
| `MaxDocumentBytes` | unset | bytes of one input document |

The step and string and sequence limits are calibrated so that ordinary workloads use a small fraction of them (the largest benchmark scenario uses about one percent of `MaxSteps`); a transform that legitimately needs more raises
the limit it hits.

Where each limit is enforced:

| Limit | Enforced in | Error |
|---|---|---|
| `RegexMatchTimeout` | `fn:matches`, `replace`, `tokenize`, `analyze-string` (2.0 and 3.x syntax) and `xsl:analyze-string`; the `pattern` facets of schemas compiled under the policy (`SchemaSecurityOptions.RegexMatchTimeout`; `castable as` and the union member loop do not swallow the error) | `XSEC0006` |
| `MaxStringLength` | `concat`, `\|\|`, `string-join` (total length computed before the string is built), `replace` (checked as it grows), the text given to `parse-xml` and `parse-xml-fragment`, `fn:serialize` (while it writes) and `format-date`, `format-dateTime`, `format-time` (the width modifier, before padding); string constructors of `xs:integer` and `xs:decimal` refuse a string longer than the smaller of `MaxStringLength` and 1 000 000 characters; the product of two integers, one beyond 64 bits, is refused above the smaller of `MaxStringLength` and 1 000 000 digits | `XSEC0002` |
| `MaxSequenceLength` | `array:join` (while the result grows), `array:append`, `array:insert-before`; the result of an XQuery FLWOR expression; the range `a to b` (before allocation), `tokenize`, `string-to-codepoints`; the aggregating expressions comma, `for` and `!`; the members of one JSON array or object | `XSEC0002` |
| `MaxNodes` | built-in loaders (`doc`, `document`, source documents), `parse-xml`, `parse-xml-fragment`, `analyze-string`, `json-to-xml`, the JSON parser (values), temporary trees of a run (counting sinks) and XQuery element, document and direct constructors (one counter per run on the budget) | `XSEC0002` |
| `MaxDocumentBytes` | `AccessScope.Open` for every built-in read (documents, `unparsed-text*`, `json-doc`, stylesheet modules; the file size or the buffered network body) and the text given to `parse-xml` | `XSEC0002` |
| `MaxOutputCharacters` | every final result of an XSLT run (the principal result and every `xsl:result-document`, one counter per run): text, attribute values, comments and processing-instruction data, plus an approximation of the markup, so empty elements are counted; a node copied into the result counts its string value plus 8; characters replaced by a character map count at their replacement length; indentation is counted by a counting writer when the result is serialised with `indent`. A nested `fn:transform` run has its own counter | `XSEC0002` |
| `MaxMessages`, `MaxMessageCharacters` | `xsl:message` and `ExtensionContext.Message`; a nested `fn:transform` run counts its own | `XSEC0002` |
| `MaxNestedTransforms` | `fn:transform` nesting | `XSEC0002` |
| `MaxModuleCount` | compile time only; a nested `fn:transform` stylesheet has its own count | `XSEC0002` |
| `MaxExpressionDepth`, stack depth | parsers, the static check, the stack probes (next section) | `XSEC0002` |

`NonBacktracking` is not used for regular expressions: it changes capture-group results, so the timeout is the budget.
Copies of the evaluation context (focus, variables, function bodies) of a run share one per-run holder that carries the policy; a run under `Legacy` or `Permissive` allocates nothing extra for it.

Entity and DTD errors are ordinary, catchable errors: a document over the entity cap, or one with a prohibited DOCTYPE, is `FODC0002` (`FODC0006` for `parse-xml`). This is a reasoned exception to "`XSEC*` errors are not
catchable": the cap is a property of the document, not a budget of the run; each attempt is bounded by the cap and a retry loop consumes steps, so it ends in `XSEC0003` under `Restricted`. A trusted stylesheet can skip one
bad upload and continue the batch, and a hostile document cannot abort the run by itself. Without a step limit or a clock (`Legacy`, `Permissive`) a stylesheet may retry forever.

Limits that bound a long step, not only the count of steps: the string and sequence limits are checked at the sites listed above, so they bound neither memory nor a single long step. Integer arithmetic is the main example
of a long step: `BigInteger` multiplication grows by about n^1.6 and printing a number is quadratic (a million digits takes about 47 s), so under a policy a product is refused above the smaller of `MaxStringLength` and
1 000 000 digits (not configurable). Division and the parse of a string below 1 000 000 characters are not capped separately.

## Execution budget

Stylesheet logic can loop or recurse without bound, so a run can be given an execution budget. It has three independent parts:

| Part | How to set | Error |
|---|---|---|
| Step budget ("fuel") | `SecurityLimits.MaxSteps` (`SecurityPolicyBuilder.Limits`) | `XSEC0003` when exhausted |
| Wall-clock timeout | `SecurityLimits.WallClockTimeout`; the clock starts when the run (or the compilation) starts | `XSEC0003` |
| Cancellation | `XsltTransformation.Transform(CancellationToken)` or the `CancellationToken` property (also used by `TransformTo`); the `XPathExpression.Evaluate` and `XQueryExecutable.Evaluate` overloads that take a token | `XSEC0004` (an `OperationCanceledException` from a host callback is mapped to it too) |

None of these errors can be caught by `xsl:try` or XQuery `try/catch`. `Restricted` sets the step limit and the clock; `Legacy` and `Permissive` have none, so without a token a run is not bounded.

What counts as a step: a template rule invocation, a stylesheet function call, each item processed by `xsl:apply-templates`, `xsl:for-each`, `xsl:iterate` and `xsl:for-each-group` (per group), each sort key evaluation plus
the comparisons of a sort (charged as n log n up front), each node visited while building a key index, and each node visited by an accumulator. The XPath and XQuery evaluator also ticks: one step per function call, per path
step, per iteration of `for`, per iteration of a quantified expression, per item of the left operand of `!`, per item a predicate is tested on, per call of an inline function (which also passes the recursion counter, so inline-function
recursion meets `MaxRecursionDepth`), per XQuery `for` iteration, window candidate and FLWOR tuple, and a general comparison charges one row of pairs per outer item. Every node written to a counted temporary tree is a step.
The step counter is exact; the clock and the token are polled every 16 steps and at every XPath function call and bulk charge, so cancellation and timeout take effect at that granularity and only between steps. Infinite
recursion of functions and templates is covered because every call is a step.

A single step that itself runs long (one regex, one `translate` of a very large string, a host callback) is not interrupted: a run ends after the step that is running when the time is up, not at the deadline.
A tick is about one nanosecond, against one to two microseconds of engine work per template or function call; a run without a budget executes one null check per site and allocates nothing.

One budget is shared by nested runs: `xsl:evaluate` runs inside the run, and `fn:transform` hands its budget to the nested run, so both consume the same fuel, deadline and token; each `fn:transform` call is also one step.
`MaxRecursionDepth` counts nested calls inside the outermost one, so `MaxRecursionDepth = 100` allows 100 nested calls inside the entry template or function.

## Compile-time cancellation, the compile budget and the stack

Every compile entry point has a `CancellationToken` variant: `XsltCompiler.Compile(..., token)`, `XQueryCompiler.Compile(string|TextReader, token)`, `XQueryCompiler.CompileLibrary(..., token)` and
`XPathExpression.Compile(xpath, sc, token)`. A cancelled token ends the compilation with `SecurityPolicyException` `XSEC0004` (not catchable by `xsl:try`). A compilation has a budget of its own (`XsltCompilerOptions.CompileBudget`,
internal): its token plus the `WallClockTimeout` of the policy, the deadline starting when `Compile` is called. It is polled by:

- the copy of a stylesheet module, included or imported module and imported schema document from its stream (in 80 KB pieces; a stream that never ends stops at the cancel instead of filling memory), and every XML parse that
  has a budget (stylesheet modules, schema documents, `doc()`, `document()`, the initial source, `fn:parse-xml*`, `Transform(Stream, Uri, token)`) through a polling reader that checks every 256 reads and a polling stream that
  checks every read (so one enormous text node is stopped too);
- the XPath and XQuery parsers (every 256 tokens, and in the character loops of XQuery direct constructors), including the XPath of `use-when`, shadow attributes, static variables, `as` attributes, `xsl:evaluate` and the nested
  stylesheet of `fn:transform` (which takes the token of the calling run); a static expression gets the step and time limits of the compilation's policy;
- the XSLT declaration loop, the chain of `import module` declarations (a chain deeper than 500 modules is `XSEC0002`) and the stylesheet module loader (`MaxModuleCount`);
- the standalone `XsdSchemaCompiler`, which has a public `Cancellation` property (`CancellationToken`): `Load` of a URI, stream or reader, the fetching of imported, included and redefined documents and `Compile` poll it, and a
  cancel is a `SecurityPolicyException` with `XSEC0004`. `xsl:import-schema` hands the compile token to it.

A load without a budget (no limit, no token) gets the plain reader: nothing is allocated and no flag is read. Pooled copy buffers are returned cleared.

**Regular expressions under a token or a deadline.** .NET interrupts a match only through its match timeout. With a policy that sets `RegexMatchTimeout` (`Restricted`: 2 s) that timeout stays the bound (a cancel is then seen after
the match). With a policy that sets none and a budget that a token or a `WallClockTimeout` can stop, a match runs in slices: the regex is built with a timeout of 250 ms, a `RegexMatchTimeoutException` is caught by the function, the
budget is checked, the slice doubles and the (pure) function runs again; a cancelled or expired budget ends in `XSEC0004` or `XSEC0003` instead of `XSEC0006`. A match slower than one slice gives its normal answer, taking two to
three times as long as without a token. No budget, or a budget without token and deadline, is not sliced.

**The regex construction cost rule.** The .NET `Regex` constructor cannot be interrupted and its cost is not its pattern length, so the translator bounds the estimated cost of construction (engine limit `XSEC0002`, also
without a policy). The cost is a sum in units of one translated character (about 60 ns): 1 per translated character; 8 per astral block a character class expands; 30 per capturing group; 50 plus index / 100 per
alternation branch; 12 per case-insensitive letter; nodes x literal characters / 256 per concatenation (an escaped character, a one-character class, an astral character or a non-capturing group is a node, a run of plain
characters is one); an exactly counted single-character literal (`a{1}` to `a{64}`) is a literal node of that many characters; the loops that can match nothing (`*`, `?`, `{0,n}`) of one concatenation cost loops squared / 32 and
every quantifier costs 4; an anchor costs 3 (a multiline anchor 60); a character-class atom costs 100; a case-insensitive class with a range costs 40 plus its width / 16 (a negated one 200 more). The limit is 20 000 000 for the
pattern (about 1.2 s) and 4 194 304 for one character class with its subtractions together (the class is read before it is emitted, which bounds its memory). Counted quantifiers above 64, counted groups and classes
and group nesting are not expanded by the constructor. Literal text is translated as itself, so ordinary text is linear. Group and class-subtraction nesting is limited to 500 and probes the stack. The translated-regex
cache is bounded by 512 entries and by 2^23 characters (about 250 MB at roughly 30 bytes per counted character); the workloads of the conformance suites stay far below both bounds. The weights are calibrated on one runtime and
machine (a slower machine or another .NET changes the constants, not the shape), the estimate is a model of the constructor, not a measurement, and the slowest accepted pattern still takes about 1 to 2 s of uninterruptible work.
Tests: `RegexCostRuleTests` (what must build, what must be refused), `RegexCostRuleSoundnessTests` (families the rule must catch; near-limit timings behind `XSLT_SLOW_TESTS=1`), `RegexCacheBoundTests`,
`RegexSlicingTests`, `RegexCancellationTests`.

**Long operator chains and the stack.** A single left-associative chain that the parser lets through (`1+1+1+...`, `a or b or ...`, `'a' || 'a' || ...`, `a | a | ...`, `x ! y ! ...`, `f()()()...`; the parser's chain budget
is 4 000 applied links, per top-level expression) builds a left-deep tree, and every recursive pass over it costs stack. The static check of an expression walks a long chain iteratively (innermost first, so reported errors do not
change), and every recursive pass over an expression tree (static check, the opt-in streamability analysis, the pattern analysers, `StreamSelect`) probes the stack with `RuntimeHelpers.TryEnsureSufficientExecutionStack()` and ends in
the static error `XSEC0002`, never in a stack overflow. The evaluator, the walkers of nested arrays and maps (`deep-equal`, `array:flatten`, atomization, `serialize`, `parse-json`), the JSON parser and the regex translator probe
the same way. The probe is a stack-pointer comparison and sits in compile-time passes and per nesting level, never in a per-item loop. Left-deep chains of about 600 links evaluate on a 1 MB caller stack; a longer chain ends in a
clean `XSEC0002`, and a host that needs longer chains on its own threads runs the call on a thread with a bigger stack (an XSLT run executes on a worker thread with a 256 MB stack and takes all 4 000 links). Include and import
chains are probed per module; an include chain deeper than the stack allows is `XSEC0002`. A new recursive pass over `Expr` must call one of the guards (`CompileGuard.Check()`, `StackGuard.CheckExpression()`); the AST node
types are records, so a `ToString()`, `Equals` or `GetHashCode` on a deep tree would recurse (nothing in the library calls them on a whole tree).

## Dynamic evaluation and nested runs

**Switches.** `SecurityFeatures.FnTransform` off: `fn:transform` raises `XSEC0005` before it looks at its options (also in XPath-only and XQuery use, where the policy on the `DynamicContext` decides; not catchable).
`SecurityFeatures.DynamicEvaluation` off, or `XsltCompilerOptions.AllowDynamicEvaluation = false` (the option itself defaults to `true`): `xsl:evaluate` raises `XTDE3175` (the specification names it, so it stays catchable) and
`system-property('xsl:supports-dynamic-evaluation')` is `no`; this is checked against the policy of the run as well as the compiler's, so a per-run policy can switch it off. `SecurityFeatures.LoadXQueryModule` (a separate flag,
so a host can allow one of the three) off: `fn:load-xquery-module` raises `XSEC0005` before its arguments are looked at. `Restricted` has all three off; `Permissive` and `Legacy` have them on.

**`fn:load-xquery-module`** compiles and runs query text found at run time. Without an installed engine (`XQueryEngine.Install()`, opt-in; `Xslt.Transform` has no reference to `Xslt.XQuery`) it raises FOQM0006. The module is
found by a host `IModuleResolver` (trusted) or, without one, by its `location-hints` read through the policy (`FileModuleResolver`, `XSEC0001` on denial); with no resolver and no policy no module is found (FOQM0002). The
policy in force is that of the calling context narrowed by the policy of the XSLT run, so a loaded module can only narrow it; the module runs in a copy of the caller's context and shares its budget (each load is also one step).
Nesting of loads is bounded (64, `XQDY9001`).

**`xsl:evaluate`** runs inside the calling run (same policy, budget and limits). It sees only the stylesheet functions whose visibility is `public` or `final`; a direct call of a private function is `XTDE3160`. Each instruction caches
the expressions it compiled, keyed by text, base URI, namespace context and parameter names; the cache belongs to the compiled stylesheet, holds at most 512 entries and is emptied when full; expressions are compiled outside its
lock. A host's extension functions are visible to `xsl:evaluate` only if registered with `VisibleInDynamicEvaluation()`.

**`fn:transform`** compiles and runs a new stylesheet, which inherits from the caller:

| Inherited | How |
|---|---|
| Roots | the readable and writable directories of the caller; a nested run adds none |
| Policy | the caller's policy narrowed by the nested executable's (`NarrowedBy`): a nested run can only narrow, never widen |
| Budget | the same `ExecutionBudget` (fuel, deadline, token), not reset |
| Expression depth | the smaller of the caller's `MaxExpressionDepth` and the policy limit |
| Nesting | `MaxNestedTransforms` (each nested run is a worker with a large stack, so a stylesheet that transforms itself needs this bound or a step budget) |
| Output limit | its own `MaxOutputCharacters` counter; what a nested result contributes to its parent is counted again there when copied |
| `AllowDynamicEvaluation`, `PackageResolver`, document and collection resolvers | as the caller's |

Not inherited: host extension functions and `Services`. The nested stylesheet is compiled without a function set.

**The nested-run rule: a URI that the stylesheet or query supplies never creates or widens a root.** Under `BaseRelative` the readable roots of a top-level run are the directory of the stylesheet the host compiled, the directory
of the initial context document the host supplied and `AllowedDirectories`; the writable root is the directory of the host's `BaseOutputUri` plus `AllowedOutputDirectories`. Everything that runs inside that run has exactly those
roots, under the caller's policy or a narrowing of it (`AccessScope(caller, policy)`; no constructor of a nested scope takes a URI):

| Carrier of a URI | What the URI does | What it does not do |
|---|---|---|
| `fn:transform`: `stylesheet-base-uri`, the base URI of `stylesheet-node`, `stylesheet-location`, `package-location` | base URI of the nested stylesheet: resolves its relative references (`xsl:include`, `doc('x.xml')`, `static-base-uri()`); a location is opened only if the caller may read it | make the directory readable for the nested run, its `xsl:include` and `xsl:import`, its external entities, its `xsl:import-schema` or its static expressions |
| `fn:transform`: the base URI of `source-node`, `initial-match-selection`, `global-context-item` | base URI of those nodes | become a root (the initial context document is a root only for the run the host starts) |
| `fn:transform`: `base-output-uri` | names the principal result in the result map and resolves `xsl:result-document href` | make a directory writable: a nested run writes no file, its secondary results come back in the map |
| `xml:base` in a stylesheet, `base-uri` of `xsl:evaluate` | static base URI of the expressions below it | move the roots of the run, of a `fn:transform` called there or of a module loaded there |
| XQuery `declare base-uri`, location hints of `import module` and of `fn:load-xquery-module` | resolve relative references and hints | move the roots of the query: they are the directory of the base URI the host gave the compiler (`XQueryCompiler.StaticBaseUri`) and `AllowedDirectories`; a module loaded inside an XSLT run has the roots of that run |
| Static expressions (`use-when`, static variables, shadow attributes) | evaluated under the policy of the compiler | read outside the directory of the module (an `xml:base` does not count) and `AllowedDirectories`; in the stylesheet of a nested run, outside the roots of the caller |

A read that is refused directly is refused through every one of these (`XSEC0001`; a `stylesheet-location` that may not be read is "cannot be loaded", `FOXT0002`); under `Permissive` all of them read, as the direct read does.
Consequences for hosts: a nested stylesheet given as text reads below the caller's roots even without a base URI, and a nested stylesheet loaded from one of the `AllowedDirectories` reads below the caller's roots, not below its own
directory, unless that directory is itself a root; a host that wants nested stylesheets to read somewhere names the directory in `AllowedDirectories`. In XQuery the readable root is the directory of the base URI the host gave the
compiler (for `CompileLibrary` also the `location`), taken before the prolog is applied; without a host base URI there is no base-relative root. A `FileModuleResolver` that a host constructs reads below the directory of the base URI
it was constructed with (`FileModuleResolver(policy, baseUri)`) and the directories of the policy; it does not follow the static base URI of the importing module. Static expressions use the same mechanism, so
`doc('../other/x.xml')` in a `use-when` or a static variable is `XSEC0001` unless the directory is added to `AllowedDirectories`. The rule is row 30 of the capability matrix.

**Policy-less fallback of `fn:transform`.** A static `fn:transform` runs under the policy of the compilation and follows its feature switch. For an XPath or XQuery context with no policy the hook falls back to `Restricted`
(`XSEC0005`) unless the host registers another fallback with `XsltFnTransform.Register(SecurityPolicy)`.

## Redaction and messages

**`RedactPaths`.** With `Redaction.RedactPaths` the engine removes absolute host paths from the texts it hands out: errors raised by a run (`XsltDynamicException`; the code and any `ErrorName` are kept), static errors from
`XsltCompiler.Compile`, the texts of policy-governed `fn:doc`, `unparsed-text*` and `json-doc` errors in XPath-only use (redacted where the error is created, so `$err:description` of a caught error carries no host path), and the text of
`xsl:message` (including extension function messages) and warnings that go to `MessageHandler`. Replaced are `file:` URIs, Windows drive paths and UNC paths (by `[redacted]/<last segment>`, trailing sentence punctuation stays) and the
directories the run was bound to (base, allowed and output directories) wherever they occur, first as `file:` URIs (escaped or unescaped), as native paths and with forward slashes, case-insensitively, so a directory name with spaces is
hidden completely (static errors use the directory of the stylesheet as such a root). A bare Unix path is replaced only where the text says it is a path: after a marker word (`file`, `path`, `directory`, `open`, `read`, `find`,
`retrieve`, `load`, `access`, `denied`, ...) with at most a few filler words and quotes, and the path an exception names (`FileNotFoundException.FileName` and similar) wherever it occurs. An expression, a QName or a division is left alone.
The matching is text based and best effort.

Redaction covers texts that leave the engine as errors and messages, not values: `static-base-uri()`, `document-uri()`, `base-uri()` and `resolve-uri()` return the real URIs (a stylesheet needs them to address resources, and a redacted
value would break `doc(resolve-uri(...))`), so under `Restricted` a stylesheet can write the host path of its own directory into the result. A host that minds compiles with a virtual base URI and supplies the documents through resolvers.
`MessageNodeHandler` receives the message content node unchanged.

**Message caps.** `Limits.MaxMessages` and `Limits.MaxMessageCharacters` bound what a run may send to the message sink, including `ExtensionContext.Message`; exceeding either is `XSEC0002` and ends the run.

**Result documents.** Every `xsl:result-document` result (also the streamed variant) is wrapped with the `MaxOutputCharacters` limit and shares the per-run counter with the principal result; no wrapper and no counter without the limit.

## XPath-only and XQuery use

Outside XSLT the same policy applies through `DynamicContext.Security` (XQuery: `XQueryCompiler.Security`, overridable per run with `XQueryContext.Security`).

**With no policy** the default is not `Restricted`: the access rules are those of `Legacy`, the limits and the budget stay opt-in, and the dynamic-code functions are off.

| | Default without a policy |
|---|---|
| `fn:doc`, `fn:json-doc`, `fn:unparsed-text*` | read below the directory of the static base URI only, no network, `XSEC0001` otherwise. A host `DocumentResolver` or `UnparsedTextResolver` stays trusted and is asked first |
| `fn:doc-available`, `fn:unparsed-text-available` of a denied URI | `false` (see "The `*-available` functions") |
| Document cache | one per evaluation (`doc('a') is doc('a')` holds inside one evaluation, nothing is shared between evaluations or hosts) |
| `fn:transform` | `Restricted`: `XSEC0005`, unless the host registers another fallback with `XsltFnTransform.Register(SecurityPolicy)` |
| `fn:load-xquery-module` | needs an `IModuleResolver` or a policy; without either no module is found |
| Budget (`MaxSteps`, `WallClockTimeout`, `MaxRecursionDepth`) and cancellation | opt-in: a policy on the context (`DynamicContext.Security`) or compiler (`XQueryCompiler.Security`) with one of the three limits gets a fresh budget per evaluation (`XSEC0003`); a `CancellationToken` passed to `XPathExpression.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(DynamicContext, CancellationToken)` or `XQueryExecutable.Evaluate(XQueryContext, CancellationToken)` cancels (`XSEC0004`) |
| Limits (`MaxSequenceLength`, `MaxStringLength`, regular-expression time, ...) | opt-in through the policy |

```csharp
// trusted XPath: read any local file
var ctx = new DynamicContext(item) { Security = SecurityPolicy.Permissive };
// fn:transform for hosts that evaluate XPath/XQuery without a policy (conformance runners, applications that use only the XPath package)
XsltFnTransform.Register(SecurityPolicy.Permissive);
// bound an untrusted evaluation
var restricted = new DynamicContext(item) { Security = SecurityPolicy.Restricted };
var result = expression.Evaluate(restricted, cancellationToken);   // XSEC0003 after 100 000 000 steps or 5 minutes, XSEC0004 on cancellation
```

`XsltFnTransform.Register()` with no argument installs the hook, and an evaluation without a policy then gets `XSEC0005`; an evaluation with its own policy keeps it.

**Where the state is attached.** `XPathExpression.Evaluate`, `XPathEvaluator.Evaluate(string, ...)` and `XQueryExecutable.Evaluate` work on a copy of the caller's context; the caller's context is not changed. XQuery always attaches the
state (a query can call `doc` in any module or function body); XPath only when the compiled expression names `fn:doc`, `fn:doc-available`, `fn:unparsed-text*`, `fn:json-doc`, `fn:function-lookup`, `fn:transform` or
`fn:load-xquery-module` (a static scan at compile time), so an ordinary expression allocates nothing for this. The state is flagged "default": `DynamicContext.Security` stays `null` (it is not a host policy). A function item that is
called later, outside the evaluation that made it, falls back to a state attached lazily to the copy that calls it (policy enforced, cache per copy).

**With a policy on the context:**

| Function | Behaviour |
|---|---|
| `fn:doc`, `fn:doc-available` | A host `DocumentResolver` is asked first (trusted). Otherwise the built-in loader reads through `AccessScope` (the loader XSLT uses): local files where the policy allows (`BaseRelative`: below the directory of the static base URI plus `AllowedDirectories`), network per the allow-list, DTD per `Dtd`. Denied: `XSEC0001`, not catchable (`doc-available` false); missing or not well-formed: `FODC0002` (`doc-available` false). |
| `fn:unparsed-text`, `-lines`, `-available` | A host `UnparsedTextResolver` first; otherwise the built-in reader through `AccessScope` (UTF-8, BOM detection, `encoding` argument). Denied: `XSEC0001` (`unparsed-text-available` false); unreadable: `FOUT1170`; encoding or non-XML characters: `FOUT1190`. |
| `fn:json-doc` | The same reader as `unparsed-text`. Denied: `XSEC0001`. |
| `fn:collection`, `fn:uri-collection` | No built-in loader, only the host `CollectionResolver` (trusted), else `FODC0002`. |

The documents and texts a policy-governed evaluation reads are cached in the security state of the context, which the context and its copies share (so `doc('a') is doc('a')` is true within an evaluation). A new state and an
empty cache start when the host assigns `DynamicContext.Security` again, for every `XQueryExecutable.Evaluate` that applies the compiler policy, and for every new context; nothing is shared between runs or tenants.

**The `*-available` functions.** `doc-available`, `unparsed-text-available` and `stream-available` answer `false` for a refused access (`XSEC0001`), for a missing or unreadable resource and for one that is not well-formed or cannot be decoded,
and every other `XSEC` error (limit `XSEC0002`, budget `XSEC0003`, cancellation `XSEC0004`) aborts inside them and is not caught by `xsl:try` or XQuery `try`. This holds in every host (XSLT, XPath-only with or without a policy, XQuery),
so a denied URI gives no answer a missing one does not, and `if (doc-available($u)) then doc($u) else ...` works under the default policy.

**Module imports.** `import module ... at` is a file and URI boundary decided at compile time. A host `XQueryCompiler.ModuleResolver` is trusted. Otherwise the default `FileModuleResolver` reads the location hints (relative ones
against the base URI of the importing module) through `AccessScope` with `XQueryCompiler.Security`, so the same file and network rules apply and a denial is the static error `XSEC0001`; with no policy and no resolver the default loader is
off and every import is `XQST0059`. A hint that cannot be read is skipped; an import left without a module is `XQST0059`.

## Host extension functions

Extension functions registered by the host (`XsltCompilerOptions.ExtensionFunctions`; user guide: [extension-functions.md](extension-functions.md), design: [extension-functions-design.md](extension-functions-design.md)) run as trusted
host code: the file and network policy does not constrain what a function does on its own, and a stylesheet author can call anything registered, so an untrusted stylesheet should only run with a set the host is willing to expose.
The engine gives the host these controls:

- **Dynamic code.** `xsl:evaluate` sees only functions registered with `VisibleInDynamicEvaluation()` (default false); a direct call of anything else is `XTDE3160`, and `function-lookup` and `function-available` inside dynamic code do not
  find it. `fn:transform` nested runs get no host functions at all.
- **Compile-time calls.** A call in `use-when` or a static variable is allowed only for functions that are `Deterministic()` and do not declare an `ExtensionContext` (or are marked `AvailableInUseWhen(true)`); any other registered
  function is available but a call is `XEXT0003`.
- **Reads through the policy.** `ExtensionContext.ResolveReadAccess` and `OpenRead` apply the transformation's file, network and redirect rules, but only for functions registered `Trusted()`. An untrusted function is denied with
  `XEXT0003` (catchable); a policy denial is `XSEC0001` (not catchable).
- **Cancellation and time.** The run token and budget are checked before every extension call and reach the function as `ExtensionContext.CancellationToken`. `CallTimeout(TimeSpan)` adds a per-call cooperative limit; expiry is
  `XSEC0003`. Synchronous host code that ignores the token cannot be interrupted.
- **Services.** `XsltTransformation.ServiceProvider` supplies the host objects a function may use (kept once per run); the engine never creates instances or uses reflection to find them.
- **Error classes.** `XSEC*` errors raised inside host code abort the run; `XEXT0001` (host exception) stays catchable. `ExtensionContext.Message` writes to the `xsl:message` sink.
- **What a host exception reveals.** The default `XEXT0001` text names the function and the exception type only: no exception message, no stack trace, also not in `$err:description`. `ExtensionExceptionDetail.TypeAndMessage` and
  `Full` (stack trace, a debugging aid) are the host's explicit choice.
- **No policy switch.** The switch is the set itself: `ExtensionFunctions == null` (default) or an empty set exposes nothing. `SecurityFeatures.ExtensionFunctions` (value 64) is carried by the policy builder but the engine does
  not read it; do not rely on it.

The engine itself has no `Process`, `Assembly.Load`, `Activator`, `Reflection.Emit` or script support (a grep gate in the review, not a runtime setting).

## Error codes

| Code | When |
|---|---|
| `XSEC0001` | The policy denied an access (file outside the allowed roots, network not enabled, unsupported scheme, result-document path outside the allowed roots, a special file). Static error for `xsl:include`, `xsl:import` and module imports, dynamic otherwise; never recovered by `document()` (unlike `FODC0002`). |
| `XSEC0002` | A limit was exceeded: depth, nodes, string, sequence, output, messages, nested transforms, modules, regex construction cost, stack depth. |
| `XSEC0003` | The step budget or the wall-clock time was exhausted (also an extension function's `CallTimeout`). |
| `XSEC0004` | Cancelled by a `CancellationToken`. |
| `XSEC0005` | A feature that the policy switched off was used (`fn:transform`, `fn:load-xquery-module`). |
| `XSEC0006` | The regular-expression match budget was exceeded. |

Every `XSEC*` error aborts the run: `xsl:try` and `xsl:catch` and XQuery `try/catch` do not catch it; host extension errors (`XEXT0001`) stay catchable. See `SecurityErrorCodes` and `SecurityPolicyException`.
Related codes: `XTDE3175` (`xsl:evaluate` disabled; catchable because the specification names it), `XTSE0010` (a stylesheet module is not well-formed, including a prohibited DOCTYPE or an exceeded entity limit),
`FODC0002` (`doc()`, `document()` or a source resource not found, not well-formed, or DTD prohibited or entity limit exceeded; `FODC0006` for `parse-xml`), `XEXT0001` to `XEXT0003` and `XEXT0016`
(host extension function errors at run time; `XEXT0010` to `XEXT0015` are registration errors thrown as `ExtensionRegistrationException`; causes: [extension-functions.md](extension-functions.md#the-xext-error-codes)).

## Capability matrix

Every capability that reaches outside the transformation, with its behaviour under the default preset and under the trusted presets. `CapabilityMatrixTests` has one test per row (named `RowNN`) and a test that reads this
table and fails when a row has no test. A change to a default changes a row and its test.

| # | Capability and entry points | Under `Restricted` (default for XSLT) | Under `Permissive` and `Legacy` |
|---|---|---|---|
| 1 | `document()`, XSLT `doc()`, `doc-available` | files below the base directories only, network off; denial is `XSEC0001` (`doc-available` is `false`) | `Permissive`: any local file; `Legacy`: below the base directories |
| 2 | `fn:doc` in XPath-only and XQuery use | without a policy: below the static base URI directory, per-evaluation cache; with a policy: the policy | the policy; any file under `Permissive` |
| 3 | `unparsed-text*` | same rules as row 1; size bounded by `MaxDocumentBytes` when set | same as row 1 |
| 4 | `json-doc` | the reader of `unparsed-text`; same rules | same as row 1 |
| 5 | `fn:collection`, `uri-collection` | no built-in loader: host `CollectionResolver` or `FODC0002` | same |
| 6 | `xsl:include`, `xsl:import`, `xsl:use-package`, `xsl:import-schema` | include and import through the policy (`XSEC0001`, `MaxModuleCount`); packages only through the host `PackageResolver`; schema documents through the policy | include and import through the policy; `Permissive` any file |
| 7 | `xsl:result-document` | denied to files without a handler or an output root; no overwrite | `Legacy`: below `BaseOutputUri` or the working directory, overwriting; `Permissive`: any path |
| 8 | `fn:transform` | off (`XSEC0005`) | on; the nested run inherits the narrowed policy, the budget and the roots |
| 9 | `xsl:evaluate` | off (`XTDE3175`, `system-property` says `no`) | on; only public functions and functions registered `VisibleInDynamicEvaluation()` |
| 10 | `parse-xml`, `parse-xml-fragment` | DTD mode, entity cap, `MaxNodes`, `MaxDocumentBytes` and `MaxStringLength` of the policy | DTD mode and entity cap of the policy |
| 11 | Source and secondary document loading (`XdmTreeBuilder`) | DTD per policy (internal subset); external entities and subsets never loaded | `Permissive`: external DTD subset through the access rules |
| 12 | Streamed sources | through `AccessScope`; DTD prohibited | same |
| 13 | `stream-available`, `unparsed-text-available` | policy-checked; `false` for a denied URI, a limit or cancellation aborts | same |
| 14 | `unparsed-entity-uri`, `unparsed-entity-public-id` | the document is re-read through the access scope of the run; the cache is per run, then per document | same |
| 15 | HTTP(S) client | off; with the network on: host allow-list, ports, private-address block on the connected address, manual redirects, size and time caps, no proxy | same; `Permissive` does not turn the network on |
| 16 | `environment-variable`, `available-environment-variables` | empty unless the host supplies an `IEnvironmentProvider` | same |
| 17 | `system-property` | fixed strings | same |
| 18 | `current-dateTime`, `random-number-generator` | stable within a run; the generator is deterministic for a given seed | same |
| 19 | Regular expressions | `XSEC0006` after 2 s per match; construction cost and nesting bounded (`XSEC0002`) | cost and nesting bounded; no match timeout, so a catastrophic pattern runs as long as the backtracking (sliced under a token or deadline) |
| 20 | Sequence, range and string allocation | `MaxSequenceLength`, `MaxStringLength`, 1 000 000-digit integer products (`XSEC0002`) | unbounded |
| 21 | Recursion and nesting depth | `MaxRecursionDepth` 2 000, expression depth 500, stack probes (`XSEC0002`) | stack probes only |
| 22 | Deep and large trees | `MaxNodes`, depth limits, counted temporary trees | stack probes only |
| 23 | Loops, `xsl:iterate`, accumulators, sort, keys, `xsl:number` | step budget and wall clock (`XSEC0003`) | none unless a limit or token is set |
| 24 | Output size | `MaxOutputCharacters`, per run, also for result documents and indentation | unbounded |
| 25 | `xsl:message`, `fn:trace` | `MaxMessages`, `MaxMessageCharacters` | unbounded |
| 26 | Error and message texts | host paths redacted | full paths |
| 27 | Host extension functions | none unless the host registers a set; see "Host extension functions" | same |
| 28 | Standalone schema loading | `AccessScope` with `SchemaSecurityOptions`: below the referring document, no network, DOCTYPE prohibited | `SchemaSecurityOptions.Permissive` |
| 29 | `xsl:source-document`, `xsl:merge-source`, `ParameterDocuments` | through the policy-checked document resolver (row 1) | same |
| 30 | Caller-supplied base URIs: `fn:transform` options, `xml:base`, `xsl:evaluate` `base-uri`, XQuery `declare base-uri` and location hints, static expressions | resolve references and never create or widen a root; a nested run has the roots of its caller | `Permissive`: all read, as the direct read does |

## Tests and tools

| What | Where |
|---|---|
| Policy, limits, budget, redaction, nested runs | `tests/Xslt.Transform.Tests/Security/` (`SecurityPolicyPresetTests`, `PathAndNetworkPolicyTests`, `NestedRunPolicyTests`, `DefaultPolicyTests`, ...) |
| Hostile-input suite, XSLT side | `tests/Xslt.Transform.Tests/Security/Hostile/` (`NestingBombTests`, `EntityExpansionTests`, `ResourceLimitTests`, `NetworkHostileTests`, `FileSystemHostileTests`, `PlatformHostilePathTests`, `AvailableFunctionsAndDeviceNameTests`, `NestedRunHostileTests`, `CallerSuppliedBaseUriTests`, `RedactionTests`, `EdgeCaseCatalogueTests`, `RepeatedRunStressTests`, `CapabilityMatrixTests`, ...) |
| Hostile-input suite, XPath-only and XQuery side | `tests/Xslt.XPath.Tests/HostileXPathXQueryTests.cs`, `tests/Xslt.XQuery.Tests/` (`XQueryCallerSuppliedBaseUriTests`, `BaseUriAndEntityCapTests`, ...) |
| Standalone schema loaders | `tests/Xslt.Schema.Tests/` (`SchemaStandaloneAccessTests`, `SchemaSecurityFromPolicyTests`, `LoaderCancellationTests`) |
| Depth bombs and the process-killing cases | `tools/SecurityFuzz` (`probe`), run by `NestingBombTests` in a child process |
| Fuzz harness | `tools/SecurityFuzz` (`fuzz`) |
| Budget overhead and the policy gate | `tools/Benchmarks` (`budget`, `quick --gate`), see [benchmarking.md](benchmarking.md) |

The suite assumes the `Restricted` preset where it tests a limit and states in each test which preset it uses. Every test asserts the `XSEC` code, and where the code must not be recoverable it runs the same body inside `xsl:try` or
XQuery `try/catch` and asserts that the code still comes out. Positive tests check that authorised access still works.

```text
dotnet test Xslt.slnx -c Release                                                          # hostile suite included (about 25 s in total)
dotnet test tests/Xslt.Transform.Tests -c Release --filter "FullyQualifiedName~Security.Hostile"
XSLT_SLOW_TESTS=1 dotnet test tests/Xslt.Transform.Tests -c Release --filter "FullyQualifiedName~Security.Hostile"   # adds the [SlowFact] tests
```

`[SlowFact]` (in `HostileSupport.cs`) is a `[Fact]` that is skipped unless `XSLT_SLOW_TESTS=1`: the full probe set of `NestingBombTests.AllProbes_Full`, the three "infinite recursion under plain `Restricted`" tests, the
self-recursion of `xsl:evaluate` without a budget, near-limit regex timings, a long-run memory-trend test and `FuzzHarness_Seed1_IsClean` (4 000 fuzz cases in a child process). A test that documents a known vulnerability is
`[Fact(Skip = "...")]`: the skip text names the issue, and removing the `Skip` shows the failure.

**Subprocess tests.** A stack overflow ends the process, so every depth bomb runs in `dotnet SecurityFuzz.dll probe --policy restricted|legacy --quick --stack-kb N`. `ProbeRun` in `HostileSupport.cs` starts it, reads the flushed
`BEGIN name` / `END name PASS|FAIL result=CODE` lines and, when the child dies or hangs, records CRASH or HANG for the last `BEGIN` and restarts the child without that probe. The probes run on the main thread with `Restricted`
and `Legacy`, and on a 1 MB thread with `Restricted` (the typical stack of a host's worker thread). By hand: `dotnet run -c Release --project tools/SecurityFuzz -- probe --policy restricted [--only name] [--include-known] [--quick]`;
`list` prints the probes.

**What the suite covers.**

| Area | Cases |
|---|---|
| Nesting | about 60 probes plus about 270 long-chain probes (20 families of left-deep chains at 1 000 and 3 900 links through XPath, XQuery, prolog initialisers, stylesheet `select`/AVT/global variables/patterns/`use-when` and the streamability analysis): parser, XQuery constructors and FLWOR, stylesheet and source XML nesting, `parse-xml`, `parse-json`, regex groups/classes/alternations, deep arrays and maps, variable chains, recursion |
| Entities | billion laughs and quadratic blowup through `doc()`, `parse-xml` and the stylesheet text; DTD attribute-default amplification; external entity and external DTD (file and http, never contacted); `Dtd = Prohibit`; configurable cap |
| Resources | catastrophic regex, huge strings and sequences, infinite recursion, iterate, nested loops, huge sort, wall clock, `CancellationToken`, message flood, output flood (principal and result documents, indentation, character maps), memory that grows below every limit, quadratic general comparison, huge integers, date-format widths |
| Network | local `HttpListener`: default off (server never contacted), host and port allow-list, loopback and private/metadata block in every spelling (`127.1`, decimal, hex, octal, IPv6 and mapped forms), redirects to metadata/file/ftp/data/credentials/other host, redirect loops, endless, trickled and hanging bodies |
| File system | traversal spellings (`%2e`, `%2f`, `%5c`, double encoding, 8.3 names, `::$DATA`, `:stream`, case, trailing dot), UNC and device paths, directory junctions (chained, to the parent, loops, retargeted), file symlinks (skipped where not permitted), result-document writes (Deny, output root, no overwrite, junction, ADS, `NUL`), the same denial through every reader |
| Nested runs | `fn:transform` that transforms itself (nesting limit, shared budget, wall clock, fan-out), inherited file and network policy, depth bombs in nested text, `xsl:evaluate` of bombs and reads and calling itself through a public function, one test per base-URI carrier |
| XQuery and XPath-only | module imports (traversal, http, cycles, long chains, many hints, host resolver, no policy), `doc`, `unparsed-text`, `json-doc` denial and non-catchability, no shared cache between policies, limits and regex timeout without XSLT |
| Redaction | error and message texts under `Restricted` carry no host path (access denied, missing file, static errors, `xsl:message`, caught errors) |
| Matrix | `CapabilityMatrixTests`: one test per row of the capability matrix, asserting `Restricted` and `Permissive` and, where the row says so, `Legacy` |
| Platform | `PlatformHostilePathTests`, edge-case catalogue (include chains and diamonds, sort sizes, `xsl:number`), repeated-run stress (one executable on 8 threads, 3 200 runs, the heap must stay flat) |

**Fuzz harness** (`tools/SecurityFuzz fuzz`):

```text
dotnet run -c Release --project tools/SecurityFuzz -- fuzz --seed 1 --seconds 60            # time box
dotnet run -c Release --project tools/SecurityFuzz -- fuzz --seed 3 --iterations 17000      # same seed and count: same cases
```

Run it under a hard timeout; the harness has its own per-case timeout (`--case-timeout`, default 15 s) but cannot catch a stack overflow or a native hang. Seeds are the string literals of `tests/**/*.cs` that compile as XPath,
XQuery, a stylesheet or XML, plus built-in hostile seeds and any files in `--corpus <dir>`. Mutations (all from the seeded `Random`): delete, insert and replace spans, a token dictionary (limits, URIs, XXE, oversize numbers), span
duplication, deep wrapping in brackets or elements (up to 5 000 levels), number boundary values, swap, truncate, splice of two seeds. Four targets: `xpath`, `xquery`, `xslt` (compile and run with a source document) and `xml`
(parse, identity transform, serialize). Every case runs on a 128 MB-stack worker thread under one of three policies with limits, a no-op `ResultDocumentHandler` and `MessageHandler`, so nothing is written. The oracle: success or an
`XPathErrorException` (any code); a raw `XmlException` from the source reader counts for the `xml` target. Anything else (NullReference, InvalidCast, InvalidOperation, OutOfMemory, ...) or a hang beyond the case timeout is a
finding, deduplicated by target, exception type and top engine frame, and written to `--crash-dir` (default `%TEMP%/securityfuzz-crashes`). A stack overflow kills the process; the running case is in `current-case.txt`. The process
runs with a 3 GB heap limit so that runaway allocation shows up as `OutOfMemoryException`. Exit code 0 is clean, 1 has findings. Limits of the harness: the corpus is the live test source tree, so a seed reproduces its cases
only on the same tree (a finding is also written out as its input, which is what to keep); the `Permissive`-based policy reads local files without restriction (no network, no writes).

**Review practice.** Anything that touches files, URIs, limits, dynamic code or the security policy is reviewed adversarially by someone other than the author (the brief is "break it"); a finding becomes a regression test with the
code of the error it must end in. A new place that opens a file, a stream or a connection goes through `AccessScope`, and a new recursive pass over a tree calls a stack guard.

## Known limitations

- **No hard memory or preemption guarantee.** A single step that runs long (one regular-expression construction of up to about 1 to 2 s at the cost limit, one large integer operation, a host callback) is not interrupted, the string and
  sequence limits do not bound memory, and an `OutOfMemoryException` can leave the engine. Use a process with a heap limit for hostile tenants.
- **Unpolled readers.** The cancellation token and the deadline do not reach `XsdValidator` (`Validate(string)` and `Validate(Stream)` and the loader it builds for `schemaLocation` hints), the streaming token source of a streamed
  source (`IStreamTokenSource`, `XmlReaderTokenSource`) or a library module file read by `FileModuleResolver` (bounded by `MaxDocumentBytes`). A host that needs a bound hands them a stream it can close. A running `use-when`
  expression gets a fresh deadline of the policy, not the rest of the compilation's.
- **Linux.** The regular-file check (FIFOs, devices, sockets) reads `statx` and was not run on real Linux hardware in the test environment; on a big-endian Linux (for example s390x) `FileKind` reads `st_mode` as little-endian and
  refuses every file (over-refusal, not a bypass). Most file-system hostile tests run on Windows; Linux and macOS specifics (`/proc`, `/dev`, case-sensitive roots, links without privileges) are covered by `LinuxFact` tests and
  reading only.
- **Network.** `::a.b.c.d` (the deprecated IPv4-compatible IPv6 form) is not classified as IPv4, so `::127.0.0.1` is not treated as loopback by the private-address block (read from the code, not run; most stacks do not route it, and it
  matters only when the network is on and such a literal is allowed or returned by DNS). DNS rebinding, slow-body and the interplay of redirects with the allow-list rest on the local-listener tests only.
- **Path oracle.** The path check touches the file system (existence and link target of every parent) before the containment test for a path outside the roots and returns distinct reasons, which is a weak timing and message
  oracle for the existence of directories outside the roots.
- **Context document directory.** Under `BaseRelative` the directory of the initial context document is a read root, so a source document in a shared directory exposes its siblings to the stylesheet. There is no option to exclude it.
- **Values returned as data.** `static-base-uri()`, `document-uri()`, `base-uri()` and `resolve-uri()` return real URIs (see "Redaction and messages").
- **Uncounted constructions.** The counting sinks of `MaxNodes` and `MaxStringLength` cover the non-schema-aware tree sinks; schema-aware stylesheets (`AnnotatingTreeSink`), `array:flatten` and `map:merge` are not size-checked
  (read from the code). Other multipliers of output size are not counted: character references for a narrow `encoding` and `normalization-form`.
- **Integers.** Division of huge integers and the parse of a string below 1 000 000 characters are not capped separately (2 million by 1 million digits divides in about 1.6 s).
- **Process-wide state.** `XQueryEngine.Install` and `XsltFnTransform.Register` install process-wide hooks (one trusted module resolver, one fallback policy for every tenant) and race with running transformations if called while
  runs are in progress; call them once at start-up. Two caches are performance-only shared state: `Numberer`'s format cache stops caching at 1 000 entries and the regex cache is emptied at 512 entries, so one tenant can slow
  the others' `xsl:number` or regex compilation but cannot read their data.
- **Thread stacks.** Every XSLT run and every nested `fn:transform` run uses a worker thread with a 256 MB stack; with `MaxNestedTransforms` = 8 one run can reserve 2 GB of address space. Reserve is not commit on Windows; the effect
  in Linux containers with a memory limit was not measured.
- **Standalone schema validation** was hardened for access and pattern facets; schema-library depth bombs, derivation bombs, content-model ambiguity blow-up and identity-constraint cost on hostile instances were not tested.
- **Weights of the regex cost rule** are calibrated on one runtime and machine (see "Compile-time cancellation, the compile budget and the stack").

## Planned

- **Integer digit limit as public API** (`MaxIntegerDigits`), only if a host needs to tune the fixed 1 000 000-digit bound.
- **Fuzzing.** A URI and path normalisation target for the fuzz harness, and minimised crashes kept as regression tests.
- **Polling of the remaining readers** (`XsdValidator`, the streaming token source) if a host reports a need; today they are documented limitations.
- **Default limits for XPath-only and XQuery hosts** are not planned: a budget and the limit reads on every XPath evaluation would be a cost on a default path; they stay opt-in through the policy.
