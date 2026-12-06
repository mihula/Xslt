# XQuery 3.1 implementation notes

Detail document behind [spec-coverage.md](spec-coverage.md): what the `Xslt.XQuery` package supports, the choices the specification leaves to the implementation, and the known deviations. The design is in [xquery-design.md](xquery-design.md); the numbers are in the generated [conformance.md](conformance.md) (section "XQuery 3.1"). "Supported" means implemented and exercised by the unit tests (`tests/Xslt.XQuery.Tests`) and the QT3 run.

## Conformance summary

Measured with `Qt3Runner --xquery 31` (QT3 catalog, 31,821 test cases, baseline `tools/Qt3Runner/baseline-xq31.json`):

| Measure | Value |
| --- | ---: |
| Test cases run (the rest is skipped by feature or version) | 30,337 of 31,821 |
| Passing | 30,329 |
| Failing | 8 (all documented below) |
| Pass rate of the tests run | 99.97 % (30,329 / 30,337) |
| XQuery-only tests run (buckets Q, Q-accidental, S, M, L of the runner) | 8,289 |
| XQuery-only tests passing | 8,281, 99.90 % |
| Skipped (out of scope or unsupported optional feature) | 1,484 |

The acceptance bar is 95 % of the in-scope XQuery tests (schema import, static typing and XQuery 1.0-only tests are out of scope); the measured rate is 99.90 % of the XQuery-only tests and 99.97 % over everything that runs. The baseline file is the authority for the numbers, and the XPath gates (`--xpath 20|30|31`) are independent of the XQuery front end. The skips: schema import and validation (about 1,140 with the schema environments and typed data), static typing (75), XQuery 1.0-only tests (about 130), XML 1.1, XSD 1.0, non-codepoint collation, and tests for processors that lack `fn:load-xquery-module` or serialization (`satisfied="false"`).

## API

API reference: [XQueryCompiler](api/Xslt.XQueryCompiler.md), [XQueryExecutable](api/Xslt.XQueryExecutable.md), [XQueryContext](api/Xslt.XQueryContext.md), [IModuleResolver](api/Xslt.IModuleResolver.md), [XQueryLibrary](api/Xslt.XQueryLibrary.md), [XQueryEngine](api/Xslt.XQueryEngine.md); the area is listed in [api/README.md](api/README.md#xquery).

| Type | Purpose |
| --- | --- |
| `XQueryCompiler` | Compiles a main module (`Compile`) or a library module (`CompileLibrary`). Properties: `StaticContext` (default: language version XQuery 3.1), `StaticBaseUri`, `Security` (a `SecurityPolicy`), `ModuleResolver`, `ExtensionFunctions` (host extension function set, see [Host extension functions](#host-extension-functions)); `DeclareVariable` for host-supplied external variables; `ClearModuleCache`. Static errors are `XPathStaticException`. |
| `XQueryExecutable` | The compiled query. `Evaluate` (context item and external variables, or an `XQueryContext`), `Serialize`, `EvaluateToWriter`, `EvaluateToStream`, `ExternalVariables`, `Options`. `IsUpdating` is always false. Thread-safe to run concurrently. |
| `XQueryContext` | Per run: context item, external variables, `DocumentResolver`, `CollectionResolver`, `Security`. |
| `IModuleResolver`, `InMemoryModuleResolver`, `FileModuleResolver` | Locating library modules for `import module` (see [Modules](#modules)). |
| `XQueryLibrary`, `XQueryModuleHost`, `XQueryEngine.Install()` | `fn:load-xquery-module` (see [fn:load-xquery-module](#fnload-xquery-module)). |

`Xslt.XQuery` references `Xslt.XPath`; the XPath assembly holds the parser and evaluator extensions (the XQuery grammar is only reachable through `XPathLanguageVersion.XQuery31`), so XPath and XSLT users who never touch `Xslt.XQuery` pay nothing for it (default-path cost principle in [architecture.md](architecture.md)).

## Supported features

| Area | Status | Notes |
| --- | --- | --- |
| Prolog | Supported | Version declaration, `declare namespace`, default element/function namespace, `declare base-uri`, `boundary-space`, `construction`, `copy-namespaces`, `ordering`, `empty order`, `default collation`, `decimal-format` (named and default), `option` (including `output:*`), variables (with `external` and defaults) and functions (recursion, annotations `%public`/`%private`), `declare context item`, `import module`; the order and duplicate rules of the prolog raise the XQST codes. |
| Expressions | Supported | The whole XPath 3.1 core (maps, arrays, lookup `?`, arrow `=>`, simple map `!`, inline functions, named function references, partial application, string concatenation `\|\|`) plus the XQuery-only forms below. |
| FLWOR | Supported | `for` (with `at` and `allowing empty`), `let`, `where`, `order by` (stable, `empty greatest/least`, collation), `group by` (with collation), `count`, tumbling and sliding `window` clauses, typed bindings, `return`. |
| `switch`, `typeswitch`, `try`/`catch`, `if` | Supported | `catch` with name tests and wildcards, the `err:*` variables (`code`, `description`, `value`, `module`, `line-number`, `column-number`, `additional`). |
| Constructors | Supported | Direct element, attribute, comment, processing-instruction and CDATA constructors (enclosed expressions, `{{`/`}}`, entity and character references, `xmlns` scoping, boundary-space handling), computed constructors (element, attribute, text, comment, processing-instruction, namespace, document), string constructors ``` ``[ ... `{e}` ... ]`` ```. |
| Quantified expressions, typed bindings | Supported | `some`/`every $v as T in ...`. |
| Pragmas, extension expressions | Supported | `(# name ... #) { e }`; no pragma is recognised, so the enclosed expression is the result; without one XQST0079 is raised. |
| `ordered`/`unordered` | Supported | Both are accepted; the engine evaluates in the order of the data, which the specification allows. |
| Modules | Supported | See [Modules](#modules). |
| Functions and operators | Supported | The complete F&O 3.1 library shared with XPath and XSLT, `fn:load-xquery-module`, `fn:transform` (when an XSLT hook is present), JSON functions, `fn:serialize`. |
| Serialization | Supported | `declare option output:*`, `output:parameter-document`, serialization parameters per call; see [Serialization](#serialization). |
| Update, Full Text, Scripting | Not supported | Separate specifications, not in QT3. `XQueryExecutable.IsUpdating` is false. |

## Implementation-defined choices

| Topic | Choice |
| --- | --- |
| XQuery version strings | `1.0`, `3.0` and `3.1` are accepted in `xquery version "..."` and all run with 3.1 semantics; any other string is XQST0031. There is no XQuery 1.0 mode (see [deviations](#known-deviations-and-exceptions)). |
| Static typing feature | Not implemented. Type errors are raised when the offending expression is evaluated (or at compile time where a constant makes them certain); the 75 QT3 tests that require static typing are skipped. |
| Schema import and validation | Opt-in. With a schema-aware static context (the `--xquery 31 --schema` runner level uses one) `import schema` and `validate { }` are implemented against the in-scope `XsdSchemaSet`, and location hints are not read. Without one, `import schema` is XQST0009 and `validate { }` is XQST0075 (the Schema Validation Feature is an optional feature). Design: [schema-design.md](schema-design.md). |
| Namespace axis | Kept (an optional axis in XQuery 3.1). |
| Default collation | The Unicode codepoint collation and the other collations of the shared F&O library; `declare default collation` with a URI the engine does not know is XQST0038. |
| Unicode, XML versions | XML 1.0 fifth edition character rules; XML 1.1 documents are not processed. Unicode data version is that of .NET. |
| Decimal | `xs:decimal` is a .NET `decimal` (28 to 29 digits) with big-integer `xs:integer`; the arbitrary-precision decimal feature is not provided. |
| Dates | The reference date for `xs:time` conversions with a place is 1970-01-01 (winter time, so `America/New_York` gives EST). |
| Output method in `declare option` | `output:*` options are validated at compile time (XQST0108, XQST0109, XQST0110, XQST0119) and resolved at serialization time (SEPM0004, SEPM0009, SEPM0016). |
| Implementation-specific options | `declare option` with a namespace that the engine does not know is ignored, as the specification requires. |

## Modules

- **Library modules** (`module namespace p = "uri";`) are compiled by `XQueryCompiler.CompileLibrary` and by `import module namespace p = "uri" at "hint", "hint2";`. Imports are resolved at compile time; the parsed modules are cached by location per compiler (`ClearModuleCache`, or setting `ModuleResolver`, drops the cache). Cyclic imports are accepted (XQuery 3.x allows them; XQST0093 is raised only for a module declaring `xquery version "1.0"`).
- **Resolution.** `ModuleResolver` (an `IModuleResolver`) is trusted by the host and is not checked against the security policy. Without one, and with a `Security` policy, `FileModuleResolver` reads the location hints as files (and http/https when the policy enables them), relative hints against the base URI of the importing module. Without a resolver and without a policy no module can be located and an import is XQST0059. A denied access is `XSEC0001`.
- **Visibility.** `%private` variables and functions are visible only inside their module (XPST0017 / XPST0008 from outside); imported functions and variables run in the static context of the declaring module (namespaces, base URI, decimal formats, default collation).
- **Errors.** XQST0034, 0047, 0048, 0049, 0054, 0059, 0093, 0094, 0113, XQDY0054 are raised as the specification describes.
- **Base URI.** The static base URI of a main module is `XQueryCompiler.StaticBaseUri` (set it to the location of the query text) unless the prolog says `declare base-uri`; it is the base of `fn:doc`, `fn:static-base-uri` and relative module hints. The static base URI of a library module is its location (from the resolver, or the loaded file URI). A function item made from `fn:static-base-uri#0` or `fn:function-lookup` carries the static context of the place that created it.
- **Documents.** `fn:doc` and `fn:collection` use `XQueryContext.DocumentResolver` / `CollectionResolver` (trusted); without one the policy applies, and without a policy the access rules for policy-less XPath-only and XQuery evaluation described in [security.md](security.md) apply.

## Serialization

`XQueryExecutable.Serialize`, `EvaluateToWriter` and `EvaluateToStream` serialize a result with the shared `Serializer31` (the same code as `fn:serialize` and XSLT): methods `xml`, `xhtml`, `html`, `text`, `json`, `adaptive`, all parameters of Serialization 3.1, the parameter document (`output:parameter-document`) and `declare option output:...` declarations (the options of the main module only; a library module may not declare them, XQST0108). Parameters given in the call override the declarations. Serialization errors keep the SEPM/SERE codes of the specification.

## fn:load-xquery-module

`XQueryEngine.Install()` is the opt-in that makes the function work (without it the function raises FOQM0006, and the XPath and XSLT assemblies never depend on `Xslt.XQuery`). It loads library modules with the options `xquery-version` (the 1.0/3.0/3.1 rule above), `location-hints`, `context-item`, `variables` (external variables of the module) and `vendor-options` / `content-type` (ignored); the result map has `variables` and `functions` of the public declarations, with the module instance kept alive by its functions. Errors: FOQM0001 (empty module URI), FOQM0002 (no module found, or its target namespace differs from the requested one), FOQM0003 (static error in the module), FOQM0005 (a context item or variable value does not match the declared type), FOQM0006 (an `xquery-version` other than 1.0, 3.0, 3.1, or no engine installed), XPTY0004 (an option of the wrong type); FOQM0004 is not raised. Locations are found through the `IModuleResolver` of the installation, the XSLT run's policy or the compiler. In XSLT `Xslt.Transform` does not reference `Xslt.XQuery`; the host installs the engine and the transformation asks the registry once per run for a loader bound to its policy and budget. All 61 applicable QT3 tests of the set pass in the XQuery run.

## Host extension functions

`XQueryCompiler.ExtensionFunctions` takes an `ExtensionFunctionSet` (the same object XPath and XSLT hosts use; guide: [extension-functions.md](extension-functions.md#using-the-set-from-xquery)), so registered C# functions are callable as `acme:slug($s)`. `declare function ns:f($x) external;` binds by name and arity to the set; with no binding it is the static error XPST0017. Imported library modules inherit the set. A module loaded by `fn:load-xquery-module` inherits only the functions flagged `VisibleInDynamicEvaluation` (the `xsl:evaluate` rule); a module loaded from an XSLT run gets none. The default (no set) allocates nothing and behaves as before. Tests: `tests/Xslt.XQuery.Tests/ExtensionFunctionTests.cs`.

## Security policy integration

XQuery uses the `SecurityPolicy` of [security.md](security.md) through three places: `XQueryCompiler.Security` (module imports at compile time and the default for runs), `XQueryExecutable.Security`, and `XQueryContext.Security` (per run, takes precedence). The policy governs `fn:doc`, `fn:doc-available`, `fn:collection` through the default loaders, `fn:unparsed-text*`, `fn:json-doc`, `import module ... at`, `fn:transform` (`SecurityFeatures.FnTransform`) and `fn:load-xquery-module` (`SecurityFeatures.LoadXQueryModule`, off in `SecurityPolicy.Restricted`; XSEC0005, not catchable), plus the evaluation limits (steps, wall-clock timeout, cancellation, regex timeout, string, sequence and output limits, node and document size limits). Host resolvers (`ModuleResolver`, `DocumentResolver`, `CollectionResolver`) are trusted and are not checked.

## Known deviations and exceptions

The eight failures of the QT3 run, all kept as documented exceptions (the generated report classifies them in [conformance.md](conformance.md)):

| Tests | Reason |
| --- | --- |
| `app-spec-examples/fo-test-fn-id-001`, `-002`, `fo-test-fn-element-with-id-001`, `-002`, `fo-test-fn-idref-001`, `-002` (6) | The queries use `validate` expressions to give ID/IDREF types to elements; this needs schema validation (XQST0075 without the schema level). The `--schema` level of the runner is a separate run (see [testing.md](testing.md)). |
| `prod-AxisStep/K2-Axes-54`, `prod-AxisStep/Axes112` (2) | The suite expects XQuery to reject the namespace axis (XPST0003, XQST0134 on `namespace-node()`); this library keeps the optional namespace axis, an existing tested feature shared with XPath and XSLT. |

Further limits and deviations:

- **XQuery 1.0 mode** is not implemented. 144 tests marked XQuery 1.0-only are skipped. The version strings `1.0` and `3.0` are accepted and evaluated with 3.1 semantics, so a 1.0 query that depends on a 1.0-only behaviour (for example the 1.0 rules for `xs:untypedAtomic` function conversion, or the XQuery 1.0 grammar restrictions) may behave differently.
- **Static typing** is out of scope (see [xquery-design.md](xquery-design.md)); tests needing it are skipped, not failing. **Schema import and `validate`** are skipped at the default level (XQST0009 / XQST0075 without a schema-aware context) and run only at the `--schema` level.
- **Error recovery.** The global variable initialiser is evaluated lazily on first use; its error is not caught by a `try` around that use (matches the QT3 expectation).
- **Shared-function behaviour.** `fn:json-doc` does not reject XML-invalid characters (F&O 3.1 14.7.2); `fn:format-dateTime` and `fn:format-time` with a place use the .NET time-zone database and a two-letter country code only for common zones.
- **Stack depth.** Deep recursion of user functions is limited by the host thread stack (the QT3 runner uses a 64 MB worker stack for `fn-format-number` `numberformat121`/`122`, which recurse 5,000 levels); the execution budget (`MaxSteps`) is the portable guard.
- **QT3 runner caveat.** `assert-eq`, `assert-deep-eq` and `assert` are evaluated by the engine itself, so an engine bug can change a verdict (see [testing.md](testing.md)).
- **Loaded modules.** A function item created by a variable initializer of a module loaded with `fn:load-xquery-module` and returned in the `variables` map runs in the caller's context, not in the module; the entries of the `functions` map are bound to the module instance. Schema import inside loaded modules is not supported.
- **Schema location hints.** `import schema ... at` hints are parsed but not read; the host supplies the schema ([schema-design.md](schema-design.md)).

## Planned

A public XQuery invocation hook for XSLT hosts (running an XQuery string inside a stylesheet) and shared node construction with XSLT are described in [xquery-design.md](xquery-design.md#6-planned).
