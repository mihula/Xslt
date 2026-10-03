# Changelog

Preview (`0.x`): the public API is not frozen. Newest first.

## Unreleased

### Security: resource limits that the second review found to be bypassable (SECREV2-1 to SECREV2-6)

Under a policy with limits (the default `Restricted` and any policy you set limits on; `Permissive` and `Legacy` are unchanged), these now end in `XSEC0002`/`XSEC0003` instead of running for minutes or throwing `OutOfMemoryException`:
a quadratic general comparison (`$a < $b` over two long sequences, XPath and XQuery) is charged to the step budget and the wall clock; `xs:integer`/`xs:decimal` from a string longer than 1 000 000 characters is refused;
indented serialization is counted against `MaxOutputCharacters` and `fn:serialize` against `MaxStringLength`; `fn:analyze-string`, `fn:json-to-xml`, `fn:parse-json`, `fn:string-to-codepoints` and XQuery element and document constructors respect `MaxNodes` and `MaxSequenceLength`;
the width modifier of `format-date`, `format-dateTime` and `format-time` respects `MaxStringLength`. Errors of `unparsed-text*` and `json-doc` are redacted when they are created, so `$err:description` of a caught error shows no host path.
A policy that sets `MaxNodes` now also gets an execution budget object (for the per-run node count of XQuery constructors). No public API change. Details: [docs/security.md](docs/security.md), "SECREV2".

### Breaking: XPath-only and XQuery hosts without a policy get default access rules (SEC10b)

`DynamicContext`/`XQueryExecutable` evaluations that carry no `SecurityPolicy` used to read any local file with `fn:doc` and `fn:json-doc` and ran `fn:transform` under `Legacy`.
Now such an evaluation reads local files below the directory of the static base URI only, no network (`XSEC0001` otherwise), keeps one document cache per evaluation, and
`fn:transform` is off (`XSEC0005`) unless the host registers a policy. Limits and the execution budget stay opt-in: a policy with `MaxSteps`, `WallClockTimeout` or
`MaxRecursionDepth` now bounds an XPath-only or XQuery evaluation (a fresh budget per evaluation, `XSEC0003`), and a `CancellationToken` cancels it (`XSEC0004`). Removed: the
process-wide `LegacyDocCache` and the unpoliced branch of `fn:doc`, `fn:json-doc`, `fn:unparsed-text*`; the policy-less `Legacy` fallback of `fn:transform` (RS-03).

Migration: trusted hosts name `SecurityPolicy.Permissive` (or `Legacy`) on `DynamicContext.Security` / `XQueryCompiler.Security`, and call `XsltFnTransform.Register(SecurityPolicy.Permissive)` when XPath or XQuery without a policy must run `fn:transform`.

New API: `XPathExpression.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(DynamicContext, CancellationToken)`, `XQueryExecutable.Evaluate(XQueryContext, CancellationToken)`, `XsltFnTransform.Register(SecurityPolicy)`.
Details: [docs/security.md](docs/security.md), "Default for XPath-only and XQuery hosts (SEC10b)".

### Internal: context copies are smaller (LIM4c)

The resolvers and hooks of `DynamicContext` live in the shared host-services holder; a copy is 144 bytes instead of 208 and `quick` allocation drops by 4.6 percent. No API change.

### Breaking: the XSLT default security policy is now `Restricted` (SEC10a)

`XsltCompilerOptions.Security` used to start as the `Legacy` policy. It now starts as `XsltSecurityOptions.Restricted`, and a `null` security means `Restricted` as well.
A host that sets nothing now gets: file reads below the stylesheet directory only, no network, no `xsl:result-document` files, `xsl:evaluate`, `fn:transform` and
`fn:load-xquery-module` off, resource limits (100 000 000 steps, 5 minute wall clock, 2 000 nested calls, 10 M nodes, 100 M characters, 10 M sequence items) and host paths removed
from error texts.

Migration: trusted stylesheets and documents opt out explicitly.

```csharp
var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Legacy };       // the behaviour before this change
var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive };   // any local file, external DTD subsets
```

New API: `XsltSecurityOptions.Restricted` and `XsltSecurityOptions.Legacy` (builders of the presets, next to the existing `Permissive`). The property defaults of
`new XsltSecurityOptions()` are unchanged (they equal `Legacy`).

XPath-only and XQuery hosts (`DynamicContext.Security`, `XQueryCompiler.Security`) followed with SEC10b (above). Details, the list of what migrating hosts hit first and the opt-outs: [docs/security.md](docs/security.md), "Default policy and migration (SEC10a)".
