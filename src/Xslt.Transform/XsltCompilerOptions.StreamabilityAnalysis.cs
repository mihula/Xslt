using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler options of the streamability analysis.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: run the streamability analysis (XSLT 3.0 chapter 19) at compile time and report a construct that is declared streamable
    /// (<c>xsl:mode streamable="yes"</c>, <c>xsl:accumulator</c>, <c>xsl:function streamability</c>, <c>xsl:source-document streamable="yes"</c>, ...)
    /// but is not guaranteed-streamable as the static error XTSE3430. The analysis changes nothing at run time (streamable code still runs in
    /// memory). The default is false; the option is ignored when <see cref="ProcessorVersion"/> is <see cref="XsltProcessorVersion.Xslt20"/>.
    /// A doubtful construct is accepted, never rejected.
    /// </summary>
    public bool EnableStreamabilityAnalysis { get; set; }
}
