namespace XsltRunner;

/// <summary>
/// The single place that decides which engine the runner drives. Today this is the stub. When <c>src/Xslt.Transform</c> lands:
/// add a ProjectReference to it in XsltRunner.csproj, write a small <c>RealEngine : IXsltEngine</c> class here that
/// (1) compiles <c>request.Stylesheet</c> with <c>new XsltCompiler().Compile(request.StylesheetUri, new MemoryStream(request.Stylesheet))</c>,
/// (2) copies the request fields onto <c>CreateTransformation()</c> (InitialContextItem, InitialMode, InitialTemplate, Parameters,
/// DocumentResolver, UnparsedTextResolver, ResultDocumentHandler, MessageHandler),
/// (3) maps XsltStaticException / XsltDynamicException to <see cref="EngineErrorException"/> (code + IsStatic), and
/// (4) wraps the XdmResult as an <see cref="OutputDocument"/> (tree + serializer), then return it from <see cref="Create"/>.
/// </summary>
public static class EngineBinding
{
    public static IXsltEngine Create() => new StubEngine();
}
