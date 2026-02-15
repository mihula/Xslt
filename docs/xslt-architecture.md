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

Instructions never build strings and re-parse them; they push events into an `IResultSink` (`Output/IResultSink.cs`): `StartElement`, `Attribute`, `Namespace`, `EndElement`, `Text`, `Comment`, `ProcessingInstruction` and `Item` (an item of a sequence constructor result) and `RawText` (text with output escaping disabled; a default interface method that falls back to `Text`, so only `FinalResultSink` keeps the property).

| Sink | Purpose |
| --- | --- |
| `TreeSink` | builds an `XdmDocument` with `XdmTreeBuilder`: principal result, temporary trees (variables without `select`), messages |
| `FinalResultSink` | a `TreeSink` for final result trees (principal result, `xsl:result-document`): builds the tree and records the fixed-up events, which carry `disable-output-escaping`; being an instance of it is "final output state" (XTDE1480 otherwise) |
| `SerializerSink` | records fixed-up events and hands them to the `Serializer` (`Serialization/`); `XdmResult.Serialize` replays the recorded events (or, for a result without them, the tree through `NodeCopier`) |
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
- Not implemented, and rejected with `XTSE0010 ... not implemented yet`: `apply-imports`, `next-match`, `xsl:sort`, `for-each-group`, `xsl:number`, `analyze-string`, `xsl:key`, `xsl:function`, `xsl:document`, `xsl:namespace`, `perform-sort`, `decimal-format`, `namespace-alias`, tunnel parameters.
- `as` on variables and parameters is accepted but not enforced (no sequence-type conversion); 
- Static checks beyond a few codes (attribute validation on XSLT elements, forwards-compatible mode, `use-when`, duplicate-declaration rules, namespace aliases) belong to WP-B8.
- XPath compatibility mode for `version="1.0"` stylesheets belongs to WP-B7.
- `doc()` without a `DocumentResolver` loads files through the XPath default and therefore bypasses strip-space; trees copied for strip-space lose DTD ID/IDREF information.
- No XSLT 3.0 default initial template (`xsl:initial-template`) yet: without a context item and without `InitialTemplate` the run fails with XTDE0040.

## Limits of the XPath seams (requests for `Xslt.XPath`, WP-B7 or the orchestrator)

None of these blocks WP-A0, but each is a workaround:

- `DynamicContext` cannot drop a variable binding and has no slot for host state: hence one `DynamicContext` fork per sequence constructor that declares variables, and the reserved `current` variable that carries the current item.
- `XPathExpression.Evaluate` clones the `DynamicContext` on every call when the context has no explicit static context (the normal case here).
- `XdmNode` has no public accessor for the namespaces declared on an element (only in-scope ones), so `NodeCopier` computes a diff against the parent scope: O(depth) per copied element.

## Output and serialization (WP-B6)

Everything lives in `Serialization/` plus `Output/FinalResultSink` hooks. The stages:

1. **Collection and merging** (`OutputDeclaration.cs`, `OutputCollector`). `xsl:output` and `xsl:character-map` declarations are collected while declarations compile and merged by `OutputCollector.Build` into an `OutputDefinitions` object: the unnamed definition, the named ones (by `QName`, `Q{uri}local` names accepted) and the expanded character maps. For one attribute the value of the highest import precedence wins; two different values at the top precedence are XTSE1560; `cdata-section-elements` are united, `use-character-maps` concatenated in precedence order. Values are validated strictly (`yes`/`no` only, XTSE0020; unprefixed method outside xml/html/xhtml/text XTSE1570; doctype-public must be a PubidLiteral). Character maps are expanded depth-first (XTSE1580 duplicate at the same precedence, XTSE1590 unknown, XTSE1600 cycle); the highest precedence declaration of a name wins.
2. **Parameters** (`SerializationParameters`). Every parameter keeps "explicitly specified" apart from "absent" (the `...Raw` properties; the plain properties return the effective value with the xml-method default). Defaults that depend on the method or on the tree (method, indent, media type) are resolved while serializing. `Overlay` implements the xsl:result-document override rules. `StylesheetModel.Output` is the unnamed definition for the implicit principal result (with the version 1.0 rule: a version 1.0 principal stylesheet never auto-detects XHTML); `StylesheetModel.Outputs` has all definitions.
3. **Serializer** (`Serializer.cs`, a pure function over a list of fixed-up events). It chooses the method (explicit, or detected from the first element: `html` in no namespace gives html, `html` in the XHTML namespace gives xhtml, otherwise xml), validates the parameters, and writes xml, xhtml, html (HTML 4.01) or text. All serialization errors (SE*) are raised from `XdmResult.Serialize()`, never from `Transform()`: SEPM0004/0009/0010/0016, SESU0007/0011/0013, SERE0008/0012/0014/0015. Encoding: the result is a .NET string, so `encoding` means the label in the XML declaration plus representability: an unrepresentable character becomes a character reference in text and attribute values (in a CDATA section the section is closed around it), and is SERE0008 in comments, PIs and the text method. A byte order mark is a leading U+FEFF, written only for `byte-order-mark="yes"`. `EncodingSupport` registers the code page provider so legacy encodings work.
   - *Indentation*: two spaces per level, a newline after the XML declaration and DOCTYPE; elements with text children (mixed content) are written without added whitespace.
   - *Character maps* are applied to the original characters of text and attribute values first; normalization (`normalization-form`) is applied to the unmapped runs only; mapped strings are written verbatim and never escaped. Not applied inside CDATA sections, to text with disabled escaping, to comments/PIs, and (html/xhtml) to URI attributes that are percent-escaped.
   - *HTML 4.01*: void elements without end tag, boolean attribute minimization, script/style content unescaped, `&{` not escaped in attributes, `<` and `>` not escaped in attribute values, URI attributes percent-escaped (NFC first, ASCII 0x20-0x7E kept), `<meta http-equiv="Content-Type">` inserted after `<head>` (an existing one is dropped) unless `include-content-type="no"`, DOCTYPE from doctype-public/system, processing instructions end with `>`.
   - *XHTML*: XML rules plus `<br />` for the HTML void elements, `<p></p>` for other empty XHTML elements, `"` in attribute values as `&#34;`, the meta insertion.
4. **Final results**. The principal result and every `xsl:result-document` body are built by a `FinalResultSink` (tree plus recorded events) and returned as an `XdmResult` with its merged parameters. `ResultDocumentInstruction`: `href`/`format` and the serialization attributes are AVTs; `format` picks a named definition (XTDE1460), the other attributes overlay it; an invalid serialization attribute value is not raised at run time but as SEPM0016 when the result is serialized. The URI is `href` resolved against `BaseOutputUri`; the same absolute URI twice is XTDE1490, an instruction in temporary output state (inside a variable, `xsl:attribute`, `xsl:message`, ...) XTDE1480. A result whose URI is the base output URI (no `href`) becomes the principal result, and is XTDE1490 together with non-whitespace implicit principal content. Results go to `ResultDocumentHandler`; without a handler a `file:` URI is written to disk with the definition's encoding.

Not supported (documented, not silently wrong): XML 1.1 (`undeclare-prefixes` namespace undeclarations are never written), the XSLT 3.0 output methods (`adaptive`, `json`), `html-version`/HTML5 rules beyond the DOCTYPE and version check, schema validation attributes of `xsl:result-document` (XTSE1660).
