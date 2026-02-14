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
- **Template rules** (`Templates/`). Every pattern alternative becomes a `RuleEntry` (pattern, priority, import precedence, import floor, declaration order, alternative index); a mode's rules are sorted best first (precedence, then priority, then later declaration, then later union alternative) and wrapped in a `RuleSet`, which indexes them by node kind and name so a node is only tested against the rules that can match it (rank order is preserved inside every bucket). Modes are keyed by `QName`; `#default` is a reserved name, `#all` rules are merged into every mode, `#current` is resolved from the `ExecContext`. Conflict resolution takes the first matching entry; with `XsltCompilerOptions.OnMultipleMatch = Fail` two different rules of equal precedence and priority that both match are XTRE0540, otherwise the later one wins. Union alternatives with their own default priorities are separate rules (next-match from one reaches the other); with an explicit `priority` they rank equal. `xsl:apply-imports` searches `[ImportFloor, Precedence)` of the current rule (the modules imported by the stylesheet level that declared it), `xsl:next-match` everything ranked below the current rule, both in the current mode and falling back to the built-in rule; the current rule travels in `ExecContext.Matched`, is kept by `xsl:call-template`, and is dropped (XTDE0560 when needed) in `xsl:for-each` and in global variables. Built-in rules are in `TemplateExecution.BuiltIn`; they pass the parameters received on to the children.
- **Patterns** (`Patterns/Pattern.cs`). A pattern alternative is validated against the XSLT 2.0 grammar (child and attribute steps, `//`, a leading `/`, `//`, `id()` or `key()`, predicates; anything else is XTSE0340) and compiled into steps that are matched right to left: node test and predicates for the last step on the node itself, then its parent (or some ancestor after `//`) against the previous step, up to the anchor (a document node as tree root, the nodes selected by `id()`/`key()`, or nothing for a relative pattern, which also matches parentless nodes). Predicates are evaluated with the global context only (a local variable cannot shadow a global one) and with the exact positional semantics: predicates that cannot depend on `position()`/`last()` and do not yield a number are evaluated on the node alone, everything else filters the siblings the axis selects. A dynamic error in a pattern is "no match" (XSLT 2.0 section 5.5.4). Default priorities come from the shape of the pattern. The AST drops the explicit `child::` axis of `document-node()` and the type annotation of `element(N, T)`, so these two are recognized in the pattern text.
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
- Not implemented, and rejected with `XTSE0010 ... not implemented yet`: `xsl:sort`, `for-each-group`, `xsl:number`, `analyze-string`, `xsl:key`, `xsl:function`, `xsl:document`, `xsl:namespace`, `perform-sort`, `result-document`, `character-map`, `decimal-format`, `namespace-alias`, tunnel parameters.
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
