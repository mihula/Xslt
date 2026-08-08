# Security model

The processor is safe by default: it never reads or writes outside the directories it was given and never touches the network
unless the host opts in. All knobs live in one public class, `XsltSecurityOptions`
(`XsltCompilerOptions.Security`, copied into the `XsltExecutable`, overridable per run with `XsltTransformation.Security`).

See [security-analysis.md](security-analysis.md) for the threat model review, known gaps and the planned unified policy.

## Threat model

Untrusted stylesheets and/or untrusted source documents. Attacks considered: XXE (external entities / external DTD subset reading
local files or URLs), entity expansion ("billion laughs"), `document()`/`doc()`/`unparsed-text()`/`xsl:include`/`xsl:import`
reading arbitrary files or doing SSRF, and `xsl:result-document` overwriting arbitrary files. Out of scope: CPU/memory exhaustion by
the stylesheet logic itself, symbolic links and junctions inside an allowed directory (paths are compared lexically), and
resolvers supplied by the host.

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
the other limits (except those listed under Resource limits), `Features.FnTransform`, hosts/ports/redirects and redaction are carried for SEC5 to SEC10. `DynamicContext.Security` is null unless a host or the XSLT run sets it.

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
