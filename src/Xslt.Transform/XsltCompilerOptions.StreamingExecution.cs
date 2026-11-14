namespace Xslt.Transform;

/// <summary>Compiler options of work package E2 (streaming execution).</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: allow streamable constructs to be executed through the streaming cursor instead of in memory (docs/streaming-execution.md).
    /// Turning it on runs the streamability analysis in advisory mode when <see cref="EnableStreamabilityAnalysis"/> is off: the per-construct result is recorded
    /// but XTSE3430 is never thrown, so compile-time verdicts do not change. The default is false; the option is ignored when
    /// <see cref="ProcessorVersion"/> is <see cref="XsltProcessorVersion.Xslt20"/>.
    /// </summary>
    public bool EnableStreaming { get; set; }
}
