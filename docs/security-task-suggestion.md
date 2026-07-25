# Task: Security Hardening & Vulnerability Assessment for XSLT/XPath Engine

## Context

We are developing a .NET-based XPath 2.0/3.1 and XSLT 2.0/3.0 processing engine with high standards conformance.

The next objective is to assess and harden the engine against security vulnerabilities, especially when processing untrusted XML documents, XSLT stylesheets and XPath expressions.

Historical vulnerabilities in Xalan, libxslt and applications integrating Saxon demonstrate risks including arbitrary code execution, SSRF, local file disclosure, security-policy bypass, memory corruption and denial of service.

**Goal: Make the engine secure by default, with explicitly configurable capabilities, enforceable resource limits, and comprehensive security regression testing.**

## 1. Security Architecture Assessment

Inspect the existing implementation before making changes.

Identify and document:

- All entry points accepting XML, XPath, XSLT, URIs and external resources.
- XML parser configuration, DTD processing and external entity resolution.
- Functions accessing external resources, including `doc()`, `document()`, `collection()`, `unparsed-text()`, `unparsed-text-lines()` and `json-doc()`.
- XSLT instructions that can generate external output, particularly `xsl:result-document`.
- Extension function mechanisms, .NET reflection, dynamic invocation and script execution.
- Recursive evaluation, sequence materialization, caching and memory allocation.
- Existing cancellation, timeout and resource-limiting mechanisms.
- Error handling and possible exposure of sensitive information.

Produce a security architecture overview and identify existing trust boundaries.

Distinguish between trusted stylesheets, untrusted stylesheets and untrusted source documents.

## 2. Security Policy and Safe Defaults

Design a centralized, explicit security policy for the engine.

Requirements:

- Restrict external resource access by default in untrusted execution contexts.
- Disable arbitrary filesystem and network access unless explicitly enabled.
- Restrict extension functions to explicitly registered and authorized functions.
- Prevent unrestricted .NET reflection and arbitrary method invocation.
- Require all resource-access operations to pass through a common authorization mechanism.
- Support explicitly configured URI resolvers.
- Preserve secure behavior across nested transformations and dynamically loaded documents.
- Prevent security restrictions from being bypassed through alternative APIs or code paths.

Consider an API concept such as:

```csharp
var options = new XsltExecutionOptions
{
    Security = XsltSecurityPolicy.Restricted,

    AllowExternalDocuments = false,
    AllowFileAccess = false,
    AllowNetworkAccess = false,
    AllowExtensionFunctions = false,

    MaxExecutionTime = TimeSpan.FromSeconds(10),
    MaxRecursionDepth = 256,
    MaxOutputBytes = 32 * 1024 * 1024
};
```

This is illustrative only. Adapt the design to the existing architecture and public API conventions.

Do not introduce arbitrary limits that break legitimate processing without documenting their implications.

**Important:** Security policy must be enforced by the implementation, not merely exposed as configuration flags.

## 3. XML Parser Security

Review and test:

- XML external entity processing (XXE).
- External DTD loading.
- Entity expansion attacks.
- Recursive entity definitions.
- Excessive XML nesting.
- Excessively large XML documents.
- Malformed XML and parser recovery behavior.
- URI resolution originating from XML documents.

Ensure external entities and DTDs cannot silently bypass security policy.

Preserve standards conformance where functionality is explicitly permitted.

## 4. SSRF and Filesystem Access

Analyze every operation capable of accessing external resources.

Cover at least:

- `fn:doc()`
- `fn:doc-available()`
- `fn:collection()`
- `fn:uri-collection()`
- `fn:unparsed-text()`
- `fn:unparsed-text-lines()`
- `fn:unparsed-text-available()`
- `fn:json-doc()`
- `fn:parse-xml()`, including any externally resolved resources
- `xsl:include`
- `xsl:import`
- `xsl:source-document`
- `xsl:result-document`
- `xsl:stream`, where supported
- Any custom URI loading or resolution implementation

Test against:

- Local filesystem access.
- Loopback and private network addresses.
- Cloud metadata endpoints.
- Redirects from allowed to forbidden destinations.
- Relative paths and base URI manipulation.
- URI encoding and normalization inconsistencies.
- Alternate URI schemes.
- Symbolic links and path traversal.
- Indirect resource loading through imported stylesheets.

Ensure policy is enforced at the actual resource access boundary, not just by checking the original URI string.

## 5. Extension Function and Code Execution Security

Review all mechanisms capable of executing host-language functionality.

Investigate:

- Extension function registration and invocation.
- Reflection-based function discovery.
- Dynamic assembly loading.
- Expression compilation.
- Generated IL, if applicable.
- Custom function resolvers.
- Callback registration.
- Access to process, environment, filesystem and network APIs.

Requirements:

- Untrusted stylesheets must not gain arbitrary access to .NET functionality.
- Extension functions must be explicitly authorized.
- Registration must not implicitly expose unrelated host methods.
- Security restrictions must apply consistently to nested execution contexts.

If dynamic compilation or code generation exists, include it in the security assessment.

## 6. Denial-of-Service Protection

Identify computationally expensive or potentially unbounded operations.

Test scenarios including:

- Deep or infinite recursion.
- Excessively nested XPath expressions.
- Exponential sequence expansion.
- Large intermediate result trees.
- Expensive regular expressions.
- Pathological sorting and grouping.
- Very large string operations.
- Large maps and arrays.
- Repeated document loading.
- Excessive result generation.
- Pathological namespace or attribute processing.

Evaluate:

- CancellationToken support.
- Execution timeouts.
- Recursion depth limits.
- Output size limits.
- Input size limits.
- Node-count limits.
- Memory consumption controls.
- Intermediate sequence limits.

Determine which limits can be enforced reliably inside the managed runtime and which require process-level isolation.

Do not claim a hard memory or execution-time limit unless it can actually be guaranteed.

## 7. Security Regression Test Suite

Create a dedicated automated security test suite, separate from standards conformance tests.

Suggested structure:

```text
tests/
  Security/
    XmlParser/
    ExternalEntities/
    UriResolution/
    Ssrf/
    FileAccess/
    ExtensionFunctions/
    ResourceExhaustion/
    CompilerRobustness/
    ErrorDisclosure/
    PolicyBypass/
```

Each test must document:

- Threat being tested.
- Required execution context.
- Expected secure behavior.
- Actual observed behavior.
- Whether the scenario is blocked by policy, rejected by parsing or constrained by resource limits.

Include positive tests proving that explicitly authorized functionality still works.

Use local test resources and mock HTTP endpoints. Tests must not depend on accessing real internal services or external cloud metadata endpoints.

All tests must be deterministic and suitable for CI execution.

## 8. Fuzzing and Robustness

Evaluate or implement fuzzing for:

- XML parsing.
- XPath parsing.
- XSLT parsing and compilation.
- XPath expression evaluation.
- XSLT execution.
- URI parsing and normalization.
- Optimization passes, if present.

Prefer mutation-based and grammar-aware fuzzing where practical.

Include malformed input, extreme nesting, unexpected Unicode sequences and combinations of valid language constructs.

Record and minimize crashes, unexpected exceptions, hangs and resource-exhaustion cases.

Convert confirmed defects into permanent regression tests.

## 9. Review Historical CVEs

Investigate the root causes and applicability of relevant historical vulnerabilities, including:

- CVE-2022-34169 — Apache Xalan-J, unsafe bytecode generation.
- CVE-2019-11068 — libxslt, security-policy bypass.
- CVE-2025-24855 — libxslt, use-after-free.
- CVE-2024-55549 — libxslt, use-after-free.
- CVE-2021-30560 — Chromium XSLT-related memory safety.
- CVE-2026-58400 — reported unsafe Saxon integration in GeoNetwork.

Verify identifiers, affected versions, exploitation prerequisites and technical details against authoritative advisories before using them as evidence.

For each applicable vulnerability, determine:

1. What was the root cause?
2. Is an equivalent architectural weakness possible in our engine?
3. Is the relevant functionality implemented?
4. Can the weakness be reproduced safely?
5. What mitigation is appropriate?
6. What regression test should be added?

Do not assume native memory-corruption vulnerabilities directly apply to a fully managed .NET implementation. Focus on transferable design weaknesses and unsafe execution behavior.

## 10. Deliverables

Produce the following:

**A. Security Assessment**

`docs/security/security-assessment.md`

Include architecture, trust boundaries, attack surface, identified vulnerabilities, severity, exploit prerequisites and recommended mitigations.

**B. Security Policy Design**

`docs/security/security-policy.md`

Document security modes, defaults, public API, capability restrictions and policy enforcement.

**C. CVE Applicability Matrix**

`docs/security/cve-review.md`

For each reviewed CVE, classify it as:

- Applicable
- Potentially applicable
- Not applicable
- Requires further investigation

Include technical justification and references.

**D. Automated Security Tests**

Implement security-focused unit and integration tests within the existing testing framework.

**E. Implementation Changes**

Implement confirmed security fixes and reasonable safe defaults without unnecessarily breaking existing public APIs or standards conformance.

**F. Final Security Summary**

`docs/security/security-summary.md`

Summarize:

- Findings and severity.
- Vulnerabilities fixed.
- Remaining risks.
- Security test coverage.
- Security policy enforcement status.
- Known limitations.
- Recommendations for production deployments.

## 11. Execution Rules

1. **Inspect first, implement second.** Understand the existing architecture before introducing new abstractions.
2. Reuse existing infrastructure where possible.
3. Prefer focused changes over unnecessary refactoring.
4. Do not silently remove standards-compliant functionality.
5. Preserve existing XPath/XSLT conformance results.
6. Maintain backward compatibility where feasible; document intentional security-related behavior changes.
7. Add regression tests for every confirmed vulnerability.
8. Use existing project coding conventions.
9. Run relevant unit tests, security tests and conformance tests after changes.
10. Do not report security issues as resolved unless the fix has been implemented and verified.
11. Do not silently downgrade failed or blocked tests into skipped tests.
12. Distinguish confirmed vulnerabilities from hypothetical risks and hardening recommendations.

## Acceptance Criteria

The task is complete when:

- [ ] The engine's security-sensitive entry points and trust boundaries are documented.
- [ ] External resource access is governed by a consistent, enforceable security policy.
- [ ] Untrusted stylesheets cannot invoke arbitrary host functionality.
- [ ] XXE, SSRF, filesystem access and resource-exhaustion scenarios have automated tests.
- [ ] Supported cancellation and resource limits are verified; unenforceable hard limits are explicitly documented.
- [ ] Relevant historical CVEs have been assessed for applicability.
- [ ] Confirmed vulnerabilities are fixed or explicitly documented as unresolved.
- [ ] Security tests are integrated into CI where practical.
- [ ] Existing XPath/XSLT conformance results have not regressed without documented justification.
- [ ] Security documentation and the final assessment are complete.

## Priority

**P0 — Critical:** Arbitrary code execution, sandbox bypass, unauthorized filesystem/network access, unsafe extension function execution.

**P1 — High:** XXE, SSRF, uncontrolled resource exhaustion, missing cancellation mechanisms, sensitive information disclosure.

**P2 — Medium:** Fuzzing coverage, configurable resource limits, diagnostic improvements, additional security regression tests.

**P3 — Hardening:** Advanced policies, deployment guidance, operational observability and defense-in-depth enhancements.

## Expected Outcome

A demonstrably hardened .NET XPath/XSLT processing engine that can execute untrusted transformations under a documented restricted security policy, while retaining standards compatibility and explicitly identifying any security guarantees that require operating-system or process-level isolation.
