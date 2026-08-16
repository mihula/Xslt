using Xslt.Transform;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace XsltRunner;

/// <summary>
/// The single place that decides which engine the runner drives: the real processor <c>src/Xslt.Transform</c> by default,
/// <see cref="StubEngine"/> (every test "not implemented") with <c>--stub</c>.
/// </summary>
public static class EngineBinding
{
    /// <param name="stub">The stub engine instead of the real one.</param>
    /// <param name="level">The run level: 20 (XSLT 2.0 processor mode, the default) or 30 (XSLT 3.0 processor mode).</param>
    /// <param name="extensions">EX7 (<c>--extension-fixtures</c>): the host extension functions the engine is compiled with; null (the default) registers none.</param>
    public static IXsltEngine Create(bool stub = false, int level = Applicability.Level20, Xslt.XPath.Extensions.ExtensionFunctionSet? extensions = null) =>
        stub ? new StubEngine() : new RealEngine(level, extensions);
}

/// <summary>Adapter from <see cref="TransformRequest"/> onto the <c>Xslt.Transform</c> public API, mapping its exceptions to the runner's error model.</summary>
public sealed class RealEngine(int level = Applicability.Level20, Xslt.XPath.Extensions.ExtensionFunctionSet? extensions = null) : IXsltEngine
{
    public string Name => "Xslt.Transform";

    /// <summary>Marker the engine puts into the message of a construct it does not implement (so far reported as XTSE0010).</summary>
    private const string NotImplementedMarker = "not implemented";

    public OutputDocument Run(TransformRequest request)
    {
        try
        {
            // At level 20 the runner executes the XSLT 2.0 conformance run (bucket A), so where 2.0 and 3.0 differ the 2.0 rules apply;
            // at level 30 (--xslt 30) the processor is in XSLT 3.0 mode.
            // The conformance suite reads arbitrary local files and external DTDs: opt in to the permissive security policy.
            var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive, OnMultipleMatch = request.FailOnMultipleMatch ? MultipleMatchPolicy.Fail : MultipleMatchPolicy.UseLast, ProcessorVersion = level >= Applicability.Level30 ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20 };
            if (extensions != null) options.ExtensionFunctions = extensions;
            foreach (var (name, value) in request.StaticParameters) options.StaticParameters[name] = value;
            if (request.SchemaAware) ApplySchema(options, request);
            if (request.PackageVersionLowest) options.PackageVersionPolicy = PackageVersionPolicy.Lowest;
            options.EnableAssertions = level >= Applicability.Level30 && !request.DisableAssertions;
            options.AllowDynamicEvaluation = !request.DisableDynamicEvaluation;
            options.StreamabilityAnalysis = level >= Applicability.Level30 && request.StreamabilityAnalysis;   // P6.2: bucket H only
            options.StreamingExecution = level >= Applicability.Level30 && request.StreamingExecution;   // T9: second run of the differential gate
            if (request.Packages.Count > 0)
            {
                var libraries = request.Packages;
                options.PackageResolver = name => libraries.Where(p => p.Name == name).Select(p => new XsltPackageSource(p.Name, p.Version, p.BaseUri, () => new MemoryStream(p.Bytes))).ToList();
            }
            var executable = new XsltCompiler(options).Compile(request.StylesheetUri, new MemoryStream(request.Stylesheet));

            var t = executable.CreateTransformation();
            t.Security = XsltSecurityOptions.Permissive;
            t.InitialContextItem = request.InitialContextItem;
            t.InitialMatchSelection = request.InitialMatchSelection;
            t.InitialMode = request.InitialMode;
            t.InitialTemplate = request.InitialTemplate;
            t.InitialFunction = request.InitialFunction;
            foreach (var a in request.InitialFunctionArguments) t.InitialFunctionArguments.Add(a);
            foreach (var (name, value) in request.StaticParameters) t.Parameters[name] = value;
            foreach (var (name, value) in request.Parameters) t.Parameters[name] = value;
            foreach (var (name, value) in request.TemplateParameters) t.TemplateParameters[name] = value;
            foreach (var (name, value) in request.TunnelParameters) t.TunnelParameters[name] = value;
            t.DocumentResolver = request.DocumentResolver;
            t.StreamResolver = request.StreamResolver;
            t.UnparsedTextResolver = request.UnparsedTextResolver;
            t.CollectionResolver = request.CollectionResolver;
            t.BaseOutputUri = request.BaseOutputUri;
            // The message is handed over as the serialized markup of its document node, so assert-message can inspect elements, not only the string value.
            if (request.MessageHandler is { } messages)
                t.MessageNodeHandler = node => messages(Xslt.Transform.Serialization.NodeSerialization.ToXmlFragment(node));
            t.WarningHandler = request.WarningHandler;
            t.RawResult = request.RawResult && level >= Applicability.Level30;
            if (request.ResultDocumentHandler is { } handler)
                t.ResultDocumentHandler = (uri, result) => handler(uri, Wrap(result));

            try { return Wrap(t.Transform()); }
            finally
            {
                if (request.StreamingStatsHandler is { } sink)
                {
                    var st = t.StreamingStats;
                    sink(new StreamingRunInfo(st.Streamed, st.StreamedConstructs, st.RefusedReason, new Dictionary<string, int>(st.RefusedReasons)));
                }
            }
        }
        catch (XPathErrorException ex)
        {
            if (ex.Message.Contains(NotImplementedMarker, StringComparison.Ordinal))
                throw new EngineNotImplementedException(ex.Message);
            throw new EngineErrorException(ex.ErrorCode, ex.Message, ex is XsltStaticException or XPathStaticException);
        }
    }

    /// <summary>
    /// SC7 seam for SC8: hands the schema level to the compiler options. <c>XsltCompilerOptions.SchemaAware</c> and <c>SchemaSet</c> are added by SC8
    /// (docs/schema-design.md, section 3 "API"); until that lands the properties do not exist and this does nothing, so <c>--schema</c> runs still work
    /// (<c>xsl:import-schema</c> then raises XTSE1650 and the tests report it). Reflection keeps this runner independent of the order the packages merge in;
    /// replace it with the two assignments once SC8 is on main.
    /// </summary>
    private static void ApplySchema(XsltCompilerOptions options, TransformRequest request)
    {
        var type = typeof(XsltCompilerOptions);
        if (type.GetProperty("SchemaAware") is { CanWrite: true } aware && aware.PropertyType == typeof(bool)) aware.SetValue(options, true);
        if (request.SchemaSet != null && type.GetProperty("SchemaSet") is { CanWrite: true } set && set.PropertyType.IsInstanceOfType(request.SchemaSet)) set.SetValue(options, request.SchemaSet);
    }

    /// <summary>The serializer runs lazily (on assertion), so its errors must surface as <see cref="EngineErrorException"/> too.</summary>
    private static OutputDocument Wrap(XdmResult result) => new(result.Root, () =>
    {
        try { return result.Serialize(); }
        catch (XPathErrorException ex) { throw new EngineErrorException(ex.ErrorCode, ex.Message); }
    }, result.ResultSequence);
}
