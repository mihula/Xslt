# XPath implementation notes

Detail document behind [spec-coverage.md](spec-coverage.md): the coverage matrix there says what is available per specification; this page holds the details of the XPath 2.0 mode (grammar, axes, operators, types), the XPath 1.0 compatibility mode, the regular-expression translation and the known deviations. XPath 3.1 additions are described in [spec-coverage.md](spec-coverage.md) and, for the design, in [architecture.md](architecture.md#language-versions-and-function-modules). Test results are in [qt3-status.md](qt3-status.md) (generated, XPath 2.0 scope) and [testing.md](testing.md).

"Supported" means implemented and exercised by the unit tests; the QT3 verdicts are in the generated report.

## Version modes

`StaticContext.LanguageVersion` (`XPath20` default, `XPath30`, `XPath31`) selects the language level of an expression; it is part of the compiled `XPathExpression`, so 2.0 and 3.x expressions coexist in one process. The parser reads only the `LanguageFeatures` flags of the context it is given. The function library follows the level (`FunctionLibrary.ForVersion`: `Default20` is the 2.0 table, `Default31` adds the later modules). Everything below this heading describes the **XPath 2.0 mode**, which stays strictly 2.0: 3.x syntax (`let`, `!`, `||`, `=>`, inline functions, maps, arrays, `?`) is XPST0003 and 3.x functions are XPST0017 at level 20 (`tests/Xslt.XPath.Tests/VersionModeTests.cs` holds one negative test per row).


## Grammar

| Feature | Status | Notes |
| --- | --- | --- |
| Literals: integer, decimal, double, string | Supported | A string uses doubled quotes (`'it''s'`). There are no entity or character references (`'&amp;'` is the five characters `&amp;`), as in XPath 2.0. |
| Integer literal beyond `long` | Supported | An arbitrary-precision `xs:integer` (`XsBigInteger`). |
| Comments `(: ... :)` | Supported | Nested comments work. |
| Variable references `$name` | Supported | Prefixed names are resolved through the static namespaces. |
| Parenthesised expressions, empty sequence `()`, comma operator | Supported | |
| Context item `.` | Supported | XPDY0002 when absent. |
| Function calls | Supported | Arity is checked at compile time (XPST0017) by `XPathExpression.Compile`. |
| Path expressions: `/`, `//`, relative paths, expression steps (`E1/E2`) | Supported | `//` is expanded to `descendant-or-self::node()`; the evaluator folds `//name` into `descendant::name`. Mixed node/atomic step results raise XPTY0018. |
| Predicates on steps and on filter expressions | Supported | A single numeric result is a positional test. |
| `for $a in ..., $b in ... return` | Supported | |
| `some` / `every` ... `satisfies` | Supported | |
| `if (..) then .. else ..` | Supported | |
| Range `to` | Supported | Lazy `RangeSequence` internally. |
| `instance of`, `treat as` | Supported | See [types](#types). |
| `cast as`, `castable as` | Supported | See [types](#types). |
| `union`, `\|`, `intersect`, `except` | Supported | Results in document order without duplicates. |
| Unary `+` / `-` | Supported | |
| Name tests: `name`, `*`, `prefix:*`, `*:local` | Supported | Prefixes are resolved at parse time. Unprefixed element names use `DefaultElementNamespace`; unprefixed attribute names are in no namespace. |
| Kind tests: `node()`, `text()`, `comment()`, `processing-instruction(target?)`, `document-node()`, `element(name?)`, `attribute(name?)` | Supported | The inner `element(...)` of `document-node(element(...))` and the optional type annotation of `element(n, T)`/`attribute(n, T)` are parsed and ignored. `schema-element(n)` / `schema-attribute(n)` are parsed far enough to report an unbound prefix (XPST0081) and then the missing declaration (XPST0008): this engine is not schema-aware. |
| Namespace axis `namespace::` | Supported (built-in trees) | Namespace nodes are created on demand from `XdmNode.InScopeNamespaces()` (`NamespaceNode`): name = prefix (the default namespace has an empty name), string value = URI, identity = (element, prefix), document order after the element and before its attributes and children. Name tests on this axis are prefixes (no default element namespace applied). Empty for non-elements and for non-`XdmNode` implementations. |
| `typeswitch`, XQuery constructors | Not supported in XPath (XQuery is in progress in `Xslt.XQuery`, see [roadmap](roadmap.md#xquery)) | XPST0003 (`let`, `!`, `||` and the other 3.x constructs are accepted at levels 30 and 31 only). |

NCNames in the lexer follow the XML 1.0 Fifth Edition `NameStartChar` / `NameChar` productions (without `:`), not the .NET letter classes: `µ` (U+00B5), `×`, `÷`, `←` are XPST0003 (QT3/XSLT `error-XPST0003o`), `·`, combining marks and supplementary-plane letters are accepted inside a name. A lone surrogate is not checked.

A lone `/` followed by a name or `*` starts a step, as the XPath 2.0 grammar requires. So `/ is /`, `/ union /`, `/ * 2` and `/ instance of document-node()` are syntax errors (XPST0003). Parenthesise the slash: `(/) is (/)`, `(/) instance of document-node()`.

## Axes

| Axis | `XdmNode` (tree) | `StreamNode` (streaming) |
| --- | --- | --- |
| child, descendant, descendant-or-self, self | Yes | Yes (forward-consuming) |
| attribute | Yes | Yes (current element only) |
| parent, ancestor, ancestor-or-self | Yes | Yes (from the ancestor stack) |
| following-sibling | Yes | Yes (forward-consuming) |
| following, preceding, preceding-sibling | Yes | XTSE3430; use `Materialize()` |
| namespace | Yes (built-in trees) | No (XTSE3430) |

Reverse axes deliver nodes in reverse document order; the evaluator re-sorts path results into document order. See [streaming.md](streaming.md) for the streaming rules.

## Types

Atomic types supported in `instance of`, `cast`, `castable` and constructors (`xs:` namespace): the primitive types (`string`, `boolean`, `decimal`, `float`, `double`, `duration`, `dateTime`, `time`, `date`, the Gregorian types, `hexBinary`, `base64Binary`, `anyURI`, `QName`), `untypedAtomic`, the derived integer types, the derived string types and the duration subtypes (`dayTimeDuration`, `yearMonthDuration`). Not supported: `xs:NMTOKENS`, `xs:IDREFS`, `xs:ENTITIES` (list types), `xs:NOTATION`, user-defined and schema types.

| Item | Status |
| --- | --- |
| Derived string types | Values are `XsString` instances carrying an `XsType` tag (the derived integers work the same way), so every string function, comparison and `distinct-values` treat them as strings. Casting applies the whitespace facet and checks the lexical space (`xs:language` pattern; `XmlConvert.VerifyName` / `VerifyNCName` / `VerifyNMTOKEN`); an invalid value is FORG0001. |
| Unknown type names | `7 instance of xs:nosuch` is XPST0051 at compile time (`XPathExpression.Compile`), or at evaluation time through `XPathEvaluator.Evaluate(string, ...)`, which skips the checker. |
| `xs:integer` range | Unbounded: `long` on the fast path, `XsBigInteger` beyond 64 bits. |
| `xs:decimal` range | Unbounded and exact for literals, casts, `+ - * mod idiv`, comparison and rounding; held as `System.Decimal` when it fits (28 digits), otherwise as `BigInteger` and scale. `div` keeps 28 significant digits. Casts from `xs:double`/`xs:float` stop at the `System.Decimal` range (FOCA0001). |
| xs:QName casts | A prefixed name is resolved through the dynamic context's namespaces (FONS0004 if unbound). An unprefixed name takes the default element namespace. |
| Kind tests | `element()`, `element(name)`, `attribute()`, `attribute(name)`, `text()`, `comment()`, `processing-instruction()`, `document-node()`, `node()`, `item()`, `empty-sequence()`. |
| Node typing | No schema types today (planned, see [roadmap](roadmap.md#schema-awareness-and-xsd-validation)): elements and attributes atomize to `xs:untypedAtomic`; comments and PIs to `xs:string`. |

## Functions

The function inventory per level is generated from the signature table `src/Xslt.XPath/Functions/Signatures/SignatureData.cs` and registered by the modules under `src/Xslt.XPath/Functions/`; coverage per F&O chapter is in [spec-coverage.md](spec-coverage.md). `local:` is pre-bound but no `local:` functions exist. Collations: the codepoint collation, `html-ascii-case-insensitive` and the UCA URIs (mapped onto .NET culture comparison, see Known gaps); an unknown collation URI is FOCH0002.


## Regular expressions

Regex notes: `RegexTranslator` (cached per pattern+flags) parses the XPath/XSD regular expression with a recursive-descent parser that validates the grammar and emits an equivalent .NET pattern; whatever the XSD grammar rejects is FORX0002 (unescaped `{ } ]`, a quantifier with nothing to repeat or with min > max, `{,n}`, unbalanced parentheses, `(?` constructs (`(?:` non-capturing groups are an XPath 3.0 feature and rejected unless `RegexTranslator.Get(.., allowNonCapturingGroups: true)` is used), unknown escapes, unknown `\p{..}` categories, a back-reference to a group that does not exist or is not closed yet, an unescaped `-` that is neither first nor last in a class (except directly before another range, as in `[a-c-1-4]`, where it is a literal), a `-[` subtraction with no positive group before it, reversed ranges, an empty class). Back-references follow the FO.E24 erratum (`\11` is group 11 only if at least 11 groups have been opened, otherwise `\1` followed by `1`). Character-class subtraction `[a-z-[aeiou]]`, reluctant quantifiers (`*?`, `+?`, `??`, `{n,m}?`) and `\i \I \c \C \w \W \s \S \d \D` (also inside classes) are supported. Flag `x` removes whitespace outside classes before parsing (even inside `\p{ ... }`); `s`, `m`, `i` as specified: `^`/`$` in `m` mode match around `\n` only and `^` does not match after a trailing newline; `i` applies to literals and ranges but not to `\p{..}` categories. Matching is by code point: `.`, negated classes and non-BMP literals and ranges treat a surrogate pair as one character. Non-BMP characters have their Unicode properties: .NET regexes only see UTF-16 code units, so for code points above U+FFFF the translator emits surrogate-pair alternatives (grouped per high surrogate) from the category ranges, and a table supplies the astral blocks (`IsGothic`, `IsMusicalSymbols`, `IsCJKUnifiedIdeographsExtensionB`, `IsTags`, the supplementary part of `IsPrivateUse`, ...). `\p`, `\P`, `\d`, `\D`, `\w`, `\W`, `\s`, `\S`, `\i`, `\I`, `\c` and `\C` all work on whole code points. Category membership (`\p{L}`, `\p{Lu}`, ..., `\p{Cn}`, `\w`, `\d`, also in the BMP) uses static range tables pinned to Unicode 9.0 (`Functions/UnicodeCategoryData.cs`, generated by `tools/gen-unicode-categories.py` from `UnicodeData.txt` 9.0.0 of unicode.org; unassigned code points are `Cn`, `Cs` (surrogates) is not an XSD category, so `\p{Cs}` is FORX0002, as is `\p{LC}`), not the newer tables of the .NET runtime; the W3C `misc/unicode-90` data is Unicode 9.0. The `misc/regex-classes` reference data is Unicode 3.1, 5.2 and 6.0, so categories that changed after 6.0 fail there (see [xslt-support.md](xslt-support.md)). Class subtraction applies to the negated group: `[^cde-[ag]]` is "not c, d, e and not a, g". Flags other than `s m i x` are FORX0001. `\w` is defined as letters, marks, numbers and symbols per the XSD definition, not .NET's `\w`; `\i`/`\c` use `\p{L}`/`\p{N}` approximations of the XML name characters.

## XPath 1.0 compatibility mode

`StaticContext.XPath10Compatibility` (`WithXPath10Compatibility(bool)`, `Builder.XPath10Compatibility()`) switches on the "backwards compatible behavior" of XPath 2.0 for every expression compiled under that context; XSLT uses it for stylesheets with `version` below 2.0. It is off by default, survives all `With...` copies, and reaches the evaluator through the static context of the compiled expression (an explicit `DynamicContext.Static` overrides it). Rules are implemented in `Evaluation/XPath10Compat.cs` and verified against the normative text of the XPath 2.0 Recommendation (Second Edition, 14 Dec 2010, with errata): 3.1.5 Function Calls, 3.2.1 (axes, node tests), 3.4 Arithmetic Expressions, 3.5.2 General Comparisons, 3.6 Logical Expressions, Appendix I.1 (incompatibilities with compatibility mode true), plus the F&O appendix "Compatibility with XPath 1.0" and XSLT 2.0 sections 3.8 and 3.9. Note that the spec section called "Backwards Compatibility" is Appendix I of XPath 2.0, not 3.10.

### Rule checklist

Test names are in `tests/Xslt.XPath.Tests/Evaluation/XPath10CompatibilityTests.cs`. "Yes" means implemented as the text says; every test carries a comment quoting the section.

| # | Spec rule | Status | Test |
| --- | --- | --- | --- |
| 1 | 3.1.5: expected type is a single item or optional single item (`xs:string?`, `node()?`, `item()?`, `xs:integer`, ...): V is replaced by V[1] | Yes for every built-in with a table entry (see 5) | `FirstItemOnly_ForSingleItemParameters`, `IntegerPosition_UsesFirstItem`, `NodeParameters_UseFirstNode`, `Concat_UsesFirstItemOfEachArgument`, `XsConstructor_UsesFirstItem` |
| 2 | 3.1.5: expected type `xs:string` / `xs:string?`: V becomes `fn:string(V)` (empty becomes `""`) | Yes | `StringParameters_ConvertedWithFnString`, `EmptyStringArgument_...` |
| 3 | 3.1.5: expected type `xs:double` / `xs:double?`: V becomes `fn:number(V)` (so empty becomes NaN for a required parameter) | Yes. Deviation fixed: `subsequence` length was left empty, now NaN | `NumericParameters_ConvertedWithFnNumber`, `DoubleParameters_AreConverted` |
| 4 | 3.1.5: conversions apply only when "an argument is not of the expected type"; sequence-typed parameters are never truncated | Yes (table lists single-item parameters only) | `ArgumentsOfTheExpectedType_AreUntouched` |
| 5 | F&O appendix: numeric / numeric? parameters get `fn:number(V)`. The normative 3.1.5 text has no such rule (only `xs:double`), but the W3C XSLT tests (xpath-compat-0302, version-021) expect `round(())` / `floor(())` to give NaN in compatibility mode, and so does the engine now | Yes: first item, non-numeric through `fn:number`, empty becomes NaN (was: stays empty, before 2026-11) | `NumericFunctionsOfEmptySequence_GiveNaN`, `NumericFunctionsOfEmptySequence_StayEmptyInStandardMode`, `NumericParameters_ConvertedWithFnNumber` |
| 6 | Collation and flags parameters (`xs:string`) | Deviation fixed: the third argument of `contains`, `starts-with`, `ends-with`, `substring-*`, `compare`, the flags of `matches`/`replace`/`tokenize`, `normalize-unicode` and `distinct-values` were not converted | covered by the table; `StringParameters_...` |
| 7 | 3.4 step 1-3: atomize, empty operand gives NaN (other operand need not be evaluated), longer sequence keeps the first item | Yes | `Arithmetic_OperandsGoThroughNumber_FirstItemOnly` |
| 8 | 3.4 step 4: an operand that is `xs:boolean`, `xs:string`, `xs:decimal` (including `xs:integer`), `xs:float` or `xs:untypedAtomic` is converted with `fn:number`, i.e. to `xs:double` | Deviation fixed: decimal, integer and float operands were left alone, so `5 div 0` raised FOAR0001 and `1 div 3` was a decimal. Now `5 div 0` is INF, `1 div 3` is `0.3333333333333333`, integer overflow gives a double. Dates and durations are not converted | `Arithmetic_NumericOperandsBecomeDouble`, `..._ResultTypeIsDouble`, `Arithmetic_DateAndDurationOperandsAreNotConverted` |
| 9 | 3.4: unary `+`/`-` use the same operand rules | Yes (same fix as 8) | `UnaryOperators_ConvertNumericToDouble`, `Arithmetic_OperandsGoThroughNumber_FirstItemOnly` |
| 10 | 3.5.2 rule 1: if either operand is a single atomic `xs:boolean`, the other becomes its effective boolean value (multi-item atomic sequence gives FORG0006) | Yes | `GeneralComparison_BooleanOperandUsesEffectiveBooleanValue`, `GeneralComparison_BooleanWithMultipleAtomicsRaisesFORG0006`, `BooleanRule_AppliesOnlyToASingleAtomicBoolean` |
| 11 | Appendix I.1: `true() > number('0.5')` is false even in compatibility mode | Yes (follows from 10) | `BooleanRelationalVsNumber_UsesEffectiveBooleanValue_AppendixI1` |
| 12 | 3.5.2 rule 3: for `<`, `<=`, `>`, `>=` every item of both operands goes through `fn:number` | Deviation fixed: only strings and numbers were converted, so dates and other types kept their 2.0 ordering. Now all types convert (a date becomes NaN, the comparison is false) | `Relational_AllItemsGoThroughNumber`, `GeneralComparison_RelationalOperatorsCompareAsNumbers`, `GeneralComparison_OtherTypesKeepTheStandardRules` |
| 13 | 3.5.2 magnitude rule 1: a numeric item makes both items `xs:double` via `fn:number` (never an error) | Yes | `EqualityMagnitudeRules`, `GeneralComparison_NumberAndStringRules` |
| 14 | 3.5.2 magnitude rules 2-3: untyped vs untyped compares as strings; untyped vs another type is cast to that type (so untyped vs `xs:boolean` casts, FORG0001 on failure); everything else is a value comparison (string vs boolean is XPTY0004) | Deviation fixed: a boolean inside a longer sequence was compared with strings through an invented XPath 1.0 style EBV rule; now it follows the 2.0 rules | `BooleanRule_AppliesOnlyToASingleAtomicBoolean`, `Equality_OtherCombinationsKeepXPath20Rules` |
| 15 | 3.5.2: an empty operand makes any general comparison false | Yes | `GeneralComparison_EmptyOperand_IsFalse` |
| 16 | 3.5.1: value comparisons (`eq` ...) and node comparisons are not affected | Yes | `ValueComparison_IsNotAffected` |
| 17 | 3.6: left-to-right evaluation, the second operand of `and`/`or` is not evaluated (no error) when the first decides; an error in the first operand is raised | Yes (the evaluator short-circuits in both modes) | `LogicalExpressions_ShortCircuit_Section_3_6` |
| 18 | 3.2.1.1: the namespace axis must be supported | Yes (for `XdmNode` trees, see Known gaps) | `NamespaceAxis_IsSupported` |
| 19 | 3.2.1.2: `processing-instruction("name")` with a string literal target | Yes (also valid in 2.0 mode) | `ProcessingInstructionWithStringLiteralTarget` |
| 20 | I.1: number lexical forms: `+5`, `1.0e+3`, `INF`, `-INF` convert; `Infinity`, `-Infinity` give NaN (compat true) | Yes | `StringToNumber_Xpath20Lexical_AppendixI1` |
| 21 | I.1: numbers outside 1E-6..1E+6 serialise in scientific form | Yes | `NumberToString_ScientificOutsideRange_AppendixI1` |
| 22 | I.1: `-x\|y` parses as `(-x)\|y` and raises a type error in compatibility mode | Yes | `UnaryMinusBeforeUnion_IsATypeError_AppendixI1` |
| 23 | I.1: `A < B < C` and `10div 3` are syntax errors; `(A < B) < C` is the rewrite | Yes (parser unchanged) | `RemovedXPath10Syntax_StaysSyntaxError`, `ConsecutiveComparisonRewrittenWithParentheses_Works` |
| 24 | `to`: the operands follow the function conversion rules (spec bug 7424), so the first-item rule applies: `(1 to 5) to (3,4)` is `1 2 3` (QT3 backwards-042). Effective boolean value and predicates: no compatibility rule | Yes (`/r/n to 3` is `1 2 3`; standard mode keeps XPTY0004) | `ToOperator_FollowsTheFunctionConversionRules`, `RangeOperands_UseFirstItem`, `Predicates_NumericIsPosition_OtherwiseEbv`, `Boolean_EffectiveValueOfUntypedAndPredicatesUnchanged` |
| 25 | F&O `fn:round`: half-up, as in 1.0 | Yes | `RoundHalfUp_IsAlreadyTheStandardRule` |

Not covered by compatibility mode, by the spec's own wording:

- User-registered functions and `xsl:function` are not converted by `XPath10Compat` because their signatures are unknown to the library; the normative function conversion rules would apply to them. The compiler must apply rules 1-3 itself for stylesheet functions declared with typed parameters.
- Functions whose parameters are all sequence-typed or not single-item (`count`, `sum`, `string-join` first argument, ...) need no entry.
- The signature table covers every built-in with single-item parameters, including the date/time/duration functions (`fn:dateTime`, `*-from-date/time/dateTime/duration`, `adjust-*-to-timezone`), the QName and namespace functions (`fn:QName`, `resolve-QName`, `*-from-QName`, `namespace-uri-for-prefix`, `in-scope-prefixes`) and `collection`, `trace`, `error`, `sum` ($zero), `min`/`max`/`deep-equal`/`index-of` collation arguments (test: `DateTimeAndQNameFunctions_UseFirstItem`).

### Stylesheet-level behaviour (implemented in `Xslt.Transform`)

XSLT 2.0 sections 3.8 and 3.9 define the stylesheet-level behaviour; it cannot live in the XPath library and is implemented by the compiler (`Compilation/Scope.cs`, `Static/`, see [xslt-architecture.md](xslt-architecture.md#static-analysis)). The list below states what the compiler has to do.

- **Backwards-compatible behavior** (3.8): an element whose `[xsl:]version` is below 2.0 enables it for itself, its attributes and descendants; a `version` of 2.0 or more disables it again for that subtree (the nearest ancestor with `version` wins, including `xsl:stylesheet` itself, literal result elements via `xsl:version`, and `xsl:output/@version` is excluded). Every XPath expression, pattern and attribute value template in such a region must be compiled with `WithXPath10Compatibility()`. In such an expression every call to a function that is not in the standard function namespace and has no implementation must bind to a fallback that raises XTDE1425 only when evaluated (instead of the static error XPST0017); that needs a function library wrapper that answers every non-`fn:` name and arity. Implementations that do not support the mode must raise XTDE0160.
- **XSLT constructs with compat-dependent behavior** (XSLT 2.0 J.1.3 and the cited sections): `xsl:value-of` without `separator` and a `select` of several items uses only the first item (the rest is discarded); an attribute value template or text value template whose value has several items uses only the first (the atomized sequence, first item converted to string); `xsl:number/@value` discards items after the first, replaces an empty sequence by NaN and outputs NaN for a non-numeric first item; `xsl:sort/@select` with several items uses the first item (otherwise a type error); `xsl:call-template` may pass a non-tunnel `with-param` that the template does not declare (XTSE0680 is waived, the parameter is ignored); `xsl:key`: if any `xsl:key` of a name enables the mode, the `use` values and the `key()` argument are cast to strings and compared as strings; a pattern in such a region is evaluated as if its equivalent expression ran with compatibility mode true; `function-available()` returns false for names that only have the fallback error function; with no explicit output method the XML method (not XHTML) is chosen when the first element looks like XHTML (a serializer/compiler concern).
- **Forwards-compatible behavior** (3.9): an element whose `version` is greater than 2.0 enables it. In that region the compiler ignores top-level XSLT-namespace elements that XSLT 2.0 does not allow, ignores attributes XSLT 2.0 does not allow on an element, and for an XSLT-namespace element not allowed in a sequence constructor evaluates its `xsl:fallback` children only (siblings of the fallbacks are ignored; with no `xsl:fallback` child the usual static error applies). This is a stylesheet-structure rule only: it does not turn the XPath compatibility mode on, and this library has no forwards-compatible expression mode.
- `version` below 2.0 and above 2.0 can be combined by nesting (for example `version="1.0"` on a literal result element inside a 3.0 stylesheet region); the compiler therefore carries two independent flags down the tree, not one mode.

QT3 gate: the catalogue has no XP10-tagged tests (no `spec` value mentions XP10; the only dependency is the feature `xpath-1.0-compatibility`, on five tests, four of which are XP30+ and one needs `fn:generate-id`). `Qt3Runner --xp10-compat` runs tests carrying that feature in compatibility mode (still 0 runnable, baseline unchanged), and `--xp10-compat-all` compiles every test in compatibility mode as an informational probe: 14875 pass and 337 differ, all of them tests that expect an XPath 2.0 type error (XPTY0004, FORG0001), division-by-zero error, an integer/decimal result type or the 2.0 empty-sequence result, i.e. differences by design (op-to, op-numeric-*, round-half-to-even, abs, GeneralComp eq/ne). The behaviours are therefore covered by `XPath10CompatibilityTests` (141 cases) against the quoted spec text.


## Known gaps and deviations

| Area | State |
| --- | --- |
| Collation | The codepoint collation, html-ascii-case-insensitive and UCA URIs (see below) are built in; an unknown collation URI is FOCH0002. |
| Derived types and schema awareness | Built-in derived integer and string types are supported (see Types). No user-defined or schema types (planned, see [roadmap](roadmap.md#schema-awareness-and-xsd-validation)), no `schema-element()` / `schema-attribute()` (XPST0008), no type annotations on nodes. |
| Regex | .NET-backed subset translation, see above. `\i`/`\c` follow the XML 1.0 Fourth Edition name tables (derived from `System.Xml.XmlConvert`, BMP only), as the XSD/XPath 2.0 definition says; QT3/XSLT `regex-syntax-xslt20` 0986 and 0987 pass. The general-category data is pinned to Unicode 9.0, the reference data of `misc/regex-classes` is Unicode 3.1, 5.2 and 6.0: all 28 failing tests (`C`, `Cf`, `Cn`, `L`, `Ll`, ..., `Zs`, the categories only; every block test passes) fail because characters were assigned or reclassified since (new letters, U+180E Zs to Cf, U+2308-230B Sm to Ps/Pe, U+00A7/U+00B6 So to Po, ...), and `regex-syntax-xslt20` 0984 (`[\w]`: U+2308/9 were symbols) and 0985 (`[\d]`: Ethiopic digits U+1369-1371 were Nd before Unicode 4.1) likewise. The test stylesheet itself says results depend on the processor's Unicode version. These 30 tests are implementation-defined, not defects; version-pinned tables would need Unicode 3.1/5.2/6.0 data files that are not available offline. |
| URI validity | `fn:resolve-uri` / `fn:collection` accept RFC 3986 references with the lenient treatment of non-ASCII characters (IRIs): control characters, space and `" < > \ ^ ` { \| }` are invalid, so are a second `#` (the fragment may not contain `#`), `[`/`]` outside the authority, a bad percent escape and a colon in the first segment of a relative reference (FORG0002). The `xs:anyURI` cast stays lenient (structure only). |
| Base URI of copied nodes | `XdmNode.BaseUri` is the document's (tree root's) base URI; the `xml:base` walk is done by the XSLT `fn:base-uri` in `Xslt.Transform`, which also keeps a per-tree base URI override for standalone copies (see [xslt-architecture.md](xslt-architecture.md)). |
| UCA collation parameters | `http://www.w3.org/2013/collation/UCA?...` is mapped onto .NET culture comparison: `lang`, `strength`, `caseFirst=upper`, `caseLevel`, `numeric=yes`, `alternate=blanked`/`shifted` (variable elements ignored up to tertiary strength; .NET's symbol class is wider than UCA's `maxVariable=punct`). `backwards=yes`, `normalization`, `maxVariable` and `reorder` are accepted and ignored (QT3 `compare-039`). `starts-with`/`ends-with` with `numeric=yes` no longer throw. |
| `fn:normalize-unicode` | NFC, NFD, NFKC, NFKD and the empty form; `FULLY-NORMALIZED` raises FOCH0003 (optional in F&O; QT3's `cbcl-fn-normalize-unicode-001a`/`006a` expect exactly that). The QT3 runner skips the tests with a `unicode-normalization-form` dependency although the engine passes `K-NormalizeUnicodeFunc-6/7/8`. |
| Case mapping vs Unicode 7.0 | `fn-lower-case-19` / `fn-upper-case-19` (dependency `unicode-version 7.0`, skipped by the runner) differ from the engine only at U+037F / U+03F3, a pair added in Unicode 7.0: the catalog data predates it, the engine follows the runtime's Unicode (`CaseMappingTests`). |
| Namespace axis | Supported only for `XdmNode` trees; the in-scope namespaces are not stored as nodes but materialised by the axis. |
| Static typing | The static check covers function existence/arity, prefix resolution, atomic type names in `cast`/`castable`/`instance of`/`treat` (XPST0051, XPST0080) and, when the static context declares its variables, variable names (XPST0008). XPST0008 for an undeclared variable cannot be detected when the host declares no variable set (the host may bind it at evaluation time): it is then raised at evaluation. There is no static type inference, so XPTY errors are always dynamic. |
| `xs:integer` / `xs:decimal` precision | Unbounded (see Types). |
| Implicit timezone | `Atomics.ImplicitTimezoneMinutes` is a process-wide static (default 0), used only for `XsDate` comparison. `DynamicContext` has no override despite the member's comment. |
| Case mapping | `upper-case`/`lower-case` apply the unconditional one-to-many SpecialCasing mappings (`ß` to `SS`, `ﬃ` to `FFI`, `İ` to `i` + U+0307, Greek and Armenian ligatures; table in `Functions/FullCaseMapping.cs`, generated from SpecialCasing.txt) and the .NET invariant simple mapping for everything else. Locale-specific (az, tr, lt) and context-sensitive (Final_Sigma) rules are not applied. |
| Huge decimal literals | Exact (arbitrary precision). |
| `XPathEvaluator.Evaluate(string, ...)` | Parses only; it skips the static checker, so unknown functions surface at evaluation time. Use `XPathExpression.Compile`. |

## Error codes used

Static (`XPathStaticException`): XPST0003, XPST0008, XPST0010, XPST0017, XPST0051, XPST0080, XPST0081. (`XPathDynamicException` and `XPathStaticException` share the base class `XPathErrorException`.)

Dynamic (`XPathDynamicException`): XPDY0002, XPDY0050, XPST0008 (undeclared variable at run time), XPST0051, XPST0080, XPTY0004, XPTY0018, XPTY0019, XPTY0020, FOAR0001, FOAR0002, FOCA0001, FOCA0002, FOCA0003, FOCH0001, FODC0001, FODT0001, FODT0003, FOER0000, FONS0004, FORG0001, FORG0003, FORG0004, FORG0005, FORG0006, FORX0001, FORX0002, FORX0003, FORX0004.

Streaming: XTSE3430 (not streamable), XTDE3365 (node no longer available).

## Verified examples

```
1 to 5                                  5 items: 1 2 3 4 5
(1,2,3) = (3,4)                         true
(1,2,3) eq 2                            XPTY0004
'10' = 10.0                             XPTY0004
xs:untypedAtomic('10') = 10.0           true
1 div 3                                 0.3333333333333333333333333333 (xs:decimal)
5 div 0                                 FOAR0001
5e0 div 0                               INF
9223372036854775807 + 1                 9223372036854775808
99999999999999999999                    xs:decimal
distinct-values((1, 1.0, '1', 1e0))     1, '1'
round(2.5)                              3
round(-2.5)                             -2
round-half-to-even(2.5)                 2
string(1.0e6)                           1.0E6
string-length('😀')                     1
matches('a','(?i)a')                    FORX0002
(1,2) treat as xs:integer               XPDY0050
$undefined (no static variable set)     XPST0008, raised at evaluation
```