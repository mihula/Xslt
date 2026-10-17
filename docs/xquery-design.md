# XQuery 3.1: scope, architecture, test strategy and task plan

Design (Q1) for the roadmap item "XQuery". It describes work that is **not implemented**; the engine today has no XQuery front end. Facts were checked against the code at the time of writing; anything not checked is marked *(unverified)*. Counts come from the QT3 catalog (`qt3tests` commit `201a6e4`, 31,821 test cases) and from two runs of `tools/Qt3Runner` (see [Method](#method-of-the-counts)).

## 1. Scope

### In scope

XQuery 3.1 (main module and library modules) on the existing XPath 3.1 core: prolog, full FLWOR, direct and computed constructors, `typeswitch`, `try`/`catch`, string constructors, pragmas, `unordered`/`ordered`, module import, external variables and the context item declaration, query-output serialization (Serialization 3.1 through the existing `Serializer31`), `fn:load-xquery-module` and the XSLT-side hook. Goal: every QT3 test that does not need an excluded feature.

### Out of scope (and why)

| Excluded | QT3 tests affected | Reason |
| --- | ---: | --- |
| Schema import, schema validation (`import schema`, `validate`, schema environments, typed data) | 825 + 62 | No schema-aware engine (same decision as for XSLT) |
| `staticTyping` feature | 29 | No static type inference |
| XQuery 1.0-only tests (`spec` = `XQ10` or `XQ10 XQ30` exactly) | 144 | Target is 3.1; the 1.0 differences are not implemented |
| XML 1.1, XSD 1.0-only, unicode-version, non-codepoint collation, arbitrary precision decimal | 19 + 14 | Same skips as the XPath levels |
| XQuery Update, Full-Text, Scripting, Higher-order extras of 4.0 | 0 | Not part of the QT3 suite (separate suites) |
| `satisfied="false"` on `fn-load-xquery-module` / `serialization` / `fn-transform-XSLT` | 16 | These run only when the feature is absent; they stay in the XPath gates |

`validate`, `import schema` and typed `element(N, T)` tests are therefore skipped by feature; the engine still raises XQST0009 (schema import) and XQST0075 (validate) for scripts that use them.

### Counts (measured)

Of 31,821 test cases, 22,050 run at `--xpath 31` (baseline-31 passes 22,049). **9,406 tests are skipped for XQuery reasons** (first-unsatisfied-dependency reasons of the level-31 run: `dep:spec=XQ10+` 6,742, `XQ30+` 1,367, `XQ31+` 998, `XQ31` 151, `XQ10` 24, other XQ spec forms 36, `fn-load-xquery-module` 84, `xquery-prolog` 3). They split as follows:

| Class | Tests |
| --- | ---: |
| **In scope for XQuery 3.1 (XQuery-only tests)** | **8,292** |
| Out of scope: schema import (feature or schema environment) | 825 |
| Out of scope: XQuery 1.0-only | 144 |
| Out of scope: schema validation / typed data | 62 |
| Out of scope: static typing | 29 |
| Out of scope: XML 1.1, XSD 1.0-only, unicode version, collation, other | 35 |
| `satisfied="false"` (feature present at the XQuery level) | 16 |
| Sum | 9,406 |

Of the 8,292 in-scope tests, 1,083 already pass when the XQuery spec levels are merely enabled (the XPath parser handles the query; 733 of them expect an error, many of those pass by accident through XPST0003, so the true floor is about 350), 6,843 fail, 353 are skipped only because the runner does not implement `serialization-matches` (308) / `assert-serialization-error` (45), and 13 need the `moduleImport` feature flag.

In-scope tests by feature class (disjoint: each test set belongs to exactly one class):

| Class | Test sets | Tests |
| --- | --- | ---: |
| P prolog declarations | `prod-VersionDecl`, `NamespaceDecl`, `DefaultNamespaceDecl`, `BaseURIDecl`, `BoundarySpaceDecl`, `ConstructionDecl`, `ContextItemDecl`, `CopyNamespacesDecl`, `DecimalFormatDecl`, `DefaultCollationDecl`, `EmptyOrderDecl`, `OrderingModeDecl`, `OptionDecl`, `VarDecl*`, `VarDefaultValue`, `FunctionDecl`, `Annotation` | 897 |
| F FLWOR | `ForClause`, `LetClause`, `WhereClause`, `OrderByClause`, `GroupByClause`, `CountClause`, `WindowClause`, `AllowingEmpty`, `PositionalVar`, `ReturnClause` | 613 |
| D direct constructors | `DirElemConstructor`, `DirElemContent*`, `DirAttributeList`, `DirectConstructor`, `Comment` | 636 |
| C computed constructors | `CompElem/Attr/Doc/Text/Comment/PI/NamespaceConstructor` | 444 |
| T other expressions | `TypeswitchExpr`, `SwitchExpr`, `TryCatchExpr`, `StringConstructor`, `ExtensionExpr`, `UnorderedExpr` | 401 |
| M modules | `prod-ModuleImport` 99, `fn-load-xquery-module` 67 | 166 |
| S serialization | `method-*` (xml, html, xhtml, json, text, adaptive) 336, `prod-OptionDecl.serialization` 38 | 374 |
| L long tail | `app-FunctxFunctx` 627, `app-Walmsley`, `misc-JsonTestSuite`, `misc-CombinedErrorCodes`, `fn-*`, `op-*`, `prod-AxisStep`, `prod-GeneralComp`, ... (they use XQuery syntax or a prolog somewhere) | 4,761 |
| Sum | | 8,292 |

Overlapping view (heuristic: regular expressions over the query text, 8,292 tests, a test may need several): direct constructors 3,598; prolog `variable`/`function` declarations 2,744; other prolog declarations 2,005; computed constructors 938; FLWOR beyond `for`/`let` 704; `typeswitch`/`switch`/`try`/string constructor/pragma/unordered 424; serialization 366; modules 197; **no tag at all 1,035** (these need only the XQuery driver; 754 already pass). Direct constructors and prolog variables/functions dominate: they are the critical path, FLWOR and `try`/`catch` are comparatively small.

Expected error-code families among in-scope tests (`<error code>` count): XPST 635, XPTY 429, XQST 346, FOJS 238, XQDY 146, XPDY 84, FORG 68, FOUT 60, FOAR 46, FODT 40, XQTY 38, FODC 26 (71 distinct XQ* codes; most frequent XQST0045 37, XQTY0024 33, XQDY0074 31, XQST0046 30, XQST0070 28, XQDY0054 26, XQST0022 21, XQDY0044 19).

### Method of the counts

(1) Catalog parsed with a script: spec/feature dependencies per test, `<module>`, query text. (2) `Qt3Runner --xpath 31` on the unmodified runner gives the 9,771 skips and the reason table (first unsatisfied dependency only; the reason table in `failures-summary.md` stops at 40 rows, the full `results.csv` was used). (3) A throw-away local patch (not committed) that adds `XQ=31` to `SpecVersions`, enables `fn-load-xquery-module` and disables the prolog/module skips gives the XQuery-level population: tests skipped before and not skipped after (7,926) plus the 353+13 skipped only for runner gaps, which is the 8,292. Environment exclusions (schema environments, non-codepoint default collation) are applied by the runner itself, so they are in the numbers. The class table is by test-set name; the regular-expression overlap view is approximate.

## 2. Architecture

### Facts about the existing code that drive the design

- **Parser.** `Parsing/XPathParser.cs` (1,123 lines): `ParserCore`, `internal sealed`, hand-written recursive descent over a pull lexer (`XPathLexer`, a struct that skips trivia on every `Next()` and can be copied to snapshot a position; it has no seek method). Prefixes are resolved to expanded `QName`s **at parse time** from a mutable `StaticNamespaces`. Syntax is gated by `LanguageFeatures` flags derived from `XPathLanguageVersion` (20/30/31); only seven places compare versions with `==`/`switch` *(grep, not audited)*. The XQuery expression grammar is mutually recursive with the XPath grammar (`ExprSingle` gains FLWOR, `typeswitch`, `try`, constructors; `PrimaryExpr` gains constructors), so it cannot be a wrapper front end.
- **AST.** `Ast/Expr.cs`: immutable `sealed record`s deriving from `abstract record Expr`. Consumers of the whole tree: `XPathEvaluator.Eval` (one `switch`, `default` throws XPST0003 "Unsupported expression node"), the private `Checker` in `XPathExpression.cs` (**no `default` case: unknown nodes are silently accepted, so XQuery nodes need their own static pass**), and in `Xslt.Transform` the pattern compiler and the streaming analyzers (`Pattern.cs`, `Streaming/Analysis/*`). XQuery nodes never reach the XSLT consumers (they only receive XPath-dialect trees).
- **Evaluator.** Eager `ISequence` results; variables are an immutable linked `VarScope` chain in `DynamicContext.Scope`; focus is mutated in place. `SequenceTypeModel.Matches`, `Atomics`, `Coercion` and `FunctionLibrary` are `internal` to `Xslt.XPath`. User functions exist only as `StaticContext.WithFunction(...)` delegates, `InlineFunctionItem` and `IFunctionItemResolver` (XSLT `xsl:function`).
- **Tree building.** `XdmTreeBuilder` has `StartElement/Attribute/Namespace/NoInheritNamespaces/Text/Comment/ProcessingInstruction/EndElement/Complete` and a `StandaloneRoot` option (a parentless element/attribute/text/comment/PI as tree root, root-less `/` raises XPDY0050). Adjacent text is merged. Document order across trees works (`XdmDocument.Id`). Not available in `Xslt.XPath`: namespace fixup, duplicate-attribute detection (XQDY0025), copy-with-new-identity, copy-namespaces modes; those live in `Xslt.Transform` (`FixupSink`, `NodeCopier`) and cannot be referenced from below. `FixupSink` lets the last duplicate attribute win, XQuery needs an error.
- **Errors.** `XPathStaticException` / `XPathDynamicException` carry only the code *local name* and a message (`fn:error` drops the namespace of the code and the value). `try`/`catch` needs `$err:code` as a QName, `$err:description`, `$err:value`, `$err:module`, `$err:line-number`, `$err:column-number`; `Xslt.Transform` already derives `err:value`/location through its own `ErrorCodes`/`SourceLocation` helpers, which should move down to `XPathErrorException` (optional `QName ErrorName`, `ISequence? Value`, source location).
- **Serialization.** `Serialization31/Serializer31.cs` + `SerializationParameters` already implement xml, xhtml, html, text, json and adaptive for `fn:serialize`; query output reuses them.
- **Hooks.** `Evaluation/Hooks.cs`: `ITransformHook` + `TransformHookRegistry.Default` is the pattern for `fn:transform` (installed by `Xslt.Transform`). `fn:load-xquery-module` is registered in `Functions/Misc31/Misc31FunctionsModule.cs` and delegates to `IXQueryModuleLoader` (XQ8; FOQM0006 without an installed engine), its signature is in `SignatureData.cs`.
- **XSLT side, measured.** The W3C XSLT suite has exactly 4 tests (`tests/fn/load-xquery-module`, all accept `FOQM0006` or `XQST0059` through `any-of`; they **already pass** in `baseline-30.json` through the stub) and no test with the `xquery_invocation` dependency (the string occurs once, in the catalog's feature list). The roadmap's "unlocks a few dozen QT3 and XSLT tests" is therefore wrong for XSLT: the real benefit is 67 QT3 `fn-load-xquery-module` tests plus exercising the 4 XSLT tests for real.

### Decision: where the code lives

Two places, split on the internal-access boundary:

1. **`Xslt.XPath` (new `XQuery/` folders, no new dependency).** AST records (`Ast/XQuery*.cs`), parser extension as `partial class ParserCore` files (`Parsing/XQuery/*.cs`, `ParserCore` becomes `partial`), evaluator extension as `partial class XPathEvaluator` files (`Evaluation/XQuery/*.cs`, a `default:` branch in `Eval` delegates to `EvalXQuery`), the node-content builder (`Xdm/Nodes/Construction/`), error value/location on `XPathErrorException`, the query-module hook interfaces. Reason: `ParserCore`, `Eval`, `SequenceTypeModel`, `Atomics` are `internal` and the grammar is recursive; subclassing instead would force a refactor of a 1,100-line sealed class. A new flag set `LanguageFeatures.XQuery*` plus `XPathLanguageVersion.XQuery31` (superset of `XPath31`) keeps XPath 2.0/3.0/3.1 behaviour byte-identical, which the three existing QT3 gates verify.
2. **`Xslt.XQuery` (new project, references `Xslt.XPath` only).** Everything that is a query *program* rather than an expression: `XQueryCompiler`, `XQueryExecutable`, `XQueryOptions`, `QueryModule` (static context per module, prolog processing, function and variable tables, global-variable ordering and cycle detection XQDY0054/XQST0054), `IModuleResolver` + default file/catalog resolver, `XQueryOutput` (serialization from `declare option output:*`), `XQueryModuleHost` (implements the load-xquery-module hook), `XQueryEngine.Install()`. Tests: new `tests/Xslt.XQuery.Tests`. `Xslt.Transform` does **not** reference it; hosts (runners, applications) call `XQueryEngine.Install()`, mirroring `TransformHookRegistry`.

Rejected: a self-contained second parser/evaluator in `Xslt.XQuery` (duplicates about 3,000 lines of XPath grammar and evaluation, and every XPath fix would have to be made twice); a cross-assembly parser subclass (needs the refactor above anyway).

### Pipeline and what each construct needs

```
query text -> XPathLexer (+XQuery tokens) -> ParserCore.ParseModule (prolog + body, or library prolog)
           -> QueryModule (Xslt.XQuery): static context, imports, function/variable tables, static pass (XPST/XQST codes)
           -> XQueryExecutable -> Evaluate(DynamicContext, external variables, context item) -> XdmSequence -> XQueryOutput.Serialize
```

| Area | Design |
| --- | --- |
| **Prolog** | `ParseModule` returns `ModuleAst` (version/encoding, module decl, ordered declarations, body or none). Order rules (XQST0003 for misplaced decls, duplicates XQST0033/0034/0038/0040/0045/0049/0055/0057/0058/0059/0060/0065..0071/0089/0097/0098/0099..0118 families) checked in the parser and the module pass. Namespace and default declarations mutate the parse-time `StaticNamespaces`, which is valid because the grammar puts them before variables/functions. `declare option` stores QName/value pairs; `output:*` options feed serialization, others are ignored (XQST0070 only for reserved prefixes). Declarations carry a `Setter` per kind: base-uri, boundary-space, ordering, empty order, construction, copy-namespaces, default collation, decimal-format (reuses `DecimalFormatScope`/`DecimalFormat`). |
| **Variables, functions, context item** | `declare variable` (internal or `external`, optional default, `as` type, private/public annotations), `declare function` (annotations, `%private`, arity overloads, recursion, forward references: all signatures registered before any body is compiled, via `StaticContext.WithFunction`), `declare context item` (external, `as` type, default value; XPTY0004/XPDY0002). Function bodies run with a `DynamicContext` cloned onto their own module's static context (`CloneWithStatic`). Global variables are initialised on first use in dependency order with a cycle check. External variables are supplied through `XQueryExecutable.Evaluate(..., externals)`. |
| **FLWOR** | New AST: `Flwor(Clause[] clauses, Expr Return)` with `ForClause(var, type, allowingEmpty, positionalVar, in)`, `LetClause`, `WhereClause`, `GroupByClause(specs with collation)`, `OrderByClause(stable, specs: modifier, empty greatest/least, collation)`, `CountClause`, `WindowClause(tumbling/sliding, start/end conditions with current/previous/next/position variables, only end)`. Evaluated as a stream of tuples (`Tuple` = immutable `VarScope` chain plus group state); `group by` re-binds non-grouping variables to the concatenation of the group (XQDY0094/XPTY0004 on non-atomizable keys), `order by` is a stable sort on atomized keys using the collation machinery already used by `fn:sort`/`xsl:sort`. The existing XPath `For`/`Let` nodes stay for the XPath dialect; in XQuery mode the parser emits `Flwor` for any clause sequence, so there is one semantics. |
| **Direct constructors** | In `ParsePrimary`, `<` followed by a name start switches to character-level scanning of the source (the parser takes the lexer `_pos`, scans tag, attributes and content itself, and calls `ParseExpr` after re-seeding the lexer with a new `Seek(int)` on `{` and resumes character scanning after the matching `}`; `_cur` is the last lexed token and the real lexer sits right after it, so the re-seed point is `_cur.End`). Handles `{{`/`}}`, entity and character references (XQST0090, XQST0003), CDATA sections, comments, PIs, attribute value templates with enclosed expressions, `xmlns` declarations scoped by pushing/popping parse-time namespaces, duplicate attributes (XQST0040), boundary-space strip/preserve for boundary whitespace (parser-time, per declaration or per direct element), prefix binding errors (XPST0081). Emits `DirElem(name, nsDecls, attrs, content[])` with content items either literal text or enclosed `Expr`. |
| **Computed constructors** | `element/attribute/document/text/comment/processing-instruction/namespace {…}` with name expression or literal name. |
| **Construction runtime** | `ContentBuilder` (new, in `Xslt.XPath`): implements the content-sequence rules of XQuery 3.1 section 3.9.1.3 and 3.9.3.1 on top of `XdmTreeBuilder` (`StandaloneRoot`): adjacent atomic values joined by one space, adjacent text merged, empty text dropped, document nodes flattened, attribute after content XQTY0024, duplicate attributes XQDY0025, namespace nodes (XQDY0102, XQDY0044, XQDY0096 reserved-prefix checks), copy of nodes with **new identity** honouring `copy-namespaces preserve/no-preserve, inherit/no-inherit`, namespace fixup for constructed names (an element whose prefix is not bound gets a declaration), base URI of constructed elements (static base URI, `xml:base`), construction mode strip (types stay `xs:untyped`/`xs:untypedAtomic`; `preserve` has no schema effect). Every constructed top-level node is its own tree, so `is`, document order and `root()` behave per spec. An optional follow-up moves `FixupSink`/`NodeCopier` logic down so XSLT and XQuery share it; this design does not depend on it. |
| **`typeswitch`, `switch`, `try/catch`, string constructor, pragma, `unordered`/`ordered`** | `Typeswitch(operand, cases(type union, var), default)` uses `SequenceTypeModel.Matches`; `switch` already exists in the AST (XPath 3.1 dialect), XQuery adds nothing. `TryCatch(try, clauses(name-test union, body))` catches `XPathErrorException` (static errors raised during evaluation of a nested module or `eval` are not caught), binds `err:*` in the `err` namespace. ``` ``[ text `{ expr }` ]`` ``` string constructors desugar to concatenation in the parser. Pragmas `(# name text #)` parse to `ExtensionExpr(pragmas, body?)` (XQST0079 if none is recognised and no body), `unordered{}`/`ordered{}` evaluate their operand unchanged. |
| **Static vs dynamic context** | Static: per `QueryModule` (namespaces, default element/function namespace, base URI, collations, boundary-space, ordering, empty-order, construction, copy-namespaces, decimal formats, in-scope variables/functions, schema types = built-ins only). Dynamic: the existing `DynamicContext` plus the module of the running function. Differences from XPath checked per construct: the `local`, `xml`, `xs`, `xsi`, `fn`, `err`, `math`, `map`, `array`, `output` prefixes are predeclared, `declare default element namespace` changes name-test resolution, string literals accept predefined entity and character references (new lexer mode), comments `(: :)` are shared, a query without prolog is an XPath expression plus the new expression forms. |
| **Modules** | Implemented by XQ6 (`src/Xslt.XQuery/Modules`). `IModuleResolver.Resolve(namespaceUri, locationHints, baseUri) -> IReadOnlyList<XQueryModuleSource(text, location)>` (empty = XQST0059); `InMemoryModuleResolver` (registered texts, matched by namespace and, with hints, by registered location); `FileModuleResolver(SecurityPolicy)` is the default and is used only when `XQueryCompiler.Security` is set (no policy and no host resolver: every import is XQST0059, unlike `doc()` which still reads without a policy until SEC10); a host `XQueryCompiler.ModuleResolver` is trusted and not checked against the policy. Compilation is a `ModuleProgram` built in three phases: **load** (parse, resolve imports, graph keyed by location or by text; cycles are allowed), **link** (per module: function library = host library + own functions + public functions of every loaded module of every namespace the module imports, per XQuery 3.1 4.12.2; variable table likewise; XQST0034/XQST0049 on collisions), **check** (static pass of all declarations and bodies of all modules). Each `UserFunction`/`GlobalVariable` keeps the static context of its own module (namespaces, default function namespace, base URI, collations, settings), so library code does not see the importer's declarations and vice versa. Private (`%private`) functions and variables are not registered in importers (XPST0017/XPST0008). Global variables are `GlobalVariable` objects initialised lazily per run (`QueryRun`), found through the module of the running `StaticContext`, so two modules of one namespace can each have a private `$x`; a dependency cycle is XQDY0054. Errors: XQST0059 (not found, target namespace mismatch, not a library), XQST0048 (declaration outside the target namespace), XQST0047/XQST0088 (parser), XQST0113 (context item declaration with a value in a library; the type of a library's context item declaration constrains the program's context item, XPTY0004), XQST0093 only when the main module says `xquery version "1.0"` (XQuery 3.0 removed the cycle error, and QT3 expects cycles to work at 3.1), `import schema` stays unsupported. Library parse results (AST and post-prolog namespaces) are cached per compiler by location and revalidated against the text each time; the static state is per program. The `module namespace` prefix may be re-declared by the prolog. Known gap: a function item for a context-dependent built-in (`fn:static-base-uri#0`) captured in a library does not capture the library's static context (2 QT3 tests, `xqhof16/18`); fixing it costs a field per `BuiltInFunctionItem` on the default path. |
| **Error catalogue** | One static table `XQueryErrors` (code, family, spec section, message template) so that every raise site uses a named constant: XPST (grammar/static), XQST (prolog and static), XPTY/XQTY (type), XPDY/XQDY (dynamic), FOxx stay with the function library. Static errors are raised as `XPathStaticException` before evaluation; the static pass runs once per module and covers undeclared names, duplicate declarations, namespace conflicts, circular imports, invalid option names, constructor name errors. Where QT3 accepts both a static or a dynamic raise (type errors), the dynamic one is used unless it is cheap to do statically. |
| **Serialization of query output** | `XQueryOutput.Serialize(XdmSequence, SerializationParameters?)`: parameters from `declare option output:method "xml"` etc. (Serialization 3.1 names), overridden by an API-supplied parameter map; defaults: method `xml`, no declaration unless requested, `adaptive` and `json` as in `Serializer31`. The runner needs `serialization-matches`, `assert-serialization` and `assert-serialization-error` for 353 currently skipped tests. |
| **API surface** | `XQueryCompiler { StaticBaseUri, LanguageVersion=31, ModuleResolver, Collations, DefaultElementNamespace..., DeclaredExternalVariables, Compile(string, baseUri) -> XQueryExecutable }`, `XQueryExecutable { Evaluate(XQueryContext) -> XdmSequence, Serialize(...), ExternalVariables, IsUpdating=false }`, `XQueryContext { ContextItem, Variables, DocumentResolver, CollectionResolver, hooks... }` (a thin wrapper that fills a `DynamicContext`). Thread-safety as for `XPathExpression`: executable immutable, one context per thread. |
| **`fn:load-xquery-module` / host hook** | `IXQueryModuleLoader` (in `Xslt.XPath/Evaluation/Hooks.cs`): `LoadModule(string moduleUri, XdmMap options, DynamicContext) -> XdmMap` returning `{variables, functions}` per F&O 3.1 14.7 (options: `xquery-version`, `location-hints`, `context-item`, `variables`, `vendor-options`); errors FOQM0001..0006, XQST0059. `DynamicContext.XQueryLoader` with `XQueryHookRegistry.Default` as for `ITransformHook`; `Misc31` stub delegates to it (default still FOQM0006, so XPath levels are unchanged). `XQueryModuleHost` in `Xslt.XQuery` implements it with `XQueryCompiler`. The "xsl:evaluate-like" hook is the same interface plus `IXQueryEvaluator.Evaluate(string query, DynamicContext)` for hosts that want to run a query string in an XSLT context; XSLT 3.0 itself defines no instruction for it. |

## 3. Test strategy

New runner level `--xquery 31` in `tools/Qt3Runner`, mirroring the XSLT runner's levels and buckets:

- **Engine seam.** `IQueryEngine` (like `IXsltEngine`): `ExpressionEngine` (today's path: `XPathExpression.Compile` with `XPathLanguageVersion.XQuery31`) for XQ0, then `XQueryEngine` (an adapter onto `XQueryCompiler`). The level sets `SpecVersions["XQ"]=31` and `XP` to 31; tests whose `spec` excludes both stay out. Supported features at this level: `moduleImport`, `fn-load-xquery-module`, `serialization`, `higherOrderFunctions`, `xpath-1.0-compatibility` stays off. The prolog regex and `HasModule` skips are dropped at this level.
- **Environment mapping.** `<module uri file>` entries go to the `IModuleResolver` (by `uri`), `<param>` with `declared` to external variables, `<context-item>` to the declared context item, `static-base-uri`, `decimal-format`, `collation`, `resource`, `collection` as today.
- **Assertions.** Implement `serialization-matches`, `assert-serialization` (with `normalize-space`/`ignore-prefixes`), `assert-serialization-error` once for the query level (the XSLT runner has equivalents to copy): 353 tests.
- **Buckets** (in `failures-summary.md`): Q = XQuery-only tests that run (8,292 minus runner gaps once fixed; the thing to flip), R = tests shared with the XPath gate re-run through the XQuery front end (about 22,050; protects against front-end regressions), S = serialization assertions, M = module tests (166), L = `fn-load-xquery-module`, X = out of scope with reason (1,114).
- **Baselines and gates.** `baseline-xq31.json` (new; created by the integration step, not by feature branches; **this task edits no baseline**). Starting point: baseline-31 (22,049) plus the 1,083 XQuery tests that pass today; target at the end: all of R plus about 8,000 of Q (the rest being environment, collation or error-precedence edge cases to document in `xquery-support.md`). Gates before every merge: `dotnet test Xslt.slnx -c Release`; Qt3Runner `--xpath 20`, `30`, `31` with `--check-baseline` (the XPath front end must not change); Qt3Runner `--xquery 31 --check-baseline` from XQ1 on; XsltRunner levels 20 and 30 `--check-baseline`. Each task also adds unit tests under `tests/Xslt.XQuery.Tests` (or `Xslt.XPath.Tests/XQuery/` for parser/evaluator work) that assert error codes, not messages.
- **Accidental passes.** 733 error-expecting tests pass today because XPST0003 is raised for unknown syntax. They are expected to stay passing but will start to run real checks; a flip from pass to fail there is a real finding, not noise. Task XQ0 records them in a bucket `Q-accidental` (error tests that pass while the query's first token is a keyword unknown to the XPath parser).

## 4. Task breakdown (one sonnet agent, one worktree each)

Naming: the XPath 3.1 work packages already use `X1`..`X9` in code comments and `unsupported:Xn` skip reasons; the XQuery tasks therefore use the prefix XQ. In this document tasks are `XQ0..XQ10` (decision D3 in section 6). Counts below are the *class* sets they are mainly responsible for, with the overlap caveat of section 1: a test that needs constructors and FLWOR flips only when both exist.

### XQ0 Foundation (serial, first)
- **Goal.** Seams so that later tasks touch disjoint files. `XPathLanguageVersion.XQuery31` + `LanguageFeatures.XQuery*`; `ParserCore` and `XPathEvaluator` `partial`; lexer: `Seek(int)`, XQuery string-literal reference mode, pragma token `(#`; AST records for every XQuery construct (data only, section 2); `Eval` default branch to `EvalXQuery`, which dispatches to stub methods in one partial file per area (`Flwor.cs`, `Constructors.cs`, `Typeswitch.cs`, `TryCatch.cs`, ...) throwing a named "not implemented" error; parser dispatch points likewise (`ParseModule`, `ParseFlwor`, `ParseDirectConstructor`, ...) in per-area partial files; `XPathErrorException` gains `ErrorName`, `Value`, `Location` (backward compatible); `Xslt.XQuery` project (csproj, `XQueryCompiler`/`XQueryExecutable` skeleton calling the XPath-level parser), `tests/Xslt.XQuery.Tests`, solution entries; Qt3Runner `--xquery 31` with `IQueryEngine`, environment mapping, the three serialization assertion kinds, the buckets above; `Q-accidental` bucket.
- **Touches.** `src/Xslt.XPath/{Ast,Parsing,Evaluation}`, `src/Xslt.XQuery`, `tools/Qt3Runner`, `Xslt.slnx`, `docs/testing.md`.
- **Spec.** XQuery 3.1 grammar appendix A (for the AST), F&O 3.1 14.7 (hook signatures only).
- **Flips.** About 1,035 tag-free tests become real passes (754 already pass); runner assertions release up to 353 tests that still need XQ1/XQ7.
- **Dependencies.** none. **Risk.** medium: the AST shape is shared by everything; mitigated by reviewing it against the grammar productions before merging. **Gate.** all existing gates unchanged plus `--xquery 31` runs without crash.

### XQ1 Prolog, declarations, compiler API (large)
- **Goal.** `ParseModule` prolog (version, module declaration, all `declare` forms, `declare option`, annotations, `declare variable/function/context item`), `QueryModule`, static pass for XQST codes, `XQueryCompiler`/`XQueryExecutable`/`XQueryContext`, recursion and forward references, global variable ordering, external variables, `fn:static-base-uri`/`default collation`/decimal-format scopes per module.
- **Touches.** `Parsing/XQuery/Prolog*.cs`, `Evaluation/XQuery/Functions*.cs`, `src/Xslt.XQuery/*`.
- **Spec.** XQuery 3.1 sections 4.1 to 4.19 (prolog), 2.1 (static context), 5.x errors.
- **Flips.** Class P (897) and the variable/function share of L (functx 627, Walmsley, UseCases) and D/C tests that also declare things: up to about 3,300 tests with only P and V needs.
- **Dependencies.** XQ0. **Risk.** high (largest surface, XQST error precedence). **Gate.** `--xquery 31` check; XQ1 must keep all R-bucket tests passing.

### XQ2 FLWOR (large; parallel with XQ1, XQ3, XQ4)
- **Goal.** `for` (with `at`, `allowing empty`, types), `let`, `where`, `group by`, `order by` (stable, empty greatest/least, collation), `count`, `tumbling`/`sliding` windows, `return`; the XPath dialect keeps `For`/`Let`.
- **Touches.** `Parsing/XQuery/Flwor.cs`, `Evaluation/XQuery/Flwor.cs`, tests.
- **Spec.** XQuery 3.1 section 3.12. **Flips.** Class F (613); with the other tasks about 700 FLWOR-tagged tests.
- **Dependencies.** XQ0. **Risk.** medium (window semantics). **Gate.** as XQ1.

### XQ3 Construction runtime and computed constructors (large; parallel)
- **Goal.** `ContentBuilder` (section 2), copy-namespaces/inherit modes, namespace fixup, XQDY0025/XQTY0024/XQDY0044/XQDY0072/XQDY0074/XQDY0096/XQDY0101/XQDY0102 errors, computed constructors for element, attribute, document, text, comment, PI, namespace.
- **Touches.** `Xdm/Nodes/Construction/*`, `Evaluation/XQuery/Constructors.cs`, `Parsing/XQuery/Computed.cs`, `XdmTreeBuilder` (small additions).
- **Spec.** 3.9.1 to 3.9.4. **Flips.** Class C (444); the runtime is also the base of D.
- **Dependencies.** XQ0. **Risk.** high (namespace rules are subtle, node identity, document order). **Gate.** as XQ1.

### XQ4 `typeswitch`, `try/catch`, string constructor, pragma, `unordered`, remaining expression forms (medium; parallel)
- **Goal.** As in section 2, plus `validate` raising XQST0075, `ordered{}`/`unordered{}`, `err:*` variables with namespaced codes, nested try/catch, catch of static errors from `fn:` calls, `XPathErrorException` value/location plumbing from XQ0.
- **Touches.** `Parsing/XQuery/Misc.cs`, `Evaluation/XQuery/{Typeswitch,TryCatch,Misc}.cs`.
- **Spec.** 3.15, 3.16, 3.14, 3.10, 3.13, 3.19, 3.7.
- **Flips.** Class T (401). **Dependencies.** XQ0. **Risk.** low-medium. **Gate.** as XQ1.

### XQ5 Direct constructors (large; after XQ3)
- **Goal.** Character-level direct element/attribute/comment/PI/CDATA constructors in the parser, enclosed expressions, entity/char references, `{{`/`}}`, attribute value templates, `xmlns` scoping, boundary-space handling, whitespace per `declare boundary-space`, all content error codes (XQST0022, XQST0040, XQST0085, XQST0090, XPST0081).
- **Touches.** `Parsing/XQuery/Direct.cs` (+ lexer `Seek` use), `Evaluation/XQuery/Constructors.cs` (the `DirElem` case).
- **Spec.** 3.9.1, A.2.2 whitespace and A.2.3 lexical states. **Flips.** Class D (636) and, with P/V, most of the 3,598 constructor-tagged tests.
- **Dependencies.** XQ3 (runtime API), XQ0. **Risk.** high (lexical states, whitespace, namespaces). **Gate.** as XQ1.

### XQ6 Module system (medium; after XQ1) - done
- **Goal.** Library modules, `import module` with location hints, `IModuleResolver`, parsed-module cache, cycle handling (XQST0093 for version 1.0 only), private/public visibility, module-scoped static context for imported functions/variables, runner `<module>` mapping, XQST0047/0048/0054/0059/0093/0094, XQDY0054.
- **Touches.** `src/Xslt.XQuery/Modules/*`, `Parsing/XQuery/Prolog.Import.cs`, `tools/Qt3Runner` (module registry).
- **Spec.** 5 (modules), 4.12 to 4.13. **Flips.** `prod-ModuleImport` (99) plus the 13 `moduleImport`-feature tests and about 100 more module-tagged tests in other sets (total 197 tagged).
- **Dependencies.** XQ1. **Risk.** medium. **Gate.** as XQ1.

### XQ7 Query-output serialization (medium; after XQ1) - done

**As built.** `src/Xslt.XQuery/Output/XQueryOutput.cs` (internal) plus public members on `XQueryExecutable`: `GetSerializationParameters(XdmMap? parameters, XQueryContext? context)`, `Serialize(result, XdmMap?|SerializationParameters, XQueryContext?)` to string, `TextWriter` or `Stream` (encoding and byte-order mark of the parameters), `EvaluateToWriter` and `EvaluateToStream`. Evaluation is untouched (zero cost without serialization). The serializer is the shared `Serializer31` of `fn:serialize` (not the event serializer of `Xslt.Transform`: `Xslt.XQuery` references only `Xslt.XPath`, so the HTML/XHTML rules now exist in `MarkupWriter` and in the XSLT serializer, to be unified by a later package). No file of `Xslt.Transform` changed, but the `Serializer31` fixes listed below also change `fn:serialize` and the XSLT json/adaptive output, which goes through `Serializer31` (gates: QT3 `--xpath 20/31`, XsltRunner `--xslt 30` without regressions; one unit test of `fn:serialize` was updated for the always-`http-equiv` meta element). Parameters are resolved in this order, later wins: defaults (**the XML declaration is written**, `omit-xml-declaration` is "no", unlike `fn:serialize`), `output:parameter-document`, the `declare option output:*` declarations (lexical QName lists resolved against the module's static context, an unprefixed name takes the default element namespace), the host's parameter map. Declared options are turned into an `output:serialization-parameters` element and validated by the same `SerializationParameters.Overlay` that serves `fn:serialize` (new public `Overlay(XdmMap)` and `Overlay(XdmNode)`, which apply on top of existing values).

**Errors.** Static, at compile time and only for the main module: XQST0108 (output declaration in a library module), XQST0109 (unknown local name in the serialization namespace; `use-character-maps` is not allowed in a declaration), XQST0110 (a parameter or `parameter-document` declared twice). At serialization time (evaluation still succeeds): SEPM0016 (invalid declared value), XQST0119 (the parameter document is missing, unreadable or not an `output:serialization-parameters` element; it is read as `fn:doc` does: host `DocumentResolver`, then the security policy, XSEC0001 stays visible), SEPM0009 (standalone or a non-1.0 version with the declaration omitted), SEPM0004 (xml method with standalone or doctype-system and a result that is not one element), SESU0007/0011/0013, SENR0001, SERE00xx from the serializer. XQST0111 is the decimal-format duplicate (XQ1), not an output code. `MaxOutputCharacters` of the policy of the run is checked on the serialized text (XSEC0002); unlike the XSLT final sink it cannot stop early because `Serializer31` produces a string.

**`Serializer31` changes** (shared with `fn:serialize`, each verified against the QT3 `ser/` sets and the XPath gates): xml/xhtml escape U+007F to U+009F; `]]>` is split inside CDATA sections; `xml:space="preserve"` suppresses indentation; HTML version rules (`html-version`, else `version` for the html method; HTML 4 and HTML5 void-element lists; recognition of no-namespace and XHTML-namespace elements per version; XHTML/SVG/MathML prefix normalization in HTML5; empty elements of the xhtml method written with end tags); DOCTYPE with a public identifier only (html method); the content-type `meta` is always the `http-equiv` form; no escaping inside `script`/`style` subtrees and `&{` kept in html attributes; `cdata-section-elements` ignored for HTML elements of the html method; case-insensitive `suppress-indentation` for HTML elements; `Q{}name` accepted as a method; unprefixed QNames in parameter-document lists take the default namespace in scope; adaptive: doubles with exponent (`1.0e0`), `INF`/`-INF`/`NaN`, strings/untypedAtomic/anyURI as string literals, QNames as `Q{ns}local`, durations as `xs:duration`, newline as the default item separator, attribute values escaped; JSON `normalization-form` applied before character mapping.

**Measured.** All 375 tests of the runner's S bucket (`method-*`, `prod-OptionDecl.serialization`, every test using a serialization assertion) pass; the runner's `XQueryEngineAdapter` serializes through `XQueryExecutable.Serialize`.
- **Goal.** `XQueryOutput.Serialize` from `declare option output:*` plus API parameters, validation (SEPM0017..0019 and the other codes `SerializationParameters` already raises), the `method-*` sets, `prod-OptionDecl.serialization`.
- **Touches.** `src/Xslt.XQuery/Output/*`, `Serialization31` (gaps found by the sets), Qt3Runner assertions if XQ0 left stubs.
- **Spec.** Serialization 3.1, XQuery 3.1 section 2.2.4 (serialization) and 4.18 (option declarations).
- **Flips.** Class S (374; 351 are skipped until the assertion kinds exist). **Dependencies.** XQ1 (options), XQ0 (assertions). **Risk.** medium: `Serializer31` was built for `fn:serialize`, differences in declaration handling are *unverified*. **Gate.** as XQ1.

### XQ8 `fn:load-xquery-module` and the XSLT hook (small-medium; after XQ6) - done

**As built.**
- `Xslt.XPath/Evaluation/Hooks.cs`: `IXQueryModuleLoader.LoadModule(string moduleUri, XdmMap? options, DynamicContext)`, `XQueryHookRegistry` (`Default`, and `RunFactory`/`ForRun(policy, budget)` for XSLT runs), a default that raises FOQM0006. `DynamicContext.XQueryLoader` (explicit, else `Default`, else the FOQM0006 default) lives in a side table like `GlobalVariables`: no field, one bool test in `Clone`. The `Misc31` stub checks the argument shapes and delegates (XPTY0004 for a wrong argument).
- `Xslt.XQuery`: `XQueryCompiler.CompileLibrary(text, location)` returns `XQueryLibrary` (public: `TargetNamespace`, `ExternalVariables`, `Load(DynamicContext, contextItem, variables)`), built on the XQ6 `ModuleProgram` with the library as its main module (it registers itself under its own key, so a self-import or a cycle back to it finds it instead of loading a copy). `XQueryModuleHost` implements the loader; `XQueryEngine.Install(IModuleResolver?)` / `Uninstall()` register it. A compiled `XQueryExecutable` puts the host of its compiler (module resolver and policy) on the context of every run unless the context already carries an explicit loader, so a query run through `XQueryCompiler` needs no `Install`.
- XSLT: `XsltTransformation.NewGlobalContext` sets `XQueryHookRegistry.ForRun(policy, run.Budget)` when it is non-null. Without `Install` that is one static read per run and nothing else; `Xslt.Transform` has no reference to `Xslt.XQuery`. A stylesheet gets the engine only when the host calls `XQueryEngine.Install()` (process-wide, like `TransformHookRegistry`). The runner flag is `XsltRunner --xquery` (resolver over the environment `resource` entries).
- Result map: `variables` (public variables of the loaded module, `map(xs:QName, item()*)`) and `functions` (public functions, `map(xs:QName, map(xs:integer, function(*)))`, keyed by arity). Private declarations and everything of imported modules are left out; the functions are closures over the instance (its own variable values), each `Load` is an independent instance (own values for external variables; test 033). All variables of the module are initialized at load, so an initializer error (`FOAR0001` in 012/013) or a missing value of an external variable without default (`XPDY0002`) surfaces at load time. The module's own decimal formats, default order and boundary space apply to its functions (the function items re-enter the module's decimal-format scope).
- Options: `xquery-version` (xs:decimal or integer; 1.0, 3.0 and 3.1 accepted, anything else FOQM0006 as QT3 `fn-load-xquery-module-915` expects), `location-hints` (strings, passed to the resolver), `context-item` (focus of the variable initializers; FOQM0005 when it does not match a context item declaration type), `variables` (`map(xs:QName, item()*)`; values for declared external variables of the module and its imports are checked against the declared type, FOQM0005; other names are ignored), `vendor-options` (validated as a QName map, otherwise ignored), `content-type` (validated, ignored), unknown keys ignored. A wrong option type is XPTY0004.
- Errors: FOQM0001 (empty URI), FOQM0002 (no module found, or its target namespace differs from the URI), FOQM0003 (any static error of the module, also for a main module and for a failing import inside it), FOQM0005, FOQM0006 (no engine installed, or unsupported version); FOQM0004 is not raised. Only the first module the resolver returns is used. A module that loads itself without end is stopped at 64 nested loads (`XQDY9001`).
- Security (decision): a new `SecurityFeatures.LoadXQueryModule` flag (value 128), on in `Legacy` and `Permissive` and in the defaults of `SecurityPolicyBuilder`, off in `Restricted`; off means XSEC0005 before the arguments are looked at, not catchable (same shape as `FnTransform`). It was chosen over reusing `DynamicEvaluation` because that flag means `xsl:evaluate`, and a host may want to allow one but not the other. The policy in force is the one of the calling context narrowed by the policy of the host (the XSLT run's); a module found by location hint without a host resolver is read only through that policy (`FileModuleResolver`; with no policy and no resolver nothing is found: FOQM0002); a host resolver is trusted. Imports inside the loaded module compile under the same policy. The loaded module runs in a copy of the caller's context, so it shares the budget (`ExecutionBudget`, each load is one step) and the resolvers; a policy is attached to the module's context only when the caller has none.
- Also fixed on the way: `declare default order empty greatest` was ignored by `order by` without an explicit `empty` modifier (the parser now takes the default from the prolog of the module that is being parsed); this flipped `fn-load-xquery-module-042` to `044` (8 `prod-EmptyOrderDecl` tests flipped too).
- Measured (`--xquery 31`, 30,195 passes, +73 over the 30,122 baseline, 0 lost): all 61 applicable `fn-load-xquery-module` tests pass (60 new, one passed before), plus 8 `prod-EmptyOrderDecl`, 3 `app-Walmsley` and 2 `fn-function-lookup` tests. The 8 schema-import tests stay skipped (`schemaImport`), the 14 `satisfied=false` tests stay out. XSLT: `XsltRunner --xslt 30 --set load-xquery-module --xquery` runs the 4 tests for real, 3 pass; `load-xquery-module-001` expects XQST0059 or FOQM0006 for a missing module while this engine (as F&O 3.1 and `fn-load-xquery-module-003`) raises FOQM0002. Known gap: a function item created by an initializer of the loaded module (for example `declare variable $m:f := function() { $m:v }`) and returned in `variables` runs in the caller (static context and global variables), not in the module; only the `functions` entries are bound to the instance. Static evaluation (`use-when`, static variables) runs under the compiler policy (`UseWhen.EvaluateStatic`).
- Not done: `IXQueryEvaluator` (a hook for running an XQuery string, D4 keeps it as a later enrichment), a per-run engine switch on `XsltCompilerOptions` (installation is process-wide like `fn:transform`), schema import inside loaded modules, caching of compiled libraries across loads (the parsed AST is cached per compiler; each load builds a compiler).

**Plan (original).**
- **Goal.** `IXQueryModuleLoader` + registry + `XQueryModuleHost`; the stub in `Misc31FunctionsModule` delegates; XsltRunner flag `--xquery` that calls `XQueryEngine.Install()` and marks the `xquery_invocation` feature supported; `IXQueryEvaluator` for hosts.
- **Touches.** `Evaluation/Hooks.cs`, `Misc31FunctionsModule.cs`, `src/Xslt.XQuery/Host/*`, `tools/XsltRunner`.
- **Spec.** F&O 3.1 14.7 `fn:load-xquery-module`; XSLT 3.0 section 21 / conformance (xquery_invocation).
- **Flips.** `fn-load-xquery-module` (67) in the XQuery level; the 4 XSLT tests stay passing (now by real execution). The 14 `satisfied=false` tests stay in the XPath gates.
- **Dependencies.** XQ6. **Risk.** low. **Gate.** XsltRunner 20/30 baselines unchanged without `--xquery`; with it, the 4 tests pass for real.

### XQ9a/b/c Long-tail sweeps (3 agents, medium each; after XQ1..XQ7)
- **Goal.** Drive the remaining failures of buckets Q and L to zero or to a documented exception, one failure family per agent: (a) static errors XPST/XQST and prolog order/precedence; (b) dynamic and type errors XPTY/XQTY/XQDY/XPDY and function-conversion differences between XPath and XQuery; (c) application sets (`app-FunctxFunctx` 627, `app-Walmsley`, `misc-*`, `fn-*` shared sets, `prod-AxisStep`, `prod-GeneralComp`, JSON suite 318) plus XPath-dialect parity (R bucket must stay 100%).
- **Flips.** The remaining about 4,000 L tests and the failures that survive XQ1..XQ7. **Dependencies.** XQ1..XQ7 merged. **Risk.** medium (unknown tail, `misc-CombinedErrorCodes` 232 may expose many precedence issues). **Gate.** `--xquery 31 --check-baseline` (baseline refreshed by integration).

**XQ9a result (static-error sweep, done).** `--xquery 31` 30,195 to 30,263 (+68, 0 regressions); the XPath gates are unchanged (`--xpath 31` 22,049, `--xpath 20` 15,212). Fixed families:
- Typed quantified bindings `some|every $v as T in e` (about 25 tests): parsed in the XQuery parser (`TryParseQuantifiedXQuery`); untyped bindings keep the plain `Quantified` node, typed ones are rewritten to a FLWOR with typed `for` clauses wrapped in a quantification (the type is checked per bound item, XPTY0004).
- Annotated inline functions `%ns:name(...) function ...` (annotations validated and ignored); `%public`/`%private` on an inline function is XQST0125.
- xgc:leading-lone-slash: in XQuery `/` followed by `<` starts a relative path with a direct-constructor step (`/<a/>` valid, `/ < 5`, `/<a`, `/<a div 3` are XPST0003).
- Pragma syntax: the name must be an EQName ending at whitespace or `#)`; content must be separated by whitespace.
- `processing-instruction(Q{}x)` is XPST0003, `processing-instruction("1a")` is XPTY0004 (all dialects).
- The static checker (`XPathExpression.Checker`) now walks the XQuery expression nodes (`CheckXQuery`): undeclared variables (FLWOR, typeswitch case scoping, catch variables incl. `$err:additional`, windows, group by), unknown functions and types inside constructors and function bodies that are never evaluated. Before, these were found only if evaluated.
- Without an imported schema, a type name in `element(N, T)` / `attribute(N, T)` that is not a built-in XSD type is XPST0008 (XQuery only); `attribute(N, xs:anyType)` matches.
- A string constructor inside an enclosed expression of a direct attribute value (`SkipStringConstructor`).

Documented exceptions (not fixed): `prod-AxisStep/K2-Axes-54` and `Axes112` (the suite expects XQuery to reject the namespace axis, XPST0003 / XQST0134 on `namespace-node()`; this library keeps the optional namespace axis, an existing tested feature)). Six `app-spec-examples/fo-test-fn-*id*` tests need schema validation (XQST0075, schema level). The rest of the remaining failures are dynamic or result differences (XQ9b/XQ9c).

#### XQ9b result (dynamic and type errors)

Measured: `--xquery 31` 30,195 to 30,234 passes (+39, 0 regressions; `--xpath 31` 22,049, `--xpath 20` 15,212 unchanged). Fixed, by family:
- **switch** (`switch-901/902/011`): an operand or case operand that atomizes to more than one value is XPTY0004; NaN matches NaN across `xs:float` and `xs:double`.
- **windows / group by / order by**: a tumbling window without an end condition ends before the next item that satisfies the start condition (4 tests); a grouping variable bound again by a later spec shadows the earlier spec, which no longer takes part in the grouping (`group-013`, `group-016`; the older `FlworTests` expectation was changed accordingly); `ToDouble` of a negative-zero decimal is positive zero (4 `order by xs:float(-0.0)` tests).
- **function conversion**: in XQuery a failed cast of an untyped value keeps FORG0001 instead of XPTY0004 (`K2-FunctionProlog-24`; XPath and XSLT keep XPTY0004).
- **constructor namespaces**: the `xmlns` declarations of a direct constructor are part of the static namespaces of its enclosed expressions (`xs:QName("p:l")`, `cast as xs:QName`, 5 tests); a direct child element does not see the bindings its parent only uses in its own element and attribute names, only declared ones (`ContentBuilder` `NameDerived`, `XdmDocument.HiddenNamespaces`, honoured by `XdmNode.InScopeNamespaces`; 4 tests); the no-inherit mark of a copied element survives a second copy (2 tests); `namespace { () } {uri}` declares the default namespace; a computed document node gets the static base URI (document URI stays empty).
- **misc**: `attribute(n, xs:anyType)` matches; an `xml:id` value that is not an NCName is no ID for `fn:id` (`fn-id-25`); the error of a global variable initialiser (lazy, as before) is flagged in `Exception.Data` and is not caught by a `try` around its first use (`try-006`); empty CDATA no longer makes later boundary whitespace significant; `processing-instruction('a&#x2d;pi')` resolves references and a non-NCName literal is XPTY0004 in XQuery; `array:subarray` with a start past the end is FOAY0001.

Also fixed after review: a non-final path step that mixes nodes and atomic values is XPTY0019 (XPTY0018 stays for the last step; `XPTY0019_3`; `--xpath 20/31` unchanged); the `$err:additional` catch variable exists (empty; `try-021`); `DynamicContext.ForBody` drops the namespace override so a function body does not see the `xmlns` of its caller's constructor.

Remaining failures after XQ9b: 102 (`--xquery 31` 30,235 passes). By set: `prod-QuantifiedExpr` 25, `prod-NameTest` 8 (XPST0008 static), `prod-StepExpr` 6, `prod-PathExpr` 5, `prod-ExtensionExpr` 5, `prod-Annotation` 4, `prod-InlineFunctionExpr` 2, `prod-AxisStep` 2, `misc-CombinedErrorCodes` 2, `prod-StringConstructor`, `prod-EQName`, `prod-DefaultNamespaceDecl`, `misc-StaticContext`, `prod-FunctionDecl`, `prod-TypeswitchExpr` 1 each: static XPST/XQST, 63 tests, XQ9a. `misc-JsonTestSuite` 19, `app-spec-examples` 6 (validate expressions, XQST0075), `fn-format-dateTime/time` 4, `fn-format-number` 2, `fn-distinct-values` 1, `prod-DecimalFormatDecl` 1: shared function sets and JSON, 33 tests, XQ9c. XQ9b-family leftovers, not fixed: `misc-HigherOrderFunctions` `xqhof16`, `xqhof18` (a function item made from `fn:static-base-uri#0` or `function-lookup` inside a library module should see that module's base URI, it sees the caller's) and `app-Walmsley/d1e41648` (assertion FOTY0014 on a curly array constructor over `//product`; the same expression over a constructed document passes in a unit test, so the cause is in the catalog environment and was not found). Note: `array:subarray` and `fn:id` (shared with XPath and XSLT) were touched for FOAY0001 and the xml:id NCName rule.

#### XQ9c result (shared function sets and JSON)

Measured: `--xquery 31` 30,329 passes (baseline 30,263; the XQ9b report listed 30,235 before the XQ9a merge), 8 failures, 0 regressions against the baseline; `--xpath 31` 22,049 and `--xpath 20` 15,212 unchanged. The static leftovers listed after XQ9b (`prod-QuantifiedExpr`, `prod-NameTest`, `StepExpr`, `PathExpr`, `ExtensionExpr`, `Annotation` and the one-test sets) were already fixed by the merged XQ9a work; nothing was left to do there. Fixed, by family:
- **JSON (`misc-JsonTestSuite` 19 to 0).** `fn:json-doc` no longer rejects characters that are not valid in XML (F&O 3.1 14.7.2, unlike `unparsed-text`): they go to the JSON parser, which rejects control characters outside strings with FOJS0001 and accepts U+FFFF inside a string. A resource that cannot be decoded is FOUT1200 (was FOUT1190, FOUT1170 on the legacy local path). Mechanism: `IUnparsedTextResolver.RetrieveJson` (default interface method, falls back to `Retrieve`), implemented by the XSLT `PolicyTextResolver` (`ReadUnparsedText` skips the XML-character check for `json-doc` and caches such texts under a separate key) and by the QT3 runner's file resolver.
- **`fn:format-dateTime/time` (4 to 0).** A `$place` that is an Olson name now also converts an `xs:time` (on the reference date 1970-01-01, winter time, so `America/New_York` gives EST); a two-letter country code names the zone for an offset where there is a common one (`[ZN]`: GMT, IST, `GMT-05:00` style for negative whole-hour offsets, HST and EST for times). The XSLT formatter (`Xslt.Transform.Formatting`) is unchanged.
- **`fn:distinct-values` (1 to 0).** The hash of an `xs:QName` ignores the prefix, as equality does.
- **`fn:format-number` (2 to 0, `numberformat121/122`).** Not an engine change: the two tests recurse 5,000 levels and exceeded the runner's 16 MB worker stack (XSEC0002); the runner's stack is now 64 MB.
- **`prod-DecimalFormatDecl` (1 to 0).** Decimal formats apply only within their own module: a user function runs under the decimal formats of its declaring module (`UserFunction.DecimalFormats`, null and free when the module declares none).
- **`misc-HigherOrderFunctions` `xqhof16`, `xqhof18`.** A function item made from a named reference (`fn:static-base-uri#0`, `function-lookup#2`) now calls with the static context of the place that created it when that differs in the base URI from the caller's (one reference comparison otherwise); it used to see the caller's.
- **`app-Walmsley/d1e41648`.** A runner defect, not an engine one: an environment `source` without a `role` attribute (`render.xsl`) replaced the context item set by `role="."`; a role-less source now binds the context only when no source names the role itself. The FOTY0014 came from the runner's failure description of an array result (`Describe`), which is also fixed.

Documented exceptions (8 failures): six `app-spec-examples/fo-test-fn-{id,element-with-id,idref}-00{1,2}` need schema validation (`validate` expressions, XQST0075, schema level), and `prod-AxisStep/K2-Axes-54` and `Axes112` (see XQ9a: the optional namespace axis is kept).

Tests: `tests/Xslt.XQuery.Tests/XQ9cTests.cs`.

### XQ10 Integration (small, serial, last) - done
- Regenerate `baseline-xq31.json`, update `qt3-status.py` (an XQuery section), `spec-coverage.md`, `roadmap.md`, `testing.md`, `architecture.md`, write `xquery-support.md` (implementation-defined choices, known deviations), `docs/README.md` row. Edits baselines (the only task that does).

**XQ10 result.** `baseline-xq31.json` was already refreshed after XQ9c (30,329 passes) and is unchanged. The XQuery section of `tools/conformance-report.py` output (`docs/conformance.md`) is live: the run title no longer says foundation, and `tools/conformance/` has rows for the run-specific skips (text-resolver environments, `satisfied=false` features, `assert-xml`, `typedData`) and the eight failures. Pass rate: 8,281 of 8,289 XQuery-only tests, 99.90 % (bar 95 %); 30,329 of 30,337 tests run, 99.97 %. Documents: [xquery-support.md](xquery-support.md), roadmap, spec-coverage, testing, architecture, README.

## 5. Execution order

| Wave | Tasks (parallel) | Agents | Serial constraint | Upper bound of in-scope tests whose needed constructs exist after the wave |
| --- | --- | ---: | --- | ---: |
| 0 | XQ0 | 1 | Parser/AST/evaluator seams, runner level; everything waits | 1,035 |
| 1 | XQ1, XQ2, XQ3, XQ4 | 4 | Disjoint partial files after XQ0; XQ1 is the long pole | 4,392 (P, V, F, T, C) |
| 2 | XQ5 (needs XQ3), XQ6 and XQ7 (need XQ1) | 3 | XQ5 starts when XQ3's `ContentBuilder` API is merged; XQ6/XQ7 when XQ1 is merged | 7,926 (+ D, M) |
| 3 | XQ8 (needs XQ6) and XQ9a, XQ9b, XQ9c | 4 | XQ8 small; sweeps start from the merged state | 8,292 (+ S), then the pass rate |
| 4 | XQ10 | 1 | Baselines and docs | final |

Total 13 agent-tasks: 4 large (XQ1, XQ2, XQ3, XQ5), 7 medium (XQ0, XQ4, XQ6, XQ7, XQ9a, XQ9b, XQ9c), 2 small (XQ8, XQ10). Integration conflicts concentrate in wave 1 on the shared partial files only if XQ0 did not create one file per area; XQ0's acceptance criterion is that each wave-1 task can be done by adding or editing only its own files (plus the named switch lines, whose conflicts are trivial). The numbers in the last column are upper bounds from a regular-expression view of the queries; real passes will be lower until the long-tail wave.

## 6. Decisions

### Decided

Decided 2026-11-12 by the project owner. The numbers after "answers" refer to the earlier question list, which this section replaces.

- **D1 Architecture** (answers 3). Approved: extend `Xslt.XPath` with the XQuery AST stubs, partial `ParserCore` and `XPathEvaluator` files and the content builder; a new `Xslt.XQuery` project holds the prolog, modules, compiler API, output and the XSLT hook host.
- **D2 Acceptance bar** (answers 2). 95% of the in-scope QT3 XQuery tests (8,292). Schema import, XQuery 1.0-only tests and the other out-of-scope classes stay out.
- **D3 Task naming** (answers 1). Tasks use the prefix XQ (`XQ0`..`XQ10`) instead of `X0`..`X10`. `X1`..`X9` keep labelling the XPath 3.1 work packages in code.
- **D4 XSLT hook** (answers 6). Start with `fn:load-xquery-module` only. A broader public XQuery invocation API is open as a possible later enrichment, not rejected (see the open list below).

### Still open

These questions are unanswered. Numbers are kept from the original list.

4. **`XPathLanguageVersion.XQuery31`** as a public enum value (visible API change) versus an internal flag set. Public makes `XPathExpression.Compile` able to compile a prolog-free query; internal keeps the XPath API unchanged.
5. **Sharing node construction with XSLT.** Move `FixupSink`/`NodeCopier` logic into `Xslt.XPath` and let XSLT use it (one implementation, risk to the XSLT gates), or keep two implementations (duplicated namespace-fixup rules)?
6a. **Broader XQuery invocation API.** Beyond `fn:load-xquery-module`, should XSLT get a public XQuery invocation hook (an `xsl:evaluate`-like extension for XQuery strings)? The W3C XSLT suite exercises only the function, and 4 tests already pass through the stub. Possible later enrichment of D4.
7. **XQuery 3.0/1.0 modes.** The suite has `XQ10`-only tests (144 out of scope) and `version "1.0"`/`"3.0"` declarations. Accept all of `1.0`, `3.0`, `3.1` as version strings with 3.1 semantics (recommended), or implement a 1.0 mode?
8. **Update, Full-Text, Scripting.** Confirmed out of scope? (No QT3 tests; XUTS and FTTS are separate suites.)
9. **Module resolution default.** File-system resolution relative to the base URI and the `at` hints, with an explicit opt-in (security policy, see [security.md](security.md)), or resolver-only (no implicit file access)?
10. **Where do runner results go.** `qt3-results-xq31` / `baseline-xq31.json` as proposed, or fold the XQuery tests into `baseline-31.json`?

**Security (SEC8).** `XQueryCompiler.Security` and `XQueryContext.Security` hand a `SecurityPolicy` to the run: `fn:doc`, `doc-available`, `unparsed-text*` and `json-doc` then read through the policy (XSEC0001 when denied, not catchable by `try/catch`), the document cache is per run, and a host `DocumentResolver` stays trusted. Without a policy nothing changes yet (SEC10 flips the default). See [security.md](security.md), section "XPath-only and XQuery use".

## 7. XQuery cost evaluation

Done at the end of the XQuery work (2026-11-15, main HEAD `adaae7e`, after EX6), as required by the owner decision that the XQuery front end lives inside `Xslt.XPath` first and a split is decided on measured cost. Question: what does the XQuery code in `Xslt.XPath` cost the XPath and XSLT default paths, and is it worth a separate assembly?

**Method and caveats.** Release builds, .NET 10.0.402, Windows 11, 24 cores, no other benchmark or test running (an idle desktop session with a browser was open). The reference is the commit before XQ0 (`dfbd288`, the parent of `d75d007`), built from a `git archive` copy in a temporary directory. That reference differs from HEAD by far more than XQuery: between the two came the schema foundation (SC0 to SC9, the new `Xslt.Schema` assembly), the security and limits work (SEC3 to SEC13), extension functions (EX), streaming and sort/key optimisation (T3, O2). So every "now versus before" number below is an upper bound for XQuery; where it could be attributed, the attribution is stated. The pre-XQ0 tree has no `quick` profile, so the full `run --scale 0.1` harness (70 scenarios common to both trees) was used, with identical JIT settings forced by `DOTNET_TieredCompilation=0 DOTNET_TieredPGO=0` for both builds (the current `Benchmarks.csproj` sets them, the old one did not; without this the first comparison showed time differences of up to 2x that were pure JIT-configuration and run-order noise).

### 7.1 Assembly size

| Assembly | Before XQ0 | Now | Change |
| --- | --- | --- | --- |
| `Xslt.XPath.dll` | 699,904 B | 1,120,256 B | +420,352 B (+60 %), of which XQuery is a part (below) |
| `Xslt.XQuery.dll` | n/a | 65,536 B | new |
| `Xslt.Transform.dll` | 819,712 B | 952,832 B | +133,120 B (security, streaming, schema hooks; not XQuery) |
| `Xslt.Schema.dll` | n/a | 268,288 B | new (schema work, not XQuery) |

Attribution of the growth of `Xslt.XPath.dll`: IL bytes per method grouped by source file, read from the portable PDB (`System.Reflection.Metadata`; method to document from the sequence-point information). Method bodies total 260,803 B IL in 3,642 methods before, 392,972 B in 5,755 methods now.

| Source group in `Xslt.XPath` | IL bytes | Methods |
| --- | --- | --- |
| `Parsing/XQuery/*` (parser partials) | 22,610 | 100 |
| `Evaluation/XQuery/*` (evaluator partials) | 9,614 | 67 |
| `Ast/XQueryExpr.cs` (XQuery AST nodes) | 4,206 | 320 |
| `Xdm/Nodes/Construction/ContentBuilder.cs` | 5,040 | 49 |
| **XQuery-specific total** | **41,470 (10.6 % of IL)** | 536 |
| `Extensions/*` (EX, host extension functions) | 30,431 | 440 |
| `Security/*` (SEC) | 13,275 | 190 |
| everything else (including the small XQuery hooks in shared files, schema hooks, other fixes) | 307,796 | 4,589 |

The XQuery-specific files are therefore about 10.6 % of the IL; by the same proportion about 120 KB of the 1.12 MB file, and about 150 KB if the metadata of the many small AST types weighs more than their IL (an estimate, not a measurement: a build without those files does not compile, because shared files reference them). The small XQuery hooks inside shared files (for example the `XQueryExpr` case in `XPathEvaluator.Eval`, `DynamicContext.XQueryLoader`) are not counted and are small. Order of magnitude: XQuery costs roughly 10 to 13 % of `Xslt.XPath.dll`, the rest of the growth is other work.

### 7.2 Cold start (fresh process)

A small console program (one process is one sample, 25 interleaved samples per build, median) parses a tiny document, compiles and evaluates one XPath expression (time to first XPath evaluation), then compiles, runs and serializes a small stylesheet (time to first XSLT transform). Default tiered JIT. This machine JIT-compiles slowly (about 2 ms per method), so the absolute numbers are large; the comparison is what matters.

| Build | First XPath evaluation | First XSLT transform (after it) | Methods JIT-compiled up to first XPath | JIT time up to first XPath |
| --- | --- | --- | --- | --- |
| before XQ0 (`dfbd288`) | 995 ms | 3,326 ms | 420 | 817 ms |
| `e26b1bc` (XQ0 stubs and SC0) | 1,051 ms | 3,320 ms | 458 | 897 ms |
| `1bcde0f` (XQ3) | 1,085 ms | 3,245 ms | 435 | 854 ms |
| `7490b14` (XQ1 to XQ8, SEC, SC) | 1,189 ms | 3,434 ms | 493 | 942 ms |
| now (`adaae7e`) | 1,194 ms | 3,390 ms | 494 | 953 ms |

First XPath evaluation is about 200 ms (20 %) slower than before XQ0, first XSLT transform about 2 % slower, working set unchanged (38 MB). Everything after `7490b14` (XQ9, EX6 and the remaining XQuery sweeps) added nothing measurable. The commits do not isolate XQuery: the stubs of XQ0 together with SC0 already cost about 55 ms, and the 100 ms step to `7490b14` covers XQ1 to XQ8 together with the SEC and SC work. The likely mechanism: the first evaluation JIT-compiles `XPathEvaluator.Eval` and the parser methods, which are large switch-based methods that grew with the XQuery cases (and with the schema and limit checks); the XQuery parser and evaluator partials themselves are not entered by an XPath-only run. This is a one-time cost per process. Upper bound for XQuery: the 200 ms; a plausible share is a third to a half of it (not measured separately). ReadyToRun compilation of the library by the consuming application removes this class of cost independently of any split (not measured here).

### 7.3 Steady state: allocation and time

- **Allocation, gate.** `quick --compare` against the committed `baseline-quick.json` at HEAD: 0 regressions, 17 scenarios byte-identical, TOTAL allocated 383,890.9 KB baseline versus 383,885.2 KB now (-0.00 %), the largest single delta +0.59 % (`st-deep-apply-templates-1000`, 47 KB), and the zero-cost pair `optin-off-plain` / `optin-off-explicit` equal (6,254.9 KB both).
- **Allocation, versus before XQ0.** Over the 70 common scenarios of the full harness the total allocation went from 1,449.8 MB to 1,379.6 MB (-4.8 %); 13 scenarios allocate less (key, sort and group scenarios, the O2 work, up to -41 %), none allocates more than 1 % plus 4 KB more. The XPath and XSLT default paths do not pay allocations for the XQuery code.
- **Time.** 37 scenarios of at least 1 ms, four interleaved rounds, minimum of four: geometric mean of HEAD over before-XQ0 = 1.017 (run-to-run noise of the same build is about 9 % on this machine). The largest ratios were examined. `xs-maps-arrays` (1.26) allocates the same bytes, and a commit-by-commit run (`e26b1bc`, `1bcde0f`, `7490b14`, `5b07e02`, HEAD) showed 131 to 145 ms at every point including before XQ0 (137 ms), so it is noise. `xs-format-datetime` is about 5 % slower at HEAD only, which points at the format-time change of XQ9c (a correctness fix of the function), not at the XQuery path (not bisected further). Parse and compile scenarios agree within 2 % at every bisected commit (`parse-flat-2mb` 6.85 to 6.88 ms, `compile-small-stylesheet` 0.85 to 0.93 ms).

Conclusion for steady state: the default path is unchanged within measurement noise.

### 7.4 Fields on hot types

Instance size measured by allocating 1,000 uninitialized instances; field counts from reflection.

| Type | Before XQ0 | Now | XQuery part of the change |
| --- | --- | --- | --- |
| `DynamicContext` (one per evaluation context, copied on focus changes) | 208 B, 20 fields | 208 B, 23 fields | none in size: the new state is three one-byte flags packed into existing padding (`_hasXQueryLoader`, `_hasGlobals`, `_hasSecurity`); the XQuery loader and the global-variable hook live in static `ConditionalWeakTable`s keyed by the context, so an XPath-only context pays one flag test in `Clone` |
| `StaticContext` (immutable, one per compile or `With...` call) | 72 B, 10 fields | 112 B, 15 fields | +40 B in total: `XQuery` settings and `Construction` options references (16 B, XQuery); `Schema`, `MaxExpressionDepth` and the extension-set list (24 B, other work). Per compile, not per evaluated item |
| `XPathEvaluator` | static class | static partial class | no fields; XQuery adds `case` arms (`XQueryExpr`) to `Eval` and partial files for its own evaluation |

No hot per-item type (sequences, nodes, items) gained a field because of XQuery.

### 7.5 Recommendation: keep XQuery in `Xslt.XPath`, do not split

1. **Steady state is free.** Allocation is byte-identical or lower (gate: 0 regressions, total -0.00 %), time is within noise, `DynamicContext` did not grow, and `StaticContext` grew by 16 B of XQuery fields per compile. This is what the cost principle demands of the default path.
2. **Size is moderate.** XQuery is about 41 KB of IL (about 10.6 % of the IL, roughly 120 to 150 KB of a 1.12 MB assembly); the prolog, modules, compiler API and output already sit in the separate 64 KB `Xslt.XQuery.dll`. A split would save at most that much on disk and in the address space of an XPath-only process, which only touches code it runs.
3. **Cold start is the only measurable cost**: up to about 200 ms once per process in the first evaluation (JIT of larger shared methods) on this slow-JIT machine, of which XQuery is an undetermined part and security, schema and other work the rest. A split would not remove the shared parts and would not remove the XQuery `case` arms from `Eval` unless the evaluator dispatch were opened to an extension seam (a virtual or delegate call on the hot path, itself a steady-state cost).
4. **A split is expensive and risky now.** The XQuery parser and evaluator are partial classes of `ParserCore` and `XPathEvaluator` (decision D1), and `ContentBuilder` is shared with node construction; separating them means making many internals public or widening `InternalsVisibleTo` and re-testing a 30,329-test baseline for a gain the numbers do not show.

Revisit only if a consumer reports a cold-start or footprint requirement that ReadyToRun does not meet; the measurable lever then is the XQuery `case` arms in `Eval` and the parser entry points, not the assembly boundary. Reproduce with `tools/Benchmarks` (`quick --compare`; `run --scale 0.1` with the JIT environment variables above) and, for cold start, a fresh-process loop over the two timings of 7.2.
