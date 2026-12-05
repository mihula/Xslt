# Public API review (R2a)

Status: review for the owner, no code changed. Input of the roadmap item "Public API review and freeze" (Release section of [roadmap.md](roadmap.md)). Packaging background: [packaging.md](packaging.md).

## 0. Method and findings in short

**Method.** Every top-level `public` type declaration in `src/Xslt.XPath`, `src/Xslt.XQuery`, `src/Xslt.Transform` and `src/Xslt.Schema` was listed (408 declarations, 375 distinct names, plus the seven security types of 1.1 that sit in an indented block-scoped namespace and were found by hand; partial classes counted once; nested public types are covered through their parent, with one exception noted in 1.1). For each type the files in other assemblies that mention its name were counted with Grep (word match, so a few generic names such as `Path`, `Range`, `Sequence`, `For`, `Seq` over-count; the Ast numbers below were therefore re-checked with `using Xslt.XPath.Ast`). "Users" below is written as `assembly(files)`; `T.` is a test project, tools are named in full.

**Current visibility seams (they decide how hard internalizing is):**

| Assembly | `InternalsVisibleTo` to | Defined in |
| --- | --- | --- |
| `Xslt.XPath` | `Xslt.XPath.Tests`, `Xslt.Transform`, `Xslt.XQuery` | `src/Xslt.XPath/Parsing/AssemblyInfo.cs` (odd place, see 3.9) |
| `Xslt.Transform` | `Xslt.Transform.Tests` | csproj |
| `Xslt.Schema` | `Xslt.Schema.Tests` | csproj |
| `Xslt.XQuery` | `Xslt.XQuery.Tests` | csproj |
| tools (`Benchmarks`, `Qt3Runner`, `SecurityFuzz`, `StreamBench`, `XsdTestRunner`, `XsltRunner`) | none, they see public API only | n/a |

Consequences: `Xslt.Schema` has **no** access to `Xslt.XPath` internals, and `Xslt.XQuery.Tests`, `Xslt.Schema.Tests`, `XsltRunner.Tests` and all tools have no access to `Xslt.XPath` internals either. Anything they use from `Xslt.XPath` must stay public, get an IVT or be refactored.

**Findings that matter more than any single type:**

1. **The packaging does not match the assembly graph.** Only `Xslt.XPath` and `Xslt.Transform` are packable, but `Xslt.Transform` has a `ProjectReference` to `Xslt.Schema` and its public API exposes Schema types (`XsltCompilerOptions.SchemaSet`: `XsdSchemaSet`, `SchemaResolver`; `XsltSecurityOptions` is built from `SchemaSecurityOptions` internally). `dotnet pack` therefore writes a `Xslt.Transform` nuspec with a dependency on a package `Xslt.Schema` that is never produced. `Xslt.XQuery` is not packaged at all, while `Xslt.XPath` ships the whole XQuery parser and evaluator; the XPath package README still says "Not supported: schema awareness, XQuery". This has to be settled before the API can be frozen (open question 1).
2. **Accidental surface is about 75 percent of the public types.** The intended entry points are about 15 types (section 2.1). Everything else is either data model (keep, section 1) or implementation detail that tests and tools happened to reach.
3. **Security options exist in four unrelated shapes** (section 3.3).
4. **Namespace and assembly do not agree in places**: `DtdMode` and `FileAccessMode` live in the `Xslt.XPath` assembly but in namespace `Xslt.Transform`; the `Xslt.XPath.Schema` namespace is the seam of the `Xslt.Schema` assembly.
5. **56 file names carry sprint tags** (section 3.8).

## 1. Inventory and classification

Legend: **Keep** intended public entry point or part of the stable data model; **Internalize** accidental surface; **Decide** needs an owner choice (numbered question refers to section 5). Users are outside the type's own assembly.

### 1.1 Assembly `Xslt.XPath` (package `Xslt.XPath`)

Totals: 169 source files, about 270 public types.

#### Namespace `Xslt.XPath.Ast` (92 types): Internalize all

Users: `Xslt.Transform` (25 files, IVT), `Xslt.XQuery` (5, IVT), `T.XPath` (16, IVT), `T.Transform` (7, IVT), `T.XQuery` (1 file, **no IVT**). No tool and no `Xslt.Schema` or `Xslt.Schema.Tests` file imports the namespace (the larger counts in the raw grep are name collisions with `Path`, `Range`, `For`, `Sequence`). The AST is the parser output and the evaluator input; no host needs it. Exposed through `XPathExpression.Ast` and `XPathExpression.CompileParsed(string, Expr, ...)`, which must become internal with it.

Types: `Expr`, `XQueryExpr`, `Declaration`, `FlworClause` (abstract bases); expression records `ArgumentPlaceholder`, `ArrayTypeSpec`, `Binary`, `Cast`, `Castable`, `ComputedConstructor`, `ContextItem`, `CurlyArrayConstructor`, `DirAttribute`, `DirComment`, `DirElem`, `DirPI`, `DynamicCall`, `ExtensionExpr`, `Filter`, `Flwor`, `For`, `FunctionCall`, `FunctionTypeSpec`, `If`, `InlineFunction`, `InstanceOf`, `Let`, `Literal`, `Lookup`, `LookupKey`, `MapConstructor`, `MapTypeSpec`, `NamedFunctionRef`, `OrderedExpr`, `PartialCall`, `Path`, `Quantified`, `Range`, `Sequence`, `SequenceType`, `SimpleMap`, `SquareArrayConstructor`, `StringConstructor`, `Switch`, `TryCatch`, `Treat`, `Typeswitch`, `Unary`, `UnaryLookup`, `ValidateExpr`, `VarRef`; clause and declaration records `CountClause`, `ForClause`, `GroupByClause`, `LetClause`, `OrderByClause`, `WhereClause`, `WindowClause`, `BaseUriDeclaration`, `BoundarySpaceDeclaration`, `ConstructionDeclaration`, `ContextItemDeclaration`, `CopyNamespacesDeclaration`, `DecimalFormatDeclaration`, `DefaultCollationDeclaration`, `DefaultNamespaceDeclaration`, `EmptyOrderDeclaration`, `FunctionDeclaration`, `ModuleAst`, `ModuleImport`, `NamespaceDeclaration`, `OptionDeclaration`, `OrderingDeclaration`, `SchemaImport`, `VariableDeclaration`; structs `Annotation`, `CatchClause`, `CatchNameTest`, `ForBinding`, `FunctionParam`, `GroupingSpec`, `MapEntryExpr`, `NamespaceDecl`, `NodeTest`, `OrderSpec`, `PathStep`, `Pragma`, `Step`, `SwitchCase`, `TypeswitchCase`, `WindowCondition`; enums `Axis`, `BinaryOp`, `ComputedKind`, `DefaultNamespaceKind`, `NodeTestKind`.

Also leaks: `XQueryExecutable.Options` returns `IReadOnlyList<OptionDeclaration>` (Xslt.XQuery); replace with a small public view or drop.

#### Namespace `Xslt.XPath.Evaluation`

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `XPathExpression` | XQuery(2), Transform(28), T.*(5 projects), Benchmarks, Qt3Runner, SecurityFuzz, XsltRunner | Keep | Intended compile/evaluate entry point of XPath (README). Drop `Ast` and `CompileParsed` from the public surface. |
| `StaticContext` (+ builder) | XQuery(5), Transform(8), T.*, Benchmarks, Qt3Runner, SecurityFuzz, XsltRunner | Keep | Static options of an expression. Its public members `Namespaces` (`StaticNamespaces`), `Functions` (`FunctionLibrary`) pull more types in, see below. |
| `DynamicContext` | XQuery(5), Transform(30), T.*, Qt3Runner, SecurityFuzz, XsltRunner | Keep | Dynamic options and per-evaluation state (context item, variables, `Security`). |
| `XPathLanguageVersion` | everywhere | Keep | Language level switch. |
| `LanguageFeatures`, `LanguageFeatureTable` | T.XPath(2) | Decide (Q5) | Feature flags per language level; tests only. Recommend Internalize (`LanguageFeatures` as enum is an implementation table). |
| `XPathCollation`, `Collations`, `CollationRegistry`, `CodepointCollation` | Transform(6), T.XPath, Qt3Runner(2) | Decide (Q6) | Host-registered collations might be a real feature; today only the runner and tests use them. |
| `CultureCollation`, `HtmlAsciiCaseInsensitiveCollation` | none | Internalize | Implementations. |
| `IEnvironmentProvider`, `IUnparsedTextResolver`, `IXmlParserHook` | Transform(1 each), T.XPath, Qt3Runner(1 each) | Decide (Q6) | Host seams (environment variables, `unparsed-text`, XML parsing) used by the conformance runner; real hosts may want them, but they are hooks, not a designed API. |
| `ITransformHook`, `IXQueryModuleLoader`, `IFunctionItemResolver`, `ISerializerHook` | Transform(1), XQuery(1), T.XPath | Internalize | Seams between the assemblies; reachable through the existing IVT. |
| `TransformHookRegistry`, `XQueryHookRegistry`, `XmlParserHookRegistry` | Transform, XQuery | Internalize | Static registries of the assembly seams; no external user. `XQueryEngine.Install()` is the public switch. |
| `XPathEvaluator` (static, 8 partial files) | XQuery(2), Transform(2), T.XPath(7) | Internalize | Evaluator internals (takes `Expr`); `XPathExpression.Evaluate` is the entry point. Its string overload `Evaluate(string xpath, INode?, ...)` is a convenience: Decide whether it moves onto `XPathExpression` (Q3). |
| `Coercion`, `AtomicMap` | XQuery(2) / Transform | Internalize | Helpers. |
| `XQueryStaticSettings` | XQuery(1), T.XQuery(1) | Internalize | Parser option bag of the XQuery front end. |

#### Namespace `Xslt.XPath.Extensions` (host extension functions, documented in [extension-functions.md](extension-functions.md))

Keep: `ExtensionFunctionSet`, `ExtensionFunctionSetBuilder`, `ExtensionNamespaceBuilder`, `ExtensionContext`, `ExtensionFunctionOptions`, `XPathFunctionAttribute`, `XPathNamespaceAttribute`, `XPathOptionalAttribute`, `XPathTypeAttribute`, `ExtensionLifetime`, `ExtensionStreamability`, `ExtensionExceptionDetail`, `ExtensionRegistrationException`. Users: Transform, XQuery, T.Transform(7), T.XPath(4), Benchmarks, XsltRunner. This is the one fully designed public API in the assembly (EX0 to EX9).

Decide (Q6): `ExtensionTypeMapper` (abstract; custom type mapping, used by tests only), `ExtensionFunctionDescriptor` (introspection result), `ExtensionErrorCodes` (constants; Transform.Tests, XPath.Tests), `ExtensionInvokerMode` (used by Benchmarks and tests as a diagnostic switch). Recommend: keep `ExtensionFunctionDescriptor`, keep `ExtensionErrorCodes` (error codes are contract), internalize `ExtensionInvokerMode`, keep `ExtensionTypeMapper` only if documented.

#### Namespace `Xslt.XPath.Functions` and sub-namespaces

| Types | Users | Class | Reason |
| --- | --- | --- | --- |
| `FunctionLibrary` | Transform(24), T.XPath(9), XsltRunner(1) | Decide (Q6) | Exposed by `StaticContext.Functions`; it is the registration surface the builder wraps. Recommend Internalize and keep only `ExtensionFunctionSet`. XsltRunner needs a small refactor. |
| `XPathFunction` (delegate) | XQuery(1), Transform(1), T.* | Internalize | Raw function signature of built-in modules. |
| `FunctionModules`, `FunctionRegistry`, `IFunctionModule` | T.XPath(1) | Internalize | Module plumbing. |
| `RegexFunctionsModule`, `FormattingFunctionsModule`, `FunctionItemFunctionsModule`, `HigherOrderFunctionsModule`, `JsonFunctionsModule`, `ArrayFunctionsModule`, `MapFunctionsModule`, `MathFunctionsModule`, `Misc31FunctionsModule`, `FunctionSignaturesModule` | T.XPath(1 each) | Internalize | The function modules (F&O implementation). |
| `RegexTranslator` | Transform(1), Schema(1), T.Transform(1), XsltRunner(1) | Internalize | Regex translation helper; `Xslt.Schema` and XsltRunner need access (IVT for Schema, runner refactor). |
| `Formatting`: `Alphabets`, `DateFormatter`, `DigitPattern`, `IetfDate`, `IntegerFormatter`, `NumberFormat`, `NumberPicture`, `NumberWords`, `Numberer`, `NumberingOptions` | Transform(2 to 4 each) | Internalize | Formatting engines of `format-*` and `xsl:number`. |
| `DecimalFormat`, `DecimalFormatScope` | XQuery(1+3), Transform(3), T.XPath, Qt3Runner | Decide (Q6) | Named decimal formats are declared by stylesheets and queries; a host API to preset them is not designed. Recommend Internalize, runner via IVT-free path (see 4). |

#### Namespace `Xslt.XPath.Parsing`

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `XPathStaticException` | XQuery(6), Transform(6), T.* , Qt3Runner(3), XsltRunner | Keep | Static (syntax and static-type) error type of the entry points. |
| `StaticNamespaces` | XQuery(2), Transform(4), T.Transform(2), T.XPath(14) | Keep | Public property `StaticContext.Namespaces`; the prefix table hosts fill. |
| `XPathParser` | Transform(1), T.Transform(6), T.XPath(11) | Internalize | Parser; tests parse to AST. |
| `XQueryParser` | XQuery(2), T.XPath(1), T.XQuery(2) | Internalize | Parser; T.XQuery has no IVT. |

#### Namespace `Xslt.XPath.Schema` (seam of the schema assembly)

`ISchemaContext`, `ISchemaType`, `ISchemaElementDecl`, `ISchemaAttributeDecl`, `ISchemaNodeValidator`, `SchemaTypeKind`, `SimpleTypeVariety`, `ComplexContentKind`, `SchemaTypeExtensions`, `BuiltInSchemaContext`, `BuiltInSchemaType`, `XsAnnotated`. Users: Transform(22 files, IVT), Schema(24 files, **no IVT**), T.Schema(11), T.XPath(2), XsltRunner (`ISchemaContext`). Decide (Q4): these interfaces are the contract between `Xslt.XPath` and `Xslt.Schema`; no host should implement them. Recommend Internalize all and add `InternalsVisibleTo("Xslt.Schema")` and `("Xslt.Schema.Tests")` to `Xslt.XPath`. `XsAnnotated` is a value wrapper that atomic values may expose through the public data model: keep it public only if `IAtomicValue` exposes it (check before the change).

#### Namespace `Xslt.XPath.Security` (plus two types in namespace `Xslt.Transform`)

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `SecurityPolicy` | Transform(11), XQuery(5), T.*, SecurityFuzz(3) | Keep | Immutable security configuration; used by XQuery and `DynamicContext.Security`. |
| `UriPolicy`, `SecurityLimits`, `SecurityRedaction`, `SecurityFeatures` | Transform, XQuery, T.*, SecurityFuzz | Keep | Parts of `SecurityPolicy`. |
| `DtdMode`, `FileAccessMode` | Transform, Schema(1), T.*, SecurityFuzz | Keep, move namespace | Declared in `SecurityPolicy.cs` in namespace `Xslt.Transform` inside the XPath assembly; move to `Xslt.XPath.Security` (a rename, so it needs owner approval, Q2). |
| `SecurityPolicyException`, `SecurityErrorCodes` | Transform(6/3), XQuery(2), T.* | Keep | Error type and codes. |
| `ExecutionBudget` | XQuery(1), Transform(3), T.Transform(1), Benchmarks(2) | Decide (Q6) | Cooperative cancellation and limit counter shared across nested runs; Benchmarks uses it. Recommend Internalize. |

#### Namespace `Xslt.XPath.Serialization31`

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `SerializationParameters` (class) | XQuery(2), Transform(16), T.*, Qt3Runner | Decide (Q3) | Name clash with `Xslt.Transform.Serialization.SerializationParameters` (record, section 1.3); `XdmResult.Serialization` and `XQueryExecutable.GetSerializationParameters` return the XPath one. One type must win. |
| `Serializer31` (static) | XQuery(1), Transform(2), T.XPath, T.XQuery, Qt3Runner | Decide (Q3) | `fn:serialize` engine; a public "serialize this sequence" helper is wanted by hosts, but `XdmResult.Serialize` and `XQueryExecutable.Serialize` cover it. Recommend Internalize. |
| `StandaloneSerializerHook` | T.XPath(1) | Internalize | Hook implementation. |

#### Namespace `Xslt.XPath.Xdm` and `Xslt.XPath.Xdm.Nodes`

Keep (the data model, [xdm.md](xdm.md); used by every assembly and tool): `IItem`, `INode`, `ISequence`, `IAtomicValue`, `NodeKind`, `QName`, `XdmSequence`, `XdmSequenceExtensions`, `XdmMap`, `XdmArray`, `XdmFunctionItem`, `FunctionSignature`, `XsType`, `XPathException`, `XPathErrorException` (abstract base), `ErrorLocation`; atomic value classes `XsString`, `XsBoolean`, `XsInteger`, `XsBigInteger`, `XsDecimal`, `XsDouble`, `XsFloat`, `XsAnyUri`, `XsQName`, `XsUntypedAtomic`, `XsBinary`, `XsDate`, `XsDateTime`, `XsTime`, `XsDuration`, `XsDayTimeDuration`, `XsYearMonthDuration`, `XsGDay`, `XsGMonth`, `XsGMonthDay`, `XsGYear`, `XsGYearMonth`, `XsTemporal`; nodes `XdmDocument`, `XdmNode`, `XdmTreeBuilder`, `XdmTreeBuilderOptions`, `NamespaceNode`.

Decide (Q7): the `Xs*` value classes are many public types for one concept; hosts mostly create values through `XdmSequence`/`Atomics`. Recommend keep as they are the typed API of the data model, but review the constructors (many are `public` for internal use).

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `Seq` (static), `Atomics` (static, 5 partial files) | Transform(29/21), T.*, Qt3Runner(2), XsltRunner(2/1), Schema(2) for `Atomics` | Decide (Q7) | Static helper bags (sequence construction, casting and comparison). Hosts need a way to build sequences, but `Seq`/`Atomics` expose engine internals. Recommend: Keep a small documented factory (`XdmSequence.Of`, value constructors), Internalize `Seq` and `Atomics`; Schema needs IVT, tools need refactoring. |
| `ItemBase` | Transform(2), T.XPath | Internalize | Base class for engine items. |
| `UserFunctionItem`, `BuiltInFunctionItem`, `CoercedFunctionItem`, `InlineFunctionItem`, `PartialFunctionItem` | XQuery(1)/Transform(1)/T.XPath for `UserFunctionItem`, otherwise none | Internalize | Concrete function items; `XdmFunctionItem` is the public face. |
| `ArraySequence`, `MapKeyComparer` | Transform(3), T.*, Qt3Runner, XsltRunner | Internalize | Sequence implementation and map key comparer; Qt3Runner and XsltRunner need a small refactor (use `XdmSequence`). |
| `NodeAxes` | Transform(3), T.XPath(3), XsltRunner(1) | Internalize | Axis iteration helpers (tree navigation should be on `INode`/`XdmNode`). |
| `ContentBuilder`, `ConstructionOptions` | XQuery(1), T.XPath | Internalize | Constructor machinery. |

#### Namespace `Xslt.XPath.Xdm.Streaming` (16 types)

`StreamingCursor`, `StreamingOptions`, `StreamSelect`, `StreamStep`, `StreamAxes`, `StreamNode`, `StreamWindow`, `StreamWindowOptions`, `StreamWindowStats`, `StreamWindowLimitException`, `IStreamTokenSource`, `IStreamContentSink`, `StreamTokenKind`, `XmlReaderTokenSource`, `NameMatcher`, `AttributeFilter`. Users: Transform(3 files: `StreamSelect`, `StreamingCursor`, options), T.XPath(6). Decide (Q5): [streaming.md](streaming.md) documents the cursor as an API ("Streaming cursor reference"). Recommend: keep `StreamingCursor`, `StreamingOptions`, `StreamWindowLimitException` as the public pair "streaming read of a large document" only if the owner wants it as a product feature; otherwise Internalize all (nothing outside tests uses it). Default recommendation: Internalize the lower layer (`IStreamTokenSource`, `IStreamContentSink`, `StreamTokenKind`, `XmlReaderTokenSource`, `NameMatcher`, `AttributeFilter`, `StreamAxes`, `StreamNode`, `StreamStep`, `StreamWindow*`).

### 1.2 Assembly `Xslt.XQuery` (no package today)

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `XQueryCompiler` | T.XQuery(12), T.XPath(1), Qt3Runner(1), SecurityFuzz(3) | Keep | Instance compiler, entry point. |
| `XQueryExecutable` | T.XQuery(1) | Keep | Compiled query; members `Options` (AST type) and `IsUpdating` to review. |
| `XQueryContext` | T.XQuery(3), Qt3Runner(1) | Keep | Dynamic parameter bag (context item, variables, resolvers, security). |
| `XQueryLibrary` | none | Keep | Result of `CompileLibrary`. |
| `XQueryEngine` | XPath(1), T.XQuery(2), XsltRunner(1) | Keep | `Install()` opt-in for `fn:load-xquery-module` in XSLT runs. |
| `IModuleResolver`, `XQueryModuleSource`, `InMemoryModuleResolver`, `FileModuleResolver` | T.XQuery, XsltRunner, Qt3Runner | Keep | Module resolution API (XQ6). |
| `XQueryModuleHost` | XPath(1), T.XQuery(1) | Internalize | Implements `IXQueryModuleLoader` for the hook; no host constructs it. |

### 1.3 Assembly `Xslt.Transform` (package `Xslt.Transform`)

Few public types (234 source files); the surface is already small.

| Type | Users | Class | Reason |
| --- | --- | --- | --- |
| `XsltCompiler` | T.Transform(5), Benchmarks, SecurityFuzz, StreamBench, XsltRunner, T.XQuery, T.XsltRunner | Keep | Instance compiler: `Compile(Uri, Stream)` only (no string or file overload, see 3.1). |
| `XsltCompilerOptions` (10 partial files) | T.Transform(72), tools, XPath(1), XQuery(1) | Keep | Compile-time option bag; review members in 3.5. |
| `XsltExecutable` | T.Transform(3), Benchmarks, XsltRunner | Keep | Compiled stylesheet; `CreateTransformation()`. |
| `XsltTransformation` (7 partial files) | T.Transform(25), SecurityFuzz, XsltRunner, T.XQuery | Keep | Per-run state, parameters, handlers, `Transform()`, `TransformTo(...)`. |
| `XdmResult` | T.Transform(5), XsltRunner | Keep | Result tree plus serialization parameters; see 3.2. |
| `XsltProcessorVersion` | T.Transform(65), tools | Keep | Version switch (2.0/3.0). |
| `XsltSecurityOptions` | T.Transform(16), tools(5) | Keep | The XSLT security builder; see 3.3. |
| `XsltStaticException`, `XsltDynamicException` | T.Transform(7/11), XsltRunner | Keep | Error types (3.4). |
| `XsltPackageSource`, `PackageVersionPolicy` | T.Transform(4), XsltRunner | Keep | `xsl:use-package` resolution. |
| `MultipleMatchPolicy` | T.Transform(2), XsltRunner | Keep | Ambiguous rule policy. |
| `StreamedTransformResult`, `XsltStreamingStats` | T.Transform(1/3) | Keep | Result of `TransformTo` and streaming statistics. |
| `IResultSink` | XPath(1), Schema(1), T.Transform(1) | Decide (Q6) | Output sink abstraction (51 own files use it); no host implements it today. Recommend Internalize. |
| `NodeSerialization` (static) | T.Transform(1), XsltRunner(1) | Decide (Q3) | Overlaps with `XdmResult.Serialize` and `Serializer31`. Recommend Internalize; XsltRunner via IVT-free path. |
| `SerializationParameters` (sealed record, ns `Xslt.Transform.Serialization`) | XPath(3), XQuery(2), T.* | Decide (Q3) | Name clash with the `Xslt.XPath.Serialization31` class. |
| `XsltFnTransform` (static) | Qt3Runner(1) | Internalize | Runner hook installer for `fn:transform`. |
| `PostureProbe` (static, ns `Xslt.Transform.Streaming.Analysis`) | XsltRunner(1), T.Transform(10) | Internalize | Streamability analysis report for tests and the runner; keep reachable through IVT for `Xslt.Transform.Tests`; the runner's sweep needs IVT or a public report API (Q5). |

### 1.4 Assembly `Xslt.Schema` (no package today)

84 public types in six namespaces. Intended entry points: `XsdSchemaCompiler`, `SchemaCompilationResult`, `SchemaCompilationException`, `SchemaDiagnostic`, `SchemaDiagnosticSeverity`, `SchemaSecurityOptions`, `SchemaDtdMode`, `SchemaFileAccess`, `SchemaResolver`, `SchemaCatalog`, `XsdSchemaSet`, `XsdSchemaSetBuilder` (Decide: only if builders stay a host feature), `XsdValidator`, `SchemaValidatorOptions`, `ValidationMode`, `ValidationResult`, `ValidationError`, `Validity`, `ValidatedAttribute` (used by Transform), `SchemaErrors`, `SchemaErrorInfo`, `SchemaErrorFamily`. Users: Transform (`XsdSchemaSet` 5, `SchemaResolver` 2, `SchemaSecurityOptions`, `SchemaValidator`/`XsdValidator`/`ValidationResult` 1 each), Qt3Runner, XsdTestRunner, XsltRunner, T.Schema.

| Namespace | Types | Class | Reason |
| --- | --- | --- | --- |
| `Xslt.Schema` | `XsdSchemaSet`, `XsdSchemaSetBuilder`, `SchemaErrors`, `SchemaErrorInfo`, `SchemaErrorFamily` | Keep (`XsdSchemaSetBuilder` Decide) | Result and error catalog. `SchemaErrors` (static, 16 own files) is mostly a constants table: Decide whether the codes are contract. |
| `Xslt.Schema.Loading` | `XsdSchemaCompiler`, `SchemaCompilationResult`, `SchemaCompilationException`, `SchemaDiagnostic`, `SchemaDiagnosticSeverity`, `SchemaSecurityOptions`, `SchemaDtdMode`, `SchemaFileAccess`, `SchemaResolver`, `SchemaCatalog` | Keep | Loader entry point and its options (but see 3.3 for duplicated option enums). |
| `Xslt.Schema.Loading` | `IBuiltInTypeProvider`, `ISimpleTypeCompleter`, `IComplexTypeCompleter`, `ISchemaCompletionStep`, `SchemaCompilationContext`, `SimpleTypesSeam`, `ContentModelsSeam` | Internalize | Construction seams between the schema sub-parts (T.Schema 1 each, IVT exists). The compiler's public properties `BuiltInTypes`, `SimpleTypeCompleter`, `ComplexTypeCompleter`, `CompletionSteps` must go internal with them. |
| `Xslt.Schema.Validation` | `XsdValidator`, `SchemaValidatorOptions`, `ValidationMode`, `ValidationResult`, `ValidationError`, `Validity`, `ValidatedAttribute` | Keep | Validator entry point and results. |
| `Xslt.Schema.Validation` | `SchemaValidator` (Transform 1), `IValidatedContentSink`, `ValidatedElementStart`, `ValidatedElementEnd`, `XdmTreeSink`, `IdentityConstraintTracker`, `IIdentityConstraintTracker`, `IdentityError`, `IdentityIdKind`, `IdentityResult` | Internalize (`SchemaValidator`: Transform uses it, needs `InternalsVisibleTo("Xslt.Transform")`) | Event-level validation plumbing. |
| `Xslt.Schema.Components` | `XsdSimpleType`, `XsdComplexType`, `XsdElementDecl`, `XsdAttributeDecl`, `XsdAttributeUse`, `XsdAttributeGroup`, `XsdGroupDefinition`, `XsdIdentityConstraint`, `XsdModelGroup`, `XsdNotation`, `XsdParticle`, `XsdTerm`, `XsdWildcard`, `SchemaComponent`, `FacetSet`, `EnumerationValue`, `SimpleTypeValidator`, enums `Compositor`, `DeclarationScope`, `DerivationMethod`, `DerivationSet`, `IdentityConstraintCategory`, `NamespaceConstraintVariety`, `ProcessContents`, `WhiteSpaceHandling` | Decide (Q4) | The schema component model (read-only introspection of loaded schemas). Used by T.Schema only. Recommend Internalize for 1.0 (the same model is reachable through `ISchemaType` once that is settled), reopen if hosts need schema reflection. |
| `Xslt.Schema.ContentModels` | `CompiledContentModel`, `ComplexTypeChecker`, `ContentModelCodes`, `ContentModelDiagnostic`, `ContentModelFactory`, `ContentModelMatcher`, `DerivationBuilders`, `AttributeResolution`, `ExpectedItem`, `MatchKind`, `MatchResult`, `ParticleRestriction`, `TypeDerivation`, `WildcardOperations` | Internalize | Implementation (T.Schema only, IVT exists). |
| `Xslt.Schema.SimpleTypes` | `BuiltInSimpleTypes`, `SimpleTypeCheckError`, `SimpleTypeResult`, `ValueSpace`, `XsdPattern`, `XsdSimpleTypes` | Internalize | Implementation (T.Schema only). |

## 2. Summary of the classification

### 2.1 Intended entry points (about 15 types)

| Task | Types |
| --- | --- |
| Evaluate XPath | `XPathExpression`, `StaticContext`, `DynamicContext`, `XPathLanguageVersion`, `XdmTreeBuilder`, `XdmDocument`, `XdmSequence` |
| Extend with C# functions | `ExtensionFunctionSetBuilder`, `ExtensionFunctionSet` and attributes |
| Run XSLT | `XsltCompiler`, `XsltCompilerOptions`, `XsltExecutable`, `XsltTransformation`, `XdmResult`, `XsltSecurityOptions` |
| Run XQuery | `XQueryCompiler`, `XQueryExecutable`, `XQueryContext`, `XQueryEngine`, `IModuleResolver` |
| Schemas | `XsdSchemaCompiler`, `XsdSchemaSet`, `XsdValidator` |
| Errors | `XPathException`, `XPathErrorException`, `XPathStaticException`, `XsltStaticException`, `XsltDynamicException`, `SecurityPolicyException`, `SchemaCompilationException` |

### 2.2 Counts (approximate, counted per name)

| Assembly | Public types | Keep | Internalize | Decide |
| --- | --- | --- | --- | --- |
| `Xslt.XPath` | about 270 | about 75 | about 165 (Ast 96, function modules and formatting 25, schema seam 12, streaming 10, helpers) | about 30 |
| `Xslt.XQuery` | 10 | 9 | 1 | 0 |
| `Xslt.Transform` | 19 | 13 | 2 | 4 |
| `Xslt.Schema` | 84 | about 22 | about 40 | about 22 (component model) |

## 3. Naming and consistency issues of the intended surface

3.1 **Static versus instance compile.** `XPathExpression.Compile(...)` is static, `XsltCompiler`, `XQueryCompiler` and `XsdSchemaCompiler` are instances, and `XQueryCompiler` mutates itself (`DeclareVariable` returns `this`, `StaticContext`, `Security`, `ModuleResolver` are settable) while `XsltCompiler` takes an immutable-looking `XsltCompilerOptions` in its constructor. Input overloads differ: `XsltCompiler.Compile(Uri baseUri, Stream)` only (no string, no `TextReader`, no file `Uri`), `XQueryCompiler.Compile(string)`, `XsdSchemaCompiler.Load(Uri | Stream | XmlReader)` plus `Add(XElement | XDocument)` plus `Compile()`. Proposal: all three languages get `Compiler` instance classes with options in the constructor and the same overload set (`string`, `Stream`+base URI, `TextReader`, `Uri`); keep `XPathExpression.Compile` static as a shortcut that forwards to an `XPathCompiler` (or document it as the one static form). Also `XsltCompiler`'s constructor registers global hooks (`FnTransformHook.RegisterDefault()`, `XsltXmlParserHook...`) as a side effect; `XQueryEngine.Install()` is an explicit static switch. Pick one pattern: explicit opt-in or constructor-bound.

3.2 **Result sequence versus items.** One concept, five spellings: `XdmSequence` (struct) is returned by `XPathExpression.Evaluate` and `XQueryExecutable.Evaluate`; `ISequence` (interface) is the engine type used for parameters (`IDictionary<QName, ISequence>` on `XsltTransformation`, `IReadOnlyDictionary<QName, ISequence>` on `XQueryContext`, `ISequence?` `ResultSequence`, `InitialMatchSelection`); `XdmResult.Items` returns `XdmSequence` wrapping only the root node, while `XdmResult.ResultSequence` returns `ISequence?` that is null except for the initial-function entry point; `Document`/`Root` give the tree. `XdmResult.ItemMode`, `Events` are internal flags a caller cannot see. Proposal: public APIs take and return `XdmSequence` (or accept `IEnumerable<IItem>`), `ISequence` becomes internal or advanced; one property `XdmResult.Items` that is the real result (the document root for tree results, the items for item results); keep `Document` for tree access.

3.3 **Security options in one place.** Four shapes today: `SecurityPolicy` (immutable record, XPath assembly, used by `DynamicContext.Security`, `XQueryCompiler.Security`, `XQueryContext.Security`, `FileModuleResolver`), `XsltSecurityOptions` (mutable builder with the same facets: `Dtd`, `FileAccess`, `AllowNetwork`, `Limits`, `Features`, `Redaction`, `ReadRules`, `WriteRules`, `Build()`, `From(policy)`), `SchemaSecurityOptions` with its own duplicate enums `SchemaFileAccess` (`Deny, BaseRelative, Unrestricted`) and `SchemaDtdMode` (`Prohibit, InternalSubset`) next to `FileAccessMode` and `DtdMode`, and loose flags on `XsltCompilerOptions` (`AllowDynamicEvaluation`, `MaxExpressionDepth`, where `Security.Features` already has `DynamicEvaluation`). `XsltCompilerOptions.Security` and `XsltTransformation.Security` are both settable, so which one wins is not visible from the type. Proposal: `SecurityPolicy` is the single public concept; `XsltSecurityOptions` stays only as the builder under a neutral name (`SecurityPolicyBuilder`, in `Xslt.XPath.Security`) used by XSLT, XQuery and Schema alike; delete `SchemaFileAccess` and `SchemaDtdMode` in favour of the shared enums; remove `AllowDynamicEvaluation` or make it a documented shortcut. This interacts with the open cost discussion of limits (SEC11-F11), so the type shape, not the checking mechanism, is what is frozen here.

3.4 **Parameter bags.** Three styles for the same thing (external variables and parameters): `XsltTransformation` has public mutable collections (`Parameters`, `TemplateParameters`, `TunnelParameters`, `InitialFunctionArguments`) plus about 15 settable properties and callbacks; `XQueryContext` has a settable `IReadOnlyDictionary` and settable resolver delegates; `DynamicContext` has its own builder. Option bags are partial classes split per sprint (3.8) with mixed styles: some are `Func<>` properties (`StylesheetResolver`, `PackageResolver`, `DocumentResolver`, `CollectionResolver`, `UnparsedTextResolver`, `StreamResolver`), some interfaces (`IModuleResolver`, `IUnparsedTextResolver`), some delegates (`SchemaResolver`). Resolver name and signature differ (`Func<string, INode?>`, `Func<Uri, TextReader>`, `Func<Uri, Stream?>`, `Func<string, Stream?>`). Proposal: one `Parameters` shape (`IDictionary<QName, XdmSequence>` with string-name overloads), one resolver style (interfaces with a delegate convenience), keys as `QName` with an implicit conversion from `string`.

3.5 **Option naming.** `XsltCompilerOptions`: `StreamingExecution`, `StreamabilityAnalysis`, `EnableAssertions`, `SchemaAware`, `PackageVersionPolicy` mix verbs and nouns; booleans for features that `LanguageFeatures` also covers. `XsltTransformation.RawResult`, `StreamingStats`, `Services` are runtime-only knobs whose names do not say what they are. `MultipleMatchPolicy.UseLast` is an XSLT 2.0 recovery choice that the 3.0 default overrides (document or collapse). *(Status 2026-11-19: the renames are done by API 3.5, section 11.)*

3.6 **Error type hierarchy.** `XPathErrorException` (abstract, `Exception`) has four sealed or concrete children: `XPathException` (non-sealed class!), `XPathStaticException`, `XsltStaticException`, `XsltDynamicException`; `SecurityPolicyException` and `StreamWindowLimitException` derive from `XPathException` (dynamic family), `ExtensionRegistrationException` derives from `ArgumentException` (unrelated), `SchemaCompilationException` from `Exception`. XQuery reuses `XPathStaticException` and `XPathException` (no `XQuery*Exception`). A host must catch `XPathErrorException` to catch everything and cannot tell static from dynamic without the type check. Proposal: root `XsltProcessingException`-style base (or keep `XPathErrorException` and rename the namespace location to the root namespace), public sealed leaves for `Static`, `Dynamic`, `Security`, and `Schema`; seal `XPathException` or rename it `XPathDynamicException`; every exception carries `ErrorCode` (QName), `Location`; document that `ExtensionRegistrationException` is an argument error by design.

3.7 **Namespaces.** `DtdMode`/`FileAccessMode` in namespace `Xslt.Transform` inside `Xslt.XPath`; the data model root namespace `Xslt.XPath.Xdm` also owns exceptions (`XPathException`, `XPathErrorException`); two classes named `SerializationParameters` (`Xslt.XPath.Serialization31`, `Xslt.Transform.Serialization`) with different shapes; `Xslt.XPath.Schema` vs assembly `Xslt.Schema`; XQuery lives in namespace `Xslt.XQuery` but its parser, evaluator and AST live in the `Xslt.XPath` assembly. `Xslt.XPath.Functions.Mathematics`, `Misc31`, `Maps`, `Json` names disappear with internalization. Proposal: move the six security types to `Xslt.XPath.Security`; keep one `SerializationParameters`; decide the root namespace layout before any rename (this is a breaking move, owner decision Q2). *(Status 2026-11-18: the layout was decided and the move done by NS1, section 10: the security types are in `Xslt.XPath` rather than `Xslt.XPath.Security`; the two `SerializationParameters` remain, in `Xslt.XPath.Serialization31` and `Xslt.Transform.Serialization`, because merging would make them ambiguous.)*

3.8 **Sprint tags in file names (56 files).** *Renamed in step 10e (section 8); the list below is the state before.* The partial-class and per-sprint file names are an internal history, not a structure. All paths are under `src/` except the last (tool):

- `Xslt.Transform/XsltCompilerOptions.{E2,EX0,EX3,S1,S6,S6a,S9b,SC8,SEC3}.cs` (9)
- `Xslt.Transform/XsltTransformation.{EX4,S8d,S9b,T11,T3,T9}.cs` (6)
- `Xslt.Transform/Compilation/InstructionRegistry.{S1,S2,S3,S4,S5a,S5b,S6,S7,SC8,SC9}.cs` (10)
- `Xslt.Transform/Static/Validator.{S1,S2,S3,S4,S5a,S5b,S6,S7,S9a}.cs` (9)
- `Xslt.Transform/Static/XsltSchema.{S1,S2,S3,S4,S5a,S5b,S6,S7}.cs` (8)
- `Xslt.Transform/Functions/FnTransform.S8d.cs`, `Functions/User/UserFunctions.S9b.cs`, `Functions/Xslt/DocumentLoading.S5b.cs`, `Functions/Xslt/MergeFunctions.S5b.cs`, `Functions/Xslt/XsltFunctionSet.S8d.cs`, `Functions/Xslt/XsltFunctionSet.S8e.cs`, `Functions/XsltXmlParserHook.S8d.cs` (7)
- `Xslt.Transform/Grouping/CompositeMap.S8b.cs`, `Grouping/ForEachGroup.S8c.cs`, `Patterns/Pattern.S2.cs`, `Templates/BuiltInRules.S2.cs`, `Whitespace/SourceWhitespace.S8c.cs` (5)
- `Xslt.XPath/Evaluation/AtomicTypes.S8d.cs` (1)
- `tools/XsltRunner/StreamingBucket.S9a.cs` (1)

Test project files and folders also carry tags and are not shipped: `tests/Xslt.Transform.Tests/{S8e,S9a,S9b}/`, `Schema/SC11bTests.cs`, `tests/Xslt.XPath.Tests/S8d/S8dFunctionTests.cs`, `XQuery/XQ4Tests.cs`, `XQ5Tests.cs`, `tests/Xslt.XQuery.Tests/{EX6ExtensionFunctionTests,SC11cSchemaTests,XQ5DirectConstructorTests,XQ6ModuleTests,XQ7OutputTests,XQ8LoadModuleTests,XQ9aStaticErrorTests,XQ9bDynamicTests,XQ9cTests}.cs`. Public docs and XML doc comments also quote tags (`T11`, `SC8`, `EX4`); check `///` text when the files are renamed.

3.9 **Smaller items.** `Xslt.XPath` IVT attributes sit in `Parsing/AssemblyInfo.cs` (move to the csproj `InternalsVisibleTo` items like the other assemblies). `XPathExpression.CompileParsed` and `.Ast` expose the AST. `XQueryExecutable.IsUpdating => false` is a placeholder property. `XQueryExecutable.Evaluate` overloads take `DynamicContext`, `IItem?`+dictionary and `XQueryContext`; `XPathExpression.Evaluate` takes `DynamicContext` or `IItem?`: align. `XdmSequence` is a struct with an `Of` factory, `ISequence` an interface with `Seq` static helpers: one construction story.

## 4. Internalization plan

### 4.1 What breaks, by project

| Project | Uses of to-be-internal types | Needs |
| --- | --- | --- |
| `Xslt.Transform` | Ast, parsers, evaluator, function modules, schema seam, hooks | Already covered by IVT from `Xslt.XPath`. No change. Needs IVT from `Xslt.Schema` for `SchemaValidator` (and any seam types it keeps using). |
| `Xslt.XQuery` | Ast (5 files), `XPathParser` family, hooks | Covered by IVT. |
| `Xslt.Schema` | `Xslt.XPath.Schema` seam (24 files), `Atomics`, `Xs*` value constructors, `RegexTranslator` | Add `InternalsVisibleTo("Xslt.Schema")` (and `"Xslt.Schema.Tests"`) to `Xslt.XPath`. |
| `T.XPath` | Ast, parser, evaluator, function modules, streaming, schema | Covered by IVT. |
| `T.Transform` | Ast (7), `XPathParser` (6), `PostureProbe` (10), security | `Xslt.XPath` IVT is **not** granted to `Xslt.Transform.Tests` today but it references Transform and XPath: add `InternalsVisibleTo("Xslt.Transform.Tests")` to `Xslt.XPath` (it already compiles against Ast, which is public now). |
| `T.XQuery` | Ast (1 file), `XQueryParser` (2), `Seq`, `StaticNamespaces`, `XQueryStaticSettings` | Add `InternalsVisibleTo("Xslt.XQuery.Tests")` to `Xslt.XPath`; refactor the one Ast use if possible. |
| `T.Schema` | Schema seam, component model | Schema IVT exists; add IVT from `Xslt.XPath` (see above). |
| `T.XsltRunner` | `XPathExpression`, `XdmTreeBuilder` (public) | No change. |
| `tools/XsltRunner` | `PostureProbe`, `FunctionLibrary`, `RegexTranslator`, `NodeAxes`, `Seq`, `Atomics`, `ISchemaContext`, `ArraySequence`, `NodeSerialization` | Tools have no IVT. Either IVT per tool (cheap, but it ties a shipped assembly to tool names) or refactor: a public streamability report entry (`XsltExecutable.StreamabilityReport`) instead of `PostureProbe`, `XdmSequence` instead of `ArraySequence`/`Seq`, node navigation via `INode`. |
| `tools/Qt3Runner` | `CollationRegistry`, `Collations`, `CodepointCollation`, `DecimalFormat(Scope)`, `IEnvironmentProvider`, `IUnparsedTextResolver`, `IXmlParserHook`, `Atomics`, `XsltFnTransform`, `Serializer31`, `SerializationParameters` | Same choice. These are conformance runner hooks: an IVT for `Qt3Runner` is acceptable (it is a test harness, not a product), if the owner prefers to keep them public they belong to the "Decide" group. |
| `tools/Benchmarks`, `SecurityFuzz`, `StreamBench`, `XsdTestRunner` | `ExecutionBudget`, `ExtensionInvokerMode`, security types, `XdmTreeBuilder` | `ExecutionBudget`, `ExtensionInvokerMode` need IVT or a public equivalent; the rest is intended public API. |

Note `T.XPath` references `tools/Qt3Runner` and `T.Transform` references `tools/SecurityFuzz`; internalizing something those tools use makes test builds fail too.

### 4.2 Order of work (each step a small commit with `dotnet build` and the relevant test project; no behaviour change, no rename)

1. **Fix IVT first.** Move the IVT attributes to csproj items; add `Xslt.Schema`, `Xslt.Schema.Tests`, `Xslt.Transform.Tests`, `Xslt.XQuery.Tests`, and (if chosen) tool names to `Xslt.XPath`; add `Xslt.Transform` to `Xslt.Schema`. Build the whole solution. This changes nothing visible and unblocks every later step.
   *R2b done:* IVT attributes moved from `Parsing/AssemblyInfo.cs` (deleted) into `Xslt.XPath.csproj` items. `Xslt.XPath` now grants `Xslt.Transform`, `Xslt.XQuery`, `Xslt.Schema`, the four test assemblies, and (temporarily, commented in the csproj) `Qt3Runner`, `XsltRunner`, `Benchmarks`, `SecurityFuzz`; `Xslt.Schema` also grants `Xslt.Transform`. `StreamBench` and `XsdTestRunner` were not granted (they build without it today). Solution builds with 0 warnings; XPath, Transform, XQuery and Schema tests green.
2. **Settle packaging** (Q1) so the intended assembly set is known.
3. **`Xslt.XPath.Ast`** (92 types, lowest risk: no tool or Schema user). Make `XPathExpression.Ast` and `CompileParsed` internal, replace `XQueryExecutable.Options` with a small public record. Build, run XPath, Transform and XQuery tests.
   *R2d done:* all 92 types of `Xslt.XPath.Ast` are internal. `XPathExpression.Ast` and `CompileParsed` are internal. `XQueryExecutable.Options` now returns a new public record `XQueryOption(QName Name, string Value)`; `QueryModule.Options` is internal. Members that exposed Ast types became internal: `XQueryExecutable.ExternalVariables`, `XQueryLibrary.ExternalVariables` (carried `SequenceType`), `XPathParser.Parse`, `XQueryParser.ParseModule`, `XPathEvaluator.Evaluate/EvaluateToXdm`, `Coercion.Coerce`, `Atomics.ValueCompare/GeneralCompare/Arithmetic/GeneralPair`, `NodeAxes` axis members, stream axis/select members, `FunctionSignature` (type), `XdmFunctionItem.Signature` and the signature registration members of `FunctionLibrary`/`FunctionRegistry`, `ExtensionFunctionDescriptor.Signature`, the `RawFunction` builders. Eleven xunit theories took Ast enums as parameters and now take `object`. Solution builds with 0 warnings; XPath 4109, Transform 3690 (7 skipped), XQuery 339, Schema 746, XsltRunner 210 green.
4. **Parsers and evaluator**: `XPathParser`, `XQueryParser`, `XPathEvaluator`, `Coercion`, `AtomicMap`, `XQueryStaticSettings`.
   *Step 4 done (freeze pass, commit "API step 4"):* the six types are internal; `StaticContext.XQuery` and `WithXQuerySettings` followed. Baseline diff: removals only.
5. **Function modules and formatting**: all `*FunctionsModule`, `FunctionModules`, `FunctionRegistry`, `IFunctionModule`, `Formatting` types, then `FunctionLibrary` and `XPathFunction` if Q6 agrees (refactor `XsltRunner`).
   *Step 5 done (5a: modules, registries, formatting engines, `RegexTranslator`; 5b: `FunctionLibrary`, `XPathFunction`, `DecimalFormat`, `DecimalFormatScope`):* `StaticContext.Functions/WithFunctions/WithFunction/Builder.Functions/AddFunction`, `DynamicContext.Functions` and `ExtensionFunctionSet.RegisterInto` became internal; hosts register functions only through `ExtensionFunctionSet`. No tool refactor was needed (the temporary tool IVT covers `XsltRunner` and `Qt3Runner`; their two public fields that named these types became internal).
6. **Hooks and registries**: `Transform/XQuery/XmlParserHookRegistry`, `ITransformHook`, `IXQueryModuleLoader`, `ISerializerHook`, `IFunctionItemResolver`, `StandaloneSerializerHook`, `XQueryModuleHost`.
   *Step 6 done:* all of these plus `IXmlParserHook`, `ExecutionBudget` (Q6), `Serializer31` (Q3), `LanguageFeatures`/`LanguageFeatureTable` and the collation implementations `CultureCollation`, `HtmlAsciiCaseInsensitiveCollation` are internal (Q6: `IUnparsedTextResolver`, `IEnvironmentProvider` and the collation registration stay public). The `DynamicContext` hook properties are internal. **Open:** `XsltFnTransform` and `ExtensionInvokerMode` stay public, see "Freeze pass results" below.
7. **Schema seam** (`Xslt.XPath.Schema`): internalize after step 1; then the `Xslt.Schema` internals (`ContentModels`, `SimpleTypes`, `Loading` seams, `Validation` plumbing, `Components` if Q4 agrees). `Xslt.Schema.Tests` already has IVT.
   *Step 7 done:* the whole seam (including `XsAnnotated`, which `IAtomicValue` does not expose) and the Schema internals (components, content models, simple types, loading seams, validation plumbing) are internal; `ValidatedAttribute` stays public with its internal members hidden, `XsdSchemaSetBuilder` and `IResultSink` are internal (nothing public was left on the builder). `XsdSchemaSet` implements `ISchemaContext` explicitly. `Xslt.Schema` grants `Xslt.Transform.Tests`, `Xslt.XPath.Tests`, `Xslt.XQuery.Tests`, `XsltRunner.Tests` (test friends) and, under `IncludeToolFriends`, `Qt3Runner` and `XsltRunner`; `Xslt.Transform` grants the four tools likewise. The public Schema surface is now the loader, the result and error types, `XsdSchemaSet` (`IsSchemaAware`, `ContainsNamespace`, `Merge`), the validator and its result types.
8. **Xdm leftovers**: function item subclasses, `ItemBase`, `ArraySequence`, `MapKeyComparer`, `ContentBuilder`, `ConstructionOptions`, `NodeAxes`, then `Seq` and `Atomics` (after Qt3Runner and XsltRunner are refactored or given IVT).
   *Step 8 done:* all internal. The data model is closed as decided in Q3: `ISequence` has `internal void Seal()` (implemented explicitly by every in-assembly implementation), `ItemBase`, `XdmFunctionItem`, `XsTemporal` and `XsDuration` have `private protected` constructors (`XdmFunctionItem` also keeps its internal abstract `Signature`), pinned by `ClosedDataModelTests` (reflection). The public `Xs*` constructors were reviewed (Q7): they validate their arguments (`XsDate`, `XsDateTime`, `XsTime`, `XsG*`, `XsBinary` check ranges and kinds), so they stay public; nothing needed to be hidden except the two protected constructors above. The `StaticContext.Schema`, `DynamicContext.Schema`, `WithSchema`, `XdmNode.TypeAnnotation`, `XdmDocument.GetTypeAnnotation` and `XdmTreeBuilder.AnnotateCurrentElement/AnnotateLastAttribute` members that named `ISchemaType` are internal.
9. **Streaming layer, Transform leftovers** (`PostureProbe`, `NodeSerialization`, `XsltFnTransform`, `IResultSink`) according to Q5 and Q6.
   *Step 9 done (with the exception of `XsltFnTransform`):* `StreamingCursor`, `StreamingOptions` (`StripWhitespace`, `SubtreeBuffering`) and the handle `StreamNode` are public; `StreamSelect`, `StreamAxes`, `StreamWindow*`, `StreamWindowLimitException`, `IStreamTokenSource`, `IStreamContentSink`, `StreamTokenKind`, `XmlReaderTokenSource`, `NameMatcher`, `AttributeFilter`, `StreamingOptions.TrackAncestors` and `StreamingCursor.NameTable` are internal. New minimal public surface: `StreamingCursor.Select(string path)` (the streamable path subset, XTSE3430 otherwise) and `XsltExecutable.Streamability` returning `StreamabilityReport` (`Entries`: `StreamabilityEntry(Construct, Line, Verdict)`, `AllAccepted`) with the enum `StreamabilityVerdict`. `PostureProbe` is internal; it is an expression-level conformance probe (sweep and posture of one XPath expression for the W3C sandp tests), not a report on a stylesheet, so the runner keeps using it through the temporary IVT and the host-facing report is the new property. `NodeSerialization` and `IResultSink` are internal.
10. *Done, see section 8.* **Then, after owner approval of Q2 and Q3**, the consistency work of section 3 (moving `DtdMode`/`FileAccessMode`, merging `SerializationParameters`, the compile-API shape, the exception hierarchy), each as its own change with a deprecation note in the changelog, and finally the file renames of 3.8 (pure `git mv`, no content change, one commit per folder).

*API1 done* (recommendation 3 of [solution-review.md](solution-review.md)): the snapshot is not waiting for steps 3 to 9 any more. `tests/Xslt.ApiSurface.Tests` pins the public surface of the four shipped assemblies in `api-baseline/<assembly>.txt` (reflection dump, no packages); every later step commits the baseline diff with its change (workflow in [testing.md](testing.md#api-surface-snapshot-testsxsltapisurfacetests)). `tests/Xslt.Consumer.Tests` compiles and runs every C# sample of the READMEs and guides without friend access; samples that cannot compile against the public surface are skipped tests named `FINDING API1-Fn` (they are listed in the API1 report; the known one is the raw extension functions section of `extension-functions.md`).

After steps 3 to 9 an API-snapshot test (`Microsoft.CodeAnalysis.PublicApiAnalyzers` or a reflection-based list in a unit test) should pin the surface so it cannot grow by accident; this needs a package that may not be available offline, hence the reflection test as fallback.

## 5. Open questions for the owner

1. **Which assemblies ship?** Today `Xslt.Transform` depends on the unpackaged `Xslt.Schema`, and XQuery is neither packaged nor mentioned in the XPath README. Recommendation: pack all four (`Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery`, `Xslt.Transform`) in lockstep; the alternative (merging Schema into Transform) saves a package but is a large move. Correct the XPath README either way.
2. **Namespace and rename policy before 1.0.** May the security types move to `Xslt.XPath.Security`, the exceptions out of `Xslt.XPath.Xdm`, and `XsltSecurityOptions` get a neutral name? Recommendation: yes, now, while versions are `0.x-preview` and the docs say the API is not frozen; one breaking release, noted in the changelog.
3. **One serialization type and one result shape.** Which `SerializationParameters` survives, is `Serializer31`/`NodeSerialization` public, and is the public sequence type `XdmSequence` (with `ISequence` internal)? Recommendation: keep the `Xslt.XPath.Serialization31` class (the F&O one both XPath and XQuery use), internalize `Serializer31` and `NodeSerialization` (serialization stays reachable through `XdmResult.Serialize` and `XQueryExecutable.Serialize`), `XdmSequence` public everywhere.
4. **Schema surface.** Should the schema component model (`Xslt.Schema.Components`) and the `Xslt.XPath.Schema` seam be public for host reflection on loaded schemas? Recommendation: no for 1.0; internalize and add IVT, reopen on demand.
5. **Streaming and analysis as product API.** Is the streaming cursor (`Xslt.XPath.Xdm.Streaming`) and `PostureProbe` (streamability report) a feature of the library? Recommendation: keep `StreamingCursor` and `StreamingOptions` public only if the owner wants a documented large-document read API; internalize the rest; expose analysis through a `XsltExecutable` report property rather than `PostureProbe`.
6. **Hooks and registries.** `IEnvironmentProvider`, `IUnparsedTextResolver`, `IXmlParserHook`, collations, `DecimalFormat`, `FunctionLibrary`, `ExecutionBudget`, `IResultSink`, `ExtensionTypeMapper`: real host extension points or runner scaffolding? Recommendation: keep `IUnparsedTextResolver`, `IEnvironmentProvider` and collation registration (hosts do need them, document them), internalize the rest, give `Qt3Runner` an IVT instead of keeping its hooks public.
7. **Data model surface.** Keep all 24 `Xs*` value classes public, and internalize the static helper bags `Seq` and `Atomics`? Recommendation: keep the classes (typed values are the API), internalize `Seq` and `Atomics`, and give `XdmSequence` the construction helpers hosts need. Check public constructors of `Xs*` before the freeze.
8. **Tools and IVT.** May the conformance and benchmark tools get `InternalsVisibleTo` instead of forcing public types? Recommendation: yes for `Qt3Runner`, `XsltRunner`, `Benchmarks` and `SecurityFuzz` as a temporary measure, with the aim to shrink the list; it keeps the shipped surface small without rewriting the harnesses. (IVT to a tool assembly does not ship anything; the assembly name only appears in metadata.)

## 6. Owner decisions so far (2026-11-16)

- **Q1:** all four packages ship in lockstep (done in R2c: `Xslt.XPath`, `Xslt.Schema`, `Xslt.XQuery`, `Xslt.Transform`).
- **Q3 (corrected after the independent review, [solution-review.md](solution-review.md) 2.2 item 1 and 2.3 item 4):** one `SerializationParameters` (`Serialization31`), `Serializer31` and `NodeSerialization` internal, as recorded. The second half, "`ISequence` internal", cannot compile (`public interface IItem : ISequence` is CS0061, and about 200 public members mention `ISequence`) and `ItemBase` as "internalize" is CS0060 (every public value class and `XdmNode` derive from it). Corrected decision: `ISequence` stays public as the type of the data model ("every item is a sequence" is XDM), but is closed to outside implementations through an `internal` abstract member; `ItemBase` stays public with a `private protected` constructor; entry points accept `ISequence` and return `XdmSequence`. `XdmFunctionItem` is a public abstract class nobody outside can derive from, and the API says so. Whether the data model is open or closed to host implementations of `IItem`, `INode` and `IAtomicValue` is thereby decided: closed.
- **Q4:** the schema component model and the `Xslt.XPath.Schema` seam are internal for 1.0.
- **Q5:** confirmed: streaming (`StreamingCursor`, `StreamingOptions`) and the streamability report are a documented product feature. The report is `XsltExecutable.Streamability`; since SMALL1 its entries also carry `Execution` and `FallbackReason`, and `XsltCompilerOptions.RequireStreamedExecution` is the "must stream or fail" option (named like its siblings `StreamingExecution` and `StreamabilityAnalysis`: a plain `bool` in a partial file of the options class, copied by `Snapshot`; the error is the library code `XSTR0001`).
- **Q2:** A, all renames and moves now in one breaking release before 1.0.
- **Q6, Q7:** accept the recommendations in section 5 (note: `ExecutionBudget` is internalized per Q6; hosts get cancellation and timeouts through the public security limits, revisit if a host API is missing).
- **Q8:** tool IVT stays as a temporary measure.

### Additions after the independent review and API1 (2026-11-16)

Sources: [solution-review.md](solution-review.md) 2.2, 2.3 and 5 (recommendation 6), and the API1 consumer tests (`tests/Xslt.Consumer.Tests`, [testing.md](testing.md)).

- **Raw extension functions need a redesign.** `ExtensionFunctionSetBuilder.RawFunction` and `ExtensionNamespaceBuilder.RawFunction` became internal in R2d because their signature exposes the AST type `SequenceType` through `FunctionSignature`, which was classified Keep and is now internal. The guide `extension-functions.md` still documents them, so the sample is a skipped consumer test. Redesign (a public, AST-free way to declare the signature of a raw function, or removing the feature from the guide) is part of the API pass; the classification of `FunctionSignature` as Keep in 1.1 is superseded.
- **Consumer-test findings API1-F1 to API1-F5** (documented samples that cannot compile against the public surface; each is a skipped test whose reason starts with `FINDING API1-Fn`): F1 raw functions in `extension-functions.md`; F2 `streaming.md` block 3 (`Xslt.XPath.Ast.Path`, `XPathParser.Parse`, `StreamSelect.FromPath`); F3 `streaming.md` block 4 (`StreamSelect` built from `StreamStep`, `Axis`, `NodeTest`); F4 `xdm.md` block 6 (`Atomics.Arithmetic`, `ValueCompare`, `GeneralCompare` with `BinaryOp`); F5 `xdm.md` block 9 (`NodeAxes.Select`, `NodeAxes.IsReverse` with `Axis`). Each is resolved either by a public replacement or by removing the sample, never by making an internal type public again.
- **Package dependencies use exact ranges.** The four packages are released in lockstep, so each dependency between them is pinned to the exact version (`[x.y.z]`), not an open lower bound.
- **No tool `InternalsVisibleTo` in release builds.** Q8 keeps the friend assemblies of the tools as a temporary measure only; they must not ship in the packed assemblies (condition them on a non-release configuration, or replace them by public equivalents), and the list shrinks over time.
- **Order.** Steps 4 to 9 of the internalisation plan (4.2) and the renames and moves of section 3 (Q2 = A) wait for the context refactor (LIM4a, host-services object) and the security work (remaining red-team findings, brief steps 4a to 4e, S1, SEC10a, SEC10b, LIM5), because both change shapes that would otherwise be frozen and then renamed again. They run in one serialised pass with nothing else in flight; see [roadmap.md](roadmap.md) ("Remaining work, in order", item 5). The API snapshot (API1) gives every step of that pass a reviewable public diff.
- **Smaller items to settle in the same pass** ([solution-review.md](solution-review.md) 2.2 items 5 to 9): error code as a `QName` with namespace, options snapshot at compile time instead of aliasing mutable options, value equality of the policy records, trimming attributes, and three sample hosts built only from the packages before the surface is called frozen (releases stay `0.x` previews until then).
- **Count correction:** the `Xslt.XPath.Ast` namespace has 92 types (section 1 said 96; R2d counted 92).

## 7. Freeze pass results (steps 4 to 9, 2026-11-16)

The pass ran as one serialised series of small commits ("API step 4" to "API step 9", "API step 6b", the API1-F1 commit, the packaging commit), no behaviour change, no renames. After every step: `dotnet build Xslt.slnx -c Release -warnaserror` (0 warnings), all test projects, the API baselines refreshed with `XSLT_API_UPDATE=1` and the diff reviewed (removals plus the intended additions only), `XSLT_SAMPLES_UPDATE=1` when a guide changed.

**Public surface (types incl. nested, from the API baselines):** 290 before, 141 after (`Xslt.XPath` 176 to 91, `Xslt.Schema` 84 to 21, `Xslt.Transform` 19 to 19 (three removed, three added), `Xslt.XQuery` 11 to 10). The baseline files were blind to every auto-property before this pass (the dump dropped `CompilerGenerated` accessors); the fix is its own commit and added 370 lines of existing surface, so older baseline diffs (steps 4 to 7) understate the removed members.

**API1 findings:**

| Finding | Resolution |
| --- | --- |
| F1 raw extension functions | Removed from the guide, kept internal. A public AST-free signature descriptor would duplicate typed delegates with `XdmSequence`/`ISequence`/`object` parameters, `params` and `Returns("...")`, which already give unconverted arguments, variadics and a checked result type, so the redesign was judged larger than the feature. The guide section "Raw access: `XdmSequence` parameters" documents the replacement and has a passing consumer test. |
| F2 `streaming.md` block 3 | Public replacement `StreamingCursor.Select(string path)`; the sample uses it. |
| F3 `streaming.md` block 4 (steps, `Axis`, `NodeTest`) | Sample replaced by the path form of the same selection (`Select("/orders/order[@status='shipped']")`); the step-based construction is not public. |
| F4 `xdm.md` block 6 (`Atomics.Arithmetic/ValueCompare/GeneralCompare`) | Sample rewritten with XPath expressions (cast, arithmetic, comparison, effective boolean value), merged into the casting block; no new API. |
| F5 `xdm.md` block 9 (`NodeAxes`) | The `NodeAxes` lines were dropped; the `XdmNode` axis methods (`Following()`, `AncestorsOrSelf()`, ...) are shown instead. |

No consumer test is skipped any more (66 tests). `docs/xdm.md` also lost the `Seq` sample line and the internal sequence classes in its diagram, and says that the data model is closed.

**Decisions taken here (all inside the owner decisions of section 6):**

- `ExecutionBudget`, `Serializer31`, `NodeSerialization`, `IResultSink`, `LanguageFeatures`/`LanguageFeatureTable` (recommended Internalize in 1.1) are internal. `XsdSchemaSetBuilder` is internal because its only public member left was `Build()`.
- `StreamNode` stays public next to `StreamingCursor` and `StreamingOptions`: it is the type of `cursor.Current`, it implements `INode` and carries `Materialize()` and the validity checks that the guide documents. `StreamingOptions.TrackAncestors` and `StreamingCursor.NameTable` became internal (only the internal window layer and `NameMatcher` use them).
- `PostureProbe` is an expression-level conformance probe, not a stylesheet report, so it is internal and the host-facing report is the new `XsltExecutable.Streamability` (a minimal public type set: `StreamabilityReport`, `StreamabilityEntry`, `StreamabilityVerdict`).
- The closed data model is enforced by `ClosedDataModelTests` (reflection), because a consumer project cannot express the negative compile check.
- `XsltFnTransform` is **kept public**. Step 9 classified it as "runner hook installer", but SEC10b (security.md, CHANGELOG, `SecurityMigrationDocTests`) made `XsltFnTransform.Register(policy)` the documented migration path of XPath-only hosts that want `fn:transform`. Internalizing it removes that path without a replacement.
- The tool `InternalsVisibleTo` grants are conditional on the property `IncludeToolFriends` (default `true`; `false` for pack) instead of on `Configuration`, because `dotnet build -c Release` of the solution must build the tools. `Xslt.Schema` and `Xslt.Transform` got the same tool grants (the tools reach `SchemaValidator`, `PostureProbe`, `NodeSerialization`); the test friends are unconditional. Verified on the packed assemblies by reflection (`InternalsVisibleTo` list) and by a byte search for the tool names; the CI workflow now packs with `IncludeToolFriends=false` (no `--no-build`) and runs the same checks.
- Dependencies between the four packages are `[x.y.z]` (`Directory.Build.targets`), verified in the nuspec of each package.

**Open items (owner decisions or later passes):**

1. `XsltFnTransform` public or internal (see above); if internal, SEC10b needs another opt-in for XPath-only hosts.
2. `ExtensionInvokerMode` and the builder method `InvokerMode(...)` stay public: they are documented in the performance section of the guide, and internalizing them touches about 25 xunit theories. Section 1.1 recommended Internalize; decide, then do it together with a guide edit.
3. `ExtensionTypeMapper<T>`, `ExtensionFunctionDescriptor`, `ExtensionErrorCodes` stay (documented or contract, as 1.1 recommended).
4. `Xslt.Transform.Serialization.SerializationParameters` (record) next to the `Xslt.XPath.Serialization31` class, `DtdMode`/`FileAccessMode` in namespace `Xslt.Transform`, the four security shapes and every other item of section 3 (renames and moves, Q2 = A) are the next pass.
5. `Xslt.Schema` types that remain public but whose members expose only simple types now (`ValidatedAttribute`, `SchemaValidatorOptions`) could be reviewed together with section 3.3 (security option shapes).
6. A flaky pair seen in full runs on this machine: `StreamingMemoryTests.Streaming_retains_no_document_memory_while_tree_retains_a_lot` (known, passes alone) and, once, `HostServicesTests.Setter_ChangesOnlyItsOwnContextAndLaterCopies` and `ResourceLimitTests.F11_SettingALimit_DoesNotSlowTheRun_MoreThanTenPercent` (both pass alone and on rerun; the first reads the static `TransformHookRegistry.Default` that other tests set).

## 8. Naming and consistency pass results (step 10, owner decision Q2 = A)

The pass ran as small commits after the freeze pass, each with `dotnet build -warnaserror` (0 warnings), the test projects, the API baseline refreshed with `XSLT_API_UPDATE=1` and checked by a script (the old baseline with the intended renames applied must equal the new one as a multiset of lines; nothing else may differ), and the doc samples refreshed with `XSLT_SAMPLES_UPDATE=1`. The breaking-change table with old and new names is in the [CHANGELOG](../CHANGELOG.md) ("Breaking: naming and consistency pass"). Versions stay `0.x` previews.

| Step | Result |
| --- | --- |
| 10a-1 | `DtdMode`, `FileAccessMode` moved to `Xslt.XPath.Security`. |
| 10a-2 | `XsltSecurityOptions` is `SecurityPolicyBuilder` in `Xslt.XPath.Security` (moved to the XPath assembly, so XQuery and schema hosts can use it). |
| 10a-3 | The error family is in the root namespace `Xslt.XPath`: `XPathErrorException` (root), `XPathDynamicException` (was `XPathException`), `XPathStaticException`, `ErrorLocation`. `XsltStaticException`, `XsltDynamicException` stay in `Xslt.Transform`. `ErrorName` is a `QName` that is never null. |
| 10b | One public `SerializationParameters` (`Xslt.XPath.Serialization31`); the XSLT record became internal `OutputParameters`. |
| 10c | `CancellationToken` variants of every compile entry point, `XsltCompiler` overloads for `string`, `TextReader`, `Uri`, options snapshot at compile time. |
| 10d | Value equality of `UriPolicy` (hence of `SecurityPolicy`); registration entry points of the extension builder carry `RequiresDynamicCode` and `RequiresUnreferencedCode`. 10c and 10d are one commit (they share a test file). |
| 10e | The 56 sprint-tagged files of 3.8 were renamed by `git mv` only (similarity 100 percent, one commit per folder), then one commit fixed the file-name references in `///` comments and the design documents. |

**Decisions taken here (the document left a choice; the simplest option consistent with it was taken):**

- **Empty builder stays Legacy.** `new SecurityPolicyBuilder()` equals `SecurityPolicy.Legacy` (the semantics of `XsltSecurityOptions`); section 3 does not say otherwise. This is said in the XML doc of the type, in [security.md](security.md) and in the changelog row. The builder is not made to start from `Restricted`.
- **Decision record, SECREV2-7 (owner, 2026-11-20): keep and document.** Question: should an empty `SecurityPolicyBuilder` start from `Restricted` (or the public constructor be obsoleted), since `Security = new SecurityPolicyBuilder { AllowNetwork = true }` silently yields Legacy plus one tweak? Options: (a) keep, document prominently; (b) the parameterless builder starts from `Restricted`; (c) obsolete the constructor and require `From(...)` or a preset. Evidence: the independent review reproduced `xsl:evaluate` running and no limits with a one-property builder; the builder is the successor of `XsltSecurityOptions`, whose empty value was always Legacy, and the XML-only hosts (XQuery, schema) rely on an empty builder meaning no limits. Decision: (a); documented in security.md, the XML doc of the builder, the README security section, the changelog and a pinning test. Strongest counter-argument: the obvious way to configure one setting is the unsafe one, and a security default that is only safe when the reader has read the documentation fails exactly for the careless host; (b) would be a silent behaviour change for every host that used the empty builder as Legacy. What would change it: a reported incident, or the 1.0 freeze (a breaking change is cheapest before it).
- **Exception hierarchy: rename, do not seal.** `XPathException` became `XPathDynamicException` instead of being sealed, because `SecurityPolicyException` (public) and `StreamWindowLimitException` derive from it, and re-parenting them silently changes every `catch (XPathException)` and `is XPathException` site (about 70 in `src`, among them the `xsl:try` and XQuery `try/catch` logic that deliberately lets XSEC codes through). The compiler checks a rename; it does not check a re-parenting. The root stays `XPathErrorException` (section 3.6 allows this: "keep `XPathErrorException` and rename the namespace location to the root namespace"). `SchemaCompilationException` (a list of diagnostics, no single code) and `ExtensionRegistrationException` (an `ArgumentException`: a bad registration by the host) stay outside the family by design, documented in the XML doc of the root and in [architecture.md](architecture.md).
- **`ErrorCode` stays a string, `ErrorName` is the QName.** `ErrorCode` has about 400 uses (comparisons with string literals, `StartsWith("XPST")`); retyping it is not small. The namespaced code is `ErrorName`, which used to be a nullable "explicit name" and is now always set (the `err` namespace unless the error carries another). The distinction that XQuery `catch` and the XSEC pass-through need ("was a name given explicitly") is kept as `internal ExplicitErrorName`.
- **One serialization type, bridged at four members.** The XSLT serializer works on a record that keeps "absent" apart from "specified" and has other defaults than `fn:serialize`; rewriting it onto the mutable `Serialization31` class would put the xslt20/30 baselines at risk. So the record is internal (`OutputParameters`) and `XdmResult.Serialization`, `XdmResult.Serialize(parameters)` and `XsltTransformation.ResultDocumentWriter` use the public class, converted lazily at the boundary (nothing is allocated on the default path: `Serialize()` without arguments uses the record directly). The conversion is lossy in one direction: a host object is fully specified, so a class with `Method = "xml"` is an explicit `xml` and the automatic choice of the method from the shape of the result tree does not apply; `version`, `html-version` and `item-separator` count as specified only when set. The class default `OmitXmlDeclaration` is true (`fn:serialize`), the record default false: `r.Serialize(new SerializationParameters())` omits the declaration, `r.Serialize()` follows `xsl:output`. The `XdmResult` constructor is internal.
- **Options snapshot only where there was aliasing.** `XsltCompiler` aliased the mutable options object (the executable read it at run time); it now compiles with `XsltCompilerOptions.Snapshot()` and the executable keeps that copy. `XQueryCompiler` and `XPathExpression.Compile` already worked on values (immutable policy, static context and extension function set; the module host is created per `Compile`), so nothing changed there. A reflection test fails when a public property is added to the options and not copied.
- **Cancellation is polled, not injected into parsing.** `Compile(..., CancellationToken)` ends with `XSEC0004` (`SecurityPolicyException.Cancelled`). XSLT: before the compilation, between modules, before every declaration, and the token is attached to the budget of static expressions (`use-when`, static variables), so a running static expression is interrupted too; XPath and XQuery: before and after parsing. Parsing of one expression or module is bounded by the expression depth limit and is not interrupted in the middle. Side effect, intended: static expressions of a stylesheet now run under the step and time limits of the policy of the compilation (`Restricted`: 100 million steps, 5 minutes; `Legacy` and `Permissive` have none), they had no budget.
- **`UriPolicy` value equality compares lists in order.** Hosts and directories are compared as written; `Custom` by delegate equality. No engine code compares policies with `==` (they use `ReferenceEquals`), so the cost is nil.
- **Trimming: annotate the entry points, do not declare the assemblies trimmable.** The typed `Function<...>(Func<...>)` overloads carry `[RequiresDynamicCode]`; the `Delegate`, `MethodInfo`, `Type`, `Type<T>` and `AddAssembly` overloads carry that and `[RequiresUnreferencedCode]` (27 methods). `IsTrimmable` and `IsAotCompatible` are not set (that needs a trim-analyzer pass over the whole library). Documented in [extension-functions.md](extension-functions.md).
- **File names.** The new names describe the content (`XsltCompilerOptions.StreamingExecution.cs`, `Validator.MergeAndEvaluate.cs`, `InstructionRegistry.Core30.cs` for S1 and so on; files that were the only variant lost the tag: `FnTransform.cs`, `BuiltInRules.cs`, `CompositeMap.cs`). Class names, namespaces and the `RegisterS1` style method names inside the files are untouched (a content change, deferred). The test project files and folders of 3.8 keep their tags.

**Deferred (not done in this pass, recorded as open):**

1. **3.1 Compiler shape.** `XPathCompiler` and options-in-constructor for XQuery (`XQueryCompiler` is still a mutable object with settable `StaticContext`, `Security`, `ModuleResolver`), `Compile(Stream, baseUri)` for XQuery, `Compile(Uri)` for XQuery, and the choice between constructor-bound and explicit hook registration (`FnTransformHook.RegisterDefault()` in the `XsltCompiler` constructor versus `XQueryEngine.Install()`). `XPathExpression.Compile` stays the one static form.
2. **3.3 Schema duplicates.** `SchemaFileAccess` and `SchemaDtdMode` are not replaced by `FileAccessMode` and `DtdMode`: `SchemaDtdMode` has no `ExternalSubset`, so the merge changes what a schema loader can be told to do. `XsltCompilerOptions.AllowDynamicEvaluation` stays next to `Features.DynamicEvaluation`. `XsltCompilerOptions.Security` and `XsltTransformation.Security` are both still settable.
3. **3.2 Result shape, 3.4 parameter bags, 3.5 option names.** `ISequence` versus `XdmSequence` in parameters, one `Parameters` shape and one resolver style, option renames (done by API 3.5, section 11), `MultipleMatchPolicy.UseLast` documentation: unchanged.
4. **3.6 leftovers.** Public sealed leaves for Schema (`SchemaCompilationException` has no `ErrorCode`); `StreamWindowLimitException` is internal and still derives from `XPathDynamicException`.
5. **Compile-time cancellation inside parsing** and for XQuery module imports (polled before and after each module only), `XQueryExecutable.IsUpdating` placeholder, `Evaluate` overload alignment (3.9).
6. **Trimming and AOT declarations** (`IsTrimmable`, `IsAotCompatible`), `AddTypeMapper` is not annotated.
7. **File-name content:** the `RegisterS1`-style method names, `///` text that quotes sprint tags, test files and folders with tags.
8. The open items of section 7 (`XsltFnTransform`, `ExtensionInvokerMode`) are unchanged; the three sample hosts were written afterwards, see section 9.

**Status of the deferred list (2026-11-17, deferred-items pass).** Done items are in the [CHANGELOG](../CHANGELOG.md) ("Deferred items of the API review"); the numbering is that of the list above.

| # | Item | Status |
| --- | --- | --- |
| 1 | 3.1 compiler shape | **Partly done.** `XQueryCompiler.Compile(Stream, Uri?, CancellationToken)` and `Compile(Uri, CancellationToken)` added (same overload set as `XsltCompiler`; the compiler's own properties are not changed, the base URI applies to one compilation). **Deferred:** a separate `XPathCompiler` (`XPathExpression.Compile` stays the one documented static form), options-in-constructor for `XQueryCompiler` (making its settable properties init-only breaks every host and every test that sets `StaticBaseUri` or `ModuleResolver` after construction, and buys nothing the immutable executable does not already give), and the hook pattern (`FnTransformHook.RegisterDefault()` in the `XsltCompiler` constructor versus `XQueryEngine.Install()`): moving one to the other changes when `fn:transform` and the XML parser hook exist for XPath-only hosts, which is a behaviour decision, not a shape fix. |
| 2 | `SchemaFileAccess`, `SchemaDtdMode` | **Done.** Deleted; `SchemaSecurityOptions.FileAccess` is `FileAccessMode` and `Dtd` is `DtdMode`. `DtdMode.ExternalSubset` has no meaning for the loader (it never resolves external subsets or entities, `XmlResolver` is null and a resolver is the host's); it is accepted and behaves as `InternalSubset`, documented on the property and pinned by a test. This is the type merge only; the choice of one policy type (3.3) is untouched. |
| 3 | 3.2 result shape | **Partly done.** `XdmResult.Items` is now the real result: the items of `ResultSequence` when the run delivered items (initial function, `build-tree="no"`, json and adaptive methods), else the document node. `XdmSequence` already is an `ISequence`, so it can be put into every parameter dictionary unchanged. **Deferred:** retyping the parameter dictionaries and `ResultSequence` to `XdmSequence`, and hiding `ISequence` (decided against in Q3: `ISequence` stays public). |
| 4 | 3.4 parameter bags | **Partly done.** `XsltTransformation.SetParameter(string, ISequence)` (fluent, no-namespace name). **Deferred:** one `Parameters` shape and one resolver style (`Func<>` versus interfaces versus delegates; the signatures differ on purpose, `Uri` or `string` in, `Stream`, `TextReader` or node out); unifying them is a breaking change of about a dozen public members for no new capability. |
| 5 | 3.5 option naming | **Done (API 3.5, 2026-11-19).** Documented: `OnMultipleMatch` and `MultipleMatchPolicy.UseLast` (combined with the per-mode `on-multiple-match` by "either says fail"), `RawResult` (runtime-only). **Renamed** (pure breaking renames, no behaviour change; old to new in section 11): `StreamingExecution` to `EnableStreaming`, `StreamabilityAnalysis` to `EnableStreamabilityAnalysis`, `SchemaAware` to `EnableSchemaAwareness`, `PackageVersionPolicy` to `PackageVersionSelection`, `StreamingStats` to `StreamingStatistics`, `Services` to `ServiceProvider`. `EnableAssertions` and `RawResult` keep their names. |
| 6 | `SchemaCompilationException` error code | **Done** as `ErrorCode` (a `string`: the code of the first error diagnostic, or `schema-compilation-failed`). It does not derive from `XPathErrorException` (a list of diagnostics, no single `QName`), as decided in step 10; `Diagnostics` stays the full picture. |
| 7 | `IsTrimmable`, `IsAotCompatible` | **Done (TRIM1, 2026-11-18): set on all four projects; reflection-based extension-function registration is annotated and not trim-safe, see packaging.md. Original analysis:** Analysis build (`-p:IsTrimmable=true -p:IsAotCompatible=true`, trim and AOT analyzers on all four projects): `Xslt.Schema`, `Xslt.XQuery` and `Xslt.Transform` add no warning of their own; `Xslt.XPath` has 28 distinct warnings (IL2026, IL2055, IL2060, IL2070, IL2076, IL3050), all in the extension-function machinery (`Extensions/Mapping/TypeMapper.cs`, `Extensions/Invoker/DelegatePlan.cs`, `ExtensionDiscovery.cs`, the typed `Function<...>` builders): reflection and `MakeGenericType` by design, already marked `[RequiresUnreferencedCode]`/`[RequiresDynamicCode]` at the public entry points, but not annotated with `DynamicallyAccessedMembers` inside. A clean analyzer run is necessary, not sufficient (no trimmed publish and run of a sample was possible offline), so declaring the assemblies trimmable would claim more than was proven. Next step: annotate the mapper and invoker, then publish the three samples trimmed and AOT-compiled. |
| 8 | Sprint tags in test names and comments | **Done for names and headers.** Folders, files, namespaces and classes of the tests no longer carry sprint tags (`S1` to `S9b`, `X1` to `X7`, `SC11a` to `SC11c`, `XQ4` to `XQ9c`, `EX6`; for example `S5b/MergeTests` is `EvaluateAndMerge/MergeTests`), the `Work package ...:` and `Package ...:` prefixes of the `<summary>` heads are gone, and the xunit collection `S8 serial recursion` is `Serial recursion`. Left on purpose: security finding labels (`SEC`, `LIM`, `RT`, `SECREV`, `S1_` to `S3_` in the red-team tests, `FINDING API1-Fn`) which are ids in the security documents, and tags quoted inside method bodies and `src` comments (about 150 places, no structure depends on them; the `RegisterS1`-style method names in `src` stay item 7 of the list above). |
| - | 3.3 policy option type unification, namespace consolidation | 3.3 policy option unification: the schema half is **done** (`SchemaSecurityOptions.From(SecurityPolicy)`, 2026-11-18: one `SecurityPolicy` yields the schema loader options, mapping documented on the method and in security.md, RS-02); the rest (`XsltSecurityOptions` rename, `AllowDynamicEvaluation`, the two settable `Security` properties) **owner decision, still open.** Namespace consolidation: **done (NS1, 2026-11-18)**, section 10. |

## 9. Findings from the sample hosts built only from the packages (2026-11-17)

`samples/` holds four console applications that reference the four packed `.nupkg` files through a local feed and nothing else ([samples/README.md](../samples/README.md); `samples/run-samples.ps1`, also a CI step after the pack): (a) `XsltHost`, an XSLT transformation of a file under the default policy with a host-specific allow; (b) `XPathHost`, XPath and XQuery with an extension function, a step budget and a `CancellationToken`; (c) `SchemaHost`, schema compilation, validation from a stream, a streamed 100,000-element document and a schema-aware XSLT run (a fourth, `SchemaAwareHost`, was added later: the same schema-aware run driven by `xsl:import-schema` under the default policy with the schema directory named in `Security.AllowedDirectories`). This is the check that [solution-review.md](solution-review.md) asked for before the API is called frozen. The first three built and ran correctly on the first or second attempt, with no friend access. The one run error was a documented rule met by surprise (finding 7). The gaps below are what writing them showed; none is fixed here (none is large, several are already on the deferred list of section 8, which is named in the last column).

| # | Finding | Where it showed | Size | Already on the list |
| --- | --- | --- | --- | --- |
| 1 | **Base URIs have no single type.** *(Status 2026-11-17: done, `Uri` overloads of `XdmTreeBuilder.Load`, `StaticContext.WithBaseUri`, `XsdValidator.Validate(Stream, ...)`; see CHANGELOG.)* `XsltCompiler.Compile(Uri, ...)`, `XsdSchemaCompiler.Load(Uri)` and `Load(Stream, Uri)` take a `Uri`; `XdmTreeBuilder.Load(Stream, string)`, `XsdValidator.Validate(Stream, string baseUri)` and `StaticContext.WithBaseUri(string)` take a `string`. The samples call `new Uri(path)` for one and `new Uri(path).AbsoluteUri` for the next. | all three | small (add `Uri` overloads or pick one type) | 3.4 (parameter bags) |
| 2 | **`XsltCompiler.Compile` argument order.** *(Status: done, `Compile(Stream, Uri, token)` added, the old form stays.)* `Compile(Uri baseUri, Stream)` has the base URI first, `Compile(string, Uri baseUri = null)` and `Compile(TextReader, Uri baseUri = null)` have it last; `Compile(Uri location)` reads a file. The first form is the one the package README uses. | `XsltHost`, README | small (add `Compile(Stream, Uri)`, keep the old one) | 3.1 (compile shape) |
| 3 | **No "transform this file/stream" call.** *(Status: done, `XsltExecutable.Transform(Uri | Stream | IItem, token)`; `XdmResult.Serialize()` is still the way to get text.)* A host builds the input itself (`XdmTreeBuilder.Load(stream, uri).Root`, which must be the `.Root` item, not the `XdmDocument`) and assigns `InitialContextItem`; there is no `Transform(Stream)` or `Transform(XdmDocument)`. `XdmResult.Serialize()` is then needed to get text. Three types and four steps for the commonest call. | `XsltHost`, `SchemaHost` | medium (convenience overloads, no engine change) | 3.2 (result shape) |
| 4 | **Three option types for one policy.** *(Status: schema half done, 2026-11-18. The enums merged (item 2 above, `ExternalSubset` behaves as `InternalSubset` in the loader), so the conversion no longer fixes the mapping by accident: `SchemaSecurityOptions.From(SecurityPolicy)` maps `Dtd`, `Read.Files`, `Read.BaseDirectories`, network and `Read.Hosts`, `RedactPaths`, `MaxEntityCharacters`, `RegexMatchTimeout`; `Write`, `Features`, the other limits and the finer read rules (`Ports`, `MaxRedirects`, `MaxBytes`, `Timeout`, `DenyPrivateAddresses`, `FollowCrossHostRedirects`, `Custom`) have no schema equivalent and are documented as unmapped. Defaults of `SchemaSecurityOptions` unchanged. Still open for the owner: one builder type for XSLT, XQuery and Schema alike (3.3).)* XSLT takes the mutable `SecurityPolicyBuilder` (`options.Security.AllowedDirectories.Add(...)`), XPath and XQuery take the immutable `SecurityPolicy` (`Permissive with { Limits = ... }`), schema loading takes `SchemaSecurityOptions` with its own `SchemaFileAccess` and `SchemaDtdMode`. A host that wants one policy for a transformation and the schema it loads copies the settings by hand. | `XsltHost`, `XPathHost`, `SchemaHost` | medium (a conversion `SchemaSecurityOptions.From(SecurityPolicy)`, or the merge of 3.3) | 3.3 (schema duplicates) |
| 5 | **Budget and token need a context object.** *(Status: done for the overloads, `Evaluate(IItem?, SecurityPolicy, token)` on `XPathExpression` and `XQueryExecutable`; the `Limits` replacement pitfall is not changed.)* The shortest way to evaluate an XPath under a budget is `new DynamicContext(item) { Security = policy }` plus the `Evaluate(DynamicContext, CancellationToken)` overload; `XPathExpression.Evaluate(IItem)` and `XQueryExecutable.Evaluate(IItem, externals)` have no token or policy parameter. A replacement of `Limits` (`new SecurityLimits { MaxSteps = ... }`) also drops the other limits of the preset it started from, which is easy to read past. | `XPathHost` | small (overloads) | 3.9 (`Evaluate` alignment), SEC10b "budget and token overloads" |
| 6 | **Value access on a `XdmSequence` is ceremony.** *(Status: done, `FirstOrDefault`, `Single`, `SingleString`, `ToStringValue`.)* `expr.Evaluate(ctx).Single().StringValue` is how a host reads one string; there is no `ToString`-like helper and no typed accessor (`FirstOrDefault`, `ToStringValue()`). | `XPathHost` | small | 3.2 |
| 7 | **Streaming: `StreamNode.StringValue` of a selected element throws (`XTSE3430`).** `Select("/orders/order/total")` yields handles, and the text of the element sits on the cursor (`cursor.ConsumeStringValue()`), which the documentation says but nothing at the call site suggests; the first draft of `SchemaHost` read `node.StringValue` and failed at run time. The error text names the fix. | `SchemaHost` | small (a `SelectValues(path)` or the error type being a dedicated `StreamingException`) | *Status: deferred. Not a one-line fix: a `SelectValues` has to choose how the cursor is advanced and what happens to nested content (the cursor owns the string value because the node is a handle into a forward-only stream), and a new exception type changes the error contract (`XTSE3430` is a W3C code that the streamability analysis also throws). Needs a design note; the error text names the fix in the meantime.* |
| 8 | **`ValidationResult.IsValid` is true when nothing was assessed.** *(Status: done as an addition, `IsAssessedValid` (`Validity == Valid`); `IsValid` keeps its meaning so no caller changes, both are documented. Making `IsValid` strict would turn every lax run over unknown content into "invalid".)* It is `Errors.Count == 0`; a skipped or lax document with no declaration is "valid" and `Validity` says `NotKnown`. The sample checks both properties. | `SchemaHost` | small (document it on the property, done in the XML docs; a `bool` that means "Validity == Valid" would be clearer) | |
| 9 | **A schema-aware host run has no documented sample.** *(Status: deferred, documentation only; the `SchemaHost` and `SchemaAwareHost` samples are the example (`SchemaAwareHost` shows `xsl:import-schema`, strict `copy-of` validation, `xsl:validate` and typed values). Not done here because a new guide section must be added to the doc-sample fingerprints and reviewed with the schema guide.)* `XsltCompilerOptions { SchemaAware = true, SchemaSet = schemas }` with a stylesheet that validates (`xsl:copy-of validation="strict"`) worked on the first try, but no document shows it (the guides cover `xsl:import-schema` only). | `SchemaHost` | small (documentation; the sample is now the example) | |
| 10 | **Namespaces to import.** *(Status 2026-11-18: done by NS1, see section 10: `Xslt.XPath` now holds the evaluation, security, extension and static-namespace types, `Xslt.XPath.Xdm` the tree types, `Xslt.Schema` the loading and validation types; an XPath or XQuery host imports `Xslt.XPath` and `Xslt.XPath.Xdm`.)* *(Original text, status deferred:)* An XPath-only host needs five (`Xslt.XPath`, `.Evaluation`, `.Extensions`, `.Security`, `.Xdm.Nodes`), an XSLT host catches `XPathErrorException` from `Xslt.XPath` and so needs it too. Not wrong, but a host has no single "entry" namespace. | `XPathHost`, `XsltHost` | small (documentation) | 2.1 (entry points) |
| 11 | **Package README drift (fixed here).** The three package READMEs still said the `Restricted` preset "is not yet the default", after SEC10a (XSLT) and SEC10b (XPath, XQuery) defined the defaults. They now state the actual defaults. | reading the READMEs for the samples | done | |

Positive findings worth keeping: the compile-once model (`XsltCompiler` to `XsltExecutable` to a per-run `XsltTransformation`) was easy to follow; `ErrorCode` on `XPathErrorException` is enough to branch on every security outcome (`XSEC0001`, `XSEC0003`, `XSEC0004`); the extension function builder is a few lines; and a host that supplies a compiled `XsdSchemaSet` reaches the same schema through validation, streaming and XSLT without a conversion step.

## 10. Namespace consolidation (NS1, 2026-11-18, owner decision Q2 = A, design delegated)

Record format as in [process.md](process.md) section 6. This is the last breaking pass before 1.0; it answers section 8 finding 10 and 3.7.

**Question.** A host should have one obvious entry namespace per package. Today an XPath-only host imports five namespaces (`Xslt.XPath`, `.Evaluation`, `.Extensions`, `.Security`, `.Xdm.Nodes`), an XSLT host also needs `Xslt.XPath` for the base error type, and a schema host imports three (`Xslt.Schema`, `.Loading`, `.Validation`).

**Evidence (public types per namespace, from `tests/Xslt.ApiSurface.Tests/api-baseline`, nested types not counted; 139 public types in all four assemblies, no duplicate simple name except the nested `Builder`s).**

| Assembly | Namespace | Public types |
| --- | --- | --- |
| Xslt.XPath | `Xslt.XPath` | 4 (`ErrorLocation`, `XPathErrorException`, `XPathStaticException`, `XPathDynamicException`) |
| | `.Evaluation` | 10 (`StaticContext`, `DynamicContext`, `XPathExpression`, `XPathLanguageVersion`, collations, two resolver interfaces) |
| | `.Security` | 10 (`SecurityPolicy`, `SecurityPolicyBuilder`, `SecurityLimits`, `SecurityFeatures`, `UriPolicy`, `DtdMode`, `FileAccessMode`, `SecurityErrorCodes`, `SecurityPolicyException`, `SecurityRedaction`) |
| | `.Extensions` | 17 (host extension functions) |
| | `.Parsing` | 1 (`StaticNamespaces`, the type of `DynamicContext.Namespaces`) |
| | `.Serialization31` | 1 (`SerializationParameters`) |
| | `.Xdm` | 36 |
| | `.Xdm.Nodes` | 5 (`XdmTreeBuilder`, `XdmTreeBuilderOptions`, `XdmDocument`, `XdmNode`, `NamespaceNode`) |
| | `.Xdm.Streaming` | 3 |
| Xslt.Transform | `Xslt.Transform` | 18 (already one namespace; `XsltStaticException` and `XsltDynamicException` derive from `XPathErrorException`) |
| Xslt.XQuery | `Xslt.XQuery` | 10 (already one namespace) |
| Xslt.Schema | `Xslt.Schema` / `.Loading` / `.Validation` | 4 / 8 / 7 |

**Options.** (a) Move only the six security types and the evaluation types into `Xslt.XPath` and keep `Extensions`, `Xdm.Nodes` separate: an XPath host still needs three to four namespaces. (b) The decision below. (c) One namespace for all of `Xslt.XPath`: 85 types in one, with the data model mixed into the host API; rejected.

**Decision.**

| Old namespace | New namespace | Types |
| --- | --- | --- |
| `Xslt.XPath.Evaluation` | `Xslt.XPath` | all 10 public types |
| `Xslt.XPath.Security` | `Xslt.XPath` | all 10 |
| `Xslt.XPath.Parsing` | `Xslt.XPath` | `StaticNamespaces` |
| `Xslt.XPath.Extensions` | `Xslt.XPath` | all 17 |
| `Xslt.XPath.Xdm.Nodes` | `Xslt.XPath.Xdm` | all 5 |
| `Xslt.Schema.Loading` | `Xslt.Schema` | all 8 |
| `Xslt.Schema.Validation` | `Xslt.Schema` | all 7 |
| unchanged | | `Xslt.XPath.Xdm`, `Xslt.XPath.Xdm.Streaming`, `Xslt.XPath.Serialization31`, `Xslt.Transform`, `Xslt.XQuery` |

Result: `Xslt.XPath` has 42 public types (under the 60 limit set for this pass), `Xslt.XPath.Xdm` 41, `Xslt.Schema` 19. An XPath or XQuery host needs `Xslt.XPath` and `Xslt.XPath.Xdm` (plus `Xslt.XQuery` for XQuery); an XSLT host needs `Xslt.Transform` and `Xslt.XPath.Xdm`, and `Xslt.XPath` only to name the shared error type `XPathErrorException` or the policy types (property access such as `options.Security.AllowedDirectories.Add(...)` needs no import); a schema host needs `Xslt.Schema`. Types cannot move between assemblies, so the base error type stays in the XPath assembly.

Reasons for the deviations from "keep as is": (1) `Xdm.Nodes` merges into `Xdm` because every sample and almost every test needs `XdmTreeBuilder` (the way a host loads a document) next to `INode`/`IItem`; keeping it makes the target of two namespaces unreachable for even the smallest host. `Xdm.Streaming` stays (opt-in, three types). (2) `Extensions` merges because it is below the 60-type limit, has no simple-name clash with any public type of the four assemblies, and the XPath sample uses it. (3) `Serialization31` stays: its `SerializationParameters` clashes with `Xslt.Transform.Serialization.SerializationParameters` (different shape), and a host importing `Xslt.XPath` and the XSLT serialization namespace would get an ambiguity. (4) `Xslt.Schema` is consolidated although the brief named only XPath and XSLT hosts: the same "one entry namespace per package" rule, 19 types, no clash. (5) Files stay in their folders: the namespace of a public type is now the package namespace and no longer follows the folder (as in many libraries); moving about 45 files into the project root would only add history noise. Internal types keep their old namespaces, so `InternalsVisibleTo` tests are unaffected.

**Strongest counter-argument.** `Xslt.XPath` now lists 42 types in IntelliSense, 17 of which (extension functions) a basic host never uses, and namespace no longer equals folder, so a reader finds a type by name search rather than by path. The old split documented the layers. **What would change it:** the owner prefers a layered import (keep `Extensions` separate, 25 types in `Xslt.XPath`): a mechanical revert of one table row; or a measured IntelliSense or discoverability complaint from the hosts.

**Checks.** The api-baseline diff must be namespace text only (types and members equal after stripping the namespace prefix); the sample hosts are rebuilt from the packed packages; the doc-sample fingerprints change only in `using` lines and qualified names.

## 11. Option renames (API 3.5, 2026-11-19)

Pure breaking renames, no behaviour change (the benchmark scenarios are byte-identical), done in one release so hosts migrate once; no obsolete shims (pre-1.0). The naming rule: boolean switches of XsltCompilerOptions that turn a feature on are Enable<Feature> (EnableAssertions already was), a noun for a selection, ...Statistics instead of an abbreviation, and a member that holds an IServiceProvider is called ServiceProvider. Not renamed: RawResult (runtime-only, documented in 3.5), EnableAssertions (already in the style), MultipleMatchPolicy/OnMultipleMatch (documented earlier). The overlap with LanguageFeatures of the booleans is documented, not removed (a behaviour change). Internal members (StylesheetModel.SchemaAware, StylesheetModel.StreamingExecution, the XsltRunner request flags and the --streaming-execution switch) are unchanged.

| Type | Old | New |
| --- | --- | --- |
| `XsltCompilerOptions` | `StreamingExecution` | `EnableStreaming` |
| `XsltCompilerOptions` | `StreamabilityAnalysis` | `EnableStreamabilityAnalysis` |
| `XsltCompilerOptions` | `SchemaAware` | `EnableSchemaAwareness` |
| `XsltCompilerOptions` | `PackageVersionPolicy` (property) | `PackageVersionSelection` |
| `PackageVersionPolicy` (enum) | `PackageVersionPolicy` | `PackageVersionSelection` (members `Highest`, `Lowest` unchanged) |
| `XsltTransformation` | `StreamingStats` | `StreamingStatistics` |
| `XsltStreamingStats` (class) | `XsltStreamingStats` | `XsltStreamingStatistics` |
| `XsltTransformation` | `Services` | `ServiceProvider` |
