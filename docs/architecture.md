# Architecture

This document describes the XPath / F&O / XDM assembly `Xslt.XPath` (`src/Xslt.XPath`): XPath 2.0, 3.0 and 3.1 with the XDM, the function library and the streaming cursor. The XSLT processor that sits on top of it (`src/Xslt.Transform`) is described in [xslt-architecture.md](xslt-architecture.md); what is supported per specification is in [spec-coverage.md](spec-coverage.md). The dependency is one way: `Xslt.XPath` never references `Xslt.Transform`.

## Pipeline

```mermaid
flowchart LR
    src["XPath text"] --> lex["XPathLexer<br/>(struct, allocation-free)"]
    lex -->|tokens| parse["XPathParser<br/>(recursive descent)"]
    ns["StaticNamespaces"] --> parse
    parse --> ast["Expr AST<br/>(immutable records)"]
    ast --> check["Checker<br/>(XPST0017, XPST0008)"]
    sc["StaticContext<br/>(functions, variable names)"] --> check
    check --> expr["XPathExpression<br/>(compiled, shareable)"]
    expr --> eval["XPathEvaluator<br/>(tree walk)"]
    dc["DynamicContext<br/>(focus, variables)"] --> eval
    eval --> res["ISequence -> XdmSequence"]
```

1. **Lexer** (`Parsing/XPathLexer.cs`). A `struct` producing `Token(kind, start, length)` spans into the source string; no strings are created. Copying the struct snapshots the position, which is how the parser peeks one token ahead without allocating. Keywords are plain `Name` tokens: the parser decides from context whether `and`, `div`, `for`, ... are operators or names.
2. **Parser** (`Parsing/XPathParser.cs`). Hand-written recursive descent, one method per grammar level (`ParseOr` ... `ParsePath`). It resolves namespace prefixes while parsing, using `StaticNamespaces`: name tests and function names in the AST already carry expanded `QName`s, so the evaluator never sees a prefix. Syntax errors throw `XPathStaticException` (XPST0003) with a character position; an unbound prefix is XPST0081.
3. **AST** (`Ast/Expr.cs`). Immutable `Expr` records. Literal values are created once at parse time and reused.
4. **Static checks** (`XPathExpression.Compile`, private `Checker`). Walks the AST once to verify that every function exists with that arity (XPST0017) and, if the `StaticContext` declares its variables, that every `$var` is in scope (XPST0008). It also validates atomic type names in `cast`, `castable`, `instance of` and `treat as` (XPST0051, XPST0080). That is all the static analysis there is: no type inference.
5. **Evaluator** (`Evaluation/XPathEvaluator.cs`). A recursive tree walk: one `switch` on the node type, one small method per construct. Results are `ISequence`; `XPathExpression.Evaluate` converts the final result to `XdmSequence`.

`XPathExpression.Compile(xpath, sc)` runs steps 1-4 once; `Evaluate(ctx)` runs step 5 any number of times. `XPathEvaluator.Evaluate(string, ...)` is a convenience that parses and evaluates without the checker.

## Goal and cost principle

Goal: a standard, native (fully managed) XSLT/XPath library that covers the specifications, is fast, secure and economical with memory, and has no external package dependencies (the `src` projects have no `PackageReference`; only the in-box .NET libraries are used).

Cost principle for every change: the default path of an ordinary stylesheet or expression must not pay for a feature that most users do not use. A marginal feature that raises complexity or memory, or adds steps to the common run, ships **opt-in** (an option, a language-version flag or a separate project) and must show that the default path is unchanged. Existing examples: schema awareness (annotation storage stays null for untyped documents, measured at +16 bytes per document), streamability analysis and streaming execution (off by default), host extension functions (null by default), dynamic evaluation (a switch), XQuery syntax (only under the XQuery language version). Evidence is required, not assumed: `tools/Benchmarks` (`compare --metric alloc` against the committed baseline must show no regression on the default scenarios) next to the conformance gates, see [benchmarking.md](benchmarking.md).

## Layering and namespaces

```
Xslt.XPath.Xdm            sequences, items, QName, and the public tree types XdmDocument, XdmNode, XdmTreeBuilder (no dependencies)
Xslt.XPath                host namespace (NS1): StaticContext, DynamicContext, XPathExpression, SecurityPolicy and its family, the error family
                          (XPathErrorException, ...), ErrorLocation, StaticNamespaces and the extension-function types
Xslt.XPath.Xdm.Nodes      internal: NodeAxes and the tree implementation (the public tree types are in Xslt.XPath.Xdm)
Xslt.XPath.Xdm.Streaming  StreamingCursor, StreamNode, StreamAxes, StreamSelect, token sources
Xslt.XPath.Ast            Expr records, Axis, NodeTest
Xslt.XPath.Parsing        internal: lexer, parser
Xslt.XPath.Functions      FunctionLibrary and the fn:/xs: implementations
Xslt.XPath.Evaluation     internal: XPathEvaluator and the evaluation machinery (the public types are in Xslt.XPath)
Xslt.XPath.Security       internal: PathGuard, ExecutionBudget and the other guards
Xslt.XPath.Extensions     internal: discovery, mapping and invocation of extension functions
```

Since NS1 (api-review.md section 10) the namespace of a public type is the package namespace (`Xslt.XPath`, `Xslt.XPath.Xdm`, `Xslt.Schema`, `Xslt.Transform`, `Xslt.XQuery`) and no longer follows the folder; the folders keep the internal layers. The layering is conventional rather than enforced by separate assemblies, and it is not perfectly acyclic: the data model reaches into `Ast` for `BinaryOp` and `Axis` (`Atomics.Arithmetic`, `NodeAxes.Select`, `StreamSelect`), and `Xdm.Atomics` is also where the arithmetic and comparison semantics live. The test assembly sees internals through `InternalsVisibleTo`.

Public entry points for a host application: `XdmTreeBuilder` (get a document), `StaticContext` + `XPathExpression` (compile), `DynamicContext` (focus and variables), `XdmSequence` (read results), `StreamingCursor` / `StreamSelect` (large inputs).

## Design decisions and why

### Flat sequences, and items are singleton sequences

XDM sequences never nest, and a single item is indistinguishable from a one-item sequence. The code encodes both facts in the type system: `IItem : ISequence` with `Count == 1`. Consequences:

- An expression that yields one value returns the item itself: no wrapper allocation. Most XPath expressions (`@id`, `count(x)`, `a = b`) are singletons, so this removes an allocation per sub-expression.
- Flattening is a property of the builders (`Seq.Builder`, `XdmSequence.Builder`), not something each function must remember. A function cannot return a nested sequence because the type does not exist.
- Function signatures stay uniform: every argument and result is an `ISequence`, and the conversion rules (`FunctionConversion.cs`) turn it into what the function wants.

### `XdmSequence`: a struct for the public result type

The classic `ISequence` implementations (`ArraySequence`, items, the empty sequence) are reference types behind an interface. `XdmSequence` is a `readonly struct` with three representations: empty (`default`), one item, or `(array, offset, length)`. Zero and one item cost no allocation; `Subsequence` is an O(1) slice that shares the array; enumeration uses a struct enumerator, so `foreach` does not box; `[CollectionBuilder]` gives C# 12 collection expressions with spread. The trade-off is that assigning an `XdmSequence` to an `ISequence` variable boxes it, and the struct must be passed by value or `in`. It is the public result type, while the evaluator internals keep the interface because they mostly pass single items and arrays through anyway.

`XdmSequence.Builder` rents its working buffer from `ArrayPool<IItem>`, so growing a result does not leave garbage arrays behind; `ToSequence()` copies into an exact-size array and returns the rented one (cleared, so it does not keep items alive). It is a mutable struct that must stay in a local.

### Sealed-record AST, record structs only for leaves

An AST node that contains other nodes cannot be a struct (a struct cannot contain itself), so recursive nodes (`Binary`, `Path`, `Filter`, `For`, ...) are `sealed record` classes deriving from `abstract record Expr`. Records give value equality, `ToString` and `with` for free. Small non-recursive parts that are stored in arrays and never need identity (`ForBinding`, `NodeTest`, `Step`, `PathStep`) are `readonly record struct`s: no per-element object, better locality. Sealing makes the evaluator's type-switch checks cheap. The cost: arrays inside records (`Step.Predicates`, `Path.Steps`, `FunctionCall.Args`) are mutable in C# terms, so the AST must be treated as read-only; nothing in the library mutates it after parsing.

### Atomics are sealed classes with caches

XDM atomic values are polymorphic items that must be usable as `IItem` (and hence as one-item sequences). A `record struct` would be boxed every time it was used as an `IItem`, losing the benefit. So each atomic type is a sealed class deriving from `ItemBase`, and allocation is attacked differently:

- `XsInteger.Of` caches -128..1023; `XsBoolean` has two singletons; `XsString.Of("")` is shared; `position()`, `last()`, `count()` and integer arithmetic go through `XsInteger.Of`, so small results hit the cache.
- The value is stored in its native .NET representation (`long`, `decimal`, `double`, `float`, `string`); `StringValue` is computed on demand.
- Dispatch is pattern matching on the sealed type, which the JIT turns into a method-table compare.

The price is one small object per non-cached number. The alternative (a union struct with an `object` field plus a payload) was not tried; if profiling in the performance work shows allocation of numbers dominating, that is the place to revisit.

### Struct-of-arrays node tree

`XdmDocument` stores all nodes in parallel arrays (kind, name index, parent, subtree end, value offset/length, attribute count) and all text in two `char[]` buffers. Nodes are numbered in document order, attributes directly after their element. Hence:

- document order is `int` comparison, and a subtree is the half-open index range `(i, End[i])`: `descendant` is a linear scan, `following` is a scan from `End[i]`, `following-sibling` hops via `End[]`;
- an element's string value is one slice of the text buffer (text nodes are stored in document order), with no concatenation until `StringValue` is read;
- there is one `XdmDocument` object and a handful of arrays instead of one heap object per node (about 35 MB live for one million nodes in the memory test, versus a pointer-chasing object graph);
- names are interned (`Names[]`), so a name test is an index lookup plus `QName` equality.

`XdmNode` is a small class holding (document, index); creating one allocates, but it is cheap and equality is a field comparison. The tree is immutable after `Complete()`, so documents are safe to read from many threads.

### ArrayPool use

Pooled buffers are used where a buffer lives for one operation and its size is data-dependent: `XdmSequence.Builder` (`ArrayPool<IItem>`), and the streaming cursor's text buffer and scratch buffer (`ArrayPool<char>`, returned in `Dispose`). Long-lived or result-bearing arrays are exact-size and owned by the result.

### Error model

Two exception types, both carrying a W3C error code in `ErrorCode`:

| Type | Namespace | Raised by | Examples |
| --- | --- | --- | --- |
| `XPathStaticException` | `Xslt.XPath` | `XPathParser.Parse`, `XPathExpression.Compile` | XPST0003 (syntax, with `Position`), XPST0017, XPST0081, XPST0010, XPST0008 (undeclared variable) |
| `XPathDynamicException` | `Xslt.XPath` | evaluation, casting, functions, streaming | XPTY0004, FORG0001, FOAR0001, FORX0002, XPDY0002, XTSE3430, XTDE3365 |

The two types are siblings: both derive from the abstract `XPathErrorException` (namespace `Xslt.XPath`, which carries `ErrorCode`, `ErrorName` as a QName and `Location`), not from each other, so a `catch (XPathDynamicException)` still sees only dynamic errors and existing catch orders keep compiling; catch `XPathErrorException` to handle both. The message always begins with the code. Codes follow the XPath 2.0 / F&O / XSLT 2.0 specifications so a conformance runner can compare them with a test's expected code. Unknown atomic type names in `cast`, `castable`, `instance of` and `treat as` are XPST0051 / XPST0080 at `XPathExpression.Compile`; XPST0008 for an undeclared variable is a compile-time error only when the static context declares its variables (otherwise the host may still bind it, and it is raised at evaluation); see [xpath-support.md](xpath-support.md#known-gaps-and-deviations).

The whole family (api-review 3.6): `XPathErrorException` is the root (`ErrorCode`, `ErrorName` as a QName that is never null, `Location`); leaves are `XPathStaticException`, `XPathDynamicException` (not sealed: `SecurityPolicyException`, the XSEC family that `xsl:try` and `try/catch` never catch, derives from it), `XsltStaticException` and `XsltDynamicException` (`Xslt.Transform`). XQuery reuses the XPath leaves. `ExtensionRegistrationException` (an `ArgumentException`: a bad host registration) and `SchemaCompilationException` (a list of diagnostics) are deliberately outside the family.

Internally, casting and comparison use exceptions for control flow in a few places (`Atomics.TryCast` catches `XPathDynamicException`); that is acceptable for an error path but not for a hot loop.

### Compile once, evaluate many

`StaticContext` holds what is known before evaluation: namespace bindings, the function library, base URI and, optionally, declared variable names. It is immutable (the `With...` methods and `StaticContext.CreateBuilder()` return new instances). `XPathExpression` binds an AST to the static context it was checked under. Evaluating under a `DynamicContext` that has no static settings of its own uses the expression's static context.

Explicit `DynamicContext.Namespaces` / `DynamicContext.Functions` (the legacy per-context overrides) win for their own facet only: the expression's static context is still adopted for everything else (a custom function registered through the static context keeps resolving while `Namespaces` is overridden, and the static base URI and namespaces stay available while `Functions` is overridden). Only an explicitly set `ctx.Static` replaces the expression's static context entirely. An explicit `Functions` override hides functions registered in the static context.

### Derived atomic types: type tags, not classes

The derived integer types (`xs:long` ... `xs:unsignedByte`) and the derived string types (`xs:normalizedString` ... `xs:ENTITY`) reuse `XsInteger` / `XsString` with an `XsType` tag (`IAtomicValue.Type`), instead of one class per type. Code that pattern-matches `XsInteger` or `XsString` (arithmetic, comparison, string functions) accepts the derived values unchanged; subtype tests go through `Atomics.IsDerivedFrom` and casts through `CastExtra`. The `XsType` members for the string types were appended at the end of the enum (`NormalizedString` ... `Entity` stay contiguous, `Atomics.IsStringFamily` relies on the range).

### DTD attribute types

`XmlReader` does not expose DTD attribute types without validation, so `XdmTreeBuilder` (with `AllowDtd`) reads `<!ATTLIST>` declarations from the internal subset and records which attribute nodes are of type ID or IDREF/IDREFS (`XdmDocument.IdAttributes`, `IdRefAttributes`). `fn:id` and `fn:idref` use them. External DTD subsets are not loaded.

## Language versions and function modules

**One version per static context.** `StaticContext.LanguageVersion` (`XPathLanguageVersion.XPath20`, `XPath30`, `XPath31`; default `XPath20`) is part of the compiled `XPathExpression`, so 2.0 and 3.1 expressions coexist in one process (an XSLT 2.0 mode stylesheet and 3.1 test assertions in one run). The version is turned once into `LanguageFeatures` flags (`LanguageFeatureTable.For(version)`); the parser and the static checker test the flags and never an ambient default. 2.0 mode stays strictly 2.0: 3.x syntax is XPST0003, 3.x functions are XPST0017, and `tests/Xslt.XPath.Tests/VersionModeTests.cs` holds one negative test per row. The evaluator does not branch on the version at run time: 3.x nodes (`InlineFunction`, `Lookup`, ...) only exist if the parser built them.

**Function library as modules.** `FunctionLibrary.ForVersion(v)` returns `Default20` (the 2.0 table) or `Default31` (a superset). Functions are registered by `IFunctionModule` classes listed in `Functions/FunctionModules.cs`, one module per area (higher-order, maps, arrays, JSON, formatting, math, misc 3.1, function items, regex), each entry with a minimum version, so a 3.1 function with the same name as a 2.0 function but another arity resolves per mode. `Functions/Signatures/SignatureData.cs` holds the signature table used for XPath 1.0 compatibility conversions and function items.

**Data model additions.** Maps, arrays and function items are single items, never nested sequences: `XdmFunctionItem` (built-in, user, inline closure and partial application subclasses), `XdmMap` (immutable, keyed by a `MapKey` normal form under `op:same-key`, insertion order kept) and `XdmArray` (immutable members, each a sequence). Node and atomic items are unchanged. `Evaluation/SequenceTypeModel.cs` is the one sequence-type matcher (function subtyping, `map(K,V)`, `array(T)`, `xs:numeric`); `Evaluation/Coercion.cs` implements the 3.1 coercion rules, `FunctionConversion` keeps the 2.0 function conversion rules, and the version selects between them.

**Host seams.** Features that need the host are hooks on `DynamicContext` (`Evaluation/Hooks.cs`) whose defaults raise the error the function would raise: `ISerializerHook` (`fn:serialize`; `Serialization31` is the standalone implementation), `IUnparsedTextResolver`, `IEnvironmentProvider`, `IXmlParserHook` (`fn:parse-xml`, `fn:json-doc`), `IFunctionItemResolver` (user and host functions as function items, `function-lookup`) and `ITransformHook` (`fn:transform`, implemented by `Xslt.Transform`). `fn:load-xquery-module` (details: [xquery-support.md](xquery-support.md)) goes through `IXQueryModuleLoader` (`XQueryHookRegistry.Default` for contexts without an explicit loader, `DynamicContext.XQueryLoader` held in a side table so contexts do not grow); the default raises FOQM0006, and `Xslt.XQuery` (`XQueryEngine.Install()`, opt-in, `Xslt.Transform` does not reference it) installs the real one. An XSLT run asks the registry once per global context (`XQueryHookRegistry.ForRun`, a static null check without an engine) for a loader bound to the run's policy and budget.

**XQuery 3.1.** The grammar and the evaluator of the XQuery-only expressions live in `Xslt.XPath` (`Parsing/XQuery`, `Evaluation/XQuery`, `Ast/XQueryExpr.cs`) and are reachable only under `XPathLanguageVersion.XQuery31`, so XPath and XSLT paths run unchanged. `Xslt.XQuery` adds the host-facing layer: `XQueryCompiler` (prolog, static context, security policy), `XQueryExecutable`, module resolution and caching (`Modules/`), query-output serialization over the shared `Serializer31` (`Output/`) and the `fn:load-xquery-module` host (`XQueryModuleHost`, installed by `XQueryEngine.Install()`). Supported features, implementation-defined choices and deviations: [xquery-support.md](xquery-support.md); design: [xquery-design.md](xquery-design.md).

## Thread-safety rules

| Object | Rule |
| --- | --- |
| `XPathExpression` | Immutable; one instance may be evaluated concurrently, each thread with its own `DynamicContext`. |
| `StaticContext`, `FunctionLibrary.Default` | Treat as read-only after construction; safe to share. `StaticNamespaces` and `FunctionLibrary` are themselves mutable classes: do not mutate the instances exposed by a `StaticContext` (its `With...` methods clone before changing). |
| `DynamicContext` | **Not thread-safe.** The evaluator mutates the focus (item, position, size) and variable scope in place and restores them afterwards, to avoid per-item allocations. Use one instance per thread (`WithVariable` / `WithFocus` return copies). |
| `XdmDocument`, `XdmNode` | Immutable after construction; safe to read concurrently. |
| `XdmSequence` | Value type over immutable data; the array behind a slice must not be mutated (never exposed by the API except through `FromArray`, whose contract forbids it). `XdmSequence.Builder` is a single-owner struct. |
| `StreamingCursor`, `StreamNode`, `StreamSelect` | Not thread-safe; single consumer. Handles are only valid on the cursor's own thread of use. |
| `RegexTranslator` cache | Concurrent dictionary; safe. |
| `Atomics.ImplicitTimezoneMinutes` | **Process-wide mutable static**, read when comparing `XsDate` values. Setting it from one thread affects all evaluations. Treat it as a start-up setting. (The member's comment mentions a dynamic-context override that does not exist.) |

Verified: `Parallel.For` over eight threads sharing one compiled `XPathExpression` and one `XdmDocument`, each with its own `DynamicContext` and a different bound variable, produced the eight expected results.

## Type hierarchy

See the class diagram in [xdm.md](xdm.md#items-and-sequences). In short: `ISequence` <- `IItem` <- (`IAtomicValue`, `INode`); concrete atomics and nodes derive from `ItemBase`, which supplies the singleton-sequence behaviour; `XdmSequence`, `ArraySequence`, `RangeSequence` and the empty sequence implement `ISequence` directly.

```mermaid
flowchart TD
    ISequence --> IItem
    IItem --> IAtomicValue
    IItem --> INode
    ISequence -.-> XdmSequence["XdmSequence (struct)"]
    ISequence -.-> ArraySequence
    ISequence -.-> RangeSequence["RangeSequence (internal, lazy)"]
    IAtomicValue --> XsString & XsInteger & XsDecimal & XsDouble & XsFloat & XsBoolean & XsUntypedAtomic & XsAnyUri & XsQName & XsDate
    INode --> XdmNode["XdmNode (tree handle)"]
    INode --> StreamNode["StreamNode (stream handle)"]
```
