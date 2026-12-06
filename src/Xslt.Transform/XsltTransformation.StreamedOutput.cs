using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Serialization;
using Xslt.Transform;

namespace Xslt;

/// <summary>T11: what <see cref="XsltTransformation.TransformTo(TextWriter)"/> did with the principal result.</summary>
public sealed class StreamedTransformResult
{
    /// <summary>True when the principal result was serialized incrementally while the transformation ran (no result tree was built).</summary>
    public bool Streamed { get; internal init; }

    /// <summary>Why the principal result was built in memory and serialized afterwards (identical output), or null when it was streamed.</summary>
    public string? FallbackReason { get; internal init; }
}

public sealed partial class XsltTransformation
{
    private Func<OutputParameters, TextWriter>? _principalWriterFactory;
    private TextWriter? _principalWriter;
    private string? _principalFallback;

    /// <summary>
    /// T11 (docs/streaming-execution.md, section 9): receives the secondary results (<c>xsl:result-document</c>) of the run as they are produced, when
    /// <see cref="XsltCompilerOptions.EnableStreaming"/> is on and the result's serialization parameters are eligible. Gets the absolute URI and the
    /// serialization parameters; returns the writer to serialize into (disposed by the transformation when the result is complete), or null to handle
    /// the result as before (<see cref="ResultDocumentHandler"/>, or the file system for a <c>file:</c> URI). Without this property, an eligible
    /// result for a <c>file:</c> URI is still written to the file incrementally when no <see cref="ResultDocumentHandler"/> is set.
    /// </summary>
    public Func<Uri, Xslt.SerializationParameters, TextWriter?>? ResultDocumentWriter { get; set; }

    /// <summary>
    /// Runs the transformation and writes the principal result to <paramref name="writer"/> with the stylesheet's serialization parameters. With
    /// <see cref="XsltCompilerOptions.EnableStreaming"/> on and an eligible output definition the result is serialized while the transformation runs
    /// and no result tree is built (memory stays bounded for a large result); otherwise the result is built and serialized afterwards, with the same
    /// characters. A dynamic error after output has started leaves the part already written in the writer (the in-memory path writes nothing).
    /// The writer is flushed, not closed. Existing overloads are unchanged.
    /// </summary>
    /// <param name="writer">The writer that receives the serialized principal result.</param>
    /// <returns>A description of how the principal result was produced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <c>null</c>.</exception>
    /// <exception cref="XsltDynamicException">A dynamic error occurred.</exception>
    public StreamedTransformResult TransformTo(TextWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        return TransformToCore(_ => writer, false);
    }

    /// <summary>
    /// Like <see cref="TransformTo(TextWriter)"/>, encoding the result into <paramref name="stream"/> with the <c>encoding</c> of the serialization
    /// parameters (UTF-8 without byte order mark by default). The stream is flushed, not closed.
    /// </summary>
    /// <param name="stream">The stream that receives the encoded principal result.</param>
    /// <returns>A description of how the principal result was produced.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <c>null</c>.</exception>
    /// <exception cref="XsltDynamicException">A dynamic error occurred.</exception>
    public StreamedTransformResult TransformTo(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        return TransformToCore(p => new StreamWriter(stream, StreamEncoding(p), 1 << 16, leaveOpen: true), true);
    }

    /// <summary>The byte encoding of <see cref="TransformTo(Stream)"/>: the <c>encoding</c> parameter; UTF-8 (also when named) without a byte order mark, which only <c>byte-order-mark</c> adds.</summary>
    private static System.Text.Encoding StreamEncoding(OutputParameters p) =>
        p.Encoding.Trim().Equals("UTF-8", StringComparison.OrdinalIgnoreCase) ? new System.Text.UTF8Encoding(false) : ResultDocumentInstruction.EncodingOf(p);

    private StreamedTransformResult TransformToCore(Func<OutputParameters, TextWriter> factory, bool owned)
    {
        _principalWriterFactory = factory; _principalWriter = null; _principalFallback = null;
        try
        {
            var result = OnLargeStack(Run);
            if (!result.IsStreamed)
            {
                _principalWriter ??= factory(result.Output);
                result.Serialize(_principalWriter);
            }
            _principalWriter?.Flush();
            return new StreamedTransformResult { Streamed = result.IsStreamed, FallbackReason = result.IsStreamed ? null : _principalFallback ?? "result-not-built-as-tree" };
        }
        finally
        {
            if (owned) _principalWriter?.Dispose();
            _principalWriterFactory = null; _principalWriter = null;
        }
    }

    /// <summary>The sink of the principal result: the streaming sink when the host asked for streamed output and the output definition is eligible, otherwise the usual one.</summary>
    private IFinalResultSink CreatePrincipalSink(StylesheetModel model, OutputParameters output)
    {
        bool v30 = model.ProcessorVersion == XsltProcessorVersion.Xslt30;
        if (_principalWriterFactory is { } factory)
        {
            if (!v30 || !model.StreamingExecution) _principalFallback = "streaming-execution-off";
            else if (!StreamingResultSink.Eligibility(output, out var reason)) _principalFallback = reason;
            else return new GuardedFinalSink(new StreamingResultSink(() => _principalWriter ??= factory(output), output), output.ItemSeparator);
        }
        return FinalSinks.Create(output, null, v30, model.SchemaAware);
    }

    /// <summary>The opener of a secondary result that can be serialized incrementally, or null (build the tree, then <see cref="ResultDocumentHandler"/> or the file).</summary>
    internal Func<TextWriter>? StreamingResultDocumentOpener(Transform.Runtime.RunState run, Uri uri, OutputParameters p, bool v30)
    {
        if (!v30 || !run.Model.StreamingExecution || !StreamingResultSink.Eligibility(p, out _)) return null;
        if (ResultDocumentWriter is { } rdw && rdw(uri, ItemSerialization.ToSer31(p)) is { } writer) return () => writer;
        if (ResultDocumentHandler != null || !uri.IsFile) return null;
        if (run.Access.DenyWrite(uri) is { } reason) throw new XsltDynamicException("XSEC0001", $"Access denied: {reason}");
        return () => ResultDocumentInstruction.OpenFile(uri, p, run.Access);
    }
}
