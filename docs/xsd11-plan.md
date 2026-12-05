# XSD 1.1 (SC12): task plan

Status: **planned, not started** (owner decision 2026-11-20: plan it as a ready-to-start task; it replaces the earlier "cut for 1.0" wording of [solution-review.md](solution-review.md) 4.5). This document is the breakdown an agent can start from. It does not change any code. Background and the XSD 1.0 design it builds on: [schema-design.md](schema-design.md) (SC0 to SC11, all done). Roadmap entry: [roadmap.md](roadmap.md), section "Next / deferred".

## 1. What XSD 1.1 adds, and what is already there

Already in the engine: `StaticContext.Xsd11` switches the value and regex rules that differ in XSD 1.1 (year 0, regex classes, `xsd-version=1.1` runs of QT3: the 63 XPath-applicable tests that ask for it already pass). The schema assembly (`Xslt.Schema`, about 7,400 lines: loader 2,000, validator 1,740, content models 1,400, simple types 1,100) implements XSD 1.0 only and passes 24,767 agreeing ids of the W3C XSD suite (`tools/XsdTestRunner/baseline-xsd10.json`). It references `Xslt.XPath`, so the XPath 2.0 engine is available for assertions without a new dependency.

What has to be added (the W3C XSD 1.1 test suite groups the same features, see section 3):

| Feature | Where it bites | Size |
| --- | --- | --- |
| Assertions: `xs:assert` on complex types, `xs:assertion` as a facet of simple types (XPath 2.0 `test`, `$value`, `xpathDefaultNamespace`, inheritance and restriction rules) | loader (parse, static check), validator (evaluate over the element subtree with type annotations), XPath seam | large |
| Conditional type assignment: `xs:alternative` in element declarations (type table, XPath 2.0 subset `test` over the attributes of the element, `xs:error` as the type that always fails, interplay with `xsi:type`) | loader, validator (type decided at element start from the attributes), derivation check of the table | medium |
| Open content: `xs:openContent` and `xs:defaultOpenContent` (modes interleave and suffix, `appliesToEmpty`) | content model compiler and matcher, restriction and extension checks | medium |
| Default attribute groups: `defaultAttributes` on `xs:schema` and `defaultAttributesApply` on complex types; attribute `inheritable` | loader, attribute use computation | small |
| Wildcards: `notQName` (including `##defined`, `##definedSibling`), `notNamespace`, new intersection and union rules, relaxed unique particle attribution (a wildcard may compete with an element declaration) | wildcard operations, matcher, restriction check | large |
| `xs:all` relaxations (`maxOccurs` above 1, `xs:all` extension, group references with `xs:all`), substitution groups with several heads, `targetNamespace` on local declarations in restrictions | content model compiler, derivation checks | medium |
| `xs:override` (and the 1.1 rules of `xs:redefine`, chameleon, cycles) | loader (document graph) | medium |
| Datatypes: `xs:anyAtomicType` as a schema type, `xs:dateTimeStamp`, `explicitTimezone` facet, `xs:error` type, the 1.1 variants of `xs:yearMonthDuration`/`xs:dayTimeDuration` as schema types; `xs:precisionDecimal` is **out of scope** (optional datatype; the suite moved its tests to `extra-suite.xml`) | simple types, built-in table | small to medium |
| Identity constraints 1.1: `ref` on `xs:key`/`xs:unique`/`xs:keyref`, `xpathDefaultNamespace` on selector and field, ID/IDREF changes | loader, tracker | small |
| Conditional inclusion `vc:minVersion`/`vc:maxVersion`/`vc:typeAvailable`/`vc:facetAvailable` on schema documents | loader pre-pass | small |
| Version selection: an XSD 1.1 mode on the schema compiler; schema documents that are valid only in one version are rejected in the other | `SchemaLoadOptions`, all of the above | small, cross-cutting |

Out of scope on purpose: `xs:precisionDecimal`, XML 1.1 (`xml11Support` tests, 22 of them, stay skipped with the XML 1.1 reason), the `XSD_1.1` static typing and PSVI extras that no test asks for.

## 2. Effort estimate

The suite and the code size give the following realistic range: **about 21 to 26 agent-days (large, about 4 to 5 weeks of agent work if serialised; 12 to 15 elapsed days if two or three independent packages run in parallel)**, plus the owner's review time. The basis: XSD 1.0 (SC3 to SC6, SC11) was 6 large and several medium packages for 7,400 lines; 1.1 touches the same files (the loader `SchemaCompilation.*.cs`, `ContentModelMatcher`, `SchemaValidator`) with roughly 3,500 to 4,500 new lines plus about as many lines of tests, and the sweeps after the first full 1.1 run (SC11-style) carry the largest uncertainty (planned at 3 days, could double). The estimate excludes `xs:precisionDecimal` and XML 1.1; adding either is a separate package.

Value, to keep it honest: 8 XSLT and 22 XQuery tests in the W3C XSLT and QT3 catalogs depend on XSD 1.1, no host has asked for it, and the feature is opt-in. The plan exists so that the work can start the day a host or the owner wants it, not because the numbers demand it.

## 3. Test suite and gates

**Suite.** The W3C XSD test suite is the same clone the XSD 1.0 gate already uses (`git clone --depth 1 https://github.com/w3c/xsdtests`, default `C:/Projects/_github/xsdtests`, `$XSDTESTS_PATH`, pinned by the suite commit recorded in the baseline). It contains the 1.1 tests in the same catalog: counted by the effective `version` of the test, test group or test set (a script over `*Meta/*.testSet`, 2026-11-20): **1,001 schema tests and 1,300 instance tests are 1.1 only** (IBM 516 + 406, Saxonica 468 + 815, Oracle 9 + 17, Microsoft 6 + 28, W3C working group 2 + 34), 9 + 8 apply to both versions with different expectations, 34 + 65 are 1.0 only, and about 14,400 schema and 25,000 instance tests carry no version and are expected to behave the same in 1.1 (NIST datatypes, Sun, Microsoft, Boeing). Largest 1.1 groups: assertions (IBM `assert`, `assertion` 86 schema tests; Saxonica `Assert` 34), open content (IBM 24, Saxonica `Open` 51), type alternatives (IBM 29, Saxonica `CTA` 44), `Override` (31), wildcards (IBM 17, Saxonica `Wild` 88), identity constraints and ID (IBM 77 + 12 + 13, Saxonica `Id` 32), default attributes (IBM 17). Plus, in the other catalogs, the tests with `XSD_1.1` or `xsd-version=1.1` (8 XSLT, 22 XQuery).

**New gate.** `XsdTestRunner --xsd-version 1.1 --check-baseline tools/XsdTestRunner/baseline-xsd11.json` (the version filter `VersionIncludes10` and `ExpectedOf` become parameters; `allowed-skips-xsd11.txt` lists `precisionDecimal` and XML 1.1 groups). The baseline is written by the orchestrator after the first complete run, per the GH1 rules ("who may refresh baselines" in [process.md](process.md)). It is a per-test id baseline of the same shape as `baseline-xsd10.json`, so the existing gate code applies unchanged.

**Non-regression gates (every SC12 package).** (1) `XsdTestRunner --check-baseline tools/XsdTestRunner/baseline-xsd10.json` must pass: no id may regress, the 1.0 mode must behave byte-identically. (2) `Qt3Runner --schema` and `XsltRunner --schema` baselines (`baseline-schema-*.json`) unchanged. (3) The usual gates of [process.md](process.md) (build with warnings as errors, unit tests, API snapshot and consumer tests, QT3 and XSLT baselines). (4) `quick --compare` for both policies: allocation not higher than the committed baseline; the benchmark has schema-aware scenarios whose numbers must stay byte-identical on the XSD 1.0 path.

## 4. Cost principle (opt-in, zero cost on the 1.0 path)

XSD 1.1 is a mode, not the default: `SchemaLoadOptions.XsdVersion` (`Xsd10` default, `Xsd11`) on `XsdSchemaCompiler`, passed through `XsltCompilerOptions` and `XQueryCompiler` for `xsl:import-schema` and `import schema`. In `Xsd10` mode a schema that uses 1.1 syntax is rejected as today. Rules the packages must keep: new component fields (assertion list, type table, open content, wildcard `notQName` set) are **null for every component of a 1.0 schema** (no allocation, no extra branch beyond a null check on a path that already exists); the content model matcher keeps its current code path when the type has no open content and no `notQName` (verified by the unit tests of the existing matcher and the allocation compare); the assertion evaluator, the XPath subset checker and the subtree builder are created lazily, only when a validated type has an assertion or an alternative; the validator does no extra work per element for a schema without them. The public additions (`XsdVersion` enum and the property) are the only API change and go through the API baseline gate.

## 5. Sub-packages

Sizes: S about 1 to 1.5 agent-days, M 2 to 3, L 3 to 4. Each package ends with the gates of section 3 and reports its 1.1 suite numbers (the baseline is only written by the orchestrator).

| Id | Package | Scope | Depends on | Effort | Gate additions |
| --- | --- | --- | --- | --- | --- |
| SC12a | **Foundation and runner** | `XsdVersion` option and pass-through (schema, XSLT, XQuery options), version-dependent syntax acceptance table in the loader (a 1.1 attribute or element in 1.0 mode is an error as today), `vc:` conditional inclusion pre-pass, `XsdTestRunner --xsd-version 1.1` (version filters, per-version `expected`), `allowed-skips-xsd11.txt`, first full 1.1 run to get the starting numbers; API baseline update (additive) | none | S to M, 1.5 to 2 days | 1.0 gate identical; first 1.1 numbers recorded in the package report |
| SC12b | **Datatypes 1.1** | `xs:anyAtomicType`, `xs:dateTimeStamp`, `explicitTimezone`, `xs:error`, duration subtypes as schema types, facets that changed; the `Xsd11` value rules are reused | SC12a | M, 2 days | ibm date/time/duration/union/list sets, ms DataTypes 1.1 cases |
| SC12c | **Wildcards and content model** | `notQName`, `notNamespace`, `##defined`, `##definedSibling`, new wildcard intersection and union, relaxed UPA (element wins over wildcard), `xs:all` relaxations, several substitution group heads, local `targetNamespace`, restriction and extension checks for these | SC12a | L, 3 to 4 days | ibm wildcard, allGroup, anyAttribute, edcWildcard, substitutionGroup, restrictionOfComplexTypes; saxon All, Wild, Subsgroup, TargetNS |
| SC12d | **Open content and default attributes** | `xs:openContent`, `xs:defaultOpenContent`, modes interleave and suffix, `appliesToEmpty`, inheritance in extension and restriction; `defaultAttributes`, `defaultAttributesApply`, `inheritable` | SC12c (matcher) | M, 2 to 3 days | ibm openContent, defaultAttributesApply; saxon Open |
| SC12e | **Assertions** | parse and statically check `xs:assert` and `xs:assertion` (XPath 2.0 through the existing parser and a checker for the allowed subset), the subtree builder (a small annotated tree of the element, built only for types with assertions, through the existing `XdmTreeSink` seam), evaluation with `$value` for simple types (atomic, list, union), inheritance and restriction rules, errors `cvc-assertion`, `xpathDefaultNamespace` | SC12a | L, 3 to 4 days | ibm assert, assertion; saxon Assert; the XSLT `validation-1301`/`import-schema-164` cases |
| SC12f | **Type alternatives and `xs:error`** | `xs:alternative` table, the restricted XPath subset (attributes of the element only; reuses the checker of SC12e), type selection at element start from the attributes, `xsi:type` interplay, derivation check of the table, `xs:error` type | SC12a, SC12e (shared XPath helper) | M, 2 to 3 days | ibm typeAlternatives, typeAlternativesMixed; saxon CTA |
| SC12g | **`xs:override` and redefine** | document graph rules of `xs:override`, transitive override, cycles, chameleon, 1.1 `xs:redefine` rules | SC12a | M, 2 days | saxon Override; ibm cyclicRedefineIncludeImportOverride |
| SC12h | **Identity constraints and ID** | `ref` on key, unique, keyref, `xpathDefaultNamespace` on selector and field, 1.1 ID/IDREF rules | SC12a | S, 1 to 1.5 days | ibm idIDREF, identityConstraint, xpathDefaultNSonKeyKeyRefUnique; saxon Id; ms IdentityConstraint 1.1 cases |
| SC12i | **Long-tail sweeps** | two sweeps in the style of SC11a to SC11c over the failures of the full 1.1 run: classify each (defect, test disagreement, out of scope), fix defects, record documented exceptions | SC12b to SC12h | L, 3 days (largest uncertainty) | per-group numbers; no 1.0 regression |
| SC12j | **Integration** | `XSD_1.1`/`xsd-version=1.1` handled in the XSLT and QT3 runners (the 8 and 22 tests), `baseline-xsd11.json` and schema baselines refreshed by the orchestrator, [testing.md](testing.md), [process.md](process.md) gate table, [spec-coverage.md](spec-coverage.md), [schema-design.md](schema-design.md) (replace "optional" by the result), [roadmap.md](roadmap.md), package READMEs, a documented sample (`SchemaHost` variant) | all | S, 1.5 days | full gate set once, benchmark compare, sample hosts rebuilt from the packed packages |

**Total: about 21 to 26 agent-days** (sum of the ranges: 1.5 to 2, 2, 3 to 4, 2 to 3, 3 to 4, 2 to 3, 2, 1 to 1.5, 3, 1.5 = 21 to 26).

## 6. Order

1. SC12a first and alone (it fixes the option, the runner and the starting numbers).
2. Then in parallel where files do not collide: SC12b (simple types), SC12c (content model), SC12e (assertions: loader plus validator plus XPath seam), SC12g (override: loader document graph), SC12h (identity constraints). The loader (`SchemaCompilation.*.cs`) is shared: packages that touch it merge one at a time, in the order SC12e, SC12g, SC12c, SC12h, so each rebases on a small diff.
3. SC12d after SC12c; SC12f after SC12e.
4. SC12i after the feature packages are merged (the sweeps need the full run).
5. SC12j last.

The package split follows the process of [process.md](process.md): one worktree per package, the orchestrator merges and refreshes baselines.

## 7. Risks

| Risk | Effect | Mitigation |
| --- | --- | --- |
| The content model matcher is built for 1.0 (UPA enforced at compile time); open content and relaxed wildcard rules change what is a legal ambiguity | SC12c and SC12d are the likeliest to overrun | do SC12c first with the 1.0 matcher kept as the fast path; unit tests per rule before the suite run |
| Assertions need a subtree with annotations while validation is event driven | extra buffering, risk of cost on every validated element | lazy subtree builder only for types with assertions; allocation compare on the 1.0 path |
| The XPath subset of `xs:alternative` is a restricted dialect | false accepts or rejects | a small dedicated checker over the parsed AST, tested against the suite's negative cases |
| Test suite expectations differ per version and per processor (the suite carries `expected` per version, some tests are marked as disputed) | noisy baseline | per-version `expected`, `allowed-skips-xsd11.txt` with a reason per id, reviewed by the owner |
| Merge conflicts in the loader files between parallel packages | rework | the merge order above; one loader-touching package in flight per merge |
| Regression of the XSD 1.0 gate by shared code changes | blocks the merge | every package runs the 1.0 gate; null-by-default component fields |
| Public API growth (`XsdVersion`) conflicts with the API freeze | late breaking change | the option is added in SC12a, additively, before any release |

## 8. Triggers

SC12 does not need a trigger to start (the owner may start it at any time). It becomes more attractive when a host brings schemas that use `xs:assert` or `xs:alternative` (the catalog schema of the XSLT test `catalog-001` already does), when the XSLT and QT3 `XSD_1.1` tests are to be counted in the conformance report, or when an XSD 1.1 comparison with another processor is wanted.
