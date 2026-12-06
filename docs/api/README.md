# API reference

Reference of the public API of the four packages, one page per public type, generated from the XML documentation comments of the shipped assemblies. Do not edit the pages by hand: change the comment in the source and regenerate with `dotnet run --project tools/ApiDocs`; `dotnet run --project tools/ApiDocs -- --check` fails when the pages are out of date (see [api-design.md](../api-design.md), "API reference"). The guides explain how the types work together; this reference lists every public type and member with its signature.

All public types live in two namespaces, `Xslt` (compile, run, configure, serialize, secure, errors) and `Xslt.Xdm` (the data model and the streaming cursor); see [namespace-plan.md](../namespace-plan.md). The package column names the NuGet package that ships the type.

Counts include nested types, which have their own pages.

| Package | Types | Public members |
| --- | --- | --- |
| `Xslt.XPath` | 92 | 858 |
| `Xslt.Schema` | 19 | 118 |
| `Xslt.XQuery` | 10 | 55 |
| `Xslt.Transform` | 18 | 106 |

## Namespace `Xslt` (90 types and 1 nested type)

### Compile and run XSLT

Compile a stylesheet once, run it many times. Guide: [xslt-architecture.md](../xslt-architecture.md), [features.md](../features.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`MultipleMatchPolicy`](Xslt.MultipleMatchPolicy.md) | enum | `Xslt.Transform` | What to do when two template rules of equal import precedence and priority match the same node (XSLT 2.0 section 6.4). |
| [`PackageVersionSelection`](Xslt.PackageVersionSelection.md) | enum | `Xslt.Transform` | The version that [`XsltCompilerOptions.PackageVersionSelection`](Xslt.XsltCompilerOptions.md#m-packageversionselection) selects among the matching versions of a package. |
| [`XdmResult`](Xslt.XdmResult.md) | class | `Xslt.Transform` | A result tree (a document node) together with the serialization parameters that apply to it. |
| [`XsltCompiler`](Xslt.XsltCompiler.md) | class | `Xslt.Transform` | Compiles a stylesheet into an immutable, thread-safe [`XsltExecutable`](Xslt.XsltExecutable.md). |
| [`XsltCompilerOptions`](Xslt.XsltCompilerOptions.md) | class | `Xslt.Transform` | Options for [`XsltCompiler`](Xslt.XsltCompiler.md). |
| [`XsltExecutable`](Xslt.XsltExecutable.md) | class | `Xslt.Transform` | A compiled stylesheet. |
| [`XsltFnTransform`](Xslt.XsltFnTransform.md) | class | `Xslt.Transform` | Lets a host (a test runner, an application using only the XPath library) switch on `fn:transform` for every XPath evaluation in the process. |
| [`XsltPackageSource`](Xslt.XsltPackageSource.md) | record | `Xslt.Transform` | A package that [`XsltCompilerOptions.PackageResolver`](Xslt.XsltCompilerOptions.md#m-packageresolver) offers to an `xsl:use-package` declaration (XSLT 3.0). |
| [`XsltProcessorVersion`](Xslt.XsltProcessorVersion.md) | enum | `Xslt.Transform` | The XSLT version whose rules the processor follows, selected with [`XsltCompilerOptions.ProcessorVersion`](Xslt.XsltCompilerOptions.md#m-processorversion). |
| [`XsltTransformation`](Xslt.XsltTransformation.md) | class | `Xslt.Transform` | The state of one run of a compiled stylesheet: inputs, handlers and the result. |

### XPath

Compile and evaluate XPath expressions with a static and a dynamic context. Guide: [architecture.md](../architecture.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`DynamicContext`](Xslt.DynamicContext.md) | class | `Xslt.XPath` | Dynamic evaluation context. |
| [`StaticContext`](Xslt.StaticContext.md) | class | `Xslt.XPath` | Static evaluation context: namespace bindings, function library, base URI, default collation and (optionally) the statically known in-scope variable names. |
| [`StaticContext.Builder`](Xslt.StaticContext.Builder.md) | class | `Xslt.XPath` | Fluent builder of a [`StaticContext`](Xslt.StaticContext.md). |
| [`StaticNamespaces`](Xslt.StaticNamespaces.md) | class | `Xslt.XPath` | Static namespace context used by the parser to resolve prefixes. |
| [`XPathExpression`](Xslt.XPathExpression.md) | class | `Xslt.XPath` | An XPath expression parsed and statically checked once. |
| [`XPathLanguageVersion`](Xslt.XPathLanguageVersion.md) | enum | `Xslt.XPath` | The XPath language level an expression is compiled under (docs/architecture.md, "Language versions and function modules"). |

### XQuery

Compile and run XQuery 3.1 queries and library modules. Guide: [xquery-support.md](../xquery-support.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`FileModuleResolver`](Xslt.FileModuleResolver.md) | class | `Xslt.XQuery` | The default loader: reads the location hints as files (and, if the policy enables it, http/https resources) through the [`SecurityPolicy`](Xslt.SecurityPolicy.md) of the compiler, relative hints against the base URI of the importing module. |
| [`IModuleResolver`](Xslt.IModuleResolver.md) | interface | `Xslt.XQuery` | Finds the modules of an `import module` declaration. |
| [`InMemoryModuleResolver`](Xslt.InMemoryModuleResolver.md) | class | `Xslt.XQuery` | A resolver over registered texts: by target namespace and, when the import has location hints, by the location the module was registered under. |
| [`XQueryCompiler`](Xslt.XQueryCompiler.md) | class | `Xslt.XQuery` | Compiles XQuery 3.1 main modules: the optional prolog (version, namespaces, defaults, setters, decimal formats, options, variables, functions, context item declaration) and the query body. |
| [`XQueryContext`](Xslt.XQueryContext.md) | class | `Xslt.XQuery` | The run-time inputs of a query: the context item, external variable values and the document and collection resolvers. |
| [`XQueryEngine`](Xslt.XQueryEngine.md) | class | `Xslt.XQuery` | Host installation point of the XQuery engine, mirroring `TransformHookRegistry`. |
| [`XQueryExecutable`](Xslt.XQueryExecutable.md) | class | `Xslt.XQuery` | A compiled query; immutable, evaluated with one [`DynamicContext`](Xslt.DynamicContext.md) per thread. |
| [`XQueryLibrary`](Xslt.XQueryLibrary.md) | class | `Xslt.XQuery` | A library module compiled on its own ([`XQueryCompiler.CompileLibrary(String, String, CancellationToken)`](Xslt.XQueryCompiler.md#m-compilelibrary-string-string-cancellationtoken)): the compile step of `fn:load-xquery-module`. |
| [`XQueryModuleSource`](Xslt.XQueryModuleSource.md) | class | `Xslt.XQuery` | The text of one query module and where it came from (its location is the base URI for its own relative location hints and its identity in the module cache). |
| [`XQueryOption`](Xslt.XQueryOption.md) | record | `Xslt.XQuery` | One `declare option` declaration of a query prolog. |

### Schema

Compile XSD schemas and validate documents; the results of schema-aware processing. Guide: [schema-design.md](../schema-design.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`SchemaCatalog`](Xslt.SchemaCatalog.md) | class | `Xslt.Schema` | Maps namespaces and schema locations to the documents to load, the catalog of the loader. |
| [`SchemaCompilationException`](Xslt.SchemaCompilationException.md) | class | `Xslt.Schema` | Thrown by [`SchemaCompilationResult.GetSchemaOrThrow()`](Xslt.SchemaCompilationResult.md#m-getschemaorthrow) when the schema has errors. |
| [`SchemaCompilationResult`](Xslt.SchemaCompilationResult.md) | class | `Xslt.Schema` | The outcome of [`XsdSchemaCompiler.Compile()`](Xslt.XsdSchemaCompiler.md#m-compile): a best-effort schema set (always built) and every diagnostic. |
| [`SchemaDiagnostic`](Xslt.SchemaDiagnostic.md) | record | `Xslt.Schema` | One message of schema loading or compilation: a deterministic id (see [`SchemaErrors`](Xslt.SchemaErrors.md)), severity and the location in the schema document. |
| [`SchemaDiagnosticSeverity`](Xslt.SchemaDiagnosticSeverity.md) | enum | `Xslt.Schema` | Severity of a [`SchemaDiagnostic`](Xslt.SchemaDiagnostic.md). |
| [`SchemaErrorFamily`](Xslt.SchemaErrorFamily.md) | enum | `Xslt.Schema` | Code space of a [`SchemaErrorInfo`](Xslt.SchemaErrorInfo.md). |
| [`SchemaErrorInfo`](Xslt.SchemaErrorInfo.md) | record | `Xslt.Schema` | One catalogue entry. |
| [`SchemaErrors`](Xslt.SchemaErrors.md) | class | `Xslt.Schema` | The error code catalogue of the schema package, as `XQueryErrors` is planned for XQuery: one static table, codes asserted by tests (never messages). |
| [`SchemaResolver`](Xslt.SchemaResolver.md) | delegate | `Xslt.Schema` | Host hook that opens a schema document: `location` is the absolute URI (after the catalog), `namespaceUri` the namespace being imported or null. |
| [`SchemaSecurityOptions`](Xslt.SchemaSecurityOptions.md) | class | `Xslt.Schema` | Security policy of the built-in schema loader. |
| [`SchemaValidatorOptions`](Xslt.SchemaValidatorOptions.md) | class | `Xslt.Schema` | Options of one `SchemaValidator`/[`XsdValidator`](Xslt.XsdValidator.md). |
| [`ValidatedAttribute`](Xslt.ValidatedAttribute.md) | class | `Xslt.Schema` | An attribute after assessment, as delivered to an `IValidatedContentSink`. |
| [`ValidationError`](Xslt.ValidationError.md) | record | `Xslt.Schema` | One validity error: the `cvc-*` id, a message and the location path of the offending node (`/a/b[2]/@id`). |
| [`ValidationMode`](Xslt.ValidationMode.md) | enum | `Xslt.Schema` | How the root of a validated tree (or of a subtree) is assessed (XSD Part 1, 5.2; the XSLT `validation` attribute without preserve/strip). |
| [`ValidationResult`](Xslt.ValidationResult.md) | class | `Xslt.Schema` | The outcome of a validation run: the validity of the root, the errors, and for the tree drivers the annotated tree. |
| [`Validity`](Xslt.Validity.md) | enum | `Xslt.Schema` | The `[validity]` of an assessed item. |
| [`XsdSchemaCompiler`](Xslt.XsdSchemaCompiler.md) | class | `Xslt.Schema` | Loads XSD 1.0 schema documents and compiles them into an immutable [`XsdSchemaSet`](Xslt.XsdSchemaSet.md). |
| [`XsdSchemaSet`](Xslt.XsdSchemaSet.md) | class | `Xslt.Schema` | The compiled components of a set of schema documents: global types, element and attribute declarations, groups, attribute groups, notations and identity constraints. |
| [`XsdValidator`](Xslt.XsdValidator.md) | class | `Xslt.Schema` | Convenience drivers over `SchemaValidator`: (a) an [`XmlReader`](https://learn.microsoft.com/dotnet/api/system.xml.xmlreader), [`XDocument`](https://learn.microsoft.com/dotnet/api/system.xml.linq.xdocument), string or stream is validated and optionally built into an annotated [`XdmDocument`](Xslt.Xdm.XdmDocument.md); (b) an existing [`XdmNode`](Xslt.Xdm.XdmNode.md) tree (document or element) is re-validated into a new annotated tree (`xsl:validate`, `validation="strict\|lax"` on copies); (c) `SchemaValidator` itself is the push API for a result-sink wrapper. |

### Security

The security policy that every entry point accepts, and its parts. Guide: [security.md](../security.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`DtdMode`](Xslt.DtdMode.md) | enum | `Xslt.XPath` | How a DOCTYPE in a stylesheet, source or `document()` input is handled. |
| [`FileAccessMode`](Xslt.FileAccessMode.md) | enum | `Xslt.XPath` | Which local files may be read or written. |
| [`SecurityErrorCodes`](Xslt.SecurityErrorCodes.md) | class | `Xslt.XPath` | Error codes of security policy violations. |
| [`SecurityFeatures`](Xslt.SecurityFeatures.md) | enum | `Xslt.XPath` | Capabilities the policy can switch on or off as a whole. |
| [`SecurityLimits`](Xslt.SecurityLimits.md) | record | `Xslt.XPath` | Resource limits; null means unlimited. |
| [`SecurityPolicy`](Xslt.SecurityPolicy.md) | record | `Xslt.XPath` | Immutable security policy shared by XPath, XQuery and XSLT: DTD handling, what the built-in loaders may read and write, resource limits, feature switches and message redaction. |
| [`SecurityPolicyBuilder`](Xslt.SecurityPolicyBuilder.md) | class | `Xslt.XPath` | Mutable builder of the immutable [`SecurityPolicy`](Xslt.SecurityPolicy.md), shared by XSLT, XQuery and schema loading: XML parsing limits, which resources the built-in loaders may read and where `xsl:result-document` may write. |
| [`SecurityPolicyException`](Xslt.SecurityPolicyException.md) | class | `Xslt.XPath` | A security policy violation (codes XSEC0001 to XSEC0006, see [`SecurityErrorCodes`](Xslt.SecurityErrorCodes.md)). |
| [`SecurityRedaction`](Xslt.SecurityRedaction.md) | record | `Xslt.XPath` | What error messages may reveal. |
| [`UriPolicy`](Xslt.UriPolicy.md) | record | `Xslt.XPath` | Rules for reading or writing resources by URI. |

### Extension functions

Register C# functions that XPath, XQuery and XSLT call. Guide: [extension-functions.md](../extension-functions.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`ExtensionContext`](Xslt.ExtensionContext.md) | class | `Xslt.XPath` | What a host function may read of the evaluation: the focus and a few dynamic context values. |
| [`ExtensionErrorCodes`](Xslt.ExtensionErrorCodes.md) | class | `Xslt.XPath` | The `XEXT` error code family of host extension functions (a project code family like `XSEC`). |
| [`ExtensionExceptionDetail`](Xslt.ExtensionExceptionDetail.md) | enum | `Xslt.XPath` | How much of a host exception is copied into the XPath error raised for it ([`ExtensionErrorCodes.HostFailure`](Xslt.ExtensionErrorCodes.md#m-hostfailure)). |
| [`ExtensionFunctionDescriptor`](Xslt.ExtensionFunctionDescriptor.md) | class | `Xslt.XPath` | One registered extension function (a delegate, or a raw function that may cover several arities) as the set reports it. |
| [`ExtensionFunctionOptions`](Xslt.ExtensionFunctionOptions.md) | class | `Xslt.XPath` | Per-function metadata set while registering ([`ExtensionFunctionSetBuilder`](Xslt.ExtensionFunctionSetBuilder.md)). |
| [`ExtensionFunctionSet`](Xslt.ExtensionFunctionSet.md) | class | `Xslt.XPath` | The host functions a host exposes to XPath, XSLT and XQuery code: immutable and safe to share between threads and transformations. |
| [`ExtensionFunctionSetBuilder`](Xslt.ExtensionFunctionSetBuilder.md) | class | `Xslt.XPath` | Collects host functions and produces an immutable [`ExtensionFunctionSet`](Xslt.ExtensionFunctionSet.md). |
| [`ExtensionInvokerMode`](Xslt.ExtensionInvokerMode.md) | enum | `Xslt.XPath` | How the typed delegate invokers are produced. |
| [`ExtensionLifetime`](Xslt.ExtensionLifetime.md) | enum | `Xslt.XPath` | How the instance of a type registered with a host factory ([``` ExtensionFunctionSetBuilder.Type(Func<IServiceProvider, ``0>, ExtensionLifetime, Action<ExtensionFunctionOptions>) ```](Xslt.ExtensionFunctionSetBuilder.md#m-type-t-func-iserviceprovider-t-extensionlifetime-action-extensionfunctionoptions)) is obtained. |
| [`ExtensionNamespaceBuilder`](Xslt.ExtensionNamespaceBuilder.md) | class | `Xslt.XPath` | Registers functions inside one namespace block of [`ExtensionFunctionSetBuilder.Namespace(String, Action<ExtensionNamespaceBuilder>)`](Xslt.ExtensionFunctionSetBuilder.md#m-namespace-string-action-extensionnamespacebuilder). |
| [`ExtensionRegistrationException`](Xslt.ExtensionRegistrationException.md) | class | `Xslt.XPath` | A registration of an extension function was rejected at build time; [`ExtensionRegistrationException.ErrorCode`](Xslt.ExtensionRegistrationException.md#m-errorcode) is one of [`ExtensionErrorCodes`](Xslt.ExtensionErrorCodes.md). |
| [`ExtensionStreamability`](Xslt.ExtensionStreamability.md) | enum | `Xslt.XPath` | The streamability a host declares for an extension function. |
| [`ExtensionTypeMapper<T>`](Xslt.ExtensionTypeMapper-1.md) | class | `Xslt.XPath` | Maps a .NET type of the host (a record, a POCO, an enum) to one XDM item and back, so host functions can use it as parameter and result type (also as `T?`, `T[]`, `IEnumerable<T>`, `List<T>`). |
| [`XPathFunctionAttribute`](Xslt.XPathFunctionAttribute.md) | class | `Xslt.XPath` | Marks a public method as an extension function. |
| [`XPathNamespaceAttribute`](Xslt.XPathNamespaceAttribute.md) | class | `Xslt.XPath` | Declares the namespace URI of the extension functions of a class. |
| [`XPathOptionalAttribute`](Xslt.XPathOptionalAttribute.md) | class | `Xslt.XPath` | Marks a nullable parameter (`string?`, `Nullable<T>`) without a C# default value as optional: the function is also callable without it (and without any parameter after it, which must be optional too), and the parameter is then `null`. |
| [`XPathTypeAttribute`](Xslt.XPathTypeAttribute.md) | class | `Xslt.XPath` | Declares the XDM type of a parameter or of the return value of a host function when the .NET type alone does not say it: a `string` that is an `xs:anyURI`, a `byte[]` that is `xs:hexBinary`, an `object` or [`IItem`](Xslt.Xdm.IItem.md) restricted to `element()`, a [`ISequence`](Xslt.Xdm.ISequence.md) declared `xs:integer*`, an `IReadOnlyList<T>` that is `array(*)`. |

### Serialization

Serialization parameters for the result of a transformation or query.

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`SerializationParameters`](Xslt.SerializationParameters.md) | class | `Xslt.XPath` | The serialization parameters of XSLT and XQuery Serialization 3.1 as far as `fn:serialize` needs them. |

### Errors

Exceptions that carry a W3C error code and its location (the security and schema exceptions are listed under their area).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`ErrorLocation`](Xslt.ErrorLocation.md) | record struct | `Xslt.XPath` | Source position of an error: module URI (null for the main module), 1-based line and column (0 = unknown). |
| [`XPathDynamicException`](Xslt.XPathDynamicException.md) | class | `Xslt.XPath` | Dynamic/type XPath error carrying a W3C error code (FORG0001, XPTY0004, FOAR0001, ...). |
| [`XPathErrorException`](Xslt.XPathErrorException.md) | class | `Xslt.XPath` | Root of every error that carries a W3C error code, in XPath, XQuery and XSLT: catch this to handle any of them by its code. |
| [`XPathStaticException`](Xslt.XPathStaticException.md) | class | `Xslt.XPath` | Static (compile-time) XPath error. |
| [`XsltDynamicException`](Xslt.XsltDynamicException.md) | class | `Xslt.Transform` | Dynamic error raised while running a transformation, carrying the W3C code (XTDE0040, ...). |
| [`XsltStaticException`](Xslt.XsltStaticException.md) | class | `Xslt.Transform` | Static (compile-time) stylesheet error carrying the W3C code (XTSE0010, ...). |

### Collations and host services

Collations, environment variables and resolvers for text resources that a host can supply.

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`CodepointCollation`](Xslt.CodepointCollation.md) | class | `Xslt.XPath` | The Unicode codepoint collation (the default of the default). |
| [`CollationRegistry`](Xslt.CollationRegistry.md) | class | `Xslt.XPath` | The collations known to an XPath/XSLT processor, looked up by URI. |
| [`Collations`](Xslt.Collations.md) | class | `Xslt.XPath` | The built-in collations and helpers; the lookup methods use [`CollationRegistry.Default`](Xslt.CollationRegistry.md#m-default). |
| [`IEnvironmentProvider`](Xslt.IEnvironmentProvider.md) | interface | `Xslt.XPath` | Supplies environment variables for `fn:environment-variable` and `fn:available-environment-variables`. |
| [`IUnparsedTextResolver`](Xslt.IUnparsedTextResolver.md) | interface | `Xslt.XPath` | Reads text resources for `fn:unparsed-text`, `unparsed-text-lines`, `unparsed-text-available` and `fn:json-doc`. |
| [`XPathCollation`](Xslt.XPathCollation.md) | class | `Xslt.XPath` | A collation as XSLT needs it for xsl:sort, xsl:for-each-group and xsl:key. |

### Streaming

Streamability analysis and streamed execution of XSLT. Guide: [streaming-analysis.md](../streaming-analysis.md), [streaming-execution.md](../streaming-execution.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`StreamabilityEntry`](Xslt.StreamabilityEntry.md) | record | `Xslt.Transform` | A construct (template rule of a streamable mode, streamable accumulator, `xsl:source-document`, ...) and its verdict. |
| [`StreamabilityReport`](Xslt.StreamabilityReport.md) | class | `Xslt.Transform` | What the streamability analysis decided for a compiled stylesheet. |
| [`StreamabilityVerdict`](Xslt.StreamabilityVerdict.md) | enum | `Xslt.Transform` | The streamability verdict of one construct of a stylesheet (XSLT 3.0 section 19). |
| [`StreamedTransformResult`](Xslt.StreamedTransformResult.md) | class | `Xslt.Transform` | T11: what [`XsltTransformation.TransformTo(TextWriter)`](Xslt.XsltTransformation.md#m-transformto-textwriter) did with the principal result. |
| [`StreamingExecutionStatus`](Xslt.StreamingExecutionStatus.md) | enum | `Xslt.Transform` | Whether a construct of the report runs on the streaming cursor (as far as the compiler can tell before any run). |
| [`XsltStreamingStatistics`](Xslt.XsltStreamingStatistics.md) | class | `Xslt.Transform` | T9: what the streaming executor did during one transformation. |

## Namespace `Xslt.Xdm` (44 types and 4 nested types)

### Data model

Items, sequences, nodes, maps, arrays and function items. Guide: [xdm.md](../xdm.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`IAtomicValue`](Xslt.Xdm.IAtomicValue.md) | interface | `Xslt.XPath` | An XDM atomic value; its XSD type is [`IAtomicValue.Type`](Xslt.Xdm.IAtomicValue.md#m-type). |
| [`IItem`](Xslt.Xdm.IItem.md) | interface | `Xslt.XPath` | An XDM item: atomic value or node. |
| [`INode`](Xslt.Xdm.INode.md) | interface | `Xslt.XPath` | An XDM node: document, element, attribute, text, comment, processing instruction or namespace node. |
| [`ISequence`](Xslt.Xdm.ISequence.md) | interface | `Xslt.XPath` | XDM sequence. |
| [`ItemBase`](Xslt.Xdm.ItemBase.md) | class | `Xslt.XPath` | Convenience base so items get sequence behaviour for free. |
| [`NamespaceNode`](Xslt.Xdm.NamespaceNode.md) | class | `Xslt.XPath` | A namespace node, produced only by the (optional, deprecated in XPath 2.0) `namespace::` axis. |
| [`NodeKind`](Xslt.Xdm.NodeKind.md) | enum | `Xslt.XPath` | The seven XDM node kinds. |
| [`QName`](Xslt.Xdm.QName.md) | struct | `Xslt.XPath` | Expanded QName. |
| [`XdmArray`](Xslt.Xdm.XdmArray.md) | class | `Xslt.XPath` | An XDM array (XPath 3.1 section 2.1.2): an immutable list of members, each a sequence (possibly empty or of several items). |
| [`XdmDocument`](Xslt.Xdm.XdmDocument.md) | class | `Xslt.XPath` | Immutable XDM tree in struct-of-arrays form. |
| [`XdmFunctionItem`](Xslt.Xdm.XdmFunctionItem.md) | class | `Xslt.XPath` | A function item (XPath 3.0): a named function reference, an inline function, a partial application, a host function, and maps and arrays. |
| [`XdmMap`](Xslt.Xdm.XdmMap.md) | class | `Xslt.XPath` | An XDM map (XPath 3.1 section 2.1.1): an immutable collection of entries from atomic keys to sequences. |
| [`XdmMap.Builder`](Xslt.Xdm.XdmMap.Builder.md) | class | `Xslt.XPath` | Mutable builder for constructors: collects entries, rejecting duplicate keys. |
| [`XdmMap.Entry`](Xslt.Xdm.XdmMap.Entry.md) | record struct | `Xslt.XPath` | One entry; [`Entry.Order`](Xslt.Xdm.XdmMap.Entry.md#m-order) is the insertion index used for deterministic iteration. |
| [`XdmNode`](Xslt.Xdm.XdmNode.md) | class | `Xslt.XPath` | Lightweight handle (document + index) onto a node of an [`XdmDocument`](Xslt.Xdm.XdmDocument.md). |
| [`XdmSequence`](Xslt.Xdm.XdmSequence.md) | struct | `Xslt.XPath` | High-performance value-type XDM sequence. |
| [`XdmSequence.Builder`](Xslt.Xdm.XdmSequence.Builder.md) | struct | `Xslt.XPath` | Mutable flattening builder. |
| [`XdmSequence.Enumerator`](Xslt.Xdm.XdmSequence.Enumerator.md) | struct | `Xslt.XPath` | Allocation-free enumerator of an [`XdmSequence`](Xslt.Xdm.XdmSequence.md). |
| [`XdmSequenceExtensions`](Xslt.Xdm.XdmSequenceExtensions.md) | class | `Xslt.XPath` | Conversions to [`XdmSequence`](Xslt.Xdm.XdmSequence.md). |
| [`XdmTreeBuilder`](Xslt.Xdm.XdmTreeBuilder.md) | class | `Xslt.XPath` | Builds an [`XdmDocument`](Xslt.Xdm.XdmDocument.md). |
| [`XdmTreeBuilderOptions`](Xslt.Xdm.XdmTreeBuilderOptions.md) | class | `Xslt.XPath` | Options of [`XdmTreeBuilder`](Xslt.Xdm.XdmTreeBuilder.md) and its parsing helpers. |

### Atomic types

The atomic values of the XPath data model (the xs: types).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`XsAnyUri`](Xslt.Xdm.XsAnyUri.md) | class | `Xslt.XPath` | xs:anyURI. |
| [`XsBigInteger`](Xslt.Xdm.XsBigInteger.md) | class | `Xslt.XPath` | An integer outside the 64-bit range (reachable through xs:unsignedLong above long.MaxValue). |
| [`XsBinary`](Xslt.Xdm.XsBinary.md) | class | `Xslt.XPath` | xs:hexBinary / xs:base64Binary value (immutable byte sequence plus the type tag). |
| [`XsBoolean`](Xslt.Xdm.XsBoolean.md) | class | `Xslt.XPath` | xs:boolean. |
| [`XsDate`](Xslt.Xdm.XsDate.md) | class | `Xslt.XPath` | xs:date. |
| [`XsDateTime`](Xslt.Xdm.XsDateTime.md) | class | `Xslt.XPath` | xs:dateTime: proleptic Gregorian, year 0 = 1 BCE, decimal seconds, optional timezone. |
| [`XsDayTimeDuration`](Xslt.Xdm.XsDayTimeDuration.md) | class | `Xslt.XPath` | xs:dayTimeDuration. |
| [`XsDecimal`](Xslt.Xdm.XsDecimal.md) | class | `Xslt.XPath` | xs:decimal. |
| [`XsDouble`](Xslt.Xdm.XsDouble.md) | class | `Xslt.XPath` | xs:double. |
| [`XsDuration`](Xslt.Xdm.XsDuration.md) | class | `Xslt.XPath` | xs:duration: a month count plus a decimal second count (both carry the duration's sign, so they are never of opposite sign). |
| [`XsFloat`](Xslt.Xdm.XsFloat.md) | class | `Xslt.XPath` | xs:float. |
| [`XsGDay`](Xslt.Xdm.XsGDay.md) | class | `Xslt.XPath` | xs:gDay. |
| [`XsGMonth`](Xslt.Xdm.XsGMonth.md) | class | `Xslt.XPath` | xs:gMonth. |
| [`XsGMonthDay`](Xslt.Xdm.XsGMonthDay.md) | class | `Xslt.XPath` | xs:gMonthDay. |
| [`XsGYear`](Xslt.Xdm.XsGYear.md) | class | `Xslt.XPath` | xs:gYear. |
| [`XsGYearMonth`](Xslt.Xdm.XsGYearMonth.md) | class | `Xslt.XPath` | xs:gYearMonth. |
| [`XsInteger`](Xslt.Xdm.XsInteger.md) | class | `Xslt.XPath` | xs:integer and the integer types derived from it that fit a `long`; [`XsInteger.Type`](Xslt.Xdm.XsInteger.md#m-type) tells which. |
| [`XsQName`](Xslt.Xdm.XsQName.md) | class | `Xslt.XPath` | xs:QName. |
| [`XsString`](Xslt.Xdm.XsString.md) | class | `Xslt.XPath` | xs:string and the string types derived from it; [`XsString.Type`](Xslt.Xdm.XsString.md#m-type) tells which. |
| [`XsTemporal`](Xslt.Xdm.XsTemporal.md) | class | `Xslt.XPath` | Common base of xs:dateTime, xs:time and the xs:gXxx types (xs:date is [`XsDate`](Xslt.Xdm.XsDate.md)). |
| [`XsTime`](Xslt.Xdm.XsTime.md) | class | `Xslt.XPath` | xs:time. |
| [`XsType`](Xslt.Xdm.XsType.md) | enum | `Xslt.XPath` | The atomic type tag carried by every atomic value (built-in XSD types of XDM 3.1, section 3.3.1). |
| [`XsUntypedAtomic`](Xslt.Xdm.XsUntypedAtomic.md) | class | `Xslt.XPath` | xs:untypedAtomic: text with no type, as produced by atomizing untyped nodes. |
| [`XsYearMonthDuration`](Xslt.Xdm.XsYearMonthDuration.md) | class | `Xslt.XPath` | xs:yearMonthDuration. |

### Streaming cursor

Forward-only access to a document without building a tree. Guide: [streaming.md](../streaming.md).

| Type | Kind | Package | Summary |
| --- | --- | --- | --- |
| [`StreamNode`](Xslt.Xdm.StreamNode.md) | class | `Xslt.XPath` | Lightweight handle onto a node of a [`StreamingCursor`](Xslt.Xdm.StreamingCursor.md). |
| [`StreamingCursor`](Xslt.Xdm.StreamingCursor.md) | class | `Xslt.XPath` | Forward-only, pull-based cursor over an XML token source that exposes the current node without building a tree. |
| [`StreamingOptions`](Xslt.Xdm.StreamingOptions.md) | class | `Xslt.XPath` | Options of a [`StreamingCursor`](Xslt.Xdm.StreamingCursor.md). |
