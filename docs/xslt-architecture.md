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

## Static analysis (`Static/`, WP-B8)

Every stylesheet module, principal or included, goes through `Static/StylesheetValidator` right after it is loaded and its whitespace is stripped, before declarations are collected. The validator works on the element tree, so it covers instructions that other packages implement later.

- **`use-when`** (`Static/UseWhen.cs`): evaluated first, element by element, so an excluded element (and everything inside it, including an `xsl:include`) disappears before anything else looks at it. The expression gets the namespaces, `xpath-default-namespace`, base URI and `[xsl:]version` of the element, no focus, the static parameters of `XsltCompilerOptions.StaticParameters` as variables, the XPath function library and four availability functions answered from compile-time knowledge (`system-property`, `element-available`, `function-available`, `type-available`; `doc-available` and `unparsed-text-available` are false). `element-available` asks `InstructionRegistry.IsInstructionAvailable`, so it follows the implementation automatically.
- **Element and attribute tables** (`Static/XsltSchema.cs`, from the element syntax summaries of XSLT 2.0): allowed and required attributes with the value checks that are XTSE0020 (yes/no, enumerations, QNames, single characters), and a content model per element (sequence constructor, `param*` then sequence constructor, `sort*`, `choose`, `analyze-string`, ...). Violations are XTSE0010 (content, placement, missing attribute), XTSE0090 (unknown attribute), XTSE0120/0130 (top level text and no-namespace elements), XTSE0170/0190, XTSE0260 (non-empty empty element), XTSE0805. Select-versus-content rules (XTSE0620, 0840, 0870, 0880, 0910, 0940, 0975, 1015, 1017, 1040, 1080, 1090, 1130, 1205), duplicate parameters (XTSE0580, 0670), reserved namespaces (XTSE0080), template attributes (XTSE0500, 0530, 0550), `current-group()` in patterns (XTSE1060/1070), schema-awareness (XTSE1505, 1650, 1660) and a few declaration checks (XTSE0125, 0265, 0740, 0760, 1210, 1295, 1300) are checked here too, after the content model.
- **Compatibility** (`Compilation/Scope.cs`): `[xsl:]version` below 2.0 turns on XPath 1.0 backwards-compatible behavior for the element, its attributes and descendants (`Scope.Backwards`, passed to `StaticContext.WithXPath10Compatibility`); above 2.0 it turns on forwards-compatible behavior (`Scope.Forwards`). The two flags are independent and the nearest `version` wins. Backwards mode also binds calls of unavailable functions outside the standard namespace to a fallback that raises XTDE1425 when evaluated (`Static/FallbackFunctions.cs`: the XPath library has no wildcard seam, so the static check's XPST0017 is caught, the function is registered and the expression compiled again), and changes `xsl:value-of` and attribute value templates (first item only) and `xsl:call-template` (undeclared `with-param` is ignored). Forwards mode ignores unknown top-level XSLT elements and unknown attributes, and compiles an unknown instruction to its `xsl:fallback` children (XTSE0010 without one).
- **Extension instructions**: elements whose namespace is declared in `extension-element-prefixes` are never literal result elements; none is implemented, so they compile to their `xsl:fallback` children or, without one, to an instruction that raises XTDE1450 when evaluated (`Static/FallbackInstructions.cs`).
- **Namespace aliases** (`Static/NamespaceAliases.cs`): collected and resolved (highest import precedence, XTSE0810) before any template is compiled; literal result elements map their name, their prefixed attributes and their namespace nodes.
- **Modules**: `href="file.xml#id"` selects an embedded module (`xml:id`, an `ID` attribute declared in the internal DTD subset, the `id` of `xsl:stylesheet`, or `xsl:id`); the principal module may carry a fragment too. External DTD subsets and entities of stylesheet modules are resolved from the file system only, and an element from an external entity takes the entity's URI as its base URI.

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
- Static analysis, compatibility modes, `use-when` and namespace aliases are implemented (see Static analysis above); duplicate-declaration rules for constructs that a later package implements (XTSE0660, 0770, 1290, 1220, 1560, 1580 ...) stay with that package.
- `doc()` without a `DocumentResolver` loads files through the XPath default and therefore bypasses strip-space; trees copied for strip-space lose DTD ID/IDREF information.
- No XSLT 3.0 default initial template (`xsl:initial-template`) yet: without a context item and without `InitialTemplate` the run fails with XTDE0040.

## Limits of the XPath seams (requests for `Xslt.XPath`, WP-B7 or the orchestrator)

None of these blocks WP-A0, but each is a workaround:

- `DynamicContext` cannot drop a variable binding and has no slot for host state: hence one `DynamicContext` fork per sequence constructor that declares variables, and the reserved `current` variable that carries the current item.
- `XPathExpression.Evaluate` clones the `DynamicContext` on every call when the context has no explicit static context (the normal case here).
- `XdmNode` has no public accessor for the namespaces declared on an element (only in-scope ones), so `NodeCopier` computes a diff against the parent scope: O(depth) per copied element.
