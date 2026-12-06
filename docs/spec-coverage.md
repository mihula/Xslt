# Specification coverage

What is available, per specification. Status values: **supported** (implemented and exercised by unit tests and the W3C suites), **partial** (implemented with a documented restriction), **not supported**. This page contains no test numbers: pass and fail counts live only in the generated reports [qt3-status.md](qt3-status.md) (XPath 2.0 gate) and [xslt-status.md](xslt-status.md) (XSLT 2.0 gate), and the way to run all gates is in [testing.md](testing.md). Open work is in [roadmap.md](roadmap.md).

Detail documents: how it is built is in [architecture.md](architecture.md) (XPath, XDM, function modules), [xslt-architecture.md](xslt-architecture.md) (XSLT processor), [streaming.md](streaming.md) and [streaming-analysis.md](streaming-analysis.md) (streaming); what is implemented in detail is in [xpath-support.md](xpath-support.md) and [xslt-support.md](xslt-support.md); the data model API is in [xdm.md](xdm.md); the safety model is in [security.md](security.md).

Language level: the XPath level is chosen per `StaticContext` (`XPath20`, `XPath30`, `XPath31`; default `XPath20`, strictly 2.0). The XSLT level is chosen per compilation with `XsltCompilerOptions.ProcessorVersion` (`Xslt20`, `Xslt30`; library default `Xslt30`). The conformance gates run XPath 2.0 and 3.1, and XSLT 2.0 and 3.0.

## XPath 2.0 and XPath 3.1 (language)

| Area | XPath 2.0 | XPath 3.0 / 3.1 | Notes |
| --- | --- | --- | --- |
| Paths, axes, predicates, name and kind tests | supported | supported | All axes including `namespace::` (built-in trees only); `StreamNode` supports a subset ([streaming.md](streaming.md)). |
| `for`, `some`, `every`, `if`, `to`, set operators, `instance of`, `cast`, `castable`, `treat` | supported | supported | |
| `let`, `!`, `\|\|`, `=>`, `Q{uri}name`, `switch` | rejected (XPST0003) | supported | Gated by `LanguageFeatures` flags. |
| Named and inline function items, partial application, dynamic calls | n/a | supported | Closures capture variable bindings. |
| Maps and arrays (constructors, lookup `?`, `map(*)`/`array(*)` types) | n/a | supported | `XdmMap`, `XdmArray`; see [architecture.md](architecture.md#language-versions-and-function-modules). |
| Sequence types, coercion rules | function conversion rules | 3.1 coercion rules | Selected by language level. |
| XPath 1.0 compatibility mode | supported | supported | `StaticContext.XPath10Compatibility`; rule checklist in [xpath-support.md](xpath-support.md). |
| Atomic types | supported | supported | Primitive, derived integer, string, binary, date/time, duration subtypes. No list types (`xs:NMTOKENS`, ...) in the untyped default; user-defined and built-in schema types only with a schema-aware static context (opt-in, see the next row). |
| `xs:integer` / `xs:decimal` precision | partial | partial | `xs:integer` is unbounded; `xs:decimal` is exact for arithmetic but `div` keeps 28 significant digits and casts from double stop at the `System.Decimal` range. |
| Static typing feature | not supported | not supported | No static type inference; type errors are dynamic. |
| Schema-aware features (`schema-element`, `schema-attribute`, typed nodes) | partial (opt-in) | partial (opt-in) | Off by default: nodes atomize to `xs:untypedAtomic`. With a schema-aware static context (an `XsdSchemaSet` in the context) typed atomization, `schema-element()`/`schema-attribute()`, user-defined types and their casts work. XSD 1.1 is not supported; see [roadmap](roadmap.md#4-language-and-specification-coverage). |
| XQuery-only expressions (FLWOR, `try`/`catch`, constructors, prolog) | not supported | not supported | Supported in the `Xslt.XQuery` package under XQuery 3.1, see [XQuery 3.1](#xquery-31); the XPath levels reject them. |

## XQuery 3.1

Detail: [xquery-support.md](xquery-support.md). The QT3 run `--xquery 31` passes every test the engine can run except 8 documented failures; the numbers per feature category are in [conformance.md](conformance.md).

| Area | Status | Notes |
| --- | --- | --- |
| Main and library modules, prolog, `import module`, `declare option` | supported | Module resolver (`IModuleResolver`), file loading through the security policy, visibility, cyclic imports (XQST0093 for version 1.0 only). |
| FLWOR (`for`, `let`, `where`, `order by`, `group by`, `count`, `window`), `switch`, `typeswitch`, `try`/`catch`, quantified expressions | supported | Typed bindings, `allowing empty`, collations. |
| Direct and computed constructors, string constructors, pragmas, `ordered`/`unordered` | supported | Boundary-space, namespace scoping, copy-namespaces. |
| Serialization of query results | supported | `declare option output:*`, `output:parameter-document`, `XQueryExecutable.Serialize`/`EvaluateToWriter`/`EvaluateToStream` over `Serializer31`. |
| `fn:load-xquery-module` | supported (opt-in) | `XQueryEngine.Install()`; governed by `SecurityFeatures.LoadXQueryModule`. |
| XQuery version strings `1.0`, `3.0`, `3.1` | partial | Accepted, evaluated with 3.1 semantics; no XQuery 1.0 mode. |
| Namespace axis | supported | Kept (optional in XQuery); two QT3 tests expect rejection. |
| Schema import, `validate` | partial (opt-in) | Off by default: `import schema` is XQST0009 and `validate` is XQST0075. With a schema-aware static context (the `--xquery 31 --schema` runner level uses one) both work, with the imported schema as the in-scope schema; see [schema-design.md](schema-design.md). Static typing is not implemented. Six QT3 `app-spec-examples` id tests need `validate` and run only at the schema level. |
| XQuery Update, Full Text, Scripting | not supported | Separate specifications. |

## Functions and Operators (F&O 2.0 and 3.1)

| Area | Status | Notes |
| --- | --- | --- |
| Accessors, boolean, numeric, string, URI, QName, node, sequence functions (F&O 2.0 set) | supported | |
| Date, time and duration types, accessors, timezone adjustment, formatting (`format-date`, `format-time`, `format-dateTime`) | supported | English, German and partial Italian numbering/names; calendars AD and ISO ([xslt-architecture.md](xslt-architecture.md#numbering-and-formatting)). |
| Regular expressions (`matches`, `replace`, `tokenize`, `analyze-string`) | supported | XSD/XPath grammar validated and translated to .NET; Unicode categories pinned to Unicode 9.0 ([xpath-support.md](xpath-support.md#regular-expressions)). |
| Collations | partial | Codepoint, `html-ascii-case-insensitive` and UCA URIs mapped onto .NET culture comparison; some UCA parameters are accepted and ignored. |
| `fn:doc`, `doc-available`, `collection`, `id`, `idref`, `unparsed-text` family | supported | Documents and collections come from host resolvers or the policy-checked built-in loader ([security.md](security.md)). |
| Higher-order functions (`for-each`, `filter`, `fold-left`, `fold-right`, `for-each-pair`, `apply`, `sort`, `function-lookup`, `function-name`, `function-arity`) | supported | |
| Maps (`map:*`) and arrays (`array:*`) | supported | |
| Math (`math:*`) | supported | |
| JSON (`parse-json`, `json-doc`, `json-to-xml`, `xml-to-json`) | supported | |
| `fn:format-integer`, `fn:format-number`, `fn:parse-ietf-date`, `fn:random-number-generator`, `fn:collation-key`, `fn:contains-token`, `fn:path`, `fn:has-children`, `fn:innermost`, `fn:outermost`, environment and `unparsed-text-lines` functions | supported | |
| `fn:parse-xml`, `fn:parse-xml-fragment`, `fn:serialize` | supported | Through host seams (`IXmlParserHook`, `ISerializerHook`); `Serialization31` provides the standalone serializer. |
| `fn:transform` | supported | Implemented by `Xslt.Transform` through `ITransformHook`; a host that does not register it gets an error. |
| `fn:load-xquery-module` | optional (needs `Xslt.XQuery`) | Raises FOQM0006 until a host calls `XQueryEngine.Install()` (opt-in, see [xquery-design.md](xquery-design.md)); then it loads library modules with the options `xquery-version`, `location-hints`, `context-item`, `variables`, `vendor-options` (ignored) and `content-type` (ignored). Governed by `SecurityFeatures.LoadXQueryModule`. |
| Schema-dependent functions and XSD 1.1 features | partial (opt-in) | With a schema-aware context: typed `fn:data`, `fn:nilled`, typed `fn:deep-equal`/`fn:serialize`, and `fn:json-to-xml` with `validate=true`. Off by default. XSD 1.1 is not supported (outside the XSD 1.0 scope). See [roadmap](roadmap.md#4-language-and-specification-coverage). |

## XSLT 2.0

| Area | Status | Notes |
| --- | --- | --- |
| Stylesheet structure: `xsl:stylesheet`/`transform`, simplified stylesheets, `xsl:include`, `xsl:import` (import precedence), embedded stylesheets (`href="file.xml#id"`) | supported | |
| Template rules, modes, priorities, `apply-imports`, `next-match`, built-in rules, named templates, parameters (including tunnel) | supported | |
| Variables, parameters, `xsl:function` with `as` and overloading by arity | supported | |
| `xsl:sort`, `perform-sort`, `for-each-group` (all four grouping modes), `xsl:key`, `document()`, `generate-id()` | supported | |
| `xsl:number`, `xsl:decimal-format`, `format-number`, date/time formatting | supported | Language and calendar restrictions as above. |
| Regex instructions: `xsl:analyze-string`, `regex-group()` | supported | |
| `xsl:result-document`, `xsl:character-map`, `xsl:namespace-alias`, `xsl:output` | supported | |
| Serialization methods xml, xhtml, html (4.01), text | supported | Details and implementation-defined choices in [xslt-support.md](xslt-support.md). |
| XPath 1.0 backwards-compatible and forwards-compatible modes | supported | `version` attribute rules of XSLT 2.0 sections 3.8 and 3.9. |
| `use-when`, static analysis (XTSE errors), namespace aliases | supported | [xslt-architecture.md](xslt-architecture.md#static-analysis). |
| Extension functions | supported (host-registered) | The host registers C# functions (`XsltCompilerOptions.ExtensionFunctions`), callable from XPath and XSLT, visible to `function-available` and `use-when` (deterministic only), hidden from `xsl:evaluate` unless marked. No EXSLT, no vendor namespaces. [extension-functions.md](extension-functions.md). |
| Extension instructions | not supported | They compile to `xsl:fallback` or raise XTDE1450; not planned. |
| Schema-aware processing (`xsl:import-schema`, `type`, `validation`) | partial (opt-in) | Opt-in through `XsltCompilerOptions.EnableSchemaAwareness` (and `SchemaSet`): `xsl:import-schema`, `type`, `validation`, typed atomization and validated source and result documents. Without it these are XTSE1650 / XTSE1660. Validation of streamed documents is not supported; see [roadmap](roadmap.md#4-language-and-specification-coverage). |
| XML 1.1 | not supported | |
| Documented behaviour of the XSLT 2.0 conformance gate | see report | Every failing test has a reason in [xslt-support.md](xslt-support.md#documented-failures); the counts are in [xslt-status.md](xslt-status.md). |

## XSLT 3.0

| Area | Status | Notes |
| --- | --- | --- |
| XPath 3.1 in all expressions, text value templates (`expand-text`), shadow attributes, static parameters, `use-when` with XPath 3.1 | supported | |
| `xsl:mode` (`on-no-match`, `on-multiple-match`, `use-accumulators`), 3.0 patterns | supported | |
| `xsl:iterate`, `xsl:next-iteration`, `xsl:break`, `xsl:try`/`xsl:catch`, `xsl:where-populated`, `xsl:on-empty`, `xsl:on-non-empty`, `xsl:assert` | supported | |
| `xsl:map`, `xsl:map-entry`, `xsl:copy` with `select`, `xsl:evaluate`, `xsl:fork`, `xsl:merge` | supported | `xsl:evaluate` can be disabled (`AllowDynamicEvaluation`, [security.md](security.md)). |
| `xsl:accumulator`, `accumulator-before()`/`accumulator-after()`, `snapshot()`, `copy-of()` | supported | |
| `xsl:source-document`, `xsl:global-context-item`, `xsl:context-item`, `xsl:initial-template` | supported | |
| Packages: `xsl:package`, `xsl:use-package`, `xsl:expose`, `xsl:accept`, `xsl:override`, visibility | supported | Version resolution policy: `PackageVersionSelection`. |
| First-class stylesheet functions (`cache`, `new-each-time`), `xsl:function` as function items | supported | |
| `fn:transform`, `available-system-properties()`, `current-merge-group()`/`current-merge-key()`, `stream-available()` | supported | |
| Serialization 3.1 methods `json` and `adaptive`, `item-separator`, `build-tree` | supported | |
| HTML5 serialization (`html-version="5"`) | partial | DOCTYPE and version check only; no HTML5 element rules. |
| Streaming: `xsl:stream`, `xsl:source-document streamable`, streamable modes, accumulators and functions | partial | Accepted and executed through the in-memory fallback (guaranteed by the specification for a processor that does not claim streaming); `system-property('xsl:supports-streaming')` is `no`. |
| Static streamability analysis (posture and sweep, XTSE3430) | partial | Implemented, optional, off by default (`EnableStreamabilityAnalysis`); [streaming-analysis.md](streaming-analysis.md). |
| Streaming execution through `StreamingCursor` with bounded memory | partial | Opt-in (`EnableStreaming`): `xsl:source-document` with a consuming body, `xsl:for-each` over a striding select and `xsl:apply-templates` over child steps run on the cursor, other constructs fall back to memory; `XsltTransformation.TransformTo(TextWriter or Stream)` also serializes the result incrementally. See [streaming-execution.md](streaming-execution.md) and [roadmap](roadmap.md#4-language-and-specification-coverage). |
| Schema awareness, `xsl:import-schema`, `xsl:validate`, XSD 1.1 | partial (opt-in) | Schema awareness is opt-in (`XsltCompilerOptions.EnableSchemaAwareness`, see the row above); XSD 1.1 is not supported. [roadmap](roadmap.md#4-language-and-specification-coverage). |
| XML 1.1 | not supported | Not planned for now. |
| Host extension functions | supported | XPath, XSLT and XQuery: [extension-functions.md](extension-functions.md). |

## Serialization 3.1

| Area | Status | Notes |
| --- | --- | --- |
| Methods xml, xhtml, html (4.01), text | supported | Encoding is a label plus representability (the result is a .NET string); character maps, normalization, indentation, CDATA sections, DOCTYPE. |
| Methods json and adaptive | supported | |
| HTML5 | partial | See above. |
| Parameter documents (`output:serialization-parameters`) | supported | Used by `fn:serialize` and `xsl:result-document`. |
| XML 1.1 output | not supported | |

## Streaming

| Area | Status | Notes |
| --- | --- | --- |
| Pull cursor, `StreamSelect` path selector, bounded `Materialize()` | supported | Library component in `Xslt.XPath.Xdm.Streaming`; [streaming.md](streaming.md). |
| XSLT streaming semantics (fallback in memory) | supported | See the XSLT 3.0 table. |
| Static streamability analysis | partial | Optional, off by default. |
| Streamed execution of stylesheets | partial | Opt-in and partial; see the XSLT 3.0 table and [streaming-execution.md](streaming-execution.md). |

## Out of scope

- **XQuery update, full text and scripting**, and in XQuery 3.1 the static typing feature, plus an XQuery 1.0 mode: not supported (schema import and `validate` are opt-in, see the XQuery 3.1 table); the rest of XQuery 3.1 is supported, see [XQuery 3.1](#xquery-31). The `xquery_invocation` feature of XSLT 3.0 is available through `fn:load-xquery-module` once a host calls `XQueryEngine.Install()`.
- **Schema awareness** (XSD types, validation, `xsl:import-schema`) is implemented as opt-in (default off, untyped processing unchanged); **XSD 1.1** is not supported, and validation of streamed documents is not supported. Known remaining failures and scope: [roadmap](roadmap.md#4-language-and-specification-coverage), [schema-design.md](schema-design.md). Tests that need the schema level are run only by the `--schema` runner level; the default level classifies and skips them.
- **Extension instructions** (EXSLT, vendor extensions), **XML 1.1** and the static typing feature are not planned for now. Host extension functions are supported ([extension-functions.md](extension-functions.md)).
