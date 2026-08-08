using Xslt.XPath.Security;
using Xslt.Transform.Runtime;
using Xslt.Transform.Security;

namespace Xslt.Transform;

public sealed partial class XsltTransformation
{
    /// <summary>
    /// T3 (streaming execution, see docs/streaming-execution.md): opens the source of an <c>xsl:source-document</c> as a stream. Receives the absolute URI
    /// (fragment removed) and returns a new readable stream per call (each streamed instruction of the body reads the source on its own), or null
    /// when the source cannot be streamed, which makes the instruction run in memory. The stream must deliver the same content as
    /// <see cref="DocumentResolver"/> would build the document from. Null (the default): without a <see cref="DocumentResolver"/> the built-in file loader
    /// is used (same security policy as the in-memory load), with one the streamed path is not used, because the host document cannot be streamed.
    /// Only consulted when <see cref="XsltCompilerOptions.StreamingExecution"/> is on.
    /// </summary>
    public Func<string, Stream?>? StreamResolver { get; set; }

    internal Stream? OpenStreamSource(RunState run, string absoluteUri)
    {
        if (StreamResolver is { } resolver) return resolver(absoluteUri);
        if (DocumentResolver != null) return null;
        if (!Uri.TryCreate(absoluteUri, UriKind.Absolute, out var uri) || !uri.IsFile) return null;
        try { return run.Access.Open(uri); }
        catch (AccessDeniedException) { return null; }
    }
}
