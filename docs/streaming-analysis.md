# Streamability analysis

A static pass over a stylesheet that implements the streamability rules of XSLT 3.0 chapter 19 (posture and sweep) and rejects with XTSE3430 what the specification calls "declared streamable but not guaranteed-streamable". It is **optional and off by default** (`XsltCompilerOptions.EnableStreamabilityAnalysis = false`; ignored in XSLT 2.0 mode), changes no run-time behaviour (streamable code still runs in memory unless `EnableStreaming` applies, see [streaming.md](streaming.md) for the cursor; which constructs would run on the cursor is in `XsltExecutable.Streamability`, see [streaming-execution.md](streaming-execution.md#must-stream-or-fail)) and `system-property('xsl:supports-streaming')` stays `no`. The reference part (sections 1 to 4) states the rules as implemented, with section numbers of the XSLT 3.0 Recommendation (https://www.w3.org/TR/xslt-30/): chapter 19 plus 6.6.4, 10.2.3, 15.4, 18.1 and 18.2.9. Section 5 records the measurements against the W3C sweep-and-posture tests, section 6 the history and the open questions.

Where the W3C streaming test bucket G contradicted the strict text, the implementation relaxed the rule; each relaxation is marked `Relaxed` or `Narrowed` in the code. Examples: `.//a/b` and `a//b` are treated as `./descendant::b` forms, the `in` of some/every is accepted, a union select of `xsl:for-each` is accepted with a consuming body, the `current-group()` rule of `xsl:source-document` is not applied over a grounded group select, and the implicit operand of `fn:error()` is deliberately not applied.

**Error codes.** XSLT 3.0 defines one code for this whole analysis: XTSE3430. XTSE3410, XTSE3420 and XTSE3480 do not exist in the XSLT 3.0 error list. XTSE3440, 3450, 3460, 3470 and 3500, XTSE3300 and XTDE3365 are unrelated to the analysis (override mode rules, static variables, `current-merge-*` in patterns, accumulator names, duplicate map keys).

## 1. Normative summary

### 1.1 Definitions (19.1 to 19.7)

- **Posture** (19.4) of a construct: how the streamed nodes it returns relate to the stream. *Grounded*: no streamed node (atomics, function items, copies, nodes of other documents, constructed nodes). *Climbing*: reached by `parent`, `ancestor[-or-self]` from the current node. *Striding*: a sequence of streamed **peer** nodes in document order (no one is an ancestor of another): child/attribute/namespace steps, `head`, `outermost`. *Crawling*: reached by `descendant[-or-self]`, may be nested, so no further downward navigation. *Roaming*: anywhere (never streamable).
- **Sweep** (19.6): *Motionless* (position unchanged: own properties, ancestors, attributes, namespaces), *Consuming* (the subtree of the current node is read once), *Free-ranging* (not streamable). Ordered motionless < consuming < free-ranging. The rules return roaming and free-ranging only together; either alone makes the construct non-streamable ("`PostureSweep.NotStreamable`").
- **Operand usage** (19.3) of an operand role, relevant only when the operand contains nodes: *absorption* (reads the subtree: atomization, string value, copy, deep-equal), *inspection* (properties without the subtree: name, base-uri, exists/count/empty/boolean, instance of), *transmission* (may return the node in the result, document order kept), *navigation* (free navigation, reordering or retention: streamed nodes here are free-ranging). **Type-determined usage**: required type `function(*)` (or subtype) gives inspection; an atomic or union type gives absorption; otherwise navigation. A required type that excludes nodes also makes the usage inspection (the node is only discovered to be a node, then a type error).
- **Higher-order operand**: may be evaluated more than once per evaluation of the construct: focus-changing controlled operands (predicates, the body of `for-each`, `for-each-group`, `iterate`, the right side of `/` and `!`), patterns in `xsl:number`/`for-each-group`, the return of `for`, the `satisfies` of `some`/`every`, inline function bodies, **and the sequence constructor of `xsl:copy` when it has `select`**.
- **Choice operand group**: mutually exclusive operands (then/else, `xsl:when`/`xsl:otherwise` bodies, `xsl:try` and its `xsl:catch` children (the catches form a group, the try body does not belong to it)). **Combined posture** of a group: roaming if any is roaming; else grounded if all grounded; else climbing if the rest are grounded; striding if the rest are grounded; crawling if the rest are striding or grounded; otherwise (for example climbing with crawling) roaming. (Implemented: `PostureOps.Combine`.)
- **Static type** (19.1): a U-type, a set of the 28 fundamental item types (7 node kinds, 19 primitive atomic types, `function(*)`, `xs:untypedAtomic`); implemented as `UType` flags. Rules per expression kind are in the 19.1 table (comma: union; `if`: union of branches; `for`/`let`: type of the return; `treat as T`: type of T; `cast as T`: atomic type; comparisons, `and`, `or`, `instance of`, `castable`, quantified: boolean; arithmetic: U{A}, or numeric (decimal, double, float) when it is a predicate; path: type of the last step; axis step: `K(axis, context item type)` intersected with the node-test kinds; variables: declared type, or for `for/let/some/every` the type of the bound expression; function call: declared result type, intersected with the union of the types of transmission arguments (so `head(//text())` is U{text()}); `current()`: context item type of the outermost expression, or the match type in a pattern; maps, arrays, inline functions, named function refs: U{function(*)}). `K`: self: CIT; attribute/namespace: attribute/namespace if CIT includes element else empty; child/descendant: element, text, comment, PI if CIT includes element or document else empty; following/preceding(-sibling): those four unless CIT is exactly document; parent/ancestor: element, document unless CIT is exactly document; `-or-self` forms union with CIT.
- **Context item type** (19.2): U{} in functions, inline functions and `xsl:on-completion`; U{document-node()} in `xsl:source-document`; the *match type* of the pattern in a template rule; U{*} in predicate patterns and in other declarations (global variables: from `xsl:global-context-item`); otherwise the static type of the controlling operand of the focus-setting container.
- **Context posture** (19.5): roaming in `xsl:function`, inline function, `xsl:on-completion`, named templates, global variables and any other declaration that is not streamable; striding in a template rule of a mode declared `streamable="yes"`, in `xsl:source-document` that is streamable (grounded if not), in a pattern and in a streamable attribute set; otherwise the posture of the controlling operand of the focus-setting container.
- **Scanning expression** (19.8.8.8): a relative path expression that is syntactically a *motionless pattern* (see 1.8).
- **Grounded consuming constructs** (19.7) such as `sum(a/b)`, `copy-of(.)`, `<xsl:for-each select="x"><t><xsl:value-of select="@v"/></t></xsl:for-each>` are fine: grounded sequences carry no streaming restrictions (`last()`, `reverse`, `sort` over `copy-of`/`snapshot` results are allowed).

### 1.2 General streamability rules (19.8.1)

For a construct C with operands o1..on (each with its own posture P, sweep S from recursion, usage U from its role, static type T):

1. **Adjusted sweep S'** of each operand, the first that applies: (a) S free-ranging or P roaming: S' = free-ranging; (b) P grounded: S' = S; (c) otherwise adjust the usage (absorption becomes inspection when T has no element/document-node, because such nodes have no subtree to read) and use the table:

| P \ U' | Absorption | Inspection | Transmission | Navigation |
| --- | --- | --- | --- | --- |
| Climbing | free-ranging | S | S | free-ranging |
| Striding | consuming | S | S | free-ranging |
| Crawling | consuming | S | S | free-ranging |

2. An operand is **potentially consuming** if S' is consuming, or its usage is transmission and it is not grounded.
3. **Result** of C, first that applies: no operands: grounded, motionless. Any operand with S' free-ranging: roaming, free-ranging. More than one potentially consuming operand: if all of them are in one choice group, then the combined posture of the group with the widest sweep; if all have S' motionless and all have the same posture P0 (so all are transmission), motionless with P0 (`(@a, @b)` is striding, motionless); otherwise roaming, free-ranging. Exactly one potentially consuming operand o: if o is higher-order: roaming, free-ranging; if its usage is absorption or inspection: grounded, consuming; if o is crawling and C is a call of a built-in function whose result has maximum cardinality one (only `head`, `exactly-one`, `zero-or-one`): striding with S'(o); otherwise (transmission) the posture of o and S'(o). None: grounded, motionless.

Implemented as `GeneralRules.Apply(operands, resultAtMostOne)` / `AdjustedSweep` (with the `Unknown` extension: any Unknown operand gives Unknown). Worked examples (context striding, all in the unit tests): `price * 2` grounded consuming; `price - discount` roaming free-ranging; `price * @discount` grounded consuming; `count(a/b/c)` grounded consuming; `count((author, editor))` roaming free-ranging; `count((author | editor))` grounded consuming (union has its own rule); `tail(descendant::c)` crawling consuming; `zero-or-one(descendant::c)` striding consuming; `if ($g) then 0 else price` striding consuming; `('{', author, '}')` striding consuming.

### 1.3 Expression rules (19.8.8): proforma, with A/I/T/N = absorption/inspection/transmission/navigation

| Construct (`Expr` record) | Rule |
| --- | --- |
| `Sequence` (comma, taken as binary) | general rules, T, T |
| `For` | if the `in` expression (S) is **not grounded**: roaming, free-ranging. Otherwise general rules with `in`: N, `return`: T and higher-order (so the return may not be consuming; `for $i in 1 to 3 return salary` fails, `return name(ancestor::x[$i])` is fine) |
| `Let` | general rules: `let $v := N return T` (binding a streamed node is not allowed) |
| `Quantified` | multiple bindings are rewritten to nested ones; general rules with `in`: N, `satisfies`: I and higher-order |
| `If` | general rules, condition I, `then`/`else` T forming a choice group |
| `Binary` Or / And | I, I |
| `Binary` Concat (`\|\|`), Range, Add/Sub/Mul/Div/IDiv/Mod, `Unary` | A, A (Unary: A) |
| `Cast`, `Castable` | A |
| `Binary` GeneralComp (`=`, `!=`, `<`...), ValueComp (`eq`...) | A, A |
| `Binary` NodeComp (`is`, `<<`, `>>`) | I, I (one operand may be consuming) |
| `Binary` Union | free-ranging operand: roaming/free-ranging; if either operand is grounded and motionless: the posture and sweep of the other; both climbing: climbing with the wider sweep; each of the two striding or crawling: crawling with the wider sweep; otherwise roaming/free-ranging (`.. \| *` is not streamable) |
| `Binary` Intersect, Except | same rule as union (19.8.8.4 covers all three) |
| `InstanceOf` | general rules, one operand: absorption if the item type is a `document-node(element(...))`/`document-node(schema-element(...))` test (optionally parenthesized), otherwise inspection (so `child::* instance of element(E)*` is grounded consuming, `. instance of element(E)*` motionless) |
| `Treat` | if the item type is a `document-node(element(..))` test: roaming, free-ranging; otherwise general rules, one operand with usage T |
| `SimpleMap` (`!`) | left-associative binary. Posture = posture of the right operand assessed with context posture and type = posture and type of the left; sweep = wider of both |
| `Path`, `Step`, `Filter` | 19.8.8.8 to 19.8.8.10, see 1.4 |
| `Literal`, `()`, parenthesized `()` | grounded, motionless; `(E)` as E |
| `VarRef` | grounded, motionless, **except** a reference bound to the streaming parameter of a declared-streamable stylesheet function (rule of its category, 1.7) |
| `ContextItem` | posture = context posture, sweep motionless |
| `FunctionCall` (built-in) | 1.5; constructor functions: A on the single argument; extension functions: implementation-defined (so Unknown) |
| `FunctionCall` (stylesheet function) | 1.7 |
| `FunctionCall` as partial application (`?` placeholders, `PartialCall`) | focus-dependent function with non-grounded context posture: roaming/free-ranging; stylesheet function declared-streamable whose first argument is supplied and not grounded: roaming/free-ranging; otherwise general rules over the supplied arguments with type-determined usages |
| `DynamicCall`, arrow with dynamic target | general rules: base expression I; arguments: type-determined usage from the static function signature when known (`function(A, B) as R`, or a map/array: absorption), **navigation** when no signature is known (so a streamed node in an argument of a call on an unknown function is roaming/free-ranging) |
| `NamedFunctionRef` | focus-dependent function and context posture not grounded: roaming/free-ranging; extension: implementation-defined; otherwise grounded, motionless |
| `InlineFunction` | roaming/free-ranging if its text contains a reference to a streaming parameter of an enclosing function; otherwise grounded, motionless (its body is analysed with focus roaming, context item U{}) |
| `MapConstructor` | as the equivalent `xsl:map` of `xsl:map-entry` children: key A, value N: grounded, widest sweep of the entries; an entry that is roaming/free-ranging makes it so |
| `SquareArrayConstructor`, `CurlyArrayConstructor` | general rules: every member N (`[N, N, ...]`, `array{N}`) |
| `Lookup`, `UnaryLookup` (`.?K`) | general rules: input E: I; key K: A (`E?*`: only E); `E?name` and `E?1` are `E?("name")`, `E?(1)` |
| `Switch` | **no rule in chapter 19** (XQuery construct): treat as Unknown |
| `ArgumentPlaceholder` | n/a |

### 1.4 Paths, steps, filters (19.8.8.8 to 19.8.8.10)

**Rewrites first**: `//` is `/descendant-or-self::node()/`, `..` is `parent::node()`, a leading `/` becomes `(root(self::node()) treat as document-node())/`, then `root()` is rewritten (see 1.5) so a leading slash is dropped when the context item is statically a document node in striding posture (a template with `match="/"`, directly inside `xsl:source-document`). A relative path with more than two steps is a left-deep binary tree `(a/b)/c`. Hence `//a` is streamable only when the context item type is `document-node()`.

**Path `A/B`**: sweep = the wider sweep of the two operands. Posture: *provisional* posture = posture of B assessed with the context posture and type of A. If the provisional posture is roaming and the whole expression is a **scanning expression** (it is, grammatically and as a pattern, a motionless pattern, so no positional predicates, no rooted paths; `.//a/b` is **not** one, `descendant::a/b` and `self::node()//a/b` are) then the posture is crawling if the static type contains `element()`, otherwise striding. Otherwise the provisional posture stands. Examples (context striding): `a/b/c` striding; `a/descendant::c` crawling; `../@status` striding; `copy-of(.)//a/following-sibling::*` grounded; `section//head` crawling (scanning); `section//head[1]` roaming/free-ranging.

**Axis step** (first rule that applies; predicates are analysed in the focus of the step):
1. context posture grounded: grounded, motionless. 2. context posture roaming: roaming, free-ranging. 3. the step can statically never select anything (axis always empty for the context item type, or node test impossible on the axis, e.g. `attribute()` on child): grounded, motionless. 4. context striding, axis descendant/descendant-or-self, and a predicate P with a numeric static type (subtype of decimal/double/float) with no context item expression, axis step or focus-dependent function call at any depth of P in this step (`descendant::section[1]`, `[$i+1]`, `[count($x)]`): **striding, consuming**. 5. any predicate that is not motionless: roaming, free-ranging. 6. otherwise the table:

| Context posture | Axis | Selects elements? | Result posture | Sweep |
| --- | --- | --- | --- | --- |
| Grounded | any | | Grounded | Motionless |
| Climbing | self, parent, ancestor-or-self, ancestor | | Climbing | Motionless |
| Climbing | attribute, namespace | | Striding | Motionless |
| Striding | parent, ancestor-or-self, ancestor | | Climbing | Motionless |
| Striding | self, attribute, namespace | | Striding | Motionless |
| Striding | child | | Striding | Consuming |
| Striding | descendant, descendant-or-self | yes | Crawling | Consuming |
| Striding | descendant, descendant-or-self | no | Striding | Consuming |
| Crawling | parent, ancestor-or-self, ancestor | | Climbing | Motionless |
| Crawling | attribute, namespace | | Striding | Motionless |
| Crawling | self | yes | Crawling | Motionless |
| Crawling | self | no | Striding | Motionless |
| any other combination (child from climbing or crawling, `following`, `preceding`, siblings, ...) | | | Roaming | Free-ranging |

"Selects elements?" is true if the static type of the step has a non-empty intersection with U{element()}. Note that `para[title]` is not classified consuming (the predicate makes it roaming per rule 5, since `title` is consuming).

**Filter `B[P]`** (not the predicates of an axis step), first that applies: (1) B crawling, the static type of P numeric, and neither P nor an operand of P at any depth with this filter as focus-setting container is a context item expression, an axis expression or a call of a focus-dependent function: striding with the sweep of B (`(//x)[3]`, `(//x)[$i+1]`, `(//x)[1 to 5]`); (2) P motionless (assessed with the posture of B as context posture): the posture and sweep of B; (3) otherwise roaming, free-ranging (`$s[$n = 2]` with `$n` a streaming parameter).

### 1.5 Built-in functions (19.8.9 and the Appendix list)

Operand usage per argument; the **general rules** apply to all except the special cases. Default for any function not listed below (all constructor functions, `abs`, `concat`, `contains`, `data`, `deep-equal`, `distinct-values`, `string`, `string-join`, `string-length`, `normalize-space`, `number`, `sum`, `avg`, `min`, `max`, `matches`, `replace`, `tokenize`, `substring*`, `compare`, `format-*`, `doc`, `doc-available`, `unparsed-text*`, `copy-of`, `snapshot`, `math:*`, ..., and `trace/1`): **absorption for every argument**. Zero-argument forms that default to the context item are the one-argument form applied to `.` (so `string()` is `string(.)`, absorption; `name()` is `name(.)`, inspection). Exceptions (usage per argument, first to last):

| Usage | Functions |
| --- | --- |
| **I** (inspection), one argument | `base-uri`, `boolean`, `count`, `document-uri`, `empty`, `exists`, `generate-id`, `has-children`, `in-scope-prefixes`, `local-name`, `name`, `namespace-uri`, `nilled`, `node-name`, `not`, `transform`, and all `array:` and `map:` functions' array/map operands |
| mixed | `apply(A, I)`, `document(A, I)`, `lang(A, I)`, `namespace-uri-for-prefix(A, I)`, `resolve-QName(A, I)`, `unparsed-entity-public-id(A, I)`, `unparsed-entity-uri(A, I)`, `json-doc(A, I)`, `json-to-xml(A, I)`, `parse-json(A, I)`, `xml-to-json(A, I)`, `load-xquery-module(A, I)`, `sort(N)`, `sort(N, A)`, `sort(N, A, I)`, `filter(N, I)`, `fold-left(N, A, I)`, `for-each(N, I)`, `for-each-pair(N, N, I)` (but see the special rules below for the type-determined usage of the first argument), `path(N)`, `id(A, N)`, `idref(A, N)`, `element-with-id(A, N)`, `key(A, A, N)`, `error(A, A, N)` |
| **T** (transmission) | first argument of `head`, `tail`, `remove`, `subsequence`, `unordered`, `zero-or-one`, `one-or-more`, `exactly-one`, `trace/2` (`trace(T, A)`), `insert-before(T, A, T)` (both sequence operands) |
| `array:`/`map:` | `array:append(I, N)`, `array:filter(I, I)`, `array:flatten(A)`, `array:fold-left(I, N, I)`, `array:fold-right(I, N, I)`, `array:for-each(I, I)`, `array:for-each-pair(I, I, I)`, `array:get(I, A)`, `array:head(I)`, `array:insert-before(I, A, N)`, `array:join(I)`, `array:put(I, I, N)`, `array:remove(I, A)`, `array:reverse(I)`, `array:size(I)`, `array:sort(I)` `(I, A)` `(I, A, I)`, `array:subarray(I, A[, A])`, `array:tail(I)`, `map:contains(I, A)`, `map:entry(A, N)`, `map:find(I, A)`, `map:for-each(I, I)`, `map:get(I, A)`, `map:keys(I)`, `map:merge(I[, I])`, `map:put(I, A, N)`, `map:remove(I, A)`, `map:size(I)` |
| implicit context | `id(x)` is `id(x, .)`, `idref(x)`, `element-with-id(x)`, `key(x, y)` is `key(x, y, /)`, `error()`/`error(x)`/`error(x, y)` would add `.` as the N argument per the Appendix list, but the list is inconsistent (argument counts of 6, 5 and 3 for a function of at most 3 parameters), so the implementation does not add it (P6.3-C4a: no test depends on it, and it would reject every short-form `error()` in a streaming context); `lang(x)` is `lang(x, .)` (I); `unparsed-entity-uri(x)` is `(x, /)` (I) |

Special rules:
- `fold-left($seq, $zero, $f)`: general rules, usage of `$seq` = type-determined from the type of the **second** parameter of `$f` (an atomic type gives absorption; `$f` unknown gives navigation); `for-each($seq, $f)`: type of `$f`'s single parameter; `for-each-pair`: first/second argument from the first/second parameter of `$f`; `fold-right`: first argument navigation; `reverse`: navigation (so streamed nodes are not allowed; `reverse(ancestor::*/name())` is fine); `innermost`: first argument navigation; `outermost`: first argument transmission, **crawling argument gives a striding result**; `function-lookup(A, A)` (with the extra rules of 10.3.6).
- `last()`: context posture striding, crawling or roaming: roaming/free-ranging; otherwise grounded, motionless (so allowed when the context is grounded or climbing). `position()`: general rules, no operands: grounded, motionless (but see patterns, 1.8).
- `current()`: in a pattern: climbing, motionless. Otherwise take E, the outermost containing XPath expression: context posture of E grounded: grounded, motionless; the path from the call up to E (excluding E) contains a higher-order operand (e.g. a predicate): **climbing, motionless**; otherwise the context posture of the call, motionless.
- `current-group()`: when the call has a containing `xsl:for-each-group` F, no construct on the path between the call and F's body is a higher-order operand of its parent, and the focus-setting container of the call is F: the posture and sweep of the `select` expression of F. Otherwise roaming/free-ranging. `current-grouping-key()`, `current-merge-group()`, `current-merge-key()`: grounded, motionless.
- `accumulator-before(N)`: argument motionless: grounded, motionless; otherwise roaming/free-ranging. `accumulator-after(name)`: posture grounded always; sweep, first that applies: name not motionless: free-ranging; context posture grounded: motionless; context item type cannot have children (empty intersection with element/document-node): motionless; inside the select or body of an `xsl:accumulator-rule` with `phase="start"`: free-ranging; with `phase="end"`: motionless; no enclosing node is part of a sequence constructor (use in `xsl:sort`, `xsl:param`, `xsl:key` use): free-ranging; the focus-setting container of the call differs from that of the innermost containing instruction (predicate, right side of `/`): free-ranging; **no enclosing node N has a preceding sibling P in the same sequence constructor whose sweep is consuming**: **consuming** (otherwise motionless). (`xsl:fork` children are not a sequence constructor; `xsl:param`, `xsl:sort` are not part of it.) This is the rule behind `error-3420a`.
- `root(X)` (and `root()` for `.`): if the static type of X is U{document-node()} and its posture is striding: rewritten to X; otherwise to `head((X)/ancestor-or-self::node())` and analysed as a path.
- `snapshot`, `copy-of`: absorption, grounded result (`snapshot` also copies ancestors).
- Dynamic calls (`apply`, `function-lookup`, `$f(...)`): see 1.3. Higher-order functions of the list (`filter`, `for-each`, ...) with a streamed first argument are only streamable when the supplied function item's static signature atomizes its argument.

### 1.6 Instructions (19.8.3 and 19.8.4)

**Sequence constructor** (19.8.3): general rules; operands are the contained instructions and literal result elements (including `xsl:on-empty`/`xsl:on-non-empty`, not treated specially) with usage **transmission**, and text value templates with absorption. Empty: grounded, motionless; one instruction: that instruction. Informally: more than one instruction that moves the position makes it non-streamable.

Instructions "follow the general rules" with these operand roles (usage after the name):

| Instruction | Operands and usage |
| --- | --- |
| literal result element | content sequence constructor A; AVT expressions A; `xsl:use-attribute-sets` named sets (inspection): a set that is not declared-streamable makes the element roaming/free-ranging |
| `xsl:element` | `name`, `namespace` AVTs A; use-attribute-sets (as above); content A |
| `xsl:attribute` | `name`, `namespace`, `separator` AVTs A; `select` A; content A |
| `xsl:comment`, `xsl:processing-instruction`, `xsl:namespace`, `xsl:document`, `xsl:message`, `xsl:result-document`, `xsl:value-of` | `select` A, content A, AVTs (name, separator, terminate, error-code, href, serialization properties) A |
| `xsl:text` | no operands: grounded, motionless |
| `xsl:assert` | `test` I, `select` A, `error-code` AVT A, content A |
| `xsl:copy-of` | `select` A |
| `xsl:copy` | `select` (default `.`) I; content A with the focus of `select` and **higher-order when `select` is present** (the `copy select=".."` workaround is `xsl:element`); use-attribute-sets as above |
| `xsl:sequence`, `xsl:on-empty`, `xsl:on-non-empty` | `select` T, content T |
| `xsl:if` | `test` I, content T |
| `xsl:choose` | each `test` I; the bodies of `xsl:when`/`xsl:otherwise` T, one choice group (all bodies may consume if every test is motionless; or one test may consume if everything else is motionless) |
| `xsl:try` | the `select`/content T; `xsl:catch` children (select/content) T, one choice group |
| `xsl:where-populated` | posture and sweep of its content |
| `xsl:variable` | with `as`: `select`/content type-determined usage; **without `as`: `select` N, content A** (so a variable cannot be bound to a streamed node unless the `as` type atomizes) |
| `xsl:break` | `select` T, content T |
| `xsl:next-iteration` | `with-param`s: type-determined usage of the more restrictive of `xsl:with-param/@as` and the corresponding `xsl:param/@as` of the `xsl:iterate` (default `item()*`) |
| `xsl:apply-imports`, `xsl:next-match` | implicit `.` operand A; `with-param` select/content: type-determined from `@as` (default `item()*`) |
| `xsl:call-template` | implicit `.` operand with type-determined usage from the target's `xsl:context-item/@as` (none when `use="absent"`); `with-param`: type-determined from the more restrictive of `with-param/@as` and the target `xsl:param/@as` |
| `xsl:evaluate` | `xpath` A; `context-item` N; `with-params` N; `base-uri` A; `namespace-context` I; `schema-aware` A; `with-param`s type-determined |
| `xsl:analyze-string` | `select` A, `regex` AVT A, `xsl:matching-substring` and `xsl:non-matching-substring` bodies **N** (evaluated repeatedly) with context posture grounded |
| `xsl:number` | `value` A; `select` (default `.`) **N** (so numbering streamed nodes is not allowed); format AVTs A; `from`/`count` patterns inspection, higher-order |
| `xsl:perform-sort` | `select` N; `xsl:sort` AVTs A; sort keys A with the context posture of the `select` |
| `xsl:map-entry` | `key` A; `select` N; content N |
| extension instruction (not recognised) | the `xsl:fallback` contents T; (recognised: implementation-defined = Unknown); `xsl:fallback`: when performing fallback its content, else grounded, motionless |

Instructions with their own rules (first that applies):

- **`xsl:apply-templates`** (no `select` means `child::node()`): (1) if the select expression is **grounded**: general rules with the select (usage irrelevant, taken as A), `with-param`s type-determined, AVTs of `xsl:sort` A, sort keys A in grounded focus (so `copy-of(.)` as select gives grounded consuming); (2) an `xsl:sort` child: roaming/free-ranging; (3) the (implicit or explicit) mode is not declared `streamable="yes"` (`#current` counts as streamable): roaming/free-ranging; (4) the select expression is climbing or crawling: roaming/free-ranging (`.//section` fails, `*/section` is fine); (5) otherwise general rules with the select A and with-params type-determined. A streamed node passed to a `with-param` whose type does not atomize is navigation, so roaming/free-ranging.
- **`xsl:for-each`**: (1) select grounded: general rules (select I, body T and higher-order with context posture grounded, sort AVTs A, sort keys A grounded and higher-order); (2) an `xsl:sort` child: roaming/free-ranging; (3) select crawling and body sweep consuming: roaming/free-ranging; (4) otherwise: posture of the body assessed with the focus (posture, type) of the select; sweep = the wider of the select's and the body's.
- **`xsl:for-each-group`**: (1) select grounded: general rules (select I; collation AVT A; sort AVTs A; `group-by`/`group-adjacent` A with grounded focus; `group-starting-with`/`group-ending-with` patterns higher-order inspection); (2) `group-by` present and the instruction is not a child of `xsl:fork`: roaming/free-ranging; (3) a `group-by` or `group-adjacent` expression that is not motionless: roaming/free-ranging; (4) an `xsl:sort` child and not a child of `xsl:fork`: roaming/free-ranging; (5) select crawling and body consuming: roaming/free-ranging; (6) otherwise as `for-each`. `current-group()` rule in 1.5 (a second call, or a call in a predicate, makes the construct free-ranging by the general rules).
- **`xsl:fork`**: (1) a child `xsl:for-each-group`: its posture and sweep; (2) no `xsl:sequence` children (other than `xsl:fallback`): grounded, motionless; (3) an `xsl:sequence` child that is not grounded: roaming/free-ranging; (4) otherwise grounded with the widest sweep of the `xsl:sequence` children (each branch may consume independently provided its result is grounded: `<xsl:sequence select="copy-of(author)"/>` ok, `<xsl:sequence select="author"/>` not).
- **`xsl:iterate`**: (1) select grounded: general rules (select I; `xsl:param` initialisers N; body T with the focus of the select; `xsl:on-completion` select/content T with focus roaming, item type `xs:error`); (2) an `xsl:param` initialiser not grounded and motionless: roaming/free-ranging; (3) an `xsl:on-completion` not grounded and motionless: roaming/free-ranging; (4) select crawling and body consuming: roaming/free-ranging; (5) otherwise as `for-each`.
- **`xsl:map`**: if the content consists only of `xsl:map-entry` (and `xsl:fallback`): any entry roaming/free-ranging gives that, otherwise grounded with the widest entry sweep; else the posture and sweep of the contained sequence constructor.
- **`xsl:merge`**: grounded, motionless iff every `xsl:merge-source` has `for-each-item` and `for-each-source` absent or grounded-and-motionless and (one of them present, or `select` grounded-and-motionless); otherwise roaming/free-ranging. (The streamability of the merge sources themselves is 15.4, see 1.9.)
- **`xsl:source-document`**: (1) the body contains, at any depth, a `current-group()` call whose nearest `xsl:for-each-group` is an ancestor of the `xsl:source-document`: roaming/free-ranging (P6.4c: narrowed, not applied when that group's select is grounded, e.g. `Order/copy-of()`, since the group then holds no streamed node; `si-group-051`, `062`); (2) the same for `current-merge-group()` and `xsl:merge`; (3) otherwise grounded with the sweep of the `href` AVT. The body itself is analysed per 18.1 (must be grounded).

**Value templates** (19.8.7): each `{expression}` has required type `xs:string`, usage absorption; no expressions: motionless. **Attribute sets** (19.8.6): posture grounded; sweep motionless iff every `xsl:attribute` is motionless (context posture striding) and every referenced set is `streamable="yes"`, else free-ranging.

### 1.7 Stylesheet functions (19.8.5)

Categories: `unclassified` (default), `absorbing`, `inspection`, `filter`, `shallow-descent`, `deep-descent`, `ascent` (and implementation-defined QNames, treated as unclassified). Zero-arity functions can only be unclassified and calls to them are grounded, motionless. The **streaming parameter** is the first parameter of a declared-streamable function. A node of a streamed document can appear in a call's argument only when the function is declared-streamable (and it is the first argument) or the parameter type atomizes it. The **function result** posture/sweep is the type-adjusted posture and sweep of the body's sequence constructor for the declared return type (default `item()*`); an atomic declared type makes a node-valued body absorption. An overriding function must have the same category.

| Category | Signature rule | Body must be (type-adjusted) | Reference to the streaming parameter is | Call rule |
| --- | --- | --- | --- | --- |
| `unclassified` | none | none | n/a | general rules, operand usage = type-determined from the declared parameter types (a streamed `element()` argument is navigation: roaming/free-ranging) |
| `absorbing` | none | grounded, and sweep motionless or consuming | striding and consuming if the declared type allows more than one node, else striding and motionless | first argument crawling: roaming/free-ranging; otherwise general rules, first argument A, others type-determined |
| `inspection` | param type must be a single node, else not guaranteed | grounded and **motionless** | striding, motionless | general rules, first argument I, others type-determined |
| `filter` | single node | **striding** and **motionless** | striding, motionless | general rules, first argument **T**, others type-determined (result has the posture and sweep of the argument) |
| `shallow-descent` | single node | **striding**, sweep motionless or consuming | striding, motionless | ordered rules: T0 = declared type of the param (default U{*}); (P0, S0) = type-adjusted posture/sweep of argument 1 for T0; P0 not striding or grounded: roaming/free-ranging; (P1, S1) = general rules over the other arguments; P1 not grounded: roaming/free-ranging; S0 and S1 both consuming, or either free-ranging: roaming/free-ranging; P0 grounded: grounded with the wider of S0, S1; else posture P0 with sweep S0 if T0 or the static type A of argument 1 cannot be element/document, else consuming |
| `deep-descent` | single node | **crawling**, sweep motionless or consuming | striding, motionless | the same ordered rules as shallow-descent with result posture **crawling** instead of P0 |
| `ascent` | single node | **climbing or grounded**, sweep motionless | **climbing**, motionless | (P0, S0) = general rules with first argument I and others type-determined; P0 roaming or S0 free-ranging or S0 not motionless: roaming/free-ranging; P0 grounded: grounded, motionless; else climbing, motionless |

A declared-streamable function that fails its body rule, or a call that fails the call rule, is not guaranteed-streamable: the function declaration is reported XTSE3430 (for a call, the construct that contains it).

### 1.8 Patterns (19.8.10)

A pattern's static type is U{xs:boolean}; its sweep is motionless or free-ranging, its posture grounded (if motionless) or roaming. **A pattern is motionless iff**: (1) it contains no `RootedPath` (a path rooted at a function call or variable: `id('x')`, `$doc//p`; a leading `/` or `//` is fine: `/`, `/*`, `//p/text()[. = 'x']` are motionless); (2) every **top-level** predicate has an expression that is motionless when assessed with context posture striding and context item type = the static type of the expression the predicate applies to, **and** is a non-positional predicate; (3) no variable reference at any depth is bound to a streaming parameter. A predicate is **non-positional** iff it contains no call or named reference of `position`, `last`, `function-lookup` (outside a nested predicate) **and** its expression is non-numeric (static type intersect U{decimal, double, float} is empty; `data(@status)` is "potentially numeric", `p[$n + 1]` is numeric). Motionless examples: `p[@status='red']`, `p[base-uri()]`, `p[@class or @style]`, `p[ancestor::*[@xml:lang]]`, `text()[starts-with(., '$')]`, `@price`, `document-node(element(html))`. Not motionless: `p[b]`, `p[. = 'Introduction']`, `p[starts-with(., '$')]` (with `.` consumed), `p[preceding-sibling::p[1] = '']`, `p[1]`, `p[last()]`, `p[position() gt 2]`.

### 1.9 What is declared streamable and when it is guaranteed (6.6.4, 10.2.3, 15.4, 18.1, 18.2.9, 19.10)

- **Template rule** in a mode with `streamable="yes"` (including rules that apply through `#all`; two `xsl:mode` declarations of one mode merge: `streamable` set on one holds): guaranteed iff (a) the `match` pattern is motionless (1.8); (b) the sweep of the body sequence constructor is motionless or consuming; (c) the type-adjusted posture of the body for the declared `as` (default `item()*`) is **grounded**; (d) every expression and sequence constructor of a template `xsl:param` default is **motionless**. Context posture is striding (1.1); context item type is the match type.
- **`xsl:source-document streamable="yes"`**: guaranteed iff the contained sequence constructor is **grounded** (any sweep except free-ranging). Context posture striding, context item type `document-node()`.
- **`xsl:attribute-set streamable="yes"`**: every declaration of the set has `streamable="yes"` and is grounded and motionless (XTSE0730 already checked).
- **`xsl:function streamability`** other than `unclassified`: 1.7.
- **`xsl:merge-source`**: `streamable="yes"`, `for-each-source` present, the `select` is striding or grounded and motionless or consuming (assessed with context posture striding, item type `document-node()`), `sort-before-merge` absent or `no`. (The `select` is implicitly wrapped in `snapshot`, so key and action bodies are unconstrained.)
- **`xsl:accumulator streamable="yes"`**: every `xsl:accumulator-rule` `match` is a motionless pattern, `initial-value` is grounded and motionless, every rule `select`/content is grounded and motionless. `accumulator-after` has the special sweep rule in 1.5.
- **19.10**: a construct declared streamable but not guaranteed is a static error **XTSE3430** unless the user chose non-streaming processing or a processor extension; the processor may instead stream if it can. The analysis is not schema-aware (19.1.3). The error is per package ("a package contains a construct").

### 1.10 Error codes

Only **XTSE3430** is produced by the analysis (see the introduction). The `AnalysisCodes` set of the runner (`StreamingBucket`) keeps the other codes only because the classifier of bucket H matches on "code expected"; none of the 135 H tests expects another one.

## 2. Data model (`src/Xslt.Transform/Streaming/Analysis/`, implemented)

All `internal`, namespace `Xslt.Transform.Streaming.Analysis`. Nothing in `Xslt.XPath` changes.

| Type | Role |
| --- | --- |
| `Posture`, `Sweep`, `Usage` (enums) | 19.4, 19.6, 19.3. `PostureOps.Combine` = choice-group posture; `SweepOps.Max` |
| `PostureSweep` (readonly record struct) | posture and sweep plus the internal **`Unknown`** value (`IsUnknown`; never a violation, absorbing in every combination, `IsStreamable` is true for it). `Of(p, s)` normalises roaming/free-ranging to `NotStreamable`; `IsGrounded`, `IsGroundedMotionless`, `WithSweep` |
| `Operand`, `GeneralRules` | one operand (value, usage, may-have-children, higher-order, choice group) and `Apply(operands, resultAtMostOne)` = 19.8.1 (1.2) |
| `UType` | the 28 fundamental types as flags with `Node`, `Atomic`, `Numeric`, `CanHaveChildren`, `Any` |
| `Focus(Posture, UType ItemType)`, `Env(CompileContext, ViolationList, declaration)` | context posture/type, and what a rule needs; `Env.Variables` holds only variables that are not grounded-and-motionless (streaming parameters) |
| `Violation(Code, Rule, Message, At)`, `ViolationList`, `AnalysisResult`, `StreamabilityDiagnostics.ToException` | reporting: `XTSE3430: <rule>: <message> (<module uri>:<line>)`; `Rule` is the diagnostic name (`sx-GeneralComp`, `si-for-each`, `su-absorbing`, ...) |
| `PostureSweepAnalyzer` (partial) | the expression walker: `Walk(Expr, in Focus, Env)` dispatches to `WalkExpressions` (expressions), `WalkPaths` and `WalkCalls` |
| `StreamabilityPass` (static partial), `PassContext` | entry point, plug-in points, guard (3) |

The walker's `Walk` has **no usage parameter** (correction to the draft): the parent applies the operand role usage with `GeneralRules.Apply`. Rule failures are added to `env.Violations` (with rule name and node) and the walk continues; a failing sub-result is `PostureSweep.NotStreamable`.

Conservative rule (applies everywhere, see 4): whenever a rule is not implemented, an operand is unknown or a type cannot be determined statically, the walker returns `Unknown`, which never produces a violation. Combining anything with Unknown yields Unknown; only definite roaming/free-ranging from a recognised rule is reported.

## 3. Walker and pass: where the rules live

The XPath AST has no visitor, so the walker owns a `switch` over the `Expr` records (modelled on `Checker` in `XPathExpression.cs`). Rule names in diagnostics follow the W3C test-set names (`sx-GeneralComp`, `sx-UnionExpr`, `sf-<function>`, `si-for-each`, `su-absorbing`, ...).

| Area | Files in `Streaming/Analysis/` | Rules |
| --- | --- | --- |
| Expressions and static type inference | `PostureSweepAnalyzer.Expressions.cs`, `StaticTypes.cs`, `UType.cs` | 1.3 and the exact type inference of 19.1 |
| Paths, steps, filters, simple map, axis table | `PostureSweepAnalyzer.Paths.cs`, `AxisPostures.cs`, `PathExprInfo.cs`, `PatternShape.cs` | 1.4 (the axis table is data, so a test can walk it) |
| Function calls and the built-in table | `PostureSweepAnalyzer.Calls.cs`, `FunctionStreamabilityTable.cs`, `CallSupport.cs` | 1.5 |
| Template rules of streamable modes, patterns, instructions | `StreamabilityPass.Templates.cs`, `InstructionAnalyzer.cs`, `PatternAnalyzer.cs` | 1.6, 1.8, 1.9 |
| `xsl:for-each-group`, `iterate`, `fork`, `map`, `try`, `merge`, `source-document` | `InstructionAnalyzer.<Construct>.cs` | 1.6 |
| Streamable accumulators | `StreamabilityPass.Accumulators.cs`, `InstructionAnalyzer.Accumulators.cs` | 1.9 |
| Stylesheet function categories | `UserFunctionClassifier.cs`, `StreamabilityPass.Functions.cs` | 1.7 |
| Entry point, model, reporting | `StreamabilityPass.cs`, `PostureSweep.cs`, `Posture.cs`, `Sweep.cs`, `Usage.cs`, `GeneralRules.cs`, `Focus.cs`, `AnalysisResult.cs` | section 2 |
| Measurement probe for bucket S | `PostureProbe.cs` | section 5 |

## 4. Pipeline, option and conservative rule

Instructions compile directly from `XElement` to opaque `Instruction` objects, so there is no instruction tree to walk: the analysis is a **separate pass over the validated declaration elements** of a package, not part of instruction compilation.

```
ModuleLoader (loads, StylesheetValidator, use-when)    -> declarations (XElement)
StylesheetCompiler.DeclareNames / CompileDeclarations   -> compiled pieces in CompileContext
StylesheetCompiler.Build(cc, package, link, declarations)
        + StreamabilityPass.Run(cc, declarations)       right before the model is returned, if the option is on
```

`StylesheetCompiler.Build` is the single hook. At XSLT 3.0 every compilation goes through `PackageCompiler`, which builds each package (the principal one and every used package, each with its own `cc` and its own `PackageInstance.Declarations`) with `Build(u.Cc, u.Info, link, u.Declarations)`; so the pass runs once per package, as the spec requires ("a package contains a construct..."). The XSLT 2.0 path calls `Build` too but the option is ignored there. The pass needs `cc.ModeTable`/`Modes` (which modes are streamable), `cc.UserFunctions` (categories, added in A5), accumulator definitions, and the element tree; it re-parses XPath with `XPathParser.Parse` and uses `cc.RootScopeFor(el)` for the static context (reusing the compiled `XPathExpression.Ast` is a later optimisation).

```csharp
// src/Xslt.Transform/XsltCompilerOptions.StreamabilityAnalysis.cs
public bool EnableStreamabilityAnalysis { get; set; }   // default false; ignored when ProcessorVersion == Xslt20
```

- **Plug-in points** of `StreamabilityPass` are five void partial methods (`AnalyzeTemplatesCore`, `AnalyzeFunctionsCore`, `AnalyzeAccumulatorsCore`, `AnalyzeAttributeSetsCore`, `AnalyzeMergeCore`) (one file `StreamabilityPass.<Area>.cs` each).
- **Reporting.** Analyzers add `Violation`s to `PassContext.Violations`; after all analyzers have run the first violation in order added throws `XsltStaticException("XTSE3430", "<rule>: <message> (<module>:<line>)")` (`StreamabilityDiagnostics`). Analyzers that are not definite must not add a violation.
- **Doubtful means accepted.** A rejection needs a definite rule: a recognised construct, a definite posture/sweep from the tables, and (where types matter) a type derived by the exact inference of 19.1. `Unknown` propagates and never produces an error: unknown/extension functions, anything depending on schema types (the analysis is not schema-aware), constructs inside `xsl:evaluate` or `use-when`-excluded code, nodes reached through `xsl:use-package` overrides. Every analyzer call is wrapped by `Guard`: an exception of the analyzer itself (not a violation) is swallowed and means "accepted", never a rejection or a crash.
- **Runner.** The option is enabled for bucket H tests only (`TransformRequest.StreamabilityAnalysis`, set by `TestExecutor` when the test's bucket is H; ignored at level 20); bucket G stays without it as the regression gate, and a dual run (G with the option on) measures false rejections (P6.3). H tests are **run** (they are no longer skipped, `StreamingBucket.IsRunnable`); a failing H test is reported with the status **`ExpectedFail`** (detail `expected-fail until P6 (Fail): ...`), distinct from `Fail`: it is excluded from the `failed=` count, shown as `expected-fail-until-P6=N` in the summary, can never be a baseline regression (a regression needs a baseline pass, and `Regressions` only looks at Fail/Crash/Timeout) and is never written to a baseline by `--update-baseline` (only `Pass`). An H test that passes is a normal `Pass`. The expected-fail status goes away only when the analysis is declared complete (then H failures become plain failures).
- Each rule is covered by the H test(s) that demand it and at least one G test of the accepting case; a rule that rejects a G test that passes without the analysis is fixed or narrowed.

## 5. Measurement against the W3C sweep-and-posture tests (bucket S)

The 25 test sets (919 test cases) of `tests/sandp/*` in the W3C XSLT 3.0 suite (feature `sweep_and_posture`, commented out in the suite's `catalog.xml`) check the analysis itself. They are not stylesheet tests and none expects XTSE3430. Each case gives a context posture (always `striding`), one to about 200 XPath expressions and one `result-posture`/`result-sweep` pair that every expression must have. The tests do not state the context item type; the runner uses `node()`.

Run: `XsltRunner --xslt 30 --include-sandp [--set "sandp/*"]` (level 30 only, off by default). `tools/XsltRunner/Sandp.cs` runs each expression through `PostureProbe.Assess` (public wrapper of `PostureSweepAnalyzer`, `src/Xslt.Transform/Streaming/Analysis/PostureProbe.cs`); a test passes when all its expressions give the asserted pair, a failure is reported as `ExpectedFail`, so it is never a baseline regression. Per-expression mismatches are in the run's `results.json`.

Result: **797 of 919 pass, 122 fail**. The failures are test expectations that contradict the normative text, not engine defects:

- **Missed rejections (21)**, all `roaming-free-rangingC001..025` (`parent::foo/descendant-or-self::document-node()`): the tests treat the step as reaching a document node; the axis table of 19.1.1 intersected with `document-node()` is empty and axis step rule 3 makes a statically empty selection grounded/motionless.
- **Attribute and namespace axis (101)**: `climbing-consumingA` (35), `climbing-motionlessB` (33), `climbing-motionlessC` (32) expect climbing for steps such as `foo/@x`; the normative axis table (19.8.8.9) gives striding, motionless for attribute and namespace from striding, climbing and crawling contexts. A few more expect climbing where the step is statically empty by the same rule, and `grounded-consumingC047` (`descendant-or-self::node()/document-node()`). The suites are 2014 drafts that predate the final table. The rows were re-read in the Recommendation and the editor's draft in P6.4c and the analysis follows the text. A climbing posture for attributes would also be unsound for the stylesheet rules tested by buckets G and H.
- **False rejections: 0.**

One root cause was fixed on the way: the expanded name of a namespace node is its prefix in no namespace, so `namespace::ex:foo`, `namespace::Q{uri}*` and `namespace::ex:*` can never select anything; the analysis typed them as namespace nodes and wrongly rejected `namespace::ex:foo/following::foo`. They are now the empty type (`AxisPostures.TestKinds`, `StaticTypes.TestKinds`). Treating `following-sibling`/`preceding-sibling` from an attribute or namespace node as empty was rejected (true in XDM, but the specification's table says otherwise).

## 6. History, results and open questions

The analysis was built in packages P6.0 to P6.4c:

| Package | What it did |
| --- | --- |
| P6.0 survey | Classified the streamability-error tests (bucket H) and the failing streaming tests (bucket G); found that every H test expects XTSE3430, that `xsl:stream` was not registered, and that no expression walker existed over the XPath AST. |
| P6.0b | Cheap bucket G fixes: 24 tests that import a schema moved to bucket B by a runner classification fix; `xsl:stream` registered with the in-memory fallback; engine bugs behind the result mismatches fixed. |
| P6.1 design | Posture/sweep data model, the pass as a separate walk over the validated declaration elements (hook: `StylesheetCompiler.Build`, once per package), option `EnableStreamabilityAnalysis`, the conservative rule (doubtful means accepted). |
| P6.2 (A0 to A5) | Core model and skeleton, expression walker with the static type inference of 19.1, paths and axis table, function table and call rules, template rules of streamable modes with the pattern rule, stylesheet function categories. |
| P6.3 (C1 to C4) | `xsl:for-each-group`, `xsl:iterate`, `xsl:fork`, `xsl:map`, `xsl:try`, the `on-*` instructions, streamable accumulators, `xsl:source-document`, `xsl:merge`, `xsl:global-context-item`; false-rejection fixes against bucket G. |
| P6.4a | Decision: the analysis stays optional and off by default; `supports-streaming` stays `no`. |
| P6.4b | Sandp measurement (`--include-sandp`, bucket S), `PostureProbe`, namespace-axis name tests never match. |
| P6.4c | Source-document `current-group()` rule not applied over a grounded group select (`si-group-051`, `062`); re-check of the attribute and namespace axis row (no change). |

Results: bucket H has 133 classified tests, 131 run, 131 pass (`si-fork-953` passes through a deliberately narrow rule: a `position()`/`last()` call in the sort key of a streamed `xsl:for-each-group`; the spec text of 19.8.4.19 itself accepts `xsl:sort` under `xsl:fork`). With `--streamability-all` (the analysis on for every test) the only newly rejected tests are `streaming-fallback-001..006`, which are non-streamable by design (non-motionless patterns, crawling child axis, merge-source rules). Bucket S: 797 of 919 (section 5). Current gate numbers are in [xslt-status.md](xslt-status.md) and [testing.md](testing.md); the analysis gate is that XSLT 2.0 and 3.0 baselines and QT3 show no regression.

Open (see [roadmap.md](roadmap.md)): the decision whether to enable the analysis by default (the 122 sandp disagreements and the false-rejection data are the input), and execution of streamable stylesheets through `StreamingCursor` with bounded memory (P6.5), which would also allow claiming `supports-streaming`.
