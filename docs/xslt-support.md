# XSLT 2.0 support

What the XSLT processor in `src/Xslt.Transform` supports, which implementation-defined choices it makes, where its limits are, and why the tests it does not pass do not pass. The XPath 2.0 and F&O layer has its own document, [xpath-support.md](xpath-support.md); the design is in [xslt-architecture.md](xslt-architecture.md); the measured conformance (passing, failing and not-run counts per area and test set) is the generated [xslt-status.md](xslt-status.md).

Everything in the first sections was checked against the source, not against intentions: the instruction and declaration lists against `Compilation/InstructionRegistry.cs`, the function lists against the `RegisterFn` calls in `Functions/`, the system properties against `Functions/Xslt/SystemFunctions.cs`.

## Scope

A plain, non-schema-aware XSLT 2.0 processor with XPath 1.0 backwards-compatible mode, serialization (xml, xhtml, html 4.01, text), `xsl:result-document`, `xsl:character-map`, `xsl:function`, grouping, keys, regular-expression instructions, `xsl:number`, decimal formats and the date and time formatting functions. Target: at least 98 % of the XSLT 2.0-applicable tests of the W3C `xslt30-test` suite ("bucket A", see [testing.md](testing.md)); every other bucket A test is documented below.

## Instructions

Registered in `InstructionRegistry` (these are what `element-available()` reports):

`xsl:analyze-string`, `xsl:apply-imports`, `xsl:apply-templates`, `xsl:attribute`, `xsl:call-template`, `xsl:choose`, `xsl:comment`, `xsl:copy`, `xsl:copy-of`, `xsl:document`, `xsl:element`, `xsl:for-each`, `xsl:for-each-group`, `xsl:if`, `xsl:message`, `xsl:namespace`, `xsl:next-match`, `xsl:number`, `xsl:perform-sort`, `xsl:processing-instruction`, `xsl:result-document`, `xsl:sequence`, `xsl:sort`, `xsl:text`, `xsl:value-of`, `xsl:variable`.

Handled by their parent instruction rather than registered: `xsl:when` and `xsl:otherwise` (in `xsl:choose`), `xsl:matching-substring` and `xsl:non-matching-substring` (in `xsl:analyze-string`), `xsl:with-param` (in `xsl:apply-templates`, `xsl:call-template`, `xsl:apply-imports`, `xsl:next-match`), `xsl:param` (templates, functions), `xsl:sort` (also in `xsl:for-each`, `xsl:apply-templates`, `xsl:for-each-group`, `xsl:perform-sort`) and `xsl:fallback`. Literal result elements, attribute value templates and text value templates are of course supported.

`xsl:fallback` is honoured in forwards-compatible mode (`version` above 2.0) and for extension instructions (a namespace in `extension-element-prefixes`: the fallback children, otherwise XTDE1450 at run time).

## Declarations and modules

`xsl:attribute-set`, `xsl:character-map`, `xsl:decimal-format`, `xsl:function`, `xsl:key`, `xsl:namespace-alias`, `xsl:output`, `xsl:param`, `xsl:preserve-space`, `xsl:strip-space`, `xsl:template`, `xsl:variable`; `xsl:include` and `xsl:import` (flattened with import precedence by the module loader, `href="file.xml#id"` selects an embedded module); `xsl:stylesheet` and `xsl:transform` as root, and the simplified stylesheet. `xsl:import-schema` is recognised and rejected (XTSE1650) because the processor is not schema-aware. The standard attributes `use-when`, `xpath-default-namespace`, `default-collation`, `exclude-result-prefixes`, `extension-element-prefixes`, `version`, `xml:space` and `xml:base` are supported on every element where the specification allows them.

## Functions

| Group | Functions |
| --- | --- |
| XSLT 2.0 | `current`, `current-group`, `current-grouping-key`, `key`, `document`, `format-number`, `format-date`, `format-time`, `format-dateTime`, `generate-id`, `system-property`, `element-available`, `function-available`, `type-available`, `unparsed-entity-uri`, `unparsed-entity-public-id`, `unparsed-text`, `unparsed-text-available`, `regex-group` |
| XSLT-aware replacements of F&O functions | `base-uri` (honours `xml:base` per element) and `document-uri`; `doc`, `collection`, `id` and `idref` are the F&O functions, and `doc` and `collection` go through the transformation's document and collection resolvers |
| Extra | `current-output-uri` (XSLT 3.0 function; harmless in 2.0) |
| XPath 2.0 / F&O 2.0 | all of them; 15 212 of the 15 369 in-scope QT3 tests pass, the rest are optional features (see [qt3-status.md](qt3-status.md)) |
| User-defined | `xsl:function` (with `as`, overloading by arity) |

`system-property()` answers `xsl:version` = `2.0`, `xsl:vendor` = `Xslt.Transform`, `xsl:product-name`, `xsl:product-version`, `xsl:is-schema-aware` = `no`, `xsl:supports-serialization` = `yes`, `xsl:supports-backwards-compatibility` = `yes`, `xsl:supports-namespace-axis` = `yes`, `xsl:supports-streaming` = `no`, `xsl:supports-dynamic-evaluation` = `no`, `xsl:xpath-version` = `2.0`, `xsl:xsd-version` = `1.0`; every other name gives the empty string. `function-available('exsl:node-set')` and every other extension function is false.

## Implementation-defined choices

XSLT 2.0 leaves these to the implementation (appendix D of the specification). Choices are collected here from [xslt-architecture.md](xslt-architecture.md), which has the details.

| Area | Choice |
| --- | --- |
| Ambiguous template rule match | The last matching rule in the stylesheet wins (the XSLT 3.0 default); `XsltCompilerOptions.OnMultipleMatch = Fail` raises XTRE0540 instead. The runner sets it from the test's `on-multiple-match` dependency. |
| Collations | The codepoint collation is the default. Built in: the codepoint collation, `html-ascii-case-insensitive` and the UCA URIs (`http://www.w3.org/2013/collation/UCA?...`) mapped onto .NET culture comparison (`lang`, `strength`, `caseFirst=upper`, `caseLevel`, `numeric=yes`, `alternate`; `backwards`, `normalization`, `maxVariable` and `reorder` are accepted and ignored). `xsl:sort` without a `collation` uses `lang` and `case-order` through the same mapping. An unknown collation is XTDE1035 (sort) or FOCH0002. `default-collation` lists are honoured (XTSE0125 when none is supported). |
| Numbering (`xsl:number`, `format-number`) | Format tokens: any Unicode decimal digit family with minimum width, `a`/`A`, `i`/`I` (decimal above 99 999), `w`/`W`/`Ww`, ordinals, the circled and parenthesized digit sequences and Greek alphabetic numbering of the suite; anything else, and numbers out of a sequence's range, use `1`. Languages: English and German complete, Italian ordinals 1 to 10, every other language (and an empty `lang`) falls back to English. Ordinals follow the "inflection" and the "CLDR" naming schemes. |
| Decimal arithmetic | `xs:integer` is 64-bit, `xs:decimal` is `System.Decimal` (28 digits; the specification demands 18). `format-number` formats from exact digit strings, so the picture can be longer than that. |
| Dates | `format-date`, `format-time`, `format-dateTime`: default language English, default calendar AD; calendars AD and ISO (any other designator falls back to AD with a `[Calendar: AD]` prefix); the fallback language is announced with `[Language: en]`; Monday is day 1; `[W]` is the ISO week of the year, `[w]` applies the ISO rule to the month; the default for `Z`/`z` is `01:01`; fractional seconds round half to even; timezone names fall back to the numeric form; names are abbreviated to the longest conventional abbreviation that fits the width. Negative years, years above 9999 and year zero are accepted (XML Schema 1.1 semantics). |
| Indentation | `indent="yes"` writes two spaces per level and a newline after the XML declaration and the DOCTYPE; an element with text children (mixed content) is written without added whitespace. |
| Serialization methods | xml, xhtml, html (HTML 4.01) and text. Method detection from the first element when none is given (`html` in no namespace gives html, in the XHTML namespace xhtml). Version 1.0 principal stylesheets never auto-detect XHTML. |
| Encoding | The result is a .NET string; `encoding` is the label in the XML declaration plus representability: an unrepresentable character becomes a character reference in text and attribute values, and is SERE0008 in comments, PIs and the text method. A byte order mark is written for `byte-order-mark="yes"` only. Legacy encodings work through the code page provider. |
| Character maps and normalization | Maps are applied to the original characters first, `normalization-form` to the unmapped runs only; mapped strings are written verbatim. NFC, NFD, NFKC and NFKD are supported. |
| HTML output | HTML 4.01 rules (void elements, boolean attributes, script/style content unescaped, URI attributes escaped, `<meta http-equiv>` inserted unless `include-content-type="no"`); no HTML5 rules beyond the DOCTYPE and the version check. |
| Result documents | A secondary result goes to the host's `ResultDocumentHandler`; without a handler a `file:` URI is written to disk with the definition's encoding. Errors of serialization (SE*) are raised from `XdmResult.Serialize()`, never from `Transform()`. |
| Base URIs | Handled as text (`System.Uri` misreads `d://tests/`). Every sequence constructor carries its static base URI (module URI adjusted by `xml:base`); temporary trees get it as document base URI; each declaration pins the base URI of the module that contains it. |
| Source documents | `xsl:strip-space`/`xsl:preserve-space` are applied to the initial context tree and to trees from the document resolver; `doc()` without a resolver loads through the XPath default and bypasses space stripping. ID and IDREF attributes are read from the internal DTD subset text (the XDM tree has no DTD data). |
| `unparsed-text` | The host's resolver or `file:` URIs; UTF-8 by default with byte order mark detection; FOUT1170/FOUT1190; results are cached per transformation. |
| Messages | The message handler receives the string value of the message (markup is not delivered); `terminate="yes"` ends the transformation with XTMM9000. |
| `generate-id` | `d<docId>n<index>` (namespace nodes add `ns<prefix>`). |
| Stack depth | Templates recurse on the native stack; `Transform()` runs on a worker thread with a 256 MB stack. |
| Extension elements | None are implemented; they compile to their `xsl:fallback` children or to an instruction that raises XTDE1450 when evaluated. Calls of unknown functions outside the standard namespace in backwards-compatible mode raise XTDE1425 when evaluated. |
| `use-when` | Evaluated without focus; `system-property`, `element-available`, `function-available`, `type-available` are answered from compile-time knowledge; `doc-available` and `unparsed-text-available` are false. |

## Known limits

| Area | Limit |
| --- | --- |
| Schema awareness | None. `xsl:import-schema` is XTSE1650, `type` attributes and any validation other than `strip` are rejected (XTSE1660), and all typed-value behaviour is that of untyped data. Tests that need it are bucket B and are not run. |
| XML 1.1 | Not supported (`undeclare-prefixes` namespace undeclarations are never written; XML 1.1 documents are not read). Bucket B. |
| Streaming | `xsl:stream`, `xsl:mode streamable`, `xsl:merge` and friends are not implemented; every transformation builds the source tree. The streaming cursor of the XPath library is a separate component. Bucket B. |
| XSLT 3.0 | None of it: no `xsl:mode`, `xsl:iterate`, `xsl:try`, `xsl:evaluate`, `xsl:accumulator`, `xsl:package`, `xsl:initial-template` convention, text value templates, `expand-text`, maps, arrays, higher-order functions or XPath 3.x syntax (`!`, `||`, `let`, inline functions). Bucket C. XSLT 3.0 attributes are rejected in 2.0 mode (XTSE0090) or ignored in forwards-compatible mode. |
| Serialization | No `adaptive` or `json` method, no `html-version` or HTML5 rules, no XML 1.1 output. |
| Base URI of copies | The XDM keeps one base URI per document, so a copied element does not retain its own (base-uri-024/046). External-entity base URIs are not tracked (resolve-uri-021). |
| Unparsed entities | Declared in the file the document came from; `xsl:copy-of` of a document node does not carry them. |
| Messages | The handler gets a string, so a test that inspects the markup of a message cannot pass. |
| Extension functions | None (no EXSLT, no `saxon:`); `function-available` is false for them. |
| Unicode data | Character class tests (`\p{..}`, `\w`) follow the .NET Unicode version (16.0 declared in the runner's `SupportTable`), not the version a test was written for. |
| Performance | Unmeasured; the 1 460 `misc/unicode-90` tests are quarantined until the performance phase (the generated documents are 6 to 54 MB). |

## Test runner profile

The runner decides whether an optional dependency of a test is met from `SupportTable.ForXsltTransform()` (`tools/XsltRunner/Applicability.cs`). A test is run when every `satisfied="true"` dependency is met and every `satisfied="false"` one is not. The profile, as measured against what the engine really does:

| Dependency | Value rule |
| --- | --- |
| `supported_calendars_in_date_formatting_functions` | AD and ISO supported; `CB` is not, so `format-date-en-033` (requires `CB` absent) runs |
| `default_calendar_in_date_formatting_functions` | AD |
| `maximum_number_of_decimal_digits` | up to 28 (System.Decimal); tests that need 30, 50, 60 or 101 are not run |
| `unicode-version` | supported when the engine's data (16.0) is at least the requested version; the effect of newer data on the results is documented below (category Unicode data version) instead of hiding the tests |
| `languages_for_numbering` | `en`, `de`, `it` |
| `default_language_for_numbering` | `en` |
| `default_output_encoding` | UTF-8 |
| `default_html_version` | 4 |
| `year_component_values` | negative year, year above 9999 and year zero are all supported |
| `available_documents` | never (no network) |
| `package_version_resolution`, `enable_assertions`, `detect_accumulator_cycles`, `extension-function`, `sweep_and_posture` | never |
| `backwards_compatibility`, `disabling_output_escaping`, `namespace_axis`, `dtd`, `ignore_doc_failure`, `recognize_id_as_uri_fragment`, `additional_normalization_form`, `ordinal_scheme_name`, `combinations_for_numbering`, `unparsed_text_encoding`, `on-multiple-match` | supported (not listed in the profile); tests that require `backwards_compatibility` or `disabling_output_escaping` to be absent are not run |

The runner also loads source documents the way SAX-based processors do (a DOCTYPE turns on DTD validation with errors ignored, so whitespace the DTD declares ignorable is dropped), applies the encoding of an expected result file, and removes the CRLF that a `core.autocrlf` checkout adds to test data (the suite is stored with LF). `assert-xml` follows the catalog schema: the canonical forms are compared, attributes in C14N order, whitespace inside elements and between the nodes of a genuine fragment is content, whitespace around the single document element of a document-like fragment is not.

## Documented failures

<!-- BEGIN documented-failures -->

Generated by `tools/xslt-support-report.py` from `xslt-results/results.csv` and `tools/XsltRunner/known-failures.csv`. Do not edit by hand.

In this measurement 5827 tests pass, 126 bucket A tests fail and 1491 bucket A tests are not run.

### Failing tests by reason category

| Category | Failing tests | Meaning |
| --- | --: | --- |
| Engine bug | 53 | The engine deviates from the specification; to be fixed. |
| Documented engine limit | 11 | A known, documented limitation of the current design (see the sections above). |
| Needs XSLT 3.0 | 17 | The test is marked XSLT 2.0-compatible but uses an XSLT 3.0 or XPath 3.0 feature in the stylesheet. |
| XPath 3.0 syntax in assertions | 6 | The result is fine as far as the runner can tell, but the assertion uses XPath 3.0 syntax that the XPath 2.0 engine used for assertions rejects. |
| Unicode data version | 30 | The expected result depends on the category data of an older Unicode version; .NET uses a newer one. |
| Spec erratum or ambiguity | 4 | The specification text, an erratum or the 2.0/3.0 difference leaves room; the engine chose one reading. |
| Test data issue | 5 | The expected result cannot be produced by a conformant processor, or the test depends on something outside the suite. |
| **Total** | **126** | |

### Bucket A tests that are not run

| Reason | Tests | Meaning |
| --- | --: | --- |
| Optional dependency not applicable | 24 | The test requires an optional feature the engine lacks, or requires one the engine has to be absent (value-aware rules in `SupportTable`). |
| Schema import in the environment | 4 | Schema awareness is out of scope. |
| Packages | 1 | `xsl:package` is XSLT 3.0. |
| Quarantined (skip list) | 1 | Kills or stalls the worker; see `tools/XsltRunner/skiplist.txt`. |
| Not run in this measurement | 1460 | Excluded with `--exclude-set` (the heavy `misc/unicode-90` set). |
| Environment the runner cannot set up | 1 | See the detail text. |

**Optional dependency not applicable**

| Test | Detail |
| --- | --- |
| `as/as-0106a` | dependency: year_component_values=support negative year (absent required) |
| `as/as-0110a` | dependency: year_component_values=support year above 9999 (absent required) |
| `as/as-0111a` | dependency: year_component_values=support year above 9999 (absent required) |
| `as/as-0112a` | dependency: year_component_values=support year above 9999 (absent required) |
| `as/as-0501a` | dependency: year_component_values=support negative year (absent required) |
| `as/as-0801a` | dependency: year_component_values=support negative year (absent required) |
| `as/as-0802a` | dependency: year_component_values=support negative year (absent required) |
| `disable-output-escaping/doe-0177` | dependency: disabling_output_escaping (absent required) |
| `disable-output-escaping/doe-0402` | dependency: disabling_output_escaping (absent required) |
| `error/error-1620a` | dependency: disabling_output_escaping (absent required) |
| `error/error-1630a` | dependency: disabling_output_escaping (absent required) |
| `error/error-FODC0002a` | dependency: ignore_doc_failure (absent required) |
| `format-number/format-number-047` | dependency: maximum_number_of_decimal_digits=60 |
| `format-number/format-number-048` | dependency: maximum_number_of_decimal_digits=60 |
| `initial-template/initial-template-080` | dependency: backwards_compatibility (absent required) |
| `initial-template/initial-template-081` | dependency: backwards_compatibility (absent required) |
| `math/math-3311` | dependency: maximum_number_of_decimal_digits=50 |
| `math/math-3313` | dependency: maximum_number_of_decimal_digits=50 |
| `math/math-3315` | dependency: maximum_number_of_decimal_digits=50 |
| `number/number-0807` | dependency: maximum_number_of_decimal_digits=101 |
| `system-property/system-property-019a` | dependency: backwards_compatibility (absent required) |
| `system-property/system-property-020` | dependency: backwards_compatibility (absent required) |
| `unparsed-text/unparsed-text-2002` | dependency: available_documents=https://www.w3.org/Consortium/mission.html |
| `version/version-031` | dependency: backwards_compatibility (absent required) |

**Schema import in the environment**

| Test | Detail |
| --- | --- |
| `import-schema/import-schema-191` | env: environment imports a schema (unsupported) |
| `type/type-0303` | env: environment imports a schema (unsupported) |
| `xpath-default-namespace/xpath-default-namespace-0501` | env: environment imports a schema (unsupported) |
| `xpath-default-namespace/xpath-default-namespace-0502` | env: environment imports a schema (unsupported) |

**Packages**

| Test | Detail |
| --- | --- |
| `collection/collection-006` | env: packages are not supported |

**Quarantined (skip list)**

| Test | Detail |
| --- | --- |
| `regex-classes/regex-classes-001` | skip-list: exceeds the per-test timeout; slow regex over a huge Unicode class |

**Environment the runner cannot set up**

| Test | Detail |
| --- | --- |
| `id/id-043` | env: environment expression 'parse-xml('<root/>')' failed: XPST0017: XPST0017: Unknown function parse-xml#1 |

### Every failing test

The expected assertion and the actual outcome come from the runner; the reason is the first-pass classification in `known-failures.csv`.

#### Engine bug (53)

| Test | Reason |
| --- | --- |
| `attribute-set/attribute-set-1508` | Whitespace text copied by the built-in rules is missing between the constructed elements (not diagnosed yet). |
| `attribute-set/attribute-set-1509` | Whitespace text copied by the built-in rules is missing between the constructed elements (not diagnosed yet). |
| `attribute-set/attribute-set-1802` | An attribute set sees a local variable of the instantiating template; only global variables are visible there. |
| `avt/avt-1205` | Zero-length text nodes in a function result are not discarded when an attribute value template joins the items (extra spaces). |
| `backwards/backwards-012` | XTTE1020 raised for a sort key sequence in backwards-compatible mode; only the first item must be used. |
| `backwards/backwards-038` | xsl:key/key() in backwards-compatible mode finds nothing (conversion of the use expression). |
| `backwards/backwards-041` | Function-call argument conversion in backwards-compatible mode. |
| `choose/choose-0106` | A QName cast uses the wrong in-scope namespaces (FONS0004) when the same expression runs in different namespace contexts. |
| `construct-node/construct-node-018` | Zero-length text nodes in a sequence must be discarded before the items are joined with a separator. |
| `construct-node/construct-node-019` | Zero-length text nodes in a sequence must be discarded before the items are joined with a separator. |
| `construct-node/construct-node-020` | Zero-length text nodes in a sequence must be discarded before the items are joined with a separator. |
| `date/date-064` | Output of the a.m./p.m. formatting test differs from the expected file (not diagnosed yet). |
| `embedded-stylesheet/embedded-stylesheet-001` | xsl:xpath-default-namespace on an ancestor of an embedded stylesheet must have no effect; the engine applies it. |
| `embedded-stylesheet/embedded-stylesheet-004` | xsl:exclude-result-prefixes on an ancestor of an embedded stylesheet must have no effect; the engine applies it. |
| `embedded-stylesheet/embedded-stylesheet-014` | use-when="false()" on the root element of an included module is ignored. |
| `embedded-stylesheet/embedded-stylesheet-015` | use-when="false()" on the root element of an imported module is ignored. |
| `error/error-0047a` | An initial mode and an initial template together must raise XTDE0047. |
| `error/error-0420a` | XTDE0420 (attribute copied into a document node) is not detected. |
| `error/error-0440a` | XTDE0440 (default namespace node on a no-namespace element) is not detected. |
| `error/error-0440b` | XTDE0440 (default namespace node on a no-namespace element) is not detected. |
| `error/error-0600a` | Wrong error code (XTTE0590 instead of XTTE0600) for a parameter default that cannot be converted. |
| `error/error-0610a` | Wrong error code (XTTE0590 instead of XTDE0610). |
| `error/error-0610c` | Wrong error code (XTTE0590 instead of XTDE0610). |
| `error/error-1160a` | XTRE1160 (fragment identifier of document()) is not raised. |
| `error/error-1270a` | key() without a context node must raise XTDE1270 (XPDY0002 is raised). |
| `error/error-1270c` | key() on a tree whose root is not a document node must raise XTDE1270. |
| `error/error-1370a` | unparsed-entity-uri() without a context node must raise XTDE1370 (XPDY0002 is raised). |
| `error/error-1370b` | unparsed-entity-uri() on a tree whose root is not a document node must raise XTDE1370. |
| `error/error-1380a` | unparsed-entity-public-id() without a context node must raise XTDE1380 (XPDY0002 is raised). |
| `error/error-1380b` | unparsed-entity-public-id() on a tree whose root is not a document node must raise XTDE1380. |
| `for-each-group/for-each-group-085` | Whitespace text in the result around the groups that the expected result does not have (current-group() in a variable; not diagnosed yet). |
| `function/function-0119a` | The attribute required on xsl:param of xsl:function is accepted; XSLT 2.0 must reject it with XTSE0090. |
| `function/function-0120a` | The attribute required on xsl:param of xsl:function is accepted; XSLT 2.0 must reject it with XTSE0090. |
| `match/match-103` | Pattern predicates on a parentless attribute node match more nodes than expected. |
| `match/match-110` | Pattern predicates on a parentless attribute node match more nodes than expected. |
| `match/match-111` | Pattern predicates on a parentless attribute node match more nodes than expected. |
| `match/match-112` | Pattern predicates on a parentless attribute node match more nodes than expected. |
| `match/match-113` | Pattern predicates on a parentless attribute node match more nodes than expected. |
| `math/math-3303` | round-half-to-even on doubles with a precision gives a different value for the sixth row. |
| `math/math-3303a` | round-half-to-even on doubles with a precision gives a different value for the sixth row. |
| `message/message-0304` | Zero-length text nodes in an xsl:message sequence must be discarded before the items are joined. |
| `namespace/namespace-0912` | A variable typed element(p) rejects an element in no namespace constructed under a default namespace (XTTE0570). |
| `number/number-1004` | xsl:number without a context item must raise XTTE0990 (XTSE0010 is raised). |
| `result-document/result-document-0102` | Nodes of a secondary result document do not get its URI as base URI. |
| `select/select-2303` | Zero-length text nodes in a sequence must be discarded before the items are joined with a separator. |
| `sequence/sequence-0132` | Failing type check in xsl:sequence must raise XTTE0570 (XTSE0010 is raised). |
| `strip-space/strip-space-022` | Whitespace-only text under xml:space="preserve" is not preserved as the test expects. |
| `strip-space/strip-space-023` | A whitespace-only initial context text node subject to space stripping must leave no context item (XPDY0002). |
| `type/type-0168a` | Run-time cast of a string to xs:QName must fail with XPTY0004 in XSLT 2.0. |
| `use-when/use-when-0116` | use-when="false()" on the root element of an included module is ignored. |
| `use-when/use-when-0407` | function-available('current') must be false in a use-when expression (the engine reports it). |
| `variable/variable-4802` | Pattern that uses a variable and position()=last() is evaluated wrongly. |
| `whitespace/whitespace-025` | Result of whitespace handling in the test differs from the expected string (not diagnosed yet). |

#### Documented engine limit (11)

| Test | Reason |
| --- | --- |
| `base-uri/base-uri-024` | The base URI of a copied element is not retained (the XDM keeps one base URI per document); documented gap. |
| `base-uri/base-uri-046` | The base URI of a copied element is not retained (the XDM keeps one base URI per document); documented gap. |
| `bug/bug-1402` | The message handler receives the string value of a message; assert-message needs its markup. |
| `docbook/docbook-001` | Needs the extension function exsl:node-set (no extension functions are provided); assertion also uses an EQName. |
| `message/message-0202` | The message handler receives the string value of a message; assert-message needs its markup. |
| `message/message-0312` | The message handler receives the string value of a message; assert-message needs the document node and its elements. |
| `message/message-0403` | The message handler receives the string value of a message; assert-message needs its markup. |
| `resolve-uri/resolve-uri-021` | A processing instruction with its own base URI (external entity) is not supported; documented gap. |
| `unparsed-entity-uri/unparsed-entity-05` | Unparsed entities are not carried over by xsl:copy-of of a document node; documented gap. |
| `unparsed-entity-uri/unparsed-entity-06` | Unparsed entities are not carried over by xsl:copy-of of a document node; documented gap. |
| `version/version-017` | The message handler receives the string value of a message; the second assert-message needs the document structure. |

#### Needs XSLT 3.0 (17)

| Test | Reason |
| --- | --- |
| `backwards/backwards-046` | Uses a template named xsl:initial-template (XSLT 3.0 convention; reserved name XTSE0080 in 2.0). |
| `character-map/character-map-026` | Output method adaptive. |
| `choose/choose-0202` | Uses a template named xsl:initial-template (reserved name XTSE0080 in 2.0). |
| `collations/collations-0128` | Uses xsl:evaluate. |
| `collection/collection-005` | Uses xsl:mode. |
| `disable-output-escaping/doe-0409` | Uses a template named xsl:initial-template (reserved name XTSE0080 in 2.0). |
| `for-each-group/for-each-group-084` | Stylesheet uses the XPath 3.0 simple map operator !. |
| `for-each-group/for-each-group-091` | Uses a template named xsl:initial-template (reserved name XTSE0080 in 2.0). |
| `function/function-0302` | Stylesheet uses the XPath 3.0 string concatenation operator \|\|. |
| `function/function-1902` | Uses the attribute expand-text (XSLT 3.0). |
| `id/id-041` | Stylesheet uses the XPath 3.0 string concatenation operator \|\|. |
| `match/match-248` | Stylesheet uses the XPath 3.0 simple map operator !. |
| `match/match-254` | Stylesheet uses the XPath 3.0 simple map operator !. |
| `output/output-0724` | Uses the attribute html-version of xsl:output (XSLT 3.0). |
| `output/output-0725` | Uses the attribute html-version of xsl:output (XSLT 3.0). |
| `output/output-0726` | Uses the attribute html-version of xsl:output (XSLT 3.0). |
| `system-property/system-property-022` | Uses xsl:evaluate. |

#### XPath 3.0 syntax in assertions (6)

| Test | Reason |
| --- | --- |
| `attribute/attribute-0601` | Assertion uses an EQName (Q{uri}local). |
| `docbook/docbook-002` | Assertion uses an EQName (Q{uri}local). |
| `namespace/namespace-3301` | Assertion uses an EQName (Q{uri}local). |
| `strip-space/strip-space-003` | Assertion uses the XPath 3.0 simple map operator !. |
| `strip-space/strip-space-005` | Assertion uses the XPath 3.0 simple map operator !. |
| `xpath-default-namespace/xpath-default-namespace-0107` | Assertion uses an EQName (Q{uri}local). |

#### Unicode data version (30)

- Expected results come from Unicode 3.1/5.2/6.0 category data; .NET uses newer data.: `regex-classes-003`, `regex-classes-004`, `regex-classes-006`, `regex-classes-007`, `regex-classes-008`, `regex-classes-009`, `regex-classes-011`, `regex-classes-012`, `regex-classes-013`, `regex-classes-014`, `regex-classes-015`, `regex-classes-016`, `regex-classes-017`, `regex-classes-018`, `regex-classes-019`, `regex-classes-020`, `regex-classes-022`, `regex-classes-023`, `regex-classes-024`, `regex-classes-026`, `regex-classes-027`, `regex-classes-028`, `regex-classes-029`, `regex-classes-030`, `regex-classes-031`, `regex-classes-032`, `regex-classes-033`, `regex-classes-036`
- Character class \w tested against Unicode 3.1 data; .NET uses newer data.: `regex-syntax-xslt20-0984`
- Character class tested against Unicode 3.1 data; .NET uses newer data.: `regex-syntax-xslt20-0985`

#### Spec erratum or ambiguity (4)

| Test | Reason |
| --- | --- |
| `for-each-group/for-each-group-068` | Non-transitive grouping example of erratum E25; the result depends on how the erratum is read. |
| `initial-template/initial-template-002a` | XSLT 2.0 knows no parameters for the initial template (XTDE0060); the engine implements the 3.0 behaviour of accepting them. |
| `initial-template/initial-template-003a` | XSLT 2.0 knows no parameters for the initial template (XTDE0060); the engine implements the 3.0 behaviour of accepting them. |
| `namespace/namespace-3005` | Erratum FO.E42 (comparing namespace nodes with deep-equal): the engine raises XTDE0420 for the namespace node with an empty prefix. |

#### Test data issue (5)

| Test | Reason |
| --- | --- |
| `as/as-1303` | Expected result is pretty-printed (indentation inside <out>) that the stylesheet cannot produce. |
| `as/as-1304` | Expected result is pretty-printed (indentation inside <out>) that the stylesheet cannot produce. |
| `attribute/attribute-0004` | Expects the processor-generated namespace prefix p_1; the assertion does not use ignore-prefixes. |
| `format-number/format-number-070` | The test names the initial template main but the stylesheet has no such template. |
| `unparsed-text/unparsed-text-2003` | Needs live access to www.w3.org (http://www.w3.org/Consortium/mission.html) without declaring available_documents. |

<!-- END documented-failures -->

To regenerate this section after a run of the runner (the classification of each failing test is in `tools/XsltRunner/known-failures.csv`; a failing test without an entry makes the script exit with status 2):

```
dotnet build tools/XsltRunner -c Release
dotnet tools/XsltRunner/bin/Release/net10.0/XsltRunner.dll --out xslt-results --exclude-set "misc/unicode-90"
python -I tools/xslt-support-report.py          # --check only verifies that the document is current
```
