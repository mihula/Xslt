# Streamability analysis (design, P6.1)

Status: design only, no code. Normative source: XSLT 3.0 chapter 19 (section numbers below refer to it). Inputs: [phase6-plan.md](phase6-plan.md), [phase6-survey.md](phase6-survey.md), [streaming.md](streaming.md) (the cursor, which is not part of this analysis), [xslt-architecture.md](xslt-architecture.md).

Goal: a static pass that rejects with XTSE3430 (and the neighbouring codes) what the spec calls not streamable, so that bucket H (135 tests, all XTSE3430) can run and the 919 `sandp/*` cases can later be enabled. The pass changes no run-time behaviour: streamable code keeps running in memory (P6.5 is separate).

## 1. Data model (`src/Xslt.Transform/Streaming/Analysis/`)

New namespace `Xslt.Transform.Streaming.Analysis`, `internal`. Nothing in `Xslt.XPath` changes except (optionally, step A0) a public read-only walker helper; the posture rules live in `Xslt.Transform` because they need XSLT context (modes, current(), accumulators, stylesheet functions).

```csharp
enum Posture { Grounded, Striding, Crawling, Roaming, Climbing }       // 19.4
enum Sweep   { Motionless, Consuming, Freeranging }                    // 19.6
enum Usage   { Absorption, Inspection, Transmission, Navigation }      // 19.3 operand usage
readonly record struct PostureSweep(Posture Posture, Sweep Sweep);     // "streamability of a construct"
```

- `Posture` is the relationship of the nodes a construct returns to the streamed input: Grounded (no streamed node returned: atomics, copies, constructed nodes), Climbing (ancestors/attributes/namespaces, `parent`, `ancestor` axes), Striding (the child/attribute axis from a grounded or striding context: disjoint subtrees visited in order), Crawling (descendant axes: nested subtrees), Roaming (arbitrary: `preceding`, `following`, `root()` of streamed nodes ... ).
- `Sweep` is how much of the input the evaluation reads: Motionless (only the current node's own properties), Consuming (the subtree of the current node, once), Freeranging (anything, so the construct is not streamable on its own).
- `Usage` is the role of an operand in its parent (19.3): Absorption (the operand's nodes are consumed to produce atomics/copies: `string()`, `data()`, arithmetic), Inspection (only node properties without descendants: `name()`, `exists()`, `empty()`), Transmission (the nodes pass through unchanged: sequence constructor result, `xsl:sequence`, `if` branches, `/` right operand), Navigation (the operand is the context for navigation: left operand of `/` and `!`, the `Start` of a `Path`, `Filter.Primary`).
- A construct is **streamable** when the combination operand posture x parent usage yields a sweep of Motionless or Consuming (the "guaranteed streamable" rule, 19.8.1); the posture/sweep of the parent is then derived from the rule of the parent construct (19.8.4, 19.8.8, 19.8.9).
- Supporting types: `ContextPosture` (posture of the context item of a construct, 19.5; Grounded for the initial context, Striding for a template match on a streamed document, etc.), `Rule` (the diagnostic name, e.g. `sx-GeneralComp`, for messages and tests), `AnalysisResult` (posture, sweep, plus a list of `Violation(code, rule, node/location)`), `FunctionStreamability` (see 2.2).
- Classes: `PostureSweepAnalyzer` (the expression walker, 2), `FunctionStreamabilityTable` (2.2), `UserFunctionClassifier` (2.3), `InstructionAnalyzer` (3), `StreamabilityPass` (the entry point, 3.2), `StreamabilityDiagnostics` (error construction).

Conservative rule (applies everywhere, see 4): whenever a rule is not implemented, an operand is unknown or a type cannot be determined statically, the walker returns the neutral value **`PostureSweep.Unknown`** that never produces a violation. Concretely: add a sixth internal value `Unknown` to the result (not part of the spec's lattice); combining anything with `Unknown` yields `Unknown`; only definite `Freeranging` or a definite forbidden combination is reported.

## 2. Expression walker over the XPath AST

### 2.1 Walk structure

The AST has no visitor (survey 5), so the analyzer owns a `switch` over the `Expr` records, modelled on `Checker` in `XPathExpression.cs` (same traversal, plus a context). Signature:

```csharp
PostureSweep Walk(Expr e, in Focus focus, Usage usage, Env env)
```

`Focus` carries the context posture and whether the context item is the streamed node (`Posture` plus `ContextIsGrounded`); `Env` carries variable bindings (variable name to the `PostureSweep` of its value, 19.8.8.12), the static types of the context item (19.2), the stylesheet function table, the current mode and the visitor for errors. A rule fails by adding a `Violation`; the walk continues so one pass reports the first error by document order.

Operand-role table (19.3). The generic rule (19.8.1): for each operand, take its posture/sweep, apply the usage of its role, take the max sweep of all operands (consuming operands must be at most one, "at most one consuming operand" is the core streamability constraint) and the posture from the construct's own rule.

| `Expr` record | Rule (spec) | Operand roles and result |
| --- | --- | --- |
| `Literal` | 19.8.8 (general: grounded motionless) | Grounded, Motionless |
| `VarRef` | 19.8.8.12 | posture/sweep of the bound value; a variable bound to a streamed node-sequence has that posture; sweep Motionless on reference (the consumption happened at the binding) |
| `ContextItem` | 19.8.8.13 | posture = context posture; sweep Motionless |
| `Sequence` (comma) | general rules, 19.8.1 | all operands Transmission; consuming operands: at most one; mixing Striding and Crawling gives Roaming (tests `sx-CommaExpr`) |
| `Range` | general | both operands Absorption; result Grounded |
| `Binary` Or/And | general | operands: effective boolean value, Absorption (a node operand is only inspected, so `exists`-like: Inspection when the operand is a path) |
| `Binary` Gen*/Val* | 19.8.1, `sx-GeneralComp` | operands Absorption; at most one operand may be consuming (both consuming is XTSE3430, the `sx-GeneralComp` H tests); grounded result |
| `Binary` Is/NodeBefore/NodeAfter | general | Inspection of both; two streamed operands: Roaming/Freeranging |
| `Binary` arithmetic | general | Absorption; Grounded |
| `Binary` Union | 19.8.8.4 | both operands Transmission; result posture is the join of the two; consuming + consuming not streamable unless both grounded (`sx-UnionExpr`) |
| `Binary` Intersect/Except | 19.8.8.4 | not streamable unless the operands are grounded (Freeranging otherwise) |
| `Unary` | general | Absorption |
| `SimpleMap` | 19.8.8.7 | left Navigation, right evaluated with the left's posture as context; result posture is the right's; consuming sweep when the right consumes; (`sx-MapExpr`) |
| `If` | 19.8.8.3 | condition Absorption, branches Transmission; sweep is the sum of condition and branch sweeps, but only one branch counts |
| `For` | 19.8.8.1 | the `In` of each binding Absorption/Navigation into the range variable; the range variable is bound with the posture of its source (grounded for atomics); result per `Return` |
| `Let` | 19.8.8 (let = variable binding, as `xsl:variable` 19.8.4.41) | binding sequential; value analysed with its usage (a consuming let value that is used twice: second use is Freeranging, XTSE3430) |
| `Quantified` | 19.8.8.2 | `In` Navigation, `Satisfies` Absorption; Grounded |
| `Path` | 19.8.8.8 | `Start`/first step is the context; each following step is Navigation of the previous one; result posture derived from the axis (19.1.1/19.8.8.9); a step with a consuming predicate in a not-grounded step is Freeranging |
| `Step`(axis) | 19.8.8.9 | child/attribute/self from Striding or Grounded: Striding (child) or Climbing (attribute from a motionless element); descendant: Crawling, sweep Consuming; parent/ancestor: Climbing; following/preceding(-sibling): Roaming/Freeranging; `namespace`: Climbing. Predicates are analysed in the focus of the step; positional predicates (`position()`, `last()`) on a non-grounded step: Freeranging |
| `Filter` | 19.8.8.10 | `Primary` Navigation, predicates evaluated with the primary's posture; a numeric or positional predicate on non-grounded input is Freeranging |
| `Literal`-typed `Cast`, `Castable`, `InstanceOf`, `Treat` | `sx-InstanceofExpr`, `sx-TreatExpr`, 19.8.8.5/19.8.8.6, general | Cast/Castable: Absorption, Grounded. `InstanceOf`: operand Inspection when the sequence type is a kind test that needs no content, otherwise Absorption (`element(*, type)` needs schema: Unknown). `Treat`: Transmission, posture of operand, same sweep (a treat that must check the cardinality of a consuming operand is not streamable, the 3 `sx-TreatExpr` H tests) |
| `FunctionCall` | 19.8.8.14 and 19.8.9 | see 2.2 |
| `NamedFunctionRef`, `InlineFunction` | 19.8.8.15, 19.8.8.16 | Grounded, Motionless as values; an inline function body is analysed with a Freeranging/Unknown context (it cannot see the streamed node; free variables bound to streamed values are not allowed) |
| `DynamicCall`, `PartialCall` | 19.8.8.11 | target Absorption; arguments Absorption; Grounded, Consuming if any argument is consuming; arguments with node posture are Freeranging (a function item may navigate arbitrarily) |
| `Switch` | general (as `choose`, 19.8.4.10) | operand Absorption; case values Absorption; returns Transmission |
| `MapConstructor` | 19.8.8.17 | keys and values Absorption (`sx-MapExpr`); grounded result |
| `SquareArrayConstructor`, `CurlyArrayConstructor` | general (`sx-SquareArray`) | each member Absorption; a member that is a consuming path sequence is not allowed in a square array, since each member is one item (H test `sx-square-array-201`) |
| `Lookup`, `UnaryLookup` | 19.8.8.18 | input Absorption; the key Absorption; Grounded |
| `ArgumentPlaceholder` | n/a | ignored |

Path-step details, to be completed from 19.8.8.8/19.8.8.9: a `PathStep.Expression` (non-axis step) is analysed as a `SimpleMap` right operand. `//` is `descendant-or-self::node()` followed by a step, a combination that yields Crawling. The explicit set of tables for axis x context posture lives in one file (`AxisPostures.cs`) as data so a test can walk the table.

### 2.2 Function streamability table

`FunctionStreamabilityTable` maps (name, arity) to a `FunctionStreamability`, taken from appendix G.1 "Function Classification" (the `sf-*` test sets are named after the functions): per argument a `Usage` (absorption, inspection, transmission, navigation), the posture of the result as a function of the argument postures, plus special-case rules (19.8.9). Rules:

- **Default for fn: functions not in the table:** absorption for every argument, grounded result (this is the spec's rule for "ordinary" functions whose arguments are atomized or whose node arguments are only used for their value, appendix G.1 "absorption"). The conservative flag `Unknown` is returned for any function that the spec classifies by a rule the table does not yet describe.
- **Inspection:** `name`, `local-name`, `namespace-uri`, `node-name`, `nilled`, `base-uri`, `document-uri`, `has-children` (for the context item without argument), `path`, `exists`, `empty`, `boolean`, `not` (via the effective-boolean-value rule: inspection of the operand when it is a node sequence), `generate-id`, `lang` with grounded second argument.
- **Transmission/filter:** `head`, `tail`, `remove`, `subsequence`, `reverse`, `zero-or-one`, `one-or-more`, `exactly-one`, `unordered`, `trace`, `innermost`, `outermost` (19.8.9.13/15: consuming, crawling-to-roaming rules), `reverse` (19.8.9.17, streamable only for grounded or motionless operands), `fold-left`, `fold-right`, `for-each`, `for-each-pair`, `function-lookup` (19.8.9.8 to 19.8.9.12).
- **Aggregation (absorption, consuming operand allowed):** `count`, `sum`, `avg`, `min`, `max`, `string-join`, `string`, `data`, `distinct-values`, `deep-equal` (only one streamed operand).
- **Special:** `current` (19.8.9.3: grounded motionless; context item posture = the `xsl:for-each`/template context; in a streamable context `current()` is only allowed where the current item is the streamed node, otherwise XTSE3430, the five `sf-current` H tests), `position`, `last` (19.8.9.14/16, Freeranging when the focus is a streamed sequence), `root` (19.8.9.18, climbing to the document; Roaming result), `current-group`, `current-grouping-key`, `current-merge-group`, `current-merge-key` (19.8.9.4 to 19.8.9.7), `accumulator-before`, `accumulator-after` (19.8.9.1/2: grounded, motionless, the context item must be a streamed node), `snapshot`, `copy-of` (the `fn:snapshot`, `fn:copy-of` family: argument Absorption, the result is grounded; `snapshot` copies ancestors too), `document`, `doc`, `unparsed-text`, `id`, `idref`, `key`: argument Absorption, but node-returning ones (`id`, `key`) are Roaming/Freeranging on a streamed context.
- The table is data: one `static readonly Dictionary<(string ns,string local,int arity), FunctionStreamability>` plus a compact DSL (`A("sum",1)`, `I("name",0,1)`), so the 21 `sf-*` tests map to table rows rather than code.

### 2.3 Stylesheet functions (`su-*`)

`xsl:function streamability` (`unclassified`, `absorbing`, `inspection`, `filter`, `shallow-descent`, `deep-descent`, `ascent`) is **not stored** today (survey 4); step A5 adds `StreamabilityCategory` and the first parameter's declared type to the function model (`Functions/User`). `UserFunctionClassifier`:

- A function with a category other than `unclassified` is **checked** (19.8.5.x): its body is analysed with the first parameter bound to a streamed node of the declared type and the result must satisfy the category's constraints: `absorbing` (the body consumes the parameter, result grounded, 19.8.5.2), `inspection` (only motionless use, 19.8.5.3), `filter` (result nodes are the parameter or descendants/ancestors in transmission, 19.8.5.4), `shallow-descent` (child/attribute navigation only, 19.8.5.5), `deep-descent` (descendant navigation allowed, 19.8.5.6), `ascent` (climbing only, 19.8.5.7). A violation is XTSE3430 on the function. The categories require the first parameter's `as` to be a node type (XTSE3155 exists in `Validator.S9a.cs`; add it to the classifier otherwise).
- A call of a stylesheet function from a streaming context uses the category as `FunctionStreamability` (19.8.8.14): `absorbing` takes an absorption operand, `inspection` an inspection operand, `filter` and descent categories transmission/navigation with the corresponding result posture (`filter`: same posture as the argument; `shallow-descent`: Striding; `deep-descent`: Crawling; `ascent`: Climbing). `unclassified` is called like an ordinary function: arguments must be grounded or motionless (a streamed node argument is XTSE3430).
- `xsl:function` with `override-extension-function`/`new-each-time` is irrelevant. Recursive function categories: the check of the body does not assume other functions' categories until classified; cycles fall back to `Unknown` (conservative).

## 3. Instruction rules and pipeline

### 3.1 Instruction rules (`si-*`)

The instruction analyzer walks the compiled declaration elements (3.2) with the sequence-constructor rules of 19.8.3: the posture of a sequence constructor is the join of its instructions, its sweep the sum, and at most one instruction may be consuming per template (otherwise the template needs the second consuming construct to be motionless, XTSE3430). Per-instruction rules (19.8.4.x):

| Instruction | Section | Rule summary |
| --- | --- | --- |
| literal result element, `xsl:element`, `xsl:attribute`, `xsl:comment`, `xsl:processing-instruction`, `xsl:namespace`, `xsl:document`, `xsl:text`, `xsl:message`, `xsl:assert` | 19.8.4.1, .7, .11, .14, .15, .27, .34, .38, .26, .6 | children are Absorption (the content is atomized/copied); attribute/namespace nodes are constructed attributes on a node whose value is built from the content (same, `si-LRE`, `si-element`, `si-assert`); `xsl:message` select/content Absorption |
| `xsl:value-of`, `xsl:sequence` | 19.8.4.40, .36 | `value-of`: Absorption, Grounded; `sequence`: Transmission, posture of the operand (`si-value-of`) |
| `xsl:variable` / `xsl:param` (local) | 19.8.4.41 | value analysed with usage of its uses; a consuming streamed value may be referenced at most once (the `sx` VarRef rule); `as`/`select` rules |
| `xsl:if`, `xsl:choose`, `xsl:try`, `xsl:where-populated`, `xsl:on-empty`, `xsl:on-non-empty` | 19.8.4.21, .10, .39, .42, .31, .32 | conditions Absorption; branches Transmission/sequence constructor; at most one branch consumes; `on-non-empty`/`on-empty` force the content to be grounded or motionless (an `si-on-non-empty` G test fails today for a different reason, not this) |
| `xsl:apply-templates` | 19.8.4.5 | in a streamable mode: `select` must be Striding or Grounded (children, attributes), result is the combined result of the template rules; a Crawling/Roaming/Climbing select is XTSE3430 (`streamable`/`mode` H tests); with `with-param`, parameters must be grounded (a streamed node parameter is XTSE3430); `xsl:sort` keys must be motionless/grounded. Without `select`, the implicit `child::node()`. The called rules must be in the same streamable mode, ensured by the mode rule 3.1.1 |
| `xsl:apply-imports`, `xsl:next-match` | 19.8.4.4, .29 | same as apply-templates for the current node: motionless; parameters grounded |
| `xsl:call-template` | 19.8.4.9 | parameter values grounded; the called template body is analysed with the caller's context posture |
| `xsl:for-each` | 19.8.4.18 | `select` Navigation and Striding or Grounded; the body is analysed with the item as context (Motionless sweep for each iteration; body Consuming allowed once); `xsl:sort` keys: a sort in a streamable for-each must be grounded (`si-for-each`) |
| `xsl:for-each-group` | 19.8.4.19 | `select` consuming with posture Striding/Grounded; `group-by`/`group-adjacent`/`starting-with`/`ending-with` motionless (or grounded); the body may access only `current-group()` (Consuming once, grouped content) and `current-grouping-key()`; two accesses of `current-group()` are XTSE3430 (`si-for-each-group`, 6 tests) |
| `xsl:fork` | 19.8.4.20 | each branch is a `xsl:sequence`/`xsl:for-each-group` over the streamed input; every branch is analysed independently with the same context posture, and the sweep is the union (all branches consume the same input in one pass: the pass is streamable if each branch is streamable on its own; a non-grounded result from a non-consuming branch is rejected) (`si-fork`, 10 tests) |
| `xsl:iterate` | 19.8.4.22 | `select` Striding/Grounded; `xsl:param` initial values grounded; `xsl:next-iteration`/`xsl:break` with-param values grounded (19.8.4.28, 19.8.4.8); `xsl:on-completion` has no focus (motionless/grounded); the body is a for-each style context (`si-iterate`, 4 tests) |
| `xsl:copy` | 19.8.4.12 | on a streamed node: shallow copy is motionless; the content is the body, a consuming body is allowed once, `copy-namespaces`/`use-attribute-sets` grounded; (`si-copy`, 3) |
| `xsl:copy-of` | 19.8.4.13 | Absorption, Grounded result, Consuming (the subtree is copied); as `select` is a streamed path, the operand is Navigation then Absorption |
| `xsl:map`, `xsl:map-entry` | 19.8.4.23, .24 | content Absorption; `si-map`, 3 tests |
| `xsl:merge` | 19.8.4.25 | each `xsl:merge-source` `select` is Striding/Grounded, `xsl:merge-key` select motionless, `xsl:merge-action` content may use `current-merge-group()` once (the 2 `merge` H tests) |
| `xsl:source-document` | 19.8.4.37 | `href` grounded; with `streamable="yes"` the body is analysed with the document node as a Striding streamed context and `use-accumulators` rules; a body that is not streamable is XTSE3430; `streamable="no"` is not checked |
| `xsl:result-document`, `xsl:number`, `xsl:evaluate`, `xsl:perform-sort`, `xsl:analyze-string`, extension instructions | 19.8.4.35, .30, .16, .33, .3, .2 | arguments Absorption; `analyze-string` has a motionless/grounded `select` (the string is atomized); `perform-sort`: content consuming allowed; `evaluate`: context-item/`with-params` grounded, `xsl:evaluate` streaming is not allowed (Freeranging) |
| `xsl:fallback` | 19.8.4.17 | analysed as a sequence constructor only when its parent is not supported; otherwise ignored |

AVT/TVT (19.8.7): each embedded expression is analysed with usage Absorption; text value templates (`expand-text`) likewise. Attribute sets (19.8.6): streamable only if `streamable="yes"` and all attributes are motionless; verify the existing XTSE0730 checks are untouched.

#### 3.1.1 Declaration rules

- **Streamable mode (`xsl:mode streamable="yes"`, 19.8.4.5 and chapter 6.x): every template rule of the mode:** (a) the **pattern** is a streamable pattern (19.8.10: only child/attribute/`//` steps, predicates motionless and grounded, no `following`/`preceding` axes, no `.` that needs context beyond the node; `id()`/`key()` roots not allowed), XTSE3430 otherwise (`mode-1903`, `streamable-060`/`061`...); (b) the **body** is analysed with the matched node as a **Striding** context and with sweep Consuming allowed once or Motionless (the template is streamable if the posture of the sequence constructor with a grounded or motionless/consuming sweep is accepted, 19.8.3 and 19.8.4); (c) `xsl:apply-templates` calls inside use only this mode (or a different mode, which then must itself be streamable); (d) a template-level `xsl:param` is grounded (no streamed parameter values, the template's parameters must not be node types that are streamed). The built-in rules of a streamable mode (`on-no-match` `shallow-copy`/`deep-skip`, ...) are not templates and are assumed streamable.
- **Accumulators (19.8.4 via `xsl:accumulator streamable="yes"`):** the pattern as in (a); `xsl:accumulator-rule` `select`/body must be motionless and grounded (no downward navigation; 7 `accumulator` H tests, `accumulator-009s`). `initial-value` is grounded. Reading `accumulator-before/after()` is analysed in 2.2. A non-streamable accumulator is not checked.
- **Stylesheet functions:** 2.3. **Global variables and params:** not streamed; initial context item for a streamed stylesheet is `xsl:global-context-item use="absent"` or a motionless use; a global variable that references the streamed context item is XTSE3430 only in a streamable mode context.
- **Context item declaration:** `xsl:global-context-item streamable="yes"` (a stylesheet's initial context) is not in the survey; track as P6.3 optional step C3.

### 3.2 Pipeline integration

Instructions compile directly from `XElement` to opaque `Instruction` objects, so there is no instruction tree to walk (survey 5). Therefore the analyzer runs as a **separate pass over the validated declaration elements**, not inside instruction compilation:

```
ModuleLoader (loads, StylesheetValidator, use-when)       -> declarations (XElement)
StylesheetCompiler.DeclareNames / CompileDeclarations      -> model pieces (CompileContext)
StylesheetCompiler.Build                                   -> StylesheetModel
        + (new)  StreamabilityPass.Run(cc, declarations)  right before Build returns, if the option is on
```

`StreamabilityPass.Run(CompileContext cc, IReadOnlyList<Declaration> declarations)` is called in two places: `StylesheetCompiler.Compile` (XSLT 2.0 path, a no-op because streaming is a 3.0 feature) and `PackageCompiler` right after `CompileDeclarations` for each package (S6 packages, each analysed with its own `cc`). It needs: `cc.ModeTable` information (which modes are streamable: from `Modes.ModeDeclarations`, already stored, first read here), `cc.UserFunctions` (categories, added in A5), accumulator definitions (already in `cc`), and the element tree. For each XPath expression it uses the static context from `Scope` (`cc.RootScopeFor(el)`, `scope.Enter(...)`) and parses with `XPathParser.Parse` (cheap, expressions are small); the walker could re-use the compiled `XPathExpression.Ast` if the instruction compilers also cached it in a `Dictionary<XElement, ...>`, which is an optimisation (not required: P6.2 parses again).

Reporting: `XsltStaticException("XTSE3430", message)` with message `"<rule>: <explanation> (<module uri>:<line>)"`. The first violation in document order throws. Other codes: XTSE3430 is the general "not streamable" code and the only one any H test expects. The neighbouring codes (XTSE3410, 3420 for accumulators, 3440, 3450, 3460, 3470, 3480 for mode/merge/source-document specifics) were not verified against the spec text for this design; P6.2/P6.3 assign them per rule from chapter 19 and the error list (`error-3420a` is read first). Anything unassigned is reported as XTSE3430.

Dynamic checks: the cursor already throws XTSE3430/XTDE3365 at run time (streaming.md). Since P6.5 is not in this scope, the analysis never changes run time.

## 4. Option and conservative rule

```csharp
// src/Xslt.Transform/XsltCompilerOptions.S6a.cs  (new partial)
/// <summary>XSLT 3.0: run the streamability analysis (XSLT 3.0 chapter 19) and report XTSE3430 and related codes. Default false.</summary>
public bool StreamabilityAnalysis { get; set; }
```

- Off by default. Runner: enable it for bucket H only in P6.2; bucket G stays without it as the regression gate, and a dual run (G with the option on) is the measure of false rejections (P6.3 accumulates fixes). `ProcessorVersion == Xslt20` ignores the option.
- **Doubtful means accepted.** A rejection needs a definite rule: a recognised construct, a definite posture/sweep combination from the spec tables, and (where types matter) a known static type. `Unknown` propagates and never produces an error. This includes: unknown functions, extension functions, anything depending on schema types (19.1.3), constructs inside `xsl:evaluate` or `use-when`-excluded code, nodes reached through `xsl:use-package` overrides, any exception thrown by the analyzer itself (the pass wraps analysis of each declaration in a catch of non-XSLT exceptions and treats it as accepted, never as a rejection or crash).
- Each rule ships with the H test(s) that demand it and at least one G test of the accepting case; a rule that rejects a G test passing today is fixed or narrowed before merge.

## 5. Implementation steps

Step ids: A = P6.2, C = P6.3. Each step is sized for one agent in its own worktree; files are new unless stated. `Walker` files are in `Streaming/Analysis/`.

| Step | Content | Files | Depends on | Parallel |
| --- | --- | --- | --- | --- |
| **A0** | Core model: `Posture`, `Sweep`, `Usage`, `PostureSweep` (with `Unknown`, combine/join/max operations, unit tests for the lattice), `AnalysisResult`, `Violation`, `StreamabilityDiagnostics`; option `StreamabilityAnalysis`; empty `StreamabilityPass.Run` hook wired in `StylesheetCompiler`/`PackageCompiler`; runner switch for H | `Streaming/Analysis/{Posture,Sweep,Usage,PostureSweep,AnalysisResult,Diagnostics}.cs`, `StreamabilityPass.cs`, `XsltCompilerOptions.S6a.cs`, `Compilation/StylesheetCompiler.cs` (one call), `Packages/PackageCompiler.cs` (one call), `tools/XsltRunner/*` (flag), `tests/Xslt.Transform.Tests/Streaming/` | none | first, alone (small) |
| **A1** | Expression walker: all `Expr` records except function calls and paths (literals, variables, sequence, binary, if/for/let/quantified, constructors, lookups, treat/instance-of/cast, inline functions); `Env` and variable bindings; the `sx-*` rules for comma, general comparison, union, map, treat, instance of, square array (the 24 `sx` H tests) | `Streaming/Analysis/ExpressionWalker.cs`, `Env.cs`, `Focus.cs` | A0 | with A2, A3 |
| **A2** | Path walker and axis tables: `Path`, `Step`, `Filter`, `SimpleMap`, predicates, positional predicate rules; `AxisPostures.cs` | `Streaming/Analysis/PathWalker.cs`, `AxisPostures.cs` | A0 (interface of `Walk` agreed in A0) | with A1, A3 |
| **A3** | Function streamability table and call rule: `FunctionStreamabilityTable`, `FunctionCall` / `DynamicCall` rule, `current()`, `position()`, `last()`, `root()`, `innermost`/`outermost`/`reverse`/`count`/`sum`/`avg`/`min`/`max`/`not`/`boolean`/`empty`/`exists`/`filter` (the 21 `sf` H tests) | `Streaming/Analysis/FunctionStreamabilityTable.cs`, `CallWalker.cs` | A0 | with A1, A2 |
| **A4** | Instructions in a streamable mode and templates: `StreamabilityPass` walks `xsl:template` of streamable modes (reads `ModeInfo.Streamable`), the pattern rule (19.8.10), sequence-constructor rules (19.8.3), `apply-templates`, `for-each`, `if`, `choose`, `value-of`, `sequence`, `copy`, `copy-of`, LRE and constructors, AVTs; the 14 mode/template H tests plus the `si-*` subset (38 `si`, minus fork/iterate/for-each-group/merge) | `Streaming/Analysis/InstructionAnalyzer.cs`, `PatternAnalyzer.cs`, `TemplateAnalyzer.cs`, `StreamabilityPass.cs` | A1, A2, A3 | no (integrates A1 to A3); can start with a stub walker returning `Unknown` for the not-yet-merged parts |
| **A5** | Stylesheet function categories (`su-*`): store `streamability` and the first parameter type on the function model; `UserFunctionClassifier` check of bodies and the call rule (26 `su` H tests) | `Streaming/Analysis/UserFunctionClassifier.cs`, `Functions/User/*` (model property, parse), `Static/XsltSchema.S1.cs` (read only) | A1, A2, A3 | with A4 (shares `Walk`, not files) |
| **C1** | `xsl:for-each-group`, `xsl:iterate`, `xsl:fork`, `xsl:on-*` / `xsl:where-populated`, `xsl:map`, `xsl:try` (the rest of the 38 `si`: fork 10, for-each-group 6, iterate 4, map 3) | `Streaming/Analysis/InstructionAnalyzer.*.cs` (partial classes, own files), tests | A4 | with C2, C3 |
| **C2** | Streamable accumulators and `use-accumulators` (7 H tests, XTSE3410/3420 family), accumulator-before/after call rule | `Streaming/Analysis/AccumulatorAnalyzer.cs`, reads `Accumulators/AccumulatorDefinition.cs` | A4 | with C1, C3 |
| **C3** | `xsl:source-document streamable` (store the attribute in the model: `SourceDocument/SourceDocumentInstruction.cs` read), `xsl:merge` / `xsl:merge-source`, `xsl:stream` registration with fallback if P6.0b has not done it, `xsl:global-context-item streamable`; 3 H tests | `Streaming/Analysis/SourceDocumentAnalyzer.cs`, `MergeAnalyzer.cs`, `SourceDocument/SourceDocumentInstruction.cs`, `Merge/MergeInstruction.cs` (store parsed attributes) | A4 | with C1, C2 |
| **C4** | Run G with the option on, collect false rejections, fix or narrow rules; the 2 `error` tests | analyzer files, no test changes | C1-C3 | no |

Order and parallelism: A0, then A1/A2/A3 in parallel (disjoint files; `Walk` signature fixed in A0), then A4 and A5 in parallel, then P6.3: C1/C2/C3 in parallel, then C4. Merge conflicts are limited to `StreamabilityPass.cs` (A4 owns it; C steps add partial classes of `InstructionAnalyzer` in their own files and a one-line registration each).

Gate per step: `dotnet test Xslt.slnx -c Release` plus unit tests of the walker on small hand-written stylesheets (accepted and rejected); after A4 the runner on H and G (option on for H only); no change to the 2.0/3.0 gates or QT3.

## 6. Bucket H families mapped to steps

| Family | Tests | Rules | Step |
| --- | --: | --- | --- |
| `si-*` (LRE 3, assert 1, copy 3, element 3, for-each 4, value-of 1, map 3, for-each-group 6, fork 10, iterate 4) | 38 | 3.1 | A4 for LRE, assert, copy, element, for-each, value-of (15); C1 for map, for-each-group, fork, iterate (23) |
| `su-*` (absorbing 8, ascent 4, filter 4, inspection 4, shallow-descent 6) | 26 | 2.3 | A5 |
| `sx-*` (CommaExpr, FunctionCall, GeneralComp x6, InstanceofExpr, MapExpr, SquareArrayConstructor, TreatExpr, UnionExpr) | 24 | 2.1 (FunctionCall tests need 2.2) | A1 (22), A3 (2 `sx-FunctionCall`) |
| `sf-*` (avg, boolean, count, current, empty, exists, filter, innermost, max, min, not, reverse, sum) | 21 | 2.2 | A3 |
| mode and template constraints (`streamable` 13, `mode` 1) | 14 | 3.1.1 | A4 |
| streamable accumulators | 7 | 3.1.1 | C2 |
| `merge` 2, `source-document` 1 | 3 | 3.1 | C3 |
| `error` (`error-3420a`, `error-3430a`) | 2 | 3.2 | C4 (3430a possibly already in A4); `error-3420a` is the accumulator code (C2) |
| **Total** | **135** | | A about 100, C about 35 |

The counts per step are estimates from the survey family split (a test often needs several rules, so its step is the one completing the last rule). The survey notes that no H test names a rule, so every family is checked against the test's stylesheet when its step starts.
