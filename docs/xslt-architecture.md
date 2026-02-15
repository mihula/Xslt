# XSLT processor architecture (`Xslt.Transform`)

Status: work package WP-A0 of [xslt-plan.md](xslt-plan.md). The XPath/F&O layer is described in [architecture.md](architecture.md); this document covers only what sits on top of it. Everything below lives in `src/Xslt.Transform`; the XPath project was not modified.

## Public API

`XsltCompiler.Compile(Uri, Stream)` returns an `XsltExecutable`; `executable.CreateTransformation()` returns a per-run `XsltTransformation` with inputs (`InitialContextItem`, `InitialMatchSelection`, `InitialMode`, `InitialTemplate`, `Parameters`, `TemplateParameters`, `TunnelParameters`, `DocumentResolver`, `CollectionResolver`, `BaseOutputUri`; an initial mode that no template names is XTDE0045) and handlers (`MessageHandler`, plus `UnparsedTextResolver` and `ResultDocumentHandler`, which are declared but not used yet). `Transform()` returns an `XdmResult`: the principal result tree (a document node), the `SerializationParameters` from `xsl:output`, and `Serialize()`.

## Model: compile once, run many

```
stream -> ModuleLoader -> flat, ordered declarations (with import precedence)
       -> StylesheetCompiler: pass 1 collects global variable names, pass 2 runs the declaration handlers
       -> StylesheetModel (immutable)  ->  XsltExecutable
```

- **Loading** (`Compilation/ModuleLoader.cs`). The stylesheet is read with `XDocument` (compile-time only, so no XDM tree is needed). It strips stylesheet whitespace (whitespace-only text nodes except under `xsl:text` and `xml:space="preserve"`; comments and PIs), wraps a simplified stylesheet (`xsl:version` on a literal result element) into `xsl:stylesheet/xsl:template match="/"`, and flattens `xsl:include` (inlined at the position of the include) and `xsl:import` (the imported module's declarations get a lower precedence number). Each declaration records its effective base URI (module URI adjusted by `xml:base`) as an attribute, so the information survives flattening.
- **Scope** (`Compilation/Scope.cs`). Immutable compile-time scope of an element: in-scope namespaces, `xpath-default-namespace`, excluded namespace URIs, base URI and the local variables visible to following siblings. It builds the XPath `StaticContext` for the element: the stylesheet's function library (default functions plus the XSLT functions), the in-scope prefixes, the default element namespace and the declared variable names, so an undeclared `$variable` is XPST0008 at compile time.
- **Instructions** (`Runtime/Instruction.cs`). Every XSLT element compiles to an immutable `Instruction` with `Execute(ExecContext, IResultSink)`. A `SequenceConstructor` is an array of instructions; it can run into any sink, evaluate to a sequence (`Evaluate`), build a temporary tree (`BuildTree`) or produce a string (`EvaluateString`). XPath expressions are compiled once through `XPathExpression.Compile`; attribute value templates (`Compilation/Avt.cs`) are literal parts plus compiled expressions.
- **Execution context** (`Runtime/ExecContext.cs`). `ExecContext` wraps the XPath `DynamicContext` (focus and variables) plus XSLT state (current mode, current template rule). Because the XPath context cannot drop a variable binding, a sequence constructor that declares variables forks the context (`Fork`) once per execution; the binding is added in place on the fork and disappears with it. `RunState` is the per-run state; the model itself is never written to at run time, so executables are thread-safe.
- **Global variables** are bound as `LazyValue` sequences in a shared global `DynamicContext`: evaluated on first use, a cycle is XTDE0640, an unused variable is never evaluated. Global parameters take the value from `XsltTransformation.Parameters`; a missing required one is XTDE0050.
- **`current()`** is the one XSLT function plugged into XPath (`Functions/XsltFunctions.cs`, through `StaticContext.Builder.Functions`). The current item travels as a reserved variable bound to a mutable `CurrentHolder` that `xsl:for-each` and template invocation set and restore.
- **Template rules** (`Templates/`). Every pattern alternative becomes a `RuleEntry` (pattern, priority, import precedence, declaration order); a mode's rule list is sorted best first (precedence, then priority, then later declaration). Modes are keyed by `QName`; `#default` is a reserved name, `#all` rules are merged into every mode, `#current` is resolved from the `ExecContext`. Built-in rules are in `TemplateExecution.BuiltIn`.
- **Patterns** (`Patterns/Pattern.cs`). Compiled as XPath path expressions. A node matches if evaluating the pattern with some ancestor-or-self as context yields the node (the specification's definition). Single-step name/kind tests are decided without evaluating anything, and the last step is used as a quick reject. Union patterns are split into alternatives with their own default priorities. This is deliberately simple; full pattern semantics, id()/key() patterns and indexing by node name belong to WP-B1.
- **Source whitespace** (`Whitespace/`). `xsl:strip-space`/`preserve-space` rules are resolved by import precedence, then priority (`name` 0, `ns:*`/`*:name` -0.25, `*` -0.5), then order. The initial context tree and trees returned by the `DocumentResolver` are copied once through a filter sink that drops the whitespace-only text nodes; the initial context node is remapped into the copy.
- **Stack depth.** Templates recurse on the native stack, so `Transform()` runs on a worker thread with a 256 MB stack (3000 nested templates are a unit test).

## Result construction: sinks

Instructions never build strings and re-parse them; they push events into an `IResultSink` (`Output/IResultSink.cs`): `StartElement`, `Attribute`, `Namespace`, `EndElement`, `Text`, `Comment`, `ProcessingInstruction` and `Item` (an item of a sequence constructor result).

| Sink | Purpose |
| --- | --- |
| `TreeSink` | builds an `XdmDocument` with `XdmTreeBuilder`: principal result, temporary trees (variables without `select`), messages |
| `SerializerSink` | streams XML or text to a `TextWriter` (`Serialization/`); `XdmResult.Serialize` replays the result tree through it with `NodeCopier` |
| `SequenceSink` | collects a sequence constructor's result as items; `Item` keeps node identity (that is what `xsl:sequence` needs), constructed nodes become new nodes |
| `StringSink` | simple content (`xsl:attribute`, `xsl:comment`, `xsl:processing-instruction`, `xsl:value-of` with content): zero-length text dropped, adjacent text merged, items joined by a separator |

`TreeSink` and `SerializerSink` derive from `FixupSink`, which buffers the start tag until attributes and namespaces are complete and then does the namespace fixup (every used prefix is bound, redundant declarations are dropped, an unprefixed no-namespace element undeclares an inherited default namespace), removes duplicate attributes (last wins), and implements the separator rule (adjacent atomic values get a single space, text nodes do not). An attribute or namespace after child content is XTDE0410, on a document node XTDE0420; conflicting namespace nodes are XTDE0430.

`Item(node)` copies the node (`NodeCopier`) into tree-building sinks. `xsl:copy-of` always copies; `xsl:sequence` passes the node itself, so a `SequenceSink` keeps identity and a `TreeSink` copies.

## Registration (append only)

`Compilation/InstructionRegistry.cs` maps element local names to compilers: one block of `Instruction("name", Factory)` lines and one block of `Declaration("name", Handler)` lines. A work package adds its lines at the end of the block and its own files elsewhere; nothing else in the compiler changes. XSLT elements that exist but are not registered yet (`KnownInstructions`, `KnownDeclarations`) fail with `XTSE0010 ... is not implemented yet`, so a missing feature is loud, never silently ignored. Functions are registered the same way in `Functions/XsltFunctions.Register`. `Sorting/Sorter.cs` is the hook through which `xsl:for-each` and `xsl:apply-templates` will get `xsl:sort` (WP-B3).

Directory ownership follows the plan: `Patterns/`, `Templates/` (B1), `Variables/` (B2), `Sorting/` (B3), `Serialization/` (B6), `Functions/` (B5), `Whitespace/` and the loader belong to A0 until a later package takes them over.

## Error model

`XsltStaticException` and `XsltDynamicException` derive from the shared `XPathErrorException`, so one `catch (XPathErrorException)` handles everything and `ErrorCode` carries the W3C code (the message starts with it). Static errors of embedded XPath (XPST0003, XPST0008, XPST0017, XPST0081, ...) are re-wrapped as `XsltStaticException` with the XPath code; dynamic XPath errors raised during a run (FORG0001, XPDY0002, ...) are re-wrapped as `XsltDynamicException`, again with their own code. Tests assert codes, not messages.

## What is stubbed or missing (WP-A0)

- `xsl:call-template` is implemented here (with `xsl:with-param`, XTSE0650/0670/0680 checks) although the plan lists it under WP-B1; B1 should not redo it.
- Not implemented, and rejected with `XTSE0010 ... not implemented yet`: `apply-imports`, `next-match`, `xsl:sort`, `for-each-group`, `xsl:number`, `analyze-string`, `xsl:key`, `xsl:function`, `xsl:document`, `xsl:namespace`, `perform-sort`, `result-document`, `character-map`, `decimal-format`, `namespace-alias`, tunnel parameters.
- `as` on variables and parameters is accepted but not enforced (no sequence-type conversion); `xsl:text`/`xsl:value-of` accept `disable-output-escaping` without applying it.
- The serializer is minimal: XML and text methods, no indentation, CDATA sections, DOCTYPE, character maps or HTML rules; `xsl:output` is parsed (unnamed definition only) and its parameters are carried in `SerializationParameters`.
- Static checks beyond a few codes (attribute validation on XSLT elements, forwards-compatible mode, `use-when`, duplicate-declaration rules, namespace aliases) belong to WP-B8.
- XPath compatibility mode for `version="1.0"` stylesheets belongs to WP-B7.
- `doc()` without a `DocumentResolver` loads files through the XPath default and therefore bypasses strip-space; trees copied for strip-space lose DTD ID/IDREF information.
- No XSLT 3.0 default initial template (`xsl:initial-template`) yet: without a context item and without `InitialTemplate` the run fails with XTDE0040.

## Limits of the XPath seams (requests for `Xslt.XPath`, WP-B7 or the orchestrator)

None of these blocks WP-A0, but each is a workaround:

- `DynamicContext` cannot drop a variable binding and has no slot for host state: hence one `DynamicContext` fork per sequence constructor that declares variables, and the reserved `current` variable that carries the current item.
- `XPathExpression.Evaluate` clones the `DynamicContext` on every call when the context has no explicit static context (the normal case here).
- `XdmNode` has no public accessor for the namespaces declared on an element (only in-scope ones), so `NodeCopier` computes a diff against the parent scope: O(depth) per copied element.

## Numbering and formatting (`Formatting/`, WP-B4)

- **`xsl:number`** (`NumberInstruction`): `value` (atomized, each item `xs:integer(round(number(.)))` as an exact `BigInteger`, XTDE0980 when it is NaN, infinite or negative; in backwards compatible mode only the first item counts and anything else is formatted as `NaN`) or the position of a node (`level` single, multiple, any with `count` and `from`, evaluated by walking the tree exactly as the specification's expressions describe; `current()` inside `count` and `from` is the node being tested). Static errors XTSE0975 and XTSE0020, dynamic errors XTTE0990, XTTE1000 and XTDE0030 (invalid `lang`, `letter-value` or `grouping-size`). An empty place marker still outputs the prefix and suffix of the format.
- **Format tokens** (`Numberer`, `NumberFormat`): decimal digit patterns of any Unicode digit family (minimum width from the token), `a`/`A`, `i`/`I` (below 100000, else decimal), `w`/`W`/`Ww` words, ordinals (`1st`, `first`, German endings such as `-e`), grouping, the circled and parenthesized digit sequences of the suite (with their zero characters and ranges) and Greek alphabetic numbering. Anything else, and numbers outside a sequence's range, use the format token `1`, as the specification requires.
- **Languages**: English and German words and ordinals are complete; Italian covers the ordinals 1 to 10 (`%spellout-ordinal-masculine`/`-feminine`); every other language, and an empty `lang`, falls back to English (implementation-defined; for the date functions the fallback is announced with a `[Language: en]` prefix).
- **`xsl:decimal-format` / `format-number`** (`DecimalFormats`, `NumberPicture`): declarations are collected per name during compilation and resolved once (highest import precedence wins per attribute; XTSE1290, XTSE1295, XTSE1300, XTSE0020, XTSE0090 for attributes outside XSLT 2.0). The function reads the resolved formats through a closure over the compilation's `DecimalFormats`, so executables stay independent. Numbers are formatted from exact decimal digit strings (doubles from their shortest round-trip form, decimals and integers of any size), rounded half-to-even; the picture rules and XTDE1310 follow section 16.4; XTDE1280 for an unknown format name. In XPath 1.0 compatibility mode (`StaticContext.XPath10Compatibility`) a non-numeric first argument is converted as `number()` does.
- **`format-date`, `format-time`, `format-dateTime`** (`DateFormatter`): picture parsing with presentation modifiers, second modifiers (`t`, `o`, `a`, `c`) and width modifiers; all components (`Y M D d F W w H h P m s f Z z C E`), XTDE1340 for a syntactically wrong picture, XTDE1350 for a component the value does not have. Implementation-defined choices: the default language and calendar are English and AD; the supported calendars are AD and ISO (any other designator falls back to AD with a `[Calendar: AD]` prefix); the day of the week is numbered Monday = 1 to Sunday = 7; `[W]` is the ISO week of the year; `[w]` applies the ISO rule to the month (week 1 contains the first Thursday of the month, earlier days belong to the last week of the previous month); the default for `Z`/`z` is `01:01`, a maximum width drops the minutes of a whole-hour offset; fractional seconds are rounded half-to-even to the maximum width; timezone names (`[ZN]`) fall back to the numeric form; names are abbreviated to the longest conventional abbreviation that fits the maximum width (`Tues`, `Sept`), else cut off.
