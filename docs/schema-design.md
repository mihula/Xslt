# Schema awareness and XSD validation: design

Design of the schema support of the library: the `Xslt.Schema` assembly (XSD 1.0 loader, component model, validator), the typed data model and schema-aware XPath in `Xslt.XPath`, the schema-aware XSLT processor and the XQuery `import schema` / `validate` hooks. Schema awareness is **opt-in**: untyped processing is the default and pays nothing for it. The user-level entry points are in the package readme of `Xslt.Schema` ([src/Xslt.Schema/README.nuget.md](../src/Xslt.Schema/README.nuget.md)); the plan for XSD 1.1 is [xsd11-plan.md](xsd11-plan.md). API reference: [XsdSchemaCompiler](api/Xslt.XsdSchemaCompiler.md), [XsdSchemaSet](api/Xslt.XsdSchemaSet.md), [XsdValidator](api/Xslt.XsdValidator.md), [ValidationResult](api/Xslt.ValidationResult.md), [SchemaCatalog](api/Xslt.SchemaCatalog.md), [SchemaSecurityOptions](api/Xslt.SchemaSecurityOptions.md); the area is listed in [api/README.md](api/README.md#schema).

## 1. Scope

### Supported

**XSD 1.0 (Structures and Datatypes)** as the validation language: schema documents from files, URIs, streams, readers or in-memory XML; the full component model; `xsi:type`, `xsi:nil`, `xsi:schemaLocation` / `xsi:noNamespaceSchemaLocation` hints; identity constraints; assessment with PSVI-style annotations; strict, lax and skip validation.

| Host | What it gets |
| --- | --- |
| XPath 2.0 / 3.1 | A schema-aware static context (`StaticContext.WithSchema`): `schema-element()`, `schema-attribute()`, `element(N, T)` with real type derivation, `instance of` / `treat as` / `castable` / `cast` and constructor functions for user-defined atomic, list and union types, typed atomization (`fn:data`), `fn:nilled`, `fn:id` / `fn:idref` / `fn:element-with-id` driven by ID/IDREF types, `fn:deep-equal` of typed nodes, `fn:json-to-xml` with `validate`, `fn:analyze-string` with a typed result |
| XSLT 2.0 / 3.0 | `xsl:import-schema` (namespace, `schema-location`, inline `xs:schema`), `xsl:validate`, the `validation` and `type` attributes and `default-validation` on all constructing instructions, `input-type-annotations`, schema types in `as`, patterns with schema kind tests, typed modes, `type-available`, `system-property('xsl:is-schema-aware')`, `xsl:evaluate schema-aware`, validated source documents and result documents, the XTSE15xx/XTSE16xx/XTTE15xx error families |
| XQuery 3.1 | `import schema` and `validate { }` against a host-supplied `XsdSchemaSet` (location hints are parsed but not read) |

### Not supported

| Excluded | Why |
| --- | --- |
| XSD 1.1 (assertions, `xs:alternative`, open content, `xs:override`, `notQName`) | Opt-in later work: [xsd11-plan.md](xsd11-plan.md). The engine already has `StaticContext.Xsd11` for the value and regex rules that differ in XSD 1.1 |
| Static typing (the XQuery/XPath `staticTyping` feature) | Needs static type inference for the whole expression language; independent of schema awareness |
| Validation of a streamed source without a tree (Planned: SC10) | The streaming cursor and the posture analysis are not schema-aware. `StreamNode` is untyped |
| Schema conversion (DTD, RELAX NG), `xs:appinfo` processing, a general PSVI API | Only what the XDM needs is exposed: type annotation, nilled, validity, ID/IDREF, defaults inserted |

## 2. Architecture

### Where the code lives

The split follows the dependency direction. XPath needs types at run time; the XSD parser and validator need the cast code and the regex translator of `Xslt.XPath`.

1. **`Xslt.XPath` (`Schema/` abstractions).** Small interfaces only: `ISchemaType` (name, kind, variety, content kind, base type, primitive tag, list item and union member types, `TryValidate`, `IsDerivedFrom`), `ISchemaElementDecl`, `ISchemaAttributeDecl`, `ISchemaContext` (lookup of types and declarations by QName, namespace membership), the optional capability `ISchemaNodeValidator` (used by XQuery `validate`), and `BuiltInSchemaContext`, which wraps the built-in type tables so that `StaticContext.Schema` is never null. Annotation storage in the XDM, typed atomization and the schema-aware branches of the sequence-type machinery live here. XPath code only ever sees the interfaces.
2. **`Xslt.Schema` (references `Xslt.XPath` only).** The component model, the XSD loader (`XsdSchemaCompiler`), the compiled content models, `XsdSchemaSet`, the validator (`SchemaValidator`, `XsdValidator`) and the error catalogue. `Xslt.Transform` references it; `Xslt.XPath` does not.

*Why two assemblies:* putting the XSD machinery into `Xslt.XPath` would load a large amount of code into every consumer and give the XPath assembly the resolver and `System.Xml` loading policy it deliberately lacks; a project below `Xslt.XPath` could not validate simple types with the existing cast code and XPath would not see the types.

### Component model

`XsdSchemaSet` is immutable, thread-safe, compiled once and shared like `XsltExecutable`. It holds simple types (atomic restriction, list, union; all XSD 1.0 facets), complex types (empty, simple, element-only, mixed; extension and restriction; abstract, block, final), global and local element and attribute declarations (nillable, default, fixed, abstract, substitution groups), attribute uses and groups, model groups and particles, wildcards, identity constraints and notations. The built-in simple types are shared singletons whose value spaces use the existing cast code. Validating a value of a user-defined atomic type is: whitespace normalization, lexical parse by the base type, then the facets in order. The `pattern` facet uses an XSD-mode regex translation.

Compilation checks the schema-component constraints (`src-*`, `cos-*`, `*-props-correct`) and compiles every complex type's content model into a deterministic automaton with counters (unique particle attribution by construction, `xs:all`, wildcard overlap, element declarations consistent). Complex types leave the loader with their effective content (inherited particle, attribute uses and wildcard). Derivation-OK checks for restriction are implemented against what real schemas use and reject clear violations.

### Loader, catalog and security

`XsdSchemaCompiler` exposes `Load(Uri | Stream | XmlReader)`, `Add(XElement | XDocument)`, `LoadNamespace(ns)` and `Compile()`, which returns a `SchemaCompilationResult` (a best-effort `XsdSchemaSet` plus `SchemaDiagnostic`s with code, severity, URI and line; `GetSchemaOrThrow()`). `import`, `include` and `redefine`, chameleon include and circularity are handled by the loader. `SchemaCatalog` redirects locations and supplies namespaces (OASIS catalog files are readable). `UseFullChecking()` installs the complete simple-type and complex-type checking packages.

Security: `SchemaSecurityOptions` mirrors the file and network rules of `SecurityPolicy` (a DOCTYPE in a schema document is prohibited by default, file access is relative to the referring document, network access is off, a denial is `XSEC0001`; a host `Resolver` is trusted). `SchemaSecurityOptions.From(SecurityPolicy)` projects a policy. `XsdSchemaCompiler.Cancellation` (a `CancellationToken`, default none) stops `Load` and `Compile` with `XSEC0004`; it is polled while documents are read, before each document is processed and between components, and costs nothing without a token. `XsdValidator` does not poll the token.

### Validator

`SchemaValidator` is a push state machine (`StartDocument`, `StartElement`, `NamespaceDeclaration`, `Attribute`, `Characters`, `Comment`, `ProcessingInstruction`, `EndElement`, `EndDocument`) independent of any tree. The start tag closes implicitly with the next event, so `xsi:type` and `xsi:nil` may arrive after other attributes and a result-sink wrapper needs no extra event. `BeginSubtree(mode, type?, declaration?)` governs the next root-level element (`xsl:validate`, `validation=`, `type=`); `ValidateAttribute` assesses one stand-alone attribute. Output is the assessed stream `IValidatedContentSink` (element start with final attribute list, annotations, typed values and defaults; element end with validity and typed value); `XdmTreeSink` builds an annotated `XdmDocument` from it.

`XsdValidator(schemas, options)` offers three drivers: (a) `Validate(XmlReader | string | Stream | XDocument | XElement, ...)` for source text; (b) `Validate(XdmNode, mode?, type?, ...)`, which re-validates an XDM tree into a new annotated tree (the source is untouched); (c) `CreateValidator(sink)` for push use. An instance is thread-safe; compiled content models are cached per `XsdSchemaSet`. `ValidationResult` carries `Validity`, `Errors` (outer `cvc-*` id, inner datatype id, path such as `/a/b[2]/@id`, line and column) and `Warnings`. `SchemaValidatorOptions`: `Mode`, `AllowSchemaLocationHints` (default off; hints are checked with the same read policy, a denial is a warning `XSEC0001`), `Security`, `SchemaResolver`, `BaseUri`, `InsertDefaults`, `StripElementOnlyWhitespace` (leaves whitespace-only text in element-only content out of the built tree, as the data model of a PSVI requires), `IdentityTrackerFactory`, `MaxErrors`.

Rules implemented: element assessment (declaration lookup for the root, matcher for children, strict/lax/skip wildcards, substitution groups, abstract elements), `xsi:type` (Type Derivation OK with `block`, union members, abstract types), `xsi:nil`, attribute uses (required, prohibited, default, fixed, wildcards), simple, empty, element-only and mixed content, default and fixed values, `xs:anyType` / `xs:untyped` as lax mixed content, schema location hints.

**Identity constraints and ID/IDREF** (`IIdentityConstraintTracker`, on by default). The selector/field matcher is the restricted XSD XPath subset (`.`, names, `*`, `p:*`, `child::`, `@a`, `.//`, `|`). A frame per element declaration instance owns one table per constraint; field values are typed and compared in the value space. unique/key/keyref, `cvc-id.*`, and ENTITY (only when a callback is supplied) are checked; the answers mark ID and IDREF nodes in the XDM so `fn:id` works on validated trees.

Errors are `cvc-*` ids (instance) and `src-*` / `cos-*` ids (schema construction); XSLT maps them to the specification's codes (section 4).

### Type annotations and typed atomization

- **Storage.** `XdmDocument.Annotations` is an index per node into a table of distinct types (0 = untyped) plus a nilled bit set. It is `null` for every document built without annotations; `XdmTreeBuilder` allocates it when the first annotated node is added.
- **Typed value.** Recomputed from the string value and the annotation (`ISchemaType.TryValidate` with a prefix resolver from the node's in-scope namespaces): simple types give the value (list: one per item; union: the accepting member; user atomic types are `XsAnnotated`), nilled elements and empty content give the empty sequence, element-only content raises FOTY0012, mixed content and `xs:anyType` give `xs:untypedAtomic`. `XdmNode.TypedValue` keeps the single-value contract (XPTY0004 for none or several); `Atomics.AtomizeInto` appends every value; `AtomizeToSequenceTyped` keeps labels (used by `fn:data` and function conversion), the other entry points drop the label.
- **Untyped fast path.** Every typed branch starts with a null test on the annotation field; untyped documents take the old code path with no extra allocation.
- **Annotated atomic values: the wrapper.** A value of a user-defined atomic type is `XsAnnotated(inner, ISchemaType label)`: `IAtomicValue.Type` answers with the built-in ancestor, `StringValue` with the inner value's, operators work on `XsAnnotated.Unwrap(v)`, and `instance of`, `treat as` and function conversion read the label. *Why not a label field on every atomic class:* that adds 8 bytes to 24 to 32 byte objects (+13 % allocation on sequence-heavy untyped workloads in the spike) for something only schema-aware runs use. The wrapper costs nothing for untyped values and one 32-byte object per annotated value. Its price: code that matches a concrete class (`is XsInteger`) must unwrap first; schema-aware entry points do that once.

### Schema-aware XPath

- **Sequence types.** `SequenceTypeModel` and `AtomicTypes` take an optional `ISchemaContext` (null = built-in). An unresolved atomic type name is looked up in the schema before XPST0051 (atomic and union types; a union matches when a member does; list and complex types are XPST0051 as item types); labelled values test their label through the derivation chain; `element(N, T)` / `attribute(N, T)` compare `T` through derivation with the nilled rule; `schema-element(N)` matches the name or a substitution-group member with an annotation derived from the declared type, nilled only when the declaration is nillable.
- **Parser and checker.** `schema-element` / `schema-attribute` are accepted only by a parser created with a schema-aware context that declares the name; otherwise XPST0008. `schema-attribute(N)` as an abbreviated step takes the attribute axis. An unknown type in `element(N, T)` is XPST0008 (only with a schema-aware context). Cast targets: complex type XPST0051; `xs:anySimpleType`, `xs:anyAtomicType`, `xs:NOTATION` XPST0080; list and union types only from XPath 3.0.
- **Cast, castable, constructors.** User atomic types: cast to the built-in base, validate the canonical lexical form against facets and patterns, label the result; union: from strings the type validates, from other values the first accepting member; list: strings only, several values. Constructor functions `my:T(x)` are looked up after the function library missed, and `my:T#1` works as a named reference.
- **Function conversion.** User atomic and union types: atomization, instance test, `xs:untypedAtomic` cast to the type (a failing cast is XPTY0004; in XQuery FORG0001). A value labelled with a type derived from `xs:NOTATION` is an instance of `xs:NOTATION`; labels are unwrapped before numeric promotion.
- **IDs.** `fn:id` / `fn:element-with-id` on annotated trees use the marks the validator sets (`fn:element-with-id` returns the parent of the ID element, in document order); `fn:idref` returns the nodes of the table.

### Schema-aware XSLT

`XsltCompilerOptions.EnableSchemaAwareness` (default false) switches the behaviour on; `SchemaSet` supplies a compiled `XsdSchemaSet` imported for every stylesheet; `SchemaResolver` is a trusted host hook for schema documents (the namespace-only form uses the pseudo location `urn:x-schema:<namespace>`). Without `EnableSchemaAwareness`, `xsl:import-schema` is XTSE1650, `type` and `validation="strict|lax"` are XTSE1660 and `system-property('xsl:is-schema-aware')` is "no". With it the compiler hands the schema to every XPath static context, so `as`, `instance of`, `cast`, patterns and `xsl:evaluate` see schema types through the XPath machinery; the XSLT layer has no type machinery of its own.

| Area | Behaviour |
| --- | --- |
| `xsl:import-schema` | Run once per compilation and package after the modules are flattened. Forms: namespace only (host `SchemaResolver`), `schema-location` (resolved against the pinned `xml:base`, read under the compilation's access scope), inline `xs:schema`. A schema document that cannot be found is not an error (only a reference to a name that was not imported is: XPST0051 / XPST0008); a located document whose target namespace differs from `namespace` is XTSE0220. Several declarations for one namespace: the highest import precedence wins. The result is `XsdSchemaSet.Merge(host, imported)` (public `Merge`, `ContainsNamespace`). Errors: XTSE1650, XTSE0215, XTSE0220, XTSE0020, XTSE0010; a denied read is XSEC0001 and aborts the compilation |
| Security of imports | The compilation's `SecurityPolicy` is copied into `SchemaSecurityOptions`; every read goes through the `AccessScope`. The read roots are those of `xsl:include`; an `xml:base` resolves a location but never widens what may be read. A host `SchemaResolver` is trusted |
| Types in `as` | `xsl:param`, `xsl:variable`, `xsl:function`, template params and results use `instance of T` compiled with the schema context; an untyped atomic is cast to a user type, a node of an annotated tree is atomized typed; list types are XPST0051 in `as` |
| Patterns | `schema-element(N)`, `schema-attribute(N)`, `element(*,T)`, `attribute(*,T)`, `element(N,T)`, `document-node(schema-element(N))`. Default priority 0.25 for `schema-element` / `schema-attribute` and `element(N,T)`, 0 for `element(*,T)`; a union type matches by atomic member, list members do not |
| `type-available` | True for every in-scope type (built-in or user-defined) with a schema set; every built-in type when schema-aware without imports; the basic list otherwise |
| `is-schema-aware` | "yes" only when `EnableSchemaAwareness` is true and a schema set exists (host set or `xsl:import-schema`) |
| `xsl:evaluate` | Sees the schema only with `schema-aware="yes"` (an attribute value template, default no); otherwise user types are XPST0051 (XTDE3160) |
| `input-type-annotations` | `strip` removes the annotations of the initial source tree (a copy sharing the node arrays); `preserve` and unspecified keep them |
| Typed modes | `typed="strict"` accepts annotated elements and attributes (and other node kinds) when a schema set exists; XTTE3100 / XTTE3110 / XTSE3105 per the specification |
| Typed atomization callers | AVTs, `xsl:value-of`, sort keys, keys and grouping keys take the typed path for annotated nodes (lists, nilled) and the untyped line otherwise |

### Dynamic validation of XSLT

With `EnableSchemaAwareness`, `type`, `validation="strict|lax|preserve|strip"` and `default-validation` work on `xsl:element`, `xsl:attribute`, `xsl:copy`, `xsl:copy-of`, `xsl:document`, `xsl:result-document`, `xsl:source-document` and literal result elements; `xsl:validate` is XSLT 3.0 only.

- **Effective validation** is parsed once per instruction at compile time (`ValidationSpec`): `type` (looked up in the in-scope schema; XTSE1520, XTSE1530; validation is then "strict against that type"), else `validation`, else the innermost `default-validation` in the module (strip when none; `xsl:source-document` ignores the default). `default-validation` permits only preserve and strip; other values are XTSE0020. An unprefixed type name is resolved with the effective `xpath-default-namespace`.
- **Decorators.** The instruction compilers return the unchanged instruction unless a validation spec exists; otherwise a decorator wraps it (`ValidatedElement`, `ValidatedAttributeInstruction`, `ValidatedCopy`, `ValidatedCopyOf`, `ValidatedDocument`, `ValidatedSourceDocument`). No instruction class gained a field, so stylesheets without validation compile identically.
- **`ValidatingSink`** builds the element (or the children of a document node) in a private `TreeSink` (namespace fixup happens before assessment), validates through `XsdValidator.Validate(XdmNode, mode, type)` on completion and delivers the annotated result. One budget tick per validation.
- **Annotation transport.** `IResultSink.ElementType` / `TypedAttribute` are default no-op interface members; `AnnotatingTreeSink` (only for schema-aware compilations) and `AnnotatingFinalResultSink` keep them. An element keeps its annotation only when all its ancestors are typed, so content under an element that strips is untyped and a validated root element stays typed.
- **strip / preserve.** strip (the default) drops annotations (elements `xs:untyped`, attributes `xs:untypedAtomic`), also for the content a stripping constructor builds. preserve keeps the annotations of the nodes the content implicitly copies; a new element of `xsl:element`, a literal result element or `xsl:copy` of an element is annotated `xs:anyType`; preserve on `xsl:attribute` is strip. The built-in `deep-copy` and `shallow-copy` rules are preserve rules. The implicit document node of a variable without `as` and `select` preserves annotations.
- **strict / lax / type.** The constructed element is validated as a subtree root: strict needs a top-level declaration (or `xsi:type`), lax validates what it can and reports only invalidity, `type` forces the named type. Element-level validation ignores ID/IDREF and entity errors (the element is not a validation root) but reports identity constraints; defaults are inserted.
- **Documents.** `xsl:document`, `xsl:copy` / `xsl:copy-of` of a document node, `xsl:result-document` and `xsl:source-document` validate the document node: exactly one element child and no text children (XTTE1550), then ID/IDREF and identity constraints (XTTE1555; for `xsl:result-document` identity constraints are XTTE1510).
- **`xsl:validate`.** The content must produce one element or document node (XTTE1550); strict by default; strip returns an untyped copy, preserve the node as is. Without `EnableSchemaAwareness`: strict and `type` are XTSE1660, strip, preserve and lax are accepted and do nothing.
- **Error mapping** (the specification's codes): XTTE1510 strict invalid; XTTE1512 strict with no matching top-level declaration; XTTE1515 lax invalid; XTTE1540 `type` invalid; XTTE1545 attribute against a QName/NOTATION-derived type; XTTE1535 complex `type` on a copied attribute; XTTE1550 document shape or `xsl:validate` content; XTTE1555 document-level ID/IDREF and identity constraints; XTTE0950 namespace-sensitive content copied without its namespaces; XTSE0020, XTSE1505, XTSE1520, XTSE1530 for bad attribute values. `xsl:import-schema namespace="http://www.w3.org/XML/1998/namespace"` without a document finds a built-in schema for `xml:lang`, `xml:space`, `xml:base`, `xml:id`. Validation errors are ordinary dynamic errors, catchable by `xsl:try`; an access denial keeps its XSEC code and is not catchable (nothing in the validation path raises one: location hints stay off and no resolver is called).

### XQuery

`import schema` is accepted when the parser has a schema-aware context (`XQueryParser.ParseModule(query, ns, schema)`; `XQueryCompiler` passes `StaticContext.Schema`; library modules and `fn:load-xquery-module` inherit it): it binds the prefix or the default element namespace, XQST0058 for the same namespace twice, XQST0059 when the schema does not know the namespace (`ISchemaContext.HasNamespace`). `validate { }` (strict, lax, `type T`) goes through `ISchemaNodeValidator`, implemented by `XsdSchemaSet`: the operand must be one document or element node (XQTY0030), invalid is XQDY0027, strict without a declaration XQDY0084, unknown type XQST0104. Without a schema-aware context `import schema` is XQST0009 and `validate` is XQST0075.

### Error codes

`SchemaErrors` is one static table (code, family, spec, message template). Families: XSD validity `cvc-*` and schema construction `src-*` / `cos-*` / `*-props-correct` as string ids (no W3C code space exists; the ids follow Xerces and Saxon and are asserted only in unit tests); XSLT XTSE1505..1660, XTSE0215/0220, XTTE1510..1555, XTTE0505/0570/0950, XTTE3100/3110, XTSE3105; XPath and F&O XPST0008 and XPST0051 (decided by the schema), XPTY0004, FORG0001, FOTY0012; XQuery XQST0009/0058/0059/0104/0075, XQTY0030, XQDY0027/0061/0084; XSEC0001 and XSEC0004 for denied or cancelled loads.

### Streaming and serialization

Validation by driver (a) needs no tree, so validating a streamed source is possible in principle (Planned: SC10). The posture analysis is not schema-aware; the two schema kind tests map to element/attribute types and the streaming plan builder does not stream them. Serializers do not depend on annotations; `xsl:result-document validation=` and `type=` validate before serialization. `xs:QName` and `xs:NOTATION` typed values are resolved while the validator still has the namespace context.

## 3. Cost principle and tests

**Zero cost when unused.** Documents built without a schema have no annotation table; the checks added to shared paths are one null test or one type test per atomized item and allocate nothing; `Xslt.Transform` does not load `Xslt.Schema` before something validates (every call into the validator sits in a no-inlining bridge, and the schema members of the compile context and the stylesheet model are typed as `ISchemaContext`); no instruction class or default-path sink gained a field. The gates: the allocation tests of `Xslt.XPath.Tests` (`UntypedAllocationTests`, the streaming live-heap tests), `DefaultPathAllocationTests` in `Xslt.Transform.Tests`, and `quick --compare` of `tools/Benchmarks` with the committed baseline (allocation must not rise; the opt-in off/explicit pair must stay equal). See [benchmarking.md](benchmarking.md) and [process.md](process.md).

**Tests.**
- `Xslt.Schema.Tests`: components, facets per type, content models, derivation, identity constraints, validator, error ids, end-to-end typed XDM with the real loader.
- `Xslt.XPath.Tests/Schema`: a programmatic test double (simple, list, union, simple-content, mixed, element-only and empty types, declarations, a substitution group) and a parameterized label-leak audit that evaluates about 260 expressions with a labelled and a plain value and requires identical results.
- `Xslt.Transform.Tests/Schema` and `DynamicValidationTests`: the three import forms, every error code above, `EnableSchemaAwareness = false` negative tests, patterns, `as`, typed AVT/sort/key, modes, `input-type-annotations`, `xsl:evaluate`, packages, security, every validation construct in 2.0 and 3.0 mode.
- `Xslt.XQuery.Tests`: `import schema` and `validate`, every error code.

**Conformance gates.**
- `tools/XsdTestRunner` runs the W3C XSD test suite (`xsdtests`, located through `$XSDTESTS_PATH` or a sibling folder, results in the ignored `xsd-results/`). It honours the suite's `version` attributes (only tests that apply to XSD 1.0), loads each group's schema with `UseFullChecking`, validates every instance (schema location hints on; `--no-hints` turns them off) and reports per test set and contributor. Buckets: agree-valid, agree-invalid, false-valid, false-invalid, schema-blocked (our loader rejected a schema the suite calls valid), crash, timeout, skipped. `--check-baseline tools/XsdTestRunner/baseline-xsd10.json` fails when a test set's agreement drops; `allowed-skips.txt` lists reviewed exceptions. The baseline file is the authority for the agreement per test set.
- `Qt3Runner --schema` (levels 31 and xq31) and `XsltRunner --schema` (levels 20 and 30) build one `XsdSchemaSet` per test environment (cached by file list), put it into the static context (or `XsltCompilerOptions.SchemaSet`), validate sources marked `validation="strict|lax"` and enable the schema features of the support table. They have their own baselines (`baseline-schema-*.json`); a broken environment schema or invalid validated source is an `env:` skip, never a failure. The default (non-schema) runs and baselines are unaffected. The XSLT runner reports the buckets `SA` (schema-dependent, run), `SB` (needs streaming as well, not run) and `SC` (needs XSD 1.1, not run) and a schema class per test. See [testing.md](testing.md).

## 4. Known limitations

Validator and loader:
- XSD 1.0 only; schema documents that use XSD 1.1 constructs (`xs:assert`, lists in `substitutionGroup`) are rejected, so the W3C tests whose schemas need them (for example the XSLT `catalog-001`) cannot run.
- A keyref whose referenced key is declared on a descendant is not checked (no table in scope); `xsi:nil` on key fields is treated as an absent field.
- A few identity-constraint and Unicode-category corner cases of the pattern engine disagree with the W3C XSD suite; they are visible in the baseline and the reviewed skip list.
- `XsdValidator` does not poll a cancellation token.
- Location hints (`xsi:schemaLocation`, XQuery `import schema ... at`) are off by default or not read; XQuery `import schema` of several location hints for one namespace is not supported.

Typed data model and XPath:
- Typed values are recomputed on every atomization (no memo): a list-typed node is validated again each time it is atomized.
- Extension functions that receive a labelled value directly (not through atomization) may need `XsAnnotated.Unwrap`.
- Casts to some user list and union types (restricted unions, namespace-sensitive unions, a duplicate constructor function XQST0034, NOTATION-derived types in XQuery) and XPTY0117 for declared return types are not complete in the XQuery run.
- `fn:analyze-string` returns the typed result only when the schema-aware context declares `fn:analyze-string-result`; the schema of the functions namespace is not built into every schema-aware context.

XSLT:
- The merged schema set cannot resolve references from an imported schema into the host `SchemaSet`: give such schemas to the host set or import them all through `xsl:import-schema`.
- Imports are not visible to `use-when` or static expressions of the same compilation (only the host set is). `EnableSchemaAwareness` with nothing to import reports `is-schema-aware` "no". `fn:transform` nested stylesheets are not schema-aware.
- List types are XPST0051 in `as`. `xsl:merge-source` and `xsl:stream` do not validate (strict and `type` there stay XTSE1660).
- A validated element is delivered through events: its base URI follows the target and `inherit-namespaces="no"` of the validated element is not kept. Copies made through events keep annotations; the ID marks of a `validation="strip"` copy are dropped.
- `xsl:copy-of validation="lax"` of a node without a declaration annotates nothing (`xs:untyped`) where the specification says `xs:anyType` / `xs:untypedAtomic`. A later `xsl:attribute` of the same name in one start tag keeps the annotation of the first in a tree sink that records annotations.
- A QName in `xsi:type` of a constructed element resolves against the namespaces of the constructed tree only (a prefix removed by `exclude-result-prefixes` does not resolve).
- With `typed="strict"` a name test of an element pattern is not treated as an implicit `schema-element(N)`; XTSE3070 compares declared types textually, so equivalent union types declared in two packages may be reported as different.
- The XSLT test suite disagrees with the specification text for `import-schema-137` (the processor raises XTTE1512, the test expects XTTE1510) and `import-schema-203` (the test expects a placeholder code, the processor raises XTSE0220); these are documented exceptions.

## 5. Planned

- **SC10 streaming validation:** drive the validator by the streaming cursor (no tree), `xsl:source-document validation=` over the cursor, and a decision how the posture analysis treats typed `schema-element()` tests. Deferred: it only pays off together with a streaming execution that covers the shapes hosts use ([streaming-execution.md](streaming-execution.md)).
- **SC12 XSD 1.1:** [xsd11-plan.md](xsd11-plan.md).
- The static typing feature remains out of scope.
