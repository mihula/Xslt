# Changelog

Preview (`0.x`): the public API is not frozen. Newest first.

## Unreleased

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

Not changed: XPath-only and XQuery hosts (`DynamicContext.Security`, `XQueryCompiler.Security`) keep the legacy defaults until SEC10b, and so does the policy-less
fallback of `fn:transform` for them. Details, the list of what migrating hosts hit first and the opt-outs: [docs/security.md](docs/security.md), "Default policy and migration (SEC10a)".
