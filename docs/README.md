# Documentation index

Start with [spec-coverage.md](spec-coverage.md): what of each specification is available today. The plan is [roadmap.md](roadmap.md), the only plan document.

| Document | Content |
| --- | --- |
| [spec-coverage.md](spec-coverage.md) | Coverage matrix per specification (XPath 2.0/3.1, XQuery 3.1, F&O, XSLT 2.0/3.0, serialization, streaming) with status and links; what is out of scope |
| [features.md](features.md) | What the library can do today, by feature area, with verified examples and where to check each claim |
| [roadmap.md](roadmap.md) | Feature list with status and the open work packages (schema awareness, XQuery, streaming execution, analysis default, performance, release) |
| [architecture.md](architecture.md) | XPath / XDM assembly: pipeline, layering, design decisions, language versions and function modules, thread safety |
| [xslt-architecture.md](xslt-architecture.md) | XSLT processor: compile once and run many, template rules, result sinks, static analysis, serialization, 2.0 versus 3.0 behaviour |
| [xdm.md](xdm.md) | Data model API guide with examples (sequences, atomics, nodes) |
| [xpath-support.md](xpath-support.md) | XPath implementation notes: 2.0 grammar, types, regex translation, XPath 1.0 compatibility checklist, known deviations |
| [xslt-support.md](xslt-support.md) | XSLT inventory (instructions, declarations, functions, system properties), implementation-defined choices, limits, test runner profile, documented failures of the 2.0 gate |
| [streaming.md](streaming.md) | Streaming cursor reference: API, axes, `StreamSelect`, memory characteristics, limits |
| [streaming-analysis.md](streaming-analysis.md) | Static streamability analysis (posture and sweep): rules, model, pipeline, measurements and history |
| [streaming-execution.md](streaming-execution.md) | Design (E2) of executing streamable XSLT through the streaming cursor: ranked shapes, window model, fallback, option, memory method, task split |
| [xquery-support.md](xquery-support.md) | XQuery 3.1 notes: measured QT3 results, API, supported features, implementation-defined choices (version strings, static typing, schema import, namespace axis), modules and base URIs, serialization, `fn:load-xquery-module`, security policy integration, known deviations and documented failures |
| [xquery-design.md](xquery-design.md) | Design (Q1) of XQuery 3.1 support: scope with measured QT3 counts, architecture, test strategy, task breakdown XQ0..XQ10 in waves with the sweep results, open questions |
| [schema-design.md](schema-design.md) | Design (SC1) of schema awareness and XSD validation: scope, measured W3C test counts per feature class, architecture (component model, loader, validator, XDM annotations), test strategy, task breakdown SC0..SC13 in waves, open questions |
| [extension-functions.md](extension-functions.md) | User guide for hosts that register C# extension functions: registration styles, namespaces, type mapping, lifetimes and services, determinism and `use-when`, `xsl:evaluate` visibility, security, streaming metadata, performance, XEXT error codes, a worked example; every sample is a test |
| [extension-functions-design.md](extension-functions-design.md) | Design (EX1) of host extension functions: use cases, public API, XDM to .NET mapping, security, performance, streaming, test strategy, task breakdown EX0..EX9 in waves, open questions |
| [security.md](security.md) | Security model: DTD and entity limits, file and network policy, dynamic evaluation |
| [security-analysis.md](security-analysis.md) | SEC1 design: threat model, capability matrix, unified SecurityPolicy proposal, verified findings, task breakdown SEC2..SEC11, open questions |
| [limits-specialization-analysis.md](limits-specialization-analysis.md) | Analysis (SEC11-F11) of why any security limit slows template/function-heavy runs by about 45 percent: measured breakdown, design options (field, host-services holder, singletons, interfaces, thread-static, specialisation), recommendation and migration packages LIM0..LIM5 |
| [security-decision-brief.md](security-decision-brief.md) | Decision brief for the owner: D1 to D6 of the limits analysis, the open SEC10 questions and the remaining items, each with options, consequences, one recommendation and gated steps; summary table to answer by letter |
| [lim-carrier-design.md](lim-carrier-design.md) | Design review before LIM1 and LIM4: measured layout and copy cost of `DynamicContext`, the LIM1 carrier (mode byte, `RunCarrier`), the `HostServices` holder (copy-on-write, nested runs), step order with invariants, predicted allocation and time deltas per step, rejected alternatives, the riskiest assumption and its dry run |
| [security-task-suggestion.md](security-task-suggestion.md) | The owner's task specification for security hardening and vulnerability assessment (input to the security packages) |
| [benchmarking.md](benchmarking.md) | Benchmark and stress harness `tools/Benchmarks`: how to run, scenarios, baseline and compare, first measurement and hotspots |
| [packaging.md](packaging.md) | NuGet packages: how to pack, metadata, version policy, what is checked |
| [testing.md](testing.md) | Unit tests, QT3 and XSLT runners, options, baselines and how to regenerate the reports |
| [corpus-findings.md](corpus-findings.md) | Findings of the real-world-style stylesheet corpus (one fixed bug, spec doubts) |
| [conformance.md](conformance.md) | Generated complete conformance report: every non-passing test classified by cause, pass rates per feature category, unsupported optional features, defect clusters; do not edit by hand |
| [qt3-status.md](qt3-status.md) | Generated QT3 report (XPath 2.0 gate; the XQuery 3.1 level is in conformance.md); do not edit by hand |
| [xslt-status.md](xslt-status.md) | Generated W3C XSLT report (XSLT 2.0 gate, bucket A); do not edit by hand |
| [performance-optimization-notes.md](performance-optimization-notes.md) | Owner's performance and benchmark requirements (translated) |
| [solution-review.md](solution-review.md) | Independent review (2026-11-16) of the architecture, the public API plan, the quality gates and the working process: verified and measured findings, top 10 recommendations, order of the remaining tracks, five things to verify first |
| [api-review.md](api-review.md) | Public API review (R2a): inventory and classification of the public types, naming and consistency issues, internalisation plan, owner decisions Q1 to Q8 with the corrections after the independent review |
| [security-redteam.md](security-redteam.md) | Independent red-team review of the `Restricted` preset: verified findings RT-01 to RT-12 with reproductions, fix status, prioritised fix list |
| [process.md](process.md) | Working procedure: gate order and commands, baseline rules and who may refresh them, flake list with owners and expiry dates, single-writer hot files, review and model-allocation rules, decision records |
| [EULA.md](EULA.md) | License text: source-available commercial EULA shipped in the packages |
