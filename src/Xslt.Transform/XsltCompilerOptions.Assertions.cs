using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler options for assertions.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: when true, <c>xsl:assert</c> is evaluated and a false assertion is the dynamic error XTMM9001 (or the QName of its
    /// <c>error-code</c>); when false (the default) assertions are ignored. Has no effect in XSLT 2.0 mode, where <c>xsl:assert</c> does not exist.
    /// </summary>
    public bool EnableAssertions { get; set; }
}
