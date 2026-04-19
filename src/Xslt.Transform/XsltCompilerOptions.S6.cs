namespace Xslt.Transform;

/// <summary>A package that <see cref="XsltCompilerOptions.PackageResolver"/> offers to an <c>xsl:use-package</c> declaration (XSLT 3.0).</summary>
/// <param name="Name">The package name: the <c>name</c> attribute of its <c>xsl:package</c> element.</param>
/// <param name="Version">The package version (<c>package-version</c>, <c>1</c> when absent); the compiler picks the highest version that matches the declaration.</param>
/// <param name="BaseUri">The base URI of the package source, against which its <c>xsl:include</c> and <c>xsl:import</c> are resolved.</param>
/// <param name="Open">Opens the package source. It is called once for every <c>xsl:use-package</c> that uses the package, because every use is compiled on its own (so that two users can override it differently).</param>
public sealed record XsltPackageSource(string Name, string? Version, Uri BaseUri, Func<Stream> Open);

/// <summary>Compiler options of work package S6 (packages).</summary>
public sealed partial class XsltCompilerOptions
{
    /// <summary>
    /// XSLT 3.0: finds the packages named by <c>xsl:use-package</c>. It receives the package name and returns every available version of the
    /// package (an empty sequence or null when there is none, which is the static error XTSE3000); the compiler selects the highest version
    /// that matches the <c>package-version</c> range of the declaration. Used packages are not looked up through <see cref="StylesheetResolver"/>.
    /// </summary>
    public Func<string, IEnumerable<XsltPackageSource>?>? PackageResolver { get; set; }
}
