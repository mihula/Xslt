# XPath 3.1 plan (Phase 4)

Goal: XPath 3.1 and the XPath/F&O 3.1 function library in `src/Xslt.XPath`, as the prerequisite for XSLT 3.0 ([xslt3-plan.md](xslt3-plan.md)), without disturbing the finished XPath 2.0 conformance. Measured by the QT3 test suite (`qt3tests`, read-only data). This document refines Phase 4 of [roadmap.md](roadmap.md) in the style of [xslt-plan.md](xslt-plan.md): gate, fixed decisions, work packages with ownership, order, risks. Generated numbers in [qt3-status.md](qt3-status.md) are authoritative; the per-package estimates below were computed from `qt3-results/results.csv` (2026-11-11) and will drift.

## Starting point

- XPath 2.0 / F&O: 15 212 of 15 369 in-scope QT3 tests pass, 0 fail, 157 not runnable for optional features ([qt3-status.md](qt3-status.md)). This result is the **frozen 2.0 gate** and must not move during Phase 4.
- XPath 3.x syntax is not parsed (`let`, `!`, `||`, `=>`, inline functions, maps, arrays, `?`, `Q{}` all give XPST0003; see [xpath-support.md](xpath-support.md)). The XDM has no function, map or array items (`IItem` has atomics and nodes only, `src/Xslt.XPath/Xdm/Items.cs`).
- Seams that already exist and are reused: `StaticContext.With...` (immutable, copy on write, `StaticContext.XPath10Compatibility` is the precedent for a per-context language mode), `FunctionLibrary` plus `StaticContext.WithFunction` (how XSLT plugs in `key()`, `current()`), `DynamicContext` resolvers (`doc`, `collection`), shared `XPathErrorException` base, `FunctionConversion.cs`, the lexer/parser (`Parsing/XPathLexer.cs` 207 lines, `Parsing/XPathParser.cs` 719 lines, one method per grammar level) and the sealed-record AST (`Ast/Expr.cs`).
- Known gaps that interact with 3.1: `xs:integer` is `long` and `xs:decimal` is `System.Decimal` (the 3.1 numeric tests, `xs-numeric` 22 and several `fn-round`/`math` tests, will show this), the type model is spread over `Evaluation/AtomicTypes*.cs` (XPath) and `src/Xslt.Transform/Variables/SequenceTypes.cs` (XSLT).

## Measuring: the QT3 gate

All numbers from `qt3-status.md` / `results.csv`, QT3 total 31 821 tests.

| Measure | Tests |
| --- | --: |
| XPath 2.0 in scope (frozen gate G20): passing 15 212, not runnable 157 | 15 369 |
| Skipped today because the spec dependency is XPath 3.0/3.1 (`XP30+ XQ30+` 3 981, `XP31+ XQ31+` 2 372, `XP30+ XQ10+` 346, `XP31+ XQ31+ XT30+` 337, `XQ31+ XP31+` 125, `XP31 XQ31` 84, `XP30+` 30, `XQ30+ XP30+` 16, `XQ10+ XP30+` 7, `XP31+` 1, `XP30 XQ30` 1) | 7 300 |
| Skipped today by feature, spec otherwise satisfiable (`higherOrderFunctions` 247, `serialization` 143) | 390 |
| **Phase 4 pool (XPath 3.0/3.1 applicable)** | **7 690** |
| of which deferred or out of scope inside the pool: `fn:transform` 124 (needs XSLT, Phase 5), `fn:load-xquery-module` 83 (XQuery modules, stays out), `misc-UCACollation` 89 (UCA collations, stays out unless a collation package is decided) | 296 |
| **Runnable pool (the Phase 4 gate G31)** | **7 394** |
| Never in scope: XQuery only (`XQ10+` 6 730, `XQ30+` 1 135, `XQ31+` 784, `XQ10` 24, others), XSD 1.1 (73), XML 1.1 (8) | about 8 700 |

Exit criterion for Phase 4: at least 97 % of the 7 394 runnable pool (about 7 170 tests) pass in 3.1 mode, every remaining failure listed per reason in `docs/xpath-support.md`, **and** G20 unchanged (15 212 pass, 0 fail). Optional features the engine cannot offer (`schemaAware`, `staticTyping`, UCA, `xquery`) stay skipped with a recorded reason, like today.

### How the runner widens step by step

`tools/Qt3Runner/Applicability.cs` (`SupportTable`, `FirstUnsatisfied`, `SkipReason`) decides from the merged dependencies. Today `SupportTable` knows a flag `Xp10` and treats everything that needs `XP30`/`XP31` as out of scope. Widening is done in one place and in steps, each step ends with a regenerated `baseline.json` and `qt3-status.md` (orchestrator only):

1. **Step 4.0 (package X0)**: `SupportTable.LanguageVersion` (`XPath20` default, `XPath30`, `XPath31`) and the runner option `--xpath 20|30|31` (default 20, so the standard command still produces the frozen G20 numbers). A test is applicable at level L when its `spec` dependencies (`XP20`, `XP20+`, `XP30`, `XP30+`, `XP31`, `XP31+`, `XQ*` ignored only if an `XP*` alternative is present) are satisfied by L. A test whose dependencies contain only `XQ*` stays out. The engine binding sets `StaticContext.LanguageVersion = L`. The result writer keeps one `results.csv` per level (`qt3-results/` for 2.0, `qt3-results-31/` for 3.1), `qt3-status.py` reports both.
2. **Step 4.1 (after X1)**: level 30 enabled, `higherOrderFunctions` supported; the sets `prod-InlineFunctionExpr`, `prod-NamedFunctionRef`, `prod-ArrowPostfix`, `prod-LetClause`, `op-bang`, `op-concat`, `prod-EQName`, `misc-HigherOrderFunctions` become the first measured block. Tests that need maps/arrays are skipped with `dep:feature=...` until step 4.2.
3. **Step 4.2 (after X2)**: level 31; maps/arrays/lookup/types sets.
4. **Step 4.3 (per library package)**: a package that lands a module flips its sets from skipped to run (the set names are listed per package below); the runner rule is "run everything the spec level admits, skip only what `SupportTable` lists as unsupported", so a package never edits the runner, it only deletes its own entry from `SupportTable.Unsupported` in the one-line orchestrator commit.
5. **Step 4.4**: `serialization` feature on (needs the serializer hook, X6), the regex and formatting sets last.

QT3 tests that carry both an XP20 and an XP30+ variant of the same expectation are written as separate dependencies in the catalog; where a test is valid in both modes the runner executes it in both and the 3.1 run must pass too (regression check for the mode switch, see decision 1).

## Architecture decisions (fixed up front)

### 1. A language version per static context, 2.0 stays strictly 2.0

`StaticContext` gets an immutable property `LanguageVersion` (`enum XPathLanguageVersion { XPath20, XPath30, XPath31 }`), with `WithLanguageVersion(v)` and a builder method, exactly like `XPath10Compatibility`. `StaticContext.Default` and every existing caller stay on `XPath20`; nothing changes unless a host opts in (the XSLT compiler opts in per stylesheet, see [xslt3-plan.md](xslt3-plan.md)). The version is part of the compiled `XPathExpression`, so it is fixed at compile time and one process can hold 2.0 and 3.1 expressions side by side (needed: an XSLT 2.0 mode stylesheet and the runner's 3.1 assertion evaluation in the same run).

What the version switches (a feature table, not scattered `if (version == ...)`: `LanguageFeatures` flags derived from the version once, checked by the parser and the checker):

| Area | 2.0 mode (must stay) | 3.0 / 3.1 mode |
| --- | --- | --- |
| Syntax | `let`, `!`, `\|\|`, `=>`, `Q{uri}name`, `f#n`, `function(...) {...}`, `?`, `map{}`, `array{}`, `[ ]`, `switch`, hex/other 3.0 literal forms: **XPST0003** | accepted; 3.1-only constructs (maps, arrays, `?`, `=>`, `[ ]`) are XPST0003 in 3.0 mode |
| Static grammar details | a lone `/` followed by an operator is XPST0003 (kept, documented in xpath-support.md); `.` / `..` / `*` rules as 2.0 | the 3.0 `/` rules; a keyword used as name where 3.0 reserves it |
| Function library | the exact 2.0 library; `fn:function-lookup`, `fn:for-each`, `map:*`, `array:*`, `math:*` do not exist (XPST0017), `fn:function-available` answers false | 3.1 library, per-version arity (`fn:round#2`, `fn:string-join` unchanged, `fn:tokenize#1`, ...) |
| Type system | `item()`, atomic types, node kind tests only; `function(*)`, `map(*)`, `array(*)` in a SequenceType are XPST0003 | function, map, array tests; coercion rules (decision 4) |
| Atomization / EBV / comparison | arrays are not an XPath 2.0 concept; a function item as operand is XPTY0004 | `fn:data` and atomization flatten arrays, FOTY0013 for function items, EBV of arrays/maps FORG0006 |
| Error codes | as today | 3.1 changes (e.g. XPTY0004 vs FOTY0013/FOTY0014 on function items, FORG0001 vs FOCA0002 in some casts); the mapping is table-driven and listed in `xpath-support.md` |
| `XPath10Compatibility` | allowed | allowed (3.1 keeps the mode; XSLT 3.0 still defines backwards compatibility) |
| Default function namespace, `xs:` constructors | as today | adds `xs:dayTimeDuration` etc. already present; adds `xs:error`, the `xs:numeric` union for `instance of` |

Rules that keep 2.0 strict: (a) the lexer/parser read `LanguageFeatures` from the `StaticContext` they are given and never look at an ambient or static default; (b) `FunctionLibrary` has `ForVersion(v)`, a `Default20` that is byte for byte today's table and a `Default31` that is a superset built from additional modules (decision 3); (c) a regression test project `tests/Xslt.XPath.Tests/VersionModeTests.cs` holds one negative test per syntax and function row above (2.0 mode must give XPST0003/XPST0017), and the QT3 G20 gate runs in CI on every merge touching `src/Xslt.XPath`; (d) the evaluator never branches on the version at run time except through typed nodes: 3.x nodes (`InlineFunction`, `Lookup`, ...) can only exist if the parser built them, so 2.0 evaluation paths are not touched by the mode.

### 2. Data model for function items, maps and arrays

Everything stays inside the flat-sequence design ([architecture.md](architecture.md)): maps, arrays and functions are **single items** (`IItem`), never nested sequences. New types in `Xslt.XPath.Xdm` (new files, except `Items.cs`, which only gains the marker):

```
abstract class XdmFunctionItem : ItemBase       // Xdm/Functions/XdmFunctionItem.cs
    QName? Name; int Arity; FunctionSignature Signature;
    ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)    // coercion happens in the caller, see decision 4
    sealed subclasses: BuiltInFunctionItem (wraps a FunctionLibrary entry), UserFunctionItem (XSLT / host function),
                       InlineFunctionItem (closure: captured variable bindings + static context + body Expr),
                       PartialFunctionItem (wraps a function item with bound arguments)
sealed class XdmMap : XdmFunctionItem            // Xdm/Maps/XdmMap.cs (arity 1, a map is a function from key to value)
sealed class XdmArray : XdmFunctionItem          // Xdm/Maps/XdmArray.cs (arity 1, a function from position to member)
```

- **`XdmMap`**: immutable; entries keyed by a `MapKey` value struct (normal form of an atomic key under `op:same-key`: numeric values equal when `eq` holds and NaN equals NaN, `xs:string`/`xs:anyURI`/`xs:untypedAtomic` compare as strings, dates and QNames compare with their timezone/namespace, `xs:float`/`xs:double`/`xs:decimal`/`xs:integer` collapse to one numeric key kind). Storage: `ImmutableDictionary<MapKey, MapEntry>` plus a per-entry insertion index so iteration (`map:keys`, `map:for-each`, serialization) is deterministic; `put`/`remove` are O(log n). A persistent HAMT or a transient builder for `map:merge` of many maps is a Phase 7 stream, not now. The original key item is kept (a map keyed by `1.0` returns the key `1.0`).
- **`XdmArray`**: immutable `ImmutableArray<XdmSequence>` of members (each member is a sequence, possibly empty or multi-item). Operations copy (`array:append`, `array:insert-before`, `array:subarray` = O(n)); a Phase 7 stream may add a persistent vector.
- **Node and atomic items are untouched**; `ItemBase`, `XdmSequence`, `Seq.Builder` need no change because flattening is already a builder property and a function/map/array is just another `IItem`.
- **Type model**: one place, `Xslt.XPath.Evaluation` (new `SequenceTypeModel.cs`, replacing ad hoc checks in the evaluator and checker): item type (`ItemKind`: atomic, node kind, function test, map test, array test, union `xs:numeric`), occurrence, `Matches(IItem)` with the subtype rules of XPath 3.1 section 2.5.5 (function subtyping is contravariant in arguments and covariant in result; `map(K,V)`/`array(T)` are subtypes of `function(...)`). `src/Xslt.Transform/Variables/SequenceTypes.cs` is a second implementation today; after X2 it is rewritten as a thin adapter over the shared model (an XSLT package, S4 in the XSLT plan), not edited by the XPath packages.
- **Atomization and string value**: `XdmArray` atomizes to the concatenation of the atomized members; `string()` of a map/array/function is FOTY0014; `fn:data`, `fn:string-join`, `fn:distinct-values`, `fn:deep-equal` (map and array equality per spec) get 3.1 branches guarded by item type, not by version (an array cannot occur in 2.0 mode).

### 3. Function library structure: one module per package, no shared registration file

Today the library is one table (`Functions/FunctionLibrary.cs`, `CoreFunctions.cs`, ...). X0 turns registration into **modules**: `interface IFunctionModule { void Register(FunctionRegistry r); }` and a single `Functions/FunctionModules.cs` that lists every module class. X0 creates **empty stub module files for every package below** (compiling, registering nothing), so no later package edits a shared file: each fills in its own module. `FunctionLibrary.Default20` registers only the existing 2.0 modules; `Default31` registers them all (the 2.0 table plus the version-specific overrides, e.g. `fn:round#2`, `fn:format-date` pictures). `FunctionLibrary.ForVersion(v)` chooses. Each function entry carries `MinVersion` so a 3.1 function with the same name as a 2.0 function but different arity is resolved per mode.

Higher-order and dynamic functions need hooks that the library cannot fulfil alone; they are **seams on `DynamicContext`/`StaticContext`** added by X0 (interfaces only, with default implementations that raise the right error): `ISerializerHook` (`fn:serialize`, implemented by `Xslt.Transform`'s serializer or by a small standalone one, see X6), `IUnparsedTextResolver`, `IEnvironmentProvider` (`fn:environment-variable`), `IXmlParserHook` (`fn:parse-xml`, `fn:parse-xml-fragment`, `fn:json-doc`, `fn:unparsed-text`) and a `FunctionItemResolver` (named function reference to user and host functions, for XSLT `xsl:function` and `function-lookup`). No package may add a dependency from `Xslt.XPath` onto `Xslt.Transform` (the layering is one way).

### 4. Coercion and calling convention

3.1 replaces "function conversion rules" by "coercion rules" (function item coercion, array/map as arguments, `xs:untypedAtomic` promotion, URI to string). `FunctionConversion.cs` keeps the 2.0 rules and gains a `Coerce(IItem, SequenceType, ctx)` used for function arguments, variable `as`, inline function results and XSLT `as`. The decision is: one coercion routine, selected by version flag (2.0 callers get the 2.0 behaviour), because XSLT 3.0 `as` attributes use the same routine in 3.0 mode. Dynamic function call `$f(args)`: evaluate focus-free, coerce each argument to the declared parameter type, invoke, coerce the result.

### 5. Ownership: one agent in `Xslt.XPath` core at a time

- **XPath lock.** The *core files* are `Parsing/*`, `Ast/Expr.cs`, `Evaluation/*` (including `StaticContext.cs`), `Xdm/Items.cs`, `Xdm/Sequences.cs`, `Xdm/XdmSequence.cs`, `Functions/FunctionConversion.cs`, `Functions/FunctionLibrary.cs`, `Functions/FunctionModules.cs`. At any time **at most one agent has write access to core files**, anywhere in the repository (the orchestrator hands the lock over explicitly; a package that needs a core change sends a request note and waits or uses the batching rule below). Core work is the serial spine of this phase: X0, X1, X2 and the final X9.
- **Module lane.** Packages X3 to X8 add only **new files in their own directory** under `Functions/` or `Xdm/` and fill their own stub module (created by X0). They never touch core files, so they can run in parallel with each other and with a core package: by construction their write sets are disjoint from the core and from each other. They compile against the interfaces that X0, X1 and X2 have already merged (each lane package starts only after its dependency has merged, table below). A lane package that discovers it needs a core change files a request; the orchestrator folds it into the next core package (X2 or X9) or a small serial `X-fix` package.
- **Exception:** `Functions/RegexTranslator.cs` (X8) and the existing `StringFunctions.cs` / `DateTimeFunctions.cs` / `CoreFunctions.cs` are owned by exactly one lane package each (X8 for the regex file; X5 for the string/sequence 3.1 changes, implemented as new overload entries in its own module that shadow the 2.0 entries under `MinVersion`, not as edits of the 2.0 files, so the 2.0 behaviour cannot regress).
- Tests: each package writes unit tests in `tests/Xslt.XPath.Tests/<Package>/` (own directory), runs the QT3 sets it targets with `--xpath 31 --set <glob>` and the G20 command before reporting. `baseline.json` is regenerated by the orchestrator only, as in Phase 3.

## Work packages

Model for coding agents: `sonnet` (writing code), `haiku` for read-only surveys and bulk chores, as in [xslt-plan.md](xslt-plan.md). Every agent works in its own worktree and branch, keeps the build warning-free and G20 green.

Test estimates are QT3 tests in the 7 394 runnable pool by set family; they overlap a little at the edges (a test needs a function from one package and syntax from another), so the sum of the passes of a package alone is lower than its estimate until the dependencies are in.

| WP | Scope | Owns | Depends on | Lane | Est. tests (sets) |
| --- | --- | --- | --- | --- | --: |
| **X0** | Version mode and plumbing. `StaticContext.LanguageVersion`, `LanguageFeatures`, parser/checker read it, `FunctionLibrary.ForVersion`, `IFunctionModule` + empty stub module per package, the `DynamicContext` hook interfaces (decision 3), `VersionModeTests.cs` (2.0 must reject all 3.x syntax and functions), runner `--xpath 20\|30\|31` and `SupportTable.LanguageVersion` (step 4.0), docs skeleton in `xpath-support.md` (a new "Version modes" section) | core (`StaticContext.cs`, `Parsing/`, `Functions/FunctionLibrary.cs`, `Functions/FunctionModules.cs`, stubs), `tools/Qt3Runner/Applicability.cs`, `Program.cs` | none | core, serial | 0 new passes (G20 must stay 15 212; 3.1 run skips everything not yet landed) |
| **X1** | Grammar and function items: `let`, `!`, `\|\|`, EQName `Q{}`, union `\|`, string-concat, named function refs `f#n`, inline functions with closures, dynamic call `$f(...)`, partial application `?`, focus functions, `switch`, `fn:function-name`/`function-arity`/`function-lookup` against the library, `XdmFunctionItem` hierarchy, `coercion` for function items | core (`Parsing/*`, `Ast/Expr.cs`, `Evaluation/XPathEvaluator.cs`, `XPathExpression.cs`), new `Xdm/Functions/*` | X0 | core, serial | 1 015 (`prod-NamedFunctionRef` 556, `prod-InlineFunctionExpr` 38, `prod-ArrowPostfix` 42 (arrow needs 3.1 flag), `prod-LetClause` 22, `prod-EQName` 28, `prod-FunctionCall` 19, `op-bang` 14, `op-concat` 92, `misc-HigherOrderFunctions` 129, `prod-PathExpr`/`AxisStep`/`Predicate`/`NameTest`/`IfExpr` 26, `fn-function-name` 26, `fn-function-arity` 23); the 674 `fn-function-lookup` tests move with X4 |
| **X2** | Maps, arrays and the type model: `map{}`, `array{}`, `[ ]` constructors, lookup `?` and unary `?`, `=>` on all, `XdmMap`, `XdmArray`, `MapKey`, `SequenceTypeModel.cs` (function/map/array tests, `xs:numeric`), `instance of`/`treat`/`cast`/`castable` with the new types, `FunctionConversion.Coerce`, atomization/EBV/deep-equal/`fn:data` rules for the new items, 3.1 error code table | core (`Parsing/*`, `Ast/Expr.cs`, `Evaluation/*`, `Functions/FunctionConversion.cs`), new `Xdm/Maps/*`, `Evaluation/SequenceTypeModel.cs` | X1 | core, serial | 678 (`prod-MapConstructor` 42, `prod-SquareArrayConstructor` 2, `prod-CurlyArrayConstructor` 2, `prod-Lookup` 102, `prod-UnaryLookup` 31, `prod-MapTest` 46, `prod-ArrayTest` 47, `op-same-key` 28, `prod-CastExpr` 15, `prod-CastExpr.derived` 159, `prod-CastableExpr` 66, `prod-InstanceofExpr` 14, `prod-TreatExpr` 27, `xs-numeric` 22, `fn-data` 9, `fn-deep-equal` 35, `fn-boolean` 7, comparison/`op-to` leftovers about 27) |
| **X3** | `map:*` and `array:*` modules: `map:merge/get/put/remove/keys/contains/find/for-each/size/entry`, `map:call`; `array:*` (append, filter, flatten, fold-left/right, for-each, for-each-pair, get, head, insert-before, join, put, remove, reverse, size, sort, subarray, tail) | new `Functions/Maps/MapFunctions.cs`, `Functions/Maps/ArrayFunctions.cs`, tests dir | X2 | lane | 429 (`map-*` 220, `array-*` 209; `array-sort` 37 needs X4's `fn:sort` core) |
| **X4** | Higher-order and sequence functions: `fn:for-each`, `filter`, `fold-left`, `fold-right`, `for-each-pair`, `sort` (with collation and key function), `apply`, `function-lookup`, `innermost`, `outermost`, `head`, `tail`, `has-children`, `fn:path`; the full built-in function signature table so `f#n` and `function-lookup` resolve every library function (the 674 lookup tests walk the catalog of all functions) | new `Functions/HigherOrder/*`, `Functions/Signatures/*` (generated or hand table), tests dir | X1 (needs X2 for typed coercion of `array`/`map` parameters; can start on X1 and finish after X2) | lane | 1 013 (`fn-function-lookup` 674, `fn-for-each` 17, `fn-for-each-pair` 49, `fn-filter` 35, `fn-fold-left` 26, `fn-fold-right` 25, `fn-sort` 47, `fn-apply` 17, `fn-innermost` 55, `fn-outermost` 54, `fn-head` 8, `fn-tail` 6) |
| **X5** | 3.0/3.1 additions to existing functions and the small new ones: `math:*` (pi, sqrt, pow, exp, log, trig), `fn:round#2`, `string-join` and friends with 3.1 behaviour, `fn:contains-token`, `fn:default-language`, `fn:random-number-generator` (seeded, deterministic maps), `fn:environment-variable`, `available-environment-variables`, `fn:generate-id`, `fn:collation-key`, `fn:analyze-string`, `fn:parse-xml`, `parse-xml-fragment`, `fn:unparsed-text`, `unparsed-text-lines`, `unparsed-text-available`, `fn:uri-collection`, binary `lt/gt` for `xs:hexBinary`/`xs:base64Binary`, `fn:nilled`, `fn:doc` details, `fn:trace`/`fn:error` 3.1 forms, `fn:compare`/`contains`/`starts-with` collation-sensitive 3.1 tests | new `Functions/Misc31/*`, `Functions/Math/*`, tests dir | X0 (parse-xml, unparsed-text need the hook interfaces from X0; no X1/X2 dependency, the random-number-generator map result needs X2) | lane | 802 (`math-*` 149, misc 3.0 functions 525, binary comparison 128) plus part of the 194 residual string-function tests |
| **X6** | JSON and serialization: `fn:parse-json`, `fn:json-doc`, `fn:json-to-xml`, `fn:xml-to-json`, `fn:serialize` with the serialization parameters map/`output:serialization-parameters` element, serialization methods xml/xhtml/html/text/json/adaptive as far as QT3 `method-*` needs; `fn:serialize` is the first user of the `ISerializerHook` | new `Functions/Json/*`, `Serialization31/*` (a standalone small serializer in `Xslt.XPath`; `Xslt.Transform.Serialization` later delegates to or shares tests with it, see risks), tests dir | X2 (maps and arrays are the JSON result types) | lane | 730 (`fn-parse-json` 154, `fn-json-doc` 68, `fn-json-to-xml` 94, `fn-xml-to-json` 144, `fn-serialize` 123, `method-json` 74, `method-xml` 29, `method-html` 40, `app-UseCaseJSON` 4) |
| **X7** | Formatting functions: `fn:format-integer`, `fn:format-number` with the 3.1 picture rules (decimal-format map, exponent separators, `;` sub-pictures), `fn:format-date`/`format-dateTime`/`format-time` 3.1 (component presentation modifiers, calendars as supported), `fn:parse-ietf-date`. **One-time relocation**: the XSLT 2.0 implementations live in `src/Xslt.Transform/Formatting/` (`DateFormatter.cs` 476 lines, `Numberer.cs`, `NumberPicture.cs`, `DecimalFormat.cs`); X7 copies the logic into `Xslt.XPath/Functions/Formatting/` as the single implementation and the XSLT side (`Formatting/`) becomes an adapter, done by the XSLT owner of `Formatting/` in S4a after X7 reports (so `Xslt.Transform/Formatting/` is read-only for X7) | new `Functions/Formatting/*`, tests dir | X0 | lane | 766 (`fn-format-number` 269, `fn-format-date` 132, `fn-format-dateTime` 92, `fn-format-time` 91, `fn-format-integer` 77, `fn-parse-ietf-date` 105) |
| **X8** | Regex 3.1: non-capturing groups, lazy quantifiers per F&O 3.1, the `q` flag, `x`/`s`/`m`/`i` details, Unicode block/category escapes (also needed for XSLT `misc/regex-syntax` 990 and the `\p{Cs}` follow-up), captured-group behaviour of `fn:replace`/`fn:tokenize`/`fn:analyze-string`; the Unicode data version decision from [xslt-plan.md](xslt-plan.md) step 3.4 | `Functions/RegexTranslator.cs` (sole owner), tests dir | X0 | lane | 1 046 (`fn-matches.re` 1 009, `fn-matches` 11, `fn-replace` 9, `fn-tokenize` 17) plus the XSLT sets `misc/regex-syntax` 990 and part of `misc/unicode-90` 1 460 (see [xslt3-plan.md](xslt3-plan.md)) |
| **X9** | Conformance drive, cleanup and residual: whole-pool run at 3.1, bucket failures by cause (as `failures-summary.md` does), one agent per cluster, serial for core clusters; `app-spec-examples` (641, mostly examples from the 3.1 spec, they fail on whatever is missing), `app-FunctxFn` 73, `app-UseCaseNLP` 7, the 194 residual string/date/QName 3.1 changes, error-code table, 3.1 numeric precision decision (arbitrary-precision `xs:integer`/`xs:decimal` brought forward only if tests require it), `docs/xpath-support.md` rewritten as a version matrix, README/roadmap/testing notes | core and lane files as the failures demand, one agent at a time | all | core, serial | 915 (721 `app-*` + 194 residual) and all clusters left over |

Packages X3 to X8 can be started as soon as their dependency has merged (X5, X7, X8 right after X0, so they overlap with X1 and X2). Estimates sum to the 7 394 runnable pool.

## Order of execution and critical path

```
X0 ──┬─ X1 ── X2 ───────────────┬─ X3 ─┐
     │        │                 ├─ X6 ─┤
     │        └─ X4 (start at X1,│      ├─ merge + baseline ─ X9 (clusters) ─ gate G31 + G20
     │              finish X2)   │      │
     ├─ X5 ─────────────────────-┘      │
     ├─ X7 ──────────────────────────────┤
     └─ X8 ──────────────────────────────┘
```

- **Serial spine (critical path): X0 -> X1 -> X2 -> X9.** X1 and X2 both rewrite the parser, AST and evaluator, so they cannot overlap; X0 must land first because it creates the module stubs and the hook interfaces that keep the lane packages file-disjoint. Estimated effort order of magnitude: X0 small, X1 and X2 the two largest, X9 open-ended.
- **Parallel lane:** X5, X7 and X8 depend on X0 only and run while X1/X2 hold the core lock. X3 and X6 wait for X2 (item model). X4 starts on X1's function items and completes its map/array parameter coercion after X2.
- Serial merges: merge order X0, X1, X2, then lane packages in any order (disjoint files, one conflict-free merge each), then a regenerated baseline after each merge group.
- Phase 5 can begin before Phase 4 is finished: S0 right after X0, the XSLT instruction packages after X2 (they need map/array syntax). See the start conditions in [xslt3-plan.md](xslt3-plan.md).

## Exit criteria

Per package: its QT3 sets pass at 3.1 to the rate stated in its hand-off note (at least 95 % of the set's runnable tests, remainders classified), unit tests added, G20 unchanged (15 212 / 0 fail), allocation tests green, `VersionModeTests` extended for any new syntax or function, the package's `SupportTable` entry removed (by the orchestrator).

Per phase (4): 97 % of the 7 394 runnable pool, G20 unchanged, the version matrix in `xpath-support.md`, every failure documented, the hook interfaces documented in `architecture.md` (by the orchestrator, not by package agents).

## Risks and open questions

- **Version mode leakage.** The biggest risk to the finished 2.0 work. Mitigation: decision 1 (feature table, negative tests per row, G20 in CI, no run-time version branches). An open question is how to treat `XPath30` as a separate level: QT3 has `XP30`-only tests (about 30 + `XP30 XQ30` 1), and 3.0 differs from 3.1 only by maps/arrays/`?`/`=>`/new functions. We keep the enum value because it is cheap (feature flags) and the 3.0-only tests prove the flags.
- **Parser and evaluator shared by X1 and X2.** Serialising them costs calendar time; the alternative (two agents merging edits in `XPathParser.cs`) costs more. Keep X1 and X2 strictly ordered; if X1 takes too long, X2's non-parser parts (`XdmMap`, `XdmArray`, `MapKey`, `SequenceTypeModel`) are new files and may start in the lane before the X1 merge, with only their parser/evaluator wiring waiting for the core lock.
- **Dual serializer.** `fn:serialize` and the XSLT serializer (`Xslt.Transform/Serialization/Serializer.cs` 666 lines) are two implementations if X6 writes its own. Open question: move the serializer into `Xslt.XPath` (breaks Phase 3 ownership, a relocation window is needed) or keep two and unify in Phase 5's S7. Default decision: X6 writes `Serialization31` standalone with its own tests; S7 makes `Xslt.Transform` delegate for the new methods (json, adaptive) and the 2.0 methods stay in place.
- **Formatting relocation (X7).** Moving date/number formatting to `Xslt.XPath` conflicts with the XSLT 2.0 owner. Mitigation: relocation in two steps (copy, then adapter in S4a), only one agent in `Transform/Formatting/` at a time.
- **Numeric limits** (`long`/`decimal`). A few 3.1 tests exercise larger values and `xs:integer` arbitrary precision. Not scheduled in Phase 4; list the failures in X9 and decide then (the Phase 3.5 arbitrary-precision item, which is a core change and would need the lock).
- **Unicode data version** for regex classes and case mapping is a documented decision that X8 must take (pin 9.0 tables or keep the .NET data); it also moves XSLT numbers.
- **`app-spec-examples` (641 tests)** are a poor package signal: they fail until everything they use exists, then pass in bulk. They are measured last.
- **Schema, XQuery and UCA** stay out; `fn:transform` (124) is decided in Phase 5 because it needs the XSLT engine behind an interface (`ITransformHook`).
- **Performance:** map/array structures are first-version simple (see decision 2). Phase 7 stream 5 gets two items: persistent map/array structures and map key normalisation cost.

## Status 2026-11-12

`--xpath 31`: 22 049 of 31 821 QT3 tests pass, 1 fails, 9 771 skipped (baseline `tools/Qt3Runner/baseline-31.json`). `--xpath 20`: 15 212 pass, 0 fail, 16 609 skipped (unchanged). Numbers from the runs of 2026-11-12.
