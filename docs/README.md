# Documentation index

Start with [spec-coverage.md](spec-coverage.md): what of each specification is available. Planned work is in [roadmap.md](roadmap.md), the only plan document (the XSD 1.1 plan [xsd11-plan.md](xsd11-plan.md) is its detailed task brief).

| Document | Content |
| --- | --- |
| [spec-coverage.md](spec-coverage.md) | Coverage matrix per specification (XPath 2.0/3.1, XQuery 3.1, F&O, XSLT 2.0/3.0, serialization, streaming) with status and links; what is out of scope |
| [features.md](features.md) | What the library can do, by feature area, with verified examples and where to check each claim |
| [api-design.md](api-design.md) | Public API: packages and namespaces, entry points by task, conventions, what is internal and why, freeze rules and the API baseline test, decision records, known limitations of the API |
| [api/README.md](api/README.md) | API reference: one generated page per public type (signature, summary, every member) from the XML comments of the four assemblies, index by area and package; regenerate with `dotnet run --project tools/ApiDocs`, do not edit by hand |
| [roadmap.md](roadmap.md) | Planned and deferred work: before the first release, API, security, language coverage, performance, packaging, and what is not planned |
| [namespace-plan.md](namespace-plan.md) | The two public namespaces (`Xslt`, `Xslt.Xdm`): what lives where, the rule of thumb, how the layout is guarded |
| [architecture.md](architecture.md) | XPath / XDM assembly: pipeline, layering, design decisions, language versions and function modules, error model, thread safety |
| [xslt-architecture.md](xslt-architecture.md) | XSLT processor: compile once and run many, template rules, result sinks, static analysis, serialization, 2.0 versus 3.0 behaviour |
| [xdm.md](xdm.md) | Data model API guide with examples (sequences, atomics, nodes) |
| [xpath-support.md](xpath-support.md) | XPath implementation notes: 2.0 grammar, types, regex translation, XPath 1.0 compatibility checklist, known deviations |
| [xslt-support.md](xslt-support.md) | XSLT inventory (instructions, declarations, functions, system properties), implementation-defined choices, limits, test runner profile, documented failures of the 2.0 gate |
| [streaming.md](streaming.md) | Streaming cursor reference: API, axes, `Select`, memory characteristics, limits |
| [streaming-analysis.md](streaming-analysis.md) | Static streamability analysis (posture and sweep): rules, model, pipeline, measurements |
| [streaming-execution.md](streaming-execution.md) | Executing streamable XSLT through the streaming cursor: shapes, window model, fallback, option, memory method |
| [xquery-support.md](xquery-support.md) | XQuery 3.1: API, supported features, implementation-defined choices, modules and base URIs, serialization, `fn:load-xquery-module`, security policy integration, known deviations |
| [xquery-design.md](xquery-design.md) | Design of XQuery 3.1 support: scope, architecture, test strategy |
| [schema-design.md](schema-design.md) | Design of schema awareness and XSD validation: scope, architecture (component model, loader, validator, XDM annotations), test strategy |
| [xsd11-plan.md](xsd11-plan.md) | Plan for XSD 1.1 (planned, not started): packages, order, gates, risks |
| [extension-functions.md](extension-functions.md) | User guide for hosts that register C# extension functions: registration styles, namespaces, type mapping, lifetimes and services, determinism and `use-when`, `xsl:evaluate` visibility, security, streaming metadata, performance, XEXT error codes, a worked example; every sample is a test |
| [extension-functions-design.md](extension-functions-design.md) | Design of host extension functions: use cases, API, XDM to .NET mapping, security, performance, streaming, test strategy |
| [security.md](security.md) | Security model: threat model, presets and defaults, the unified `SecurityPolicy`, DTD and entity limits, file and network policy, dynamic evaluation, resource limits, capability matrix, known limitations |
| [benchmarking.md](benchmarking.md) | Benchmark and stress harness `tools/Benchmarks`: how to run, scenarios, baselines, gates |
| [packaging.md](packaging.md) | NuGet packages: how to pack, metadata, version policy, what is checked, trimming and native AOT |
| [testing.md](testing.md) | Unit tests, QT3 and XSLT runners, options, baselines, API baseline and consumer tests, how to regenerate the reports |
| [corpus.md](corpus.md) | Stylesheet corpus: how the real-world-style cases are built and run, behaviours and authoring rules the cases confirmed, known limitations |
| [conformance.md](conformance.md) | Generated conformance report: every non-passing test classified by cause, pass rates per feature category, unsupported optional features, defect clusters; do not edit by hand |
| [qt3-status.md](qt3-status.md) | Generated QT3 report (XPath 2.0 gate; the XQuery 3.1 level is in conformance.md); do not edit by hand |
| [xslt-status.md](xslt-status.md) | Generated W3C XSLT report (XSLT 2.0 gate); do not edit by hand |
| [process.md](process.md) | Working procedure: gate order and commands, baseline rules, single-writer hot files, review rules, decision records |
| [EULA.md](EULA.md) | License text: source-available commercial EULA shipped in the packages |
