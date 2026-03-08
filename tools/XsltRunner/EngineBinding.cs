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
    public static IXsltEngine Create(bool stub = false) => stub ? new StubEngine() : new RealEngine();
}

/// <summary>Adapter from <see cref="TransformRequest"/> onto the <c>Xslt.Transform</c> public API, mapping its exceptions to the runner's error model.</summary>
public sealed class RealEngine : IXsltEngine
{
    public string Name => "Xslt.Transform";

    /// <summary>Marker the engine puts into the message of a construct it does not implement (so far reported as XTSE0010).</summary>
    private const string NotImplementedMarker = "not implemented";

    public OutputDocument Run(TransformRequest request)
    {
        try
        {
            // The conformance suite reads arbitrary local files and external DTDs: opt in to the permissive security policy.
            var options = new XsltCompilerOptions { Security = XsltSecurityOptions.Permissive, OnMultipleMatch = request.FailOnMultipleMatch ? MultipleMatchPolicy.Fail : MultipleMatchPolicy.UseLast };
            foreach (var (name, value) in request.StaticParameters) options.StaticParameters[name] = value;
            var executable = new XsltCompiler(options).Compile(request.StylesheetUri, new MemoryStream(request.Stylesheet));

            var t = executable.CreateTransformation();
            t.Security = XsltSecurityOptions.Permissive;
            t.InitialContextItem = request.InitialContextItem;
            t.InitialMatchSelection = request.InitialMatchSelection;
            t.InitialMode = request.InitialMode;
            t.InitialTemplate = request.InitialTemplate;
            foreach (var (name, value) in request.StaticParameters) t.Parameters[name] = value;
            foreach (var (name, value) in request.Parameters) t.Parameters[name] = value;
            foreach (var (name, value) in request.TemplateParameters) t.TemplateParameters[name] = value;
            foreach (var (name, value) in request.TunnelParameters) t.TunnelParameters[name] = value;
            t.DocumentResolver = request.DocumentResolver;
            t.UnparsedTextResolver = request.UnparsedTextResolver;
            t.CollectionResolver = request.CollectionResolver;
            t.BaseOutputUri = request.BaseOutputUri;
            t.MessageHandler = request.MessageHandler;
            if (request.ResultDocumentHandler is { } handler)
                t.ResultDocumentHandler = (uri, result) => handler(uri, Wrap(result));

            return Wrap(t.Transform());
        }
        catch (XPathErrorException ex)
        {
            if (ex.Message.Contains(NotImplementedMarker, StringComparison.Ordinal))
                throw new EngineNotImplementedException(ex.Message);
            throw new EngineErrorException(ex.ErrorCode, ex.Message, ex is XsltStaticException or XPathStaticException);
        }
    }

    /// <summary>The serializer runs lazily (on assertion), so its errors must surface as <see cref="EngineErrorException"/> too.</summary>
    private static OutputDocument Wrap(XdmResult result) => new(result.Root, () =>
    {
        try { return result.Serialize(); }
        catch (XPathErrorException ex) { throw new EngineErrorException(ex.ErrorCode, ex.Message); }
    });
}
