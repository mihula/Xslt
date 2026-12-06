using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler option "must stream or fail".</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: reject at compile time a stylesheet with a streamable construct that would silently run in memory instead of on the streaming cursor. Turning it on
    /// also turns on <see cref="EnableStreaming"/>. Compilation fails with an <see cref="XsltStaticException"/> with the code <c>XSTR0001</c> whose message lists
    /// every such construct with its line and the reason, the same entries as <see cref="XsltExecutable.Streamability"/> (<see cref="StreamabilityEntry.Execution"/>).
    /// Streamable constructs are <c>xsl:source-document streamable="yes"</c>, template rules of streamable modes, streamable accumulators and streamable attribute sets;
    /// of these only a source-document whose body has a shape the executor knows, and the template rules its <c>apply-templates</c> reaches, run on the cursor
    /// today. A stylesheet without a streamable construct compiles (nothing falls back). The check is static and judges the best case: a run can still fall back
    /// for a reason only the run knows (see <see cref="XsltTransformation.StreamingStatistics"/>). Only the principal package is checked. The default is false; ignored when
    /// <see cref="ProcessorVersion"/> is <see cref="XsltProcessorVersion.Xslt20"/>.
    /// </summary>
    public bool RequireStreamedExecution { get; set; }
}
