namespace ApiDocs;

/// <summary>The area of the index a type is listed under: the index groups the types of a namespace by purpose. A new public type must be added to the table
/// (the generator refuses a type without an area, so the index stays complete).</summary>
internal static class Areas
{
    const string Compile = "Compile and run XSLT";
    const string XPath = "XPath";
    const string XQuery = "XQuery";
    const string Schema = "Schema";
    const string Security = "Security";
    const string Extension = "Extension functions";
    const string Serialization = "Serialization";
    const string Errors = "Errors";
    const string Services = "Collations and host services";
    const string Streaming = "Streaming";
    const string Data = "Data model";
    const string Atomic = "Atomic types";
    const string Cursor = "Streaming cursor";

    static readonly Dictionary<string, string[]> Table = new()
    {
        [Compile] = ["XsltCompiler", "XsltCompilerOptions", "XsltExecutable", "XsltTransformation", "XsltPackageSource", "XsltProcessorVersion", "XsltFnTransform", "MultipleMatchPolicy", "PackageVersionSelection", "XdmResult"],
        [XPath] = ["XPathExpression", "StaticContext", "DynamicContext", "XPathLanguageVersion", "StaticNamespaces"],
        [XQuery] = ["XQueryCompiler", "XQueryContext", "XQueryEngine", "XQueryExecutable", "XQueryLibrary", "XQueryModuleSource", "XQueryOption", "IModuleResolver", "FileModuleResolver", "InMemoryModuleResolver"],
        [Schema] = ["XsdSchemaCompiler", "XsdSchemaSet", "XsdValidator", "SchemaCatalog", "SchemaCompilationException", "SchemaCompilationResult", "SchemaDiagnostic", "SchemaDiagnosticSeverity", "SchemaErrorFamily", "SchemaErrorInfo", "SchemaErrors", "SchemaResolver", "SchemaSecurityOptions", "SchemaValidatorOptions", "ValidatedAttribute", "ValidationError", "ValidationMode", "ValidationResult", "Validity"],
        [Security] = ["SecurityPolicy", "SecurityPolicyBuilder", "SecurityLimits", "SecurityFeatures", "SecurityRedaction", "UriPolicy", "FileAccessMode", "DtdMode", "SecurityErrorCodes", "SecurityPolicyException"],
        [Extension] = ["ExtensionContext", "ExtensionErrorCodes", "ExtensionExceptionDetail", "ExtensionFunctionDescriptor", "ExtensionFunctionOptions", "ExtensionFunctionSet", "ExtensionFunctionSetBuilder", "ExtensionInvokerMode", "ExtensionLifetime", "ExtensionNamespaceBuilder", "ExtensionRegistrationException", "ExtensionStreamability", "ExtensionTypeMapper", "XPathFunctionAttribute", "XPathNamespaceAttribute", "XPathOptionalAttribute", "XPathTypeAttribute"],
        [Serialization] = ["SerializationParameters"],
        [Errors] = ["ErrorLocation", "XPathDynamicException", "XPathErrorException", "XPathStaticException", "XsltDynamicException", "XsltStaticException"],
        [Services] = ["CodepointCollation", "CollationRegistry", "Collations", "XPathCollation", "IEnvironmentProvider", "IUnparsedTextResolver"],
        [Streaming] = ["StreamabilityEntry", "StreamabilityReport", "StreamabilityVerdict", "StreamedTransformResult", "StreamingExecutionStatus", "XsltStreamingStatistics"],
        [Data] = ["IItem", "IAtomicValue", "INode", "ISequence", "ItemBase", "NamespaceNode", "NodeKind", "QName", "XdmArray", "XdmDocument", "XdmFunctionItem", "XdmMap", "XdmNode", "XdmSequence", "XdmSequenceExtensions", "XdmTreeBuilder", "XdmTreeBuilderOptions"],
        [Atomic] = ["XsAnyUri", "XsBigInteger", "XsBinary", "XsBoolean", "XsDate", "XsDateTime", "XsDayTimeDuration", "XsDecimal", "XsDouble", "XsDuration", "XsFloat", "XsGDay", "XsGMonth", "XsGMonthDay", "XsGYear", "XsGYearMonth", "XsInteger", "XsQName", "XsString", "XsTemporal", "XsTime", "XsType", "XsUntypedAtomic", "XsYearMonthDuration"],
        [Cursor] = ["StreamingCursor", "StreamingOptions", "StreamNode"],
    };

    static readonly Dictionary<string, string> ByName = Table.SelectMany(kv => kv.Value.Select(n => (n, kv.Key))).ToDictionary(x => x.n, x => x.Key, StringComparer.Ordinal);

    static readonly Dictionary<string, string[]> Order_ = new()
    {
        ["Xslt"] = [Compile, XPath, XQuery, Schema, Security, Extension, Serialization, Errors, Services, Streaming],
        ["Xslt.Xdm"] = [Data, Atomic, Cursor],
    };

    static readonly Dictionary<string, string> Descriptions = new()
    {
        [Compile] = "Compile a stylesheet once, run it many times. Guide: [xslt-architecture.md](../xslt-architecture.md), [features.md](../features.md).",
        [XPath] = "Compile and evaluate XPath expressions with a static and a dynamic context. Guide: [architecture.md](../architecture.md).",
        [XQuery] = "Compile and run XQuery 3.1 queries and library modules. Guide: [xquery-support.md](../xquery-support.md).",
        [Schema] = "Compile XSD schemas and validate documents; the results of schema-aware processing. Guide: [schema-design.md](../schema-design.md).",
        [Security] = "The security policy that every entry point accepts, and its parts. Guide: [security.md](../security.md).",
        [Extension] = "Register C# functions that XPath, XQuery and XSLT call. Guide: [extension-functions.md](../extension-functions.md).",
        [Serialization] = "Serialization parameters for the result of a transformation or query.",
        [Errors] = "Exceptions that carry a W3C error code and its location (the security and schema exceptions are listed under their area).",
        [Services] = "Collations, environment variables and resolvers for text resources that a host can supply.",
        [Streaming] = "Streamability analysis and streamed execution of XSLT. Guide: [streaming-analysis.md](../streaming-analysis.md), [streaming-execution.md](../streaming-execution.md).",
        [Data] = "Items, sequences, nodes, maps, arrays and function items. Guide: [xdm.md](../xdm.md).",
        [Atomic] = "The atomic values of the XPath data model (the xs: types).",
        [Cursor] = "Forward-only access to a document without building a tree. Guide: [streaming.md](../streaming.md).",
    };

    public static string Of(Type t)
    {
        var top = t;
        while (top.IsNested) top = top.DeclaringType!;
        string name = Ids.StripArity(top.Name);
        if (ByName.TryGetValue(name, out var area)) return area;
        throw new InvalidOperationException("public type " + t.FullName + " has no area: add it to tools/ApiDocs/Areas.cs");
    }

    public static IEnumerable<string> Order(string ns) => Order_.TryGetValue(ns, out var o) ? o : [];

    public static string? Description(string area) => Descriptions.GetValueOrDefault(area);
}
