using Xslt.Transform;

namespace Xslt;

/// <summary>Compiler options for package version selection.</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: which of several matching versions of a used package the compiler picks. The specification leaves this to the processor
    /// (the conformance suite's <c>package_version_resolution</c> dependency); the default is the highest version.
    /// </summary>
    public PackageVersionSelection PackageVersionSelection { get; set; } = PackageVersionSelection.Highest;

    /// <summary>
    /// XSLT 3.0: false switches <c>xsl:evaluate</c> off (a security setting; XSLT 3.0 section 10.4): evaluating the instruction is the dynamic
    /// error XTDE3175 and <c>system-property('xsl:supports-dynamic-evaluation')</c> is "no". The default is true.
    /// </summary>
    public bool AllowDynamicEvaluation { get; set; } = true;
}

/// <summary>The version that <see cref="XsltCompilerOptions.PackageVersionSelection"/> selects among the matching versions of a package.</summary>
public enum PackageVersionSelection
{
    /// <summary>The highest matching version.</summary>
    Highest,
    /// <summary>The lowest matching version.</summary>
    Lowest,
}
