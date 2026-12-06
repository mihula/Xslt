# Public API design

What is public in the four packages, why, the conventions the API follows, and the rules that keep it stable. Packaging is in [packaging.md](packaging.md), the namespace layout in [namespace-plan.md](namespace-plan.md), open API work in [roadmap.md](roadmap.md).

## 1. Principles

- **Small and designed.** A type is public because a host calls it, configures it or catches it. Parsers, the evaluator, the AST, function modules, formatting engines, hooks, registries, the schema component model and the streaming internals are `internal`. A new public type needs a reason that fits one of the entry-point tables below.
- **Compile once, run many times.** `XPathExpression`, `XQueryExecutable`, `XsltExecutable` and `XsdSchemaSet` are immutable and thread-safe. Per-run state lives in a context object (`DynamicContext`, `XQueryContext`) or in `XsltTransformation` created by `executable.CreateTransformation()`.
- **Errors carry W3C codes.** Every error derives from `XPathErrorException` and has `ErrorCode` (string, the local name) and `ErrorName` (a `QName`, never null).
- **Safe by default.** The default security policy is described in [security.md](security.md); a host widens it explicitly.
- **Opt-in features cost nothing on the default path.** Schema awareness, streaming execution, the streamability analysis, assertions and extension functions are options; without them the default path allocates and runs as if the feature did not exist (checked by the benchmark gate, see [process.md](process.md)).

## 2. Packages and namespaces

The public API is in two namespaces. The namespace names what a host does with a type, not which package or which internal layer it lives in; a namespace spans the packages.

| Namespace | Contents | Public types |
| --- | --- | ---: |
| `Xslt` | everything a host calls or configures: compilers and executables (`XsltCompiler`, `XQueryCompiler`, `XsdSchemaCompiler`, `XPathExpression`), options, transformation and result, static and dynamic contexts, security policy and builder, limits, features, extension function builders, the error family, `SerializationParameters`, schema loading and validation | 90 |
| `Xslt.Xdm` | the data model a host reads and builds: `INode`, `IItem`, `ISequence`, `XdmSequence`, `XdmMap`, `XdmArray`, `XdmTreeBuilder`, `XdmDocument`, `XdmNode`, `QName`, the atomic `Xs*` types, and the streaming cursor types (`StreamingCursor`, `StreamingOptions`, `StreamNode`) | 44 |

| Package (assembly) | Provides |
| --- | --- |
| `Xslt.XPath` | XPath 2.0 / 3.1, F&O, the whole of `Xslt.Xdm`, the security policy, host extension functions, the error family, `SerializationParameters` |
| `Xslt.Schema` | XSD 1.0 loader, `XsdSchemaSet`, validator |
| `Xslt.XQuery` | XQuery 3.1 compiler, executable, module resolvers |
| `Xslt.Transform` | XSLT compiler, executable, transformation, result |

`using Xslt;` is enough for a host that compiles, runs and serializes (`XsltCompiler`, `XsltExecutable.Transform(Uri | Stream)`, `XdmResult.Serialize()`, policy, errors, schema loading, XQuery, XPath evaluation). A host that reads or builds nodes and typed values adds `using Xslt.Xdm;` (`XdmTreeBuilder.Load`, `INode`, the items of an `XdmSequence`, the streaming cursor). A host needs one or two `using` lines in every case.

The namespace of a public type does not follow its folder or its assembly name. The assembly and package names, the folders and all internal namespaces (`Xslt.XPath.Functions`, `Xslt.Transform.Static`, `Xslt.Schema.ContentModels`, ...) are not public API. A compile error "type not found" for a type of `Xslt` can mean that the package providing it is not referenced: the table above and [packaging.md](packaging.md) say which package provides what. See [namespace-plan.md](namespace-plan.md) for the layout rule.

## 3. Entry points by task

API reference: every public type below has a generated page with its signature and members, listed by area in [api/README.md](api/README.md), for example [XsltCompiler](api/Xslt.XsltCompiler.md), [XsltExecutable](api/Xslt.XsltExecutable.md), [XPathExpression](api/Xslt.XPathExpression.md), [XQueryCompiler](api/Xslt.XQueryCompiler.md), [XsdSchemaCompiler](api/Xslt.XsdSchemaCompiler.md), [SecurityPolicy](api/Xslt.SecurityPolicy.md) and [XPathErrorException](api/Xslt.XPathErrorException.md). The pages are generated from the XML documentation comments by `tools/ApiDocs`: change the comment in the source, then run `dotnet run --project tools/ApiDocs` and commit the result; `dotnet run --project tools/ApiDocs -- --check` (a CI step and a gate in [process.md](process.md)) fails when the committed pages are out of date. A new public type needs an area in `tools/ApiDocs/Areas.cs`, otherwise the generator stops.

| Task | Types |
| --- | --- |
| Evaluate XPath | `XPathExpression` (static `Compile`), `StaticContext`, `DynamicContext`, `XPathLanguageVersion`, `XdmTreeBuilder`, `XdmDocument`, `XdmSequence` |
| Run XSLT | `XsltCompiler`, `XsltCompilerOptions`, `XsltExecutable`, `XsltTransformation`, `XdmResult`, `XsltProcessorVersion`, `XsltPackageSource`, `PackageVersionSelection`, `MultipleMatchPolicy` |
| Run XQuery | `XQueryCompiler`, `XQueryExecutable`, `XQueryContext`, `XQueryLibrary`, `XQueryEngine`, `IModuleResolver`, `FileModuleResolver`, `InMemoryModuleResolver`, `XQueryModuleSource` |
| Schemas | `XsdSchemaCompiler`, `SchemaCompilationResult`, `XsdSchemaSet`, `XsdValidator`, `SchemaValidatorOptions`, `ValidationResult`, `ValidationError`, `Validity`, `SchemaResolver`, `SchemaCatalog`, `SchemaSecurityOptions` |
| Extend with C# functions | `ExtensionFunctionSetBuilder`, `ExtensionFunctionSet`, `ExtensionNamespaceBuilder`, `ExtensionContext`, `ExtensionFunctionOptions`, the `XPath*Attribute` types, `ExtensionLifetime`, `ExtensionStreamability`, `ExtensionFunctionDescriptor`, `ExtensionTypeMapper<T>`, `ExtensionErrorCodes`, `ExtensionInvokerMode` ([extension-functions.md](extension-functions.md)) |
| Security | `SecurityPolicy` (immutable), `SecurityPolicyBuilder` (mutable, `XsltCompilerOptions.Security`), `UriPolicy`, `SecurityLimits`, `SecurityFeatures`, `SecurityRedaction`, `DtdMode`, `FileAccessMode`, `SecurityErrorCodes` ([security.md](security.md)) |
| Streaming | `StreamingCursor`, `StreamingOptions`, `StreamNode`; `XsltExecutable.Streamability` (`StreamabilityReport`, `StreamabilityEntry`, `StreamabilityVerdict`, `StreamingExecutionStatus`) |
| Errors | `XPathErrorException` (root), `XPathStaticException`, `XPathDynamicException`, `XsltStaticException`, `XsltDynamicException`, `SecurityPolicyException`, `SchemaCompilationException`, `ExtensionRegistrationException` |
| Data model | `IItem`, `INode`, `ISequence`, `IAtomicValue`, `XdmSequence`, `XdmMap`, `XdmArray`, `XdmFunctionItem`, `QName`, the atomic `Xs*` value classes, `XdmNode`, `NamespaceNode` ([xdm.md](xdm.md)) |

`XsltFnTransform.Register(SecurityPolicy)` is public: it is the way an XPath-only or XQuery host that has no `XsltCompiler` makes `fn:transform` available under a policy of its choice.

## 4. Conventions

- **Naming.** Switches that turn a feature on are `Enable<Feature>` (`EnableStreaming`, `EnableStreamabilityAnalysis`, `EnableSchemaAwareness`, `EnableAssertions`); a selection is a noun (`PackageVersionSelection`); statistics are spelled out (`StreamingStatistics`); a member holding an `IServiceProvider` is `ServiceProvider`. `RequireStreamedExecution` is the "must stream or fail" option.
- **Compile entry points.** `XsltCompiler.Compile` accepts `string`, `TextReader`, `Stream` plus base `Uri`, and a file `Uri`; `XQueryCompiler.Compile` accepts the same inputs; every compile entry point has a `CancellationToken` variant. `XPathExpression.Compile` is the one static form. `XsltCompiler` compiles with a snapshot of `XsltCompilerOptions`: changing the options object afterwards does not reach an existing executable.
- **Base URIs.** Where a base URI is taken, a `Uri` overload exists next to the `string` one.
- **Transform entry points.** `XsltExecutable.Transform(Uri | Stream | IItem, token)` parses the input (DTD prohibited), sets the initial context item and runs. `XsltTransformation` is the general form (initial mode, template, function, parameters, handlers, resolvers). `XdmResult.Serialize()` applies the stylesheet's `xsl:output`; `Serialize(SerializationParameters)` overrides it; `XdmResult.Items` is the real result (the items of a sequence result, otherwise the document node); `Document` is the result tree.
- **Sequences.** Entry points return `XdmSequence` and accept `ISequence`. `XdmSequence` offers `FirstOrDefault()`, `Single()`, `SingleString()` and `ToStringValue(separator)`.
- **Serialization.** One public `SerializationParameters` class (namespace `Xslt`, defaults of `fn:serialize`: `OmitXmlDeclaration` is true). Everything set on an object counts as specified, so the output method is not chosen from the shape of the result tree when a host passes one; `version`, `html-version` and `item-separator` count as specified only when set. `r.Serialize()` follows `xsl:output`.
- **Cancellation.** Compile and run entry points take a `CancellationToken`; a cancel ends with `SecurityPolicyException` `XSEC0004` and an exhausted time or step budget (wall-clock timeout) with `XSEC0003`, neither catchable by `xsl:try`. `XsdSchemaCompiler.Cancellation` is a property (one setting per compiler instance); `XsdValidator` and the streaming token source are not polled.
- **Value semantics of policies.** `SecurityPolicy`, `UriPolicy` and the other policy records have value equality; lists are compared element by element, in order.
- **Error model.** `XPathErrorException` is the root. `SecurityPolicyException` derives from `XPathDynamicException`. `SchemaCompilationException` (a list of diagnostics; `ErrorCode` is the code of the first error diagnostic or `schema-compilation-failed`) and `ExtensionRegistrationException` (an `ArgumentException`: a bad registration by the host) are outside the family on purpose. Hosts catch `XPathErrorException` to catch every processing error and branch on `ErrorCode`.

## 5. The data model is closed

`ISequence` is public because every item is a sequence (XDM), but it cannot be implemented outside the library: it has an `internal` abstract member, `ItemBase` and `XdmFunctionItem` have `private protected` constructors, and `XsTemporal` and `XsDuration` likewise. `IItem`, `INode` and `IAtomicValue` are therefore usable and not implementable by a host. A host builds values through `XdmSequence`, the `Xs*` constructors (which validate their arguments) and `XdmTreeBuilder`, and casts or compares through XPath expressions. `ClosedDataModelTests` pins this by reflection.

## 6. What is deliberately internal

The XPath and XQuery AST and parsers, the evaluator, the function library and function modules, formatting and numbering engines, `DecimalFormat`, `RegexTranslator`, the hook interfaces and registries between the assemblies, `ExecutionBudget` (hosts get cancellation and time limits through the public security limits and tokens), `Serializer31`, `NodeSerialization`, `IResultSink`, `LanguageFeatures`, `Seq` and `Atomics`, function item subclasses, the schema seam (`ISchemaContext` and friends), the schema component model, content models, simple-type machinery and validation plumbing, `StreamSelect` and the token-source and window layers of the streaming cursor, `PostureProbe`, `XsdSchemaSetBuilder`. Raw extension functions (a signature built from AST types) are not public; typed delegates with `XdmSequence`, `ISequence` or `object` parameters, `params` and a declared result type cover unconverted arguments and variadics. The schema component model is internal because no host has needed reflection over loaded schemas; it can be reopened on demand.

## 7. Assembly boundaries

The four assemblies are one family released in lockstep. `Xslt.Transform`, `Xslt.XQuery` and `Xslt.Schema` are friend assemblies of `Xslt.XPath` (and `Xslt.Transform` of `Xslt.Schema`) through `InternalsVisibleTo` items in the project files, which is why the dependencies between the packages are exact (`[x.y.z]`, [packaging.md](packaging.md)). The conformance and benchmark tools are friends only in builds that do not pack (`IncludeToolFriends`); packed assemblies carry no tool names. The test assemblies are friends unconditionally.

## 8. Freeze rules and the API baseline test

- `tests/Xslt.ApiSurface.Tests` dumps the public surface of the four shipped assemblies by reflection (types, members, property accessors, auto-properties included) and compares it with `tests/Xslt.ApiSurface.Tests/api-baseline/<assembly>.txt`. Any change of the public surface, also an accidental one (a new `public` type, a member that became internal), fails the test and shows the removed and added lines.
- An intended change regenerates the baselines and commits them with the change, reviewing the diff: `XSLT_API_UPDATE=1 dotnet test tests/Xslt.ApiSurface.Tests` (bash; PowerShell: `$env:XSLT_API_UPDATE=1`, then remove the variable). A pure rename or namespace move is checked by stripping the old names from the old baseline: the result must equal the new baseline as a multiset of lines.
- `tests/Xslt.Consumer.Tests` compiles and runs every C# sample of the READMEs and guides against the public surface only (no friend access). A sample that stops compiling is an API break or a stale document. Doc samples are fingerprinted; after an intended edit of a block run `XSLT_SAMPLES_UPDATE=1 dotnet test tests/Xslt.Consumer.Tests -c Release` and review the diff.
- Every public type and member has an XML documentation comment (`CS1591` is an error in the four projects), and the xml files ship in the packages.
- Changes of the public shape before the first release are made in one serialised pass with nothing else in flight (see [roadmap.md](roadmap.md): the optional policy unification), each with its baseline diff.
- Trimming and AOT: all four projects declare `IsTrimmable` and `IsAotCompatible`; registration of host extension functions is annotated `[RequiresUnreferencedCode]` and `[RequiresDynamicCode]` ([packaging.md](packaging.md)).

## 9. Decisions that shape the API

Each record keeps the strongest counter-argument and what would change it.

- **The empty `SecurityPolicyBuilder` is `Legacy`.** `new SecurityPolicyBuilder()` has every protection off; `XsltCompilerOptions.Security = new SecurityPolicyBuilder { AllowNetwork = true }` therefore replaces the `Restricted` default by Legacy plus that one setting. Why: the builder is the successor of the XSLT options object whose empty value always meant "no protection", and XML-only hosts (XQuery, schema) rely on an empty builder meaning no limits; making it start from `Restricted` would be a silent change for every host that uses it as Legacy. Counter-argument: the obvious way to configure one setting is the unsafe one, and a default that is only safe for a reader who read the documentation fails for the careless host. What would change it: a reported incident, or the freeze (a breaking change is cheapest before it). Start from `SecurityPolicyBuilder.Restricted` or edit `new XsltCompilerOptions().Security` in place. Documented in [security.md](security.md), the XML doc of the builder, and pinned by a test.
- **Where a host sets a token for the standalone schema loader.** A property on `XsdSchemaCompiler`, not on `SchemaSecurityOptions` (a policy object that is copied by `From(SecurityPolicy)` and cloned, so a token there would be dropped, and it would suggest the validator honours it) and not overloads (they multiply the surface for one setting per instance). Counter-argument: a token on a mutable property is shared state; a host that reuses one compiler across requests must set it each time. What would change it: such a host (then per-call overloads).
- **Exception hierarchy: renamed, not re-parented.** `XPathDynamicException` is the dynamic leaf and is not sealed, because `SecurityPolicyException` derives from it and re-parenting silently changes every `catch (XPathDynamicException)` site, including the `xsl:try` and XQuery `try/catch` logic that deliberately lets `XSEC` codes through.
- **`ErrorCode` is a string, `ErrorName` the `QName`.** `ErrorCode` is compared with string literals and prefixes in many places; the namespaced code is `ErrorName`.
- **One serialization type, bridged at four members.** The XSLT serializer works on an internal record that keeps "absent" apart from "specified"; the public mutable class is converted at the boundary (`XdmResult.Serialization`, `XdmResult.Serialize(parameters)`, `XsltTransformation.ResultDocumentWriter`), nothing is allocated on the default path.
- **Schema loader security shape.** `SchemaSecurityOptions.From(SecurityPolicy)` maps `Dtd`, `Read.Files`, `Read.BaseDirectories`, network and `Read.Hosts`, `Redaction.RedactPaths`, `Limits.MaxEntityCharacters` and `Limits.RegexMatchTimeout`. Not mapped (no equivalent in the loader): `Write`, `Features`, the other limits and the finer read rules (`Ports`, `MaxRedirects`, `MaxBytes`, `Timeout`, `DenyPrivateAddresses`, `FollowCrossHostRedirects`, `Custom`). `DtdMode.ExternalSubset` is accepted by the loader and behaves as `InternalSubset` (the loader never loads external subsets or entities).
- **Streaming is public as a documented feature.** `StreamingCursor`, `StreamingOptions` and `StreamNode` are public; `StreamingCursor.Select(string path)` selects with the streamable path subset (XTSE3430 otherwise); `XsltExecutable.Streamability` is the host-facing report.
- **`XsltFnTransform` stays public** (see section 3).

## 10. Known limitations of the API

- **Compiler shapes differ.** `XQueryCompiler` is a mutable object (settable `StaticContext`, `Security`, `ModuleResolver`), `XsltCompiler` takes options in its constructor. `XsltCompiler` registers process-wide `fn:transform` and XML parser hooks in its constructor, while `XQueryEngine.Install()` is an explicit static switch for `fn:load-xquery-module`; there is no separate `XPathCompiler`.
- **Parameter bags and resolvers.** Parameters are `ISequence` dictionaries keyed by `QName` on `XsltTransformation` and `XQueryContext`; `XsltTransformation.SetParameter(string, ISequence)` is the fluent no-namespace form. Resolvers are a mix of `Func<>` properties, interfaces and delegates whose signatures differ on purpose (`Uri` or `string` in, `Stream`, `TextReader` or node out).
- **Two settable security properties.** `Security` is settable on both `XsltCompilerOptions` and `XsltTransformation`, and `AllowDynamicEvaluation` and `MaxExpressionDepth` on `XsltCompilerOptions` duplicate `Security.Features.DynamicEvaluation` and `Security.Limits.MaxExpressionDepth`. Planned: POL1 in [roadmap.md](roadmap.md).
- **`ISequence` versus `XdmSequence`.** `ResultSequence` and the parameter dictionaries use `ISequence`; `XdmSequence` is an `ISequence` and can be put into every dictionary unchanged.
- **`ValidationResult.IsValid`** means "no errors"; a skipped or lax document with no declaration is valid and `Validity` says `NotKnown`. `IsAssessedValid` is true only for `Validity.Valid`.
- **`StreamNode.StringValue`** of a selected element throws (`XTSE3430`): the text sits on the cursor (`cursor.ConsumeStringValue()`). A `SelectValues(path)` helper needs a design (how the cursor advances, nested content).
- **`XsdSchemaCompiler.Compile` and the validator** have no budget beyond the security limits; `XsdValidator` does not poll a token.
- **`ExtensionInvokerMode` and `InvokerMode(...)`** are public diagnostic switches documented in the performance section of the extension guide.
- **`XQueryExecutable.IsUpdating`** is a constant `false` (XQuery Update is not supported) and the `Evaluate` overloads of `XPathExpression` and `XQueryExecutable` are close but not identical.
