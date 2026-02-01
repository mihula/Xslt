using Xslt.Transform.Compilation;

namespace Xslt.Transform;

/// <summary>Options for <see cref="XsltCompiler"/>.</summary>
public sealed class XsltCompilerOptions
{
    /// <summary>
    /// Opens a stylesheet module referenced by <c>xsl:include</c> / <c>xsl:import</c> (absolute URI). Return null when the
    /// resource cannot be retrieved (XTSE0165). Default: <c>file:</c> URIs are read from the file system, everything else fails.
    /// </summary>
    public Func<Uri, Stream?>? StylesheetResolver { get; set; }

    /// <summary>Values of static parameters (<c>xsl:param static="yes"</c>), known at compile time. Consumed by <c>use-when</c> and static variables (WP-B8).</summary>
    public IDictionary<Xslt.XPath.Xdm.QName, Xslt.XPath.Xdm.ISequence> StaticParameters { get; } = new Dictionary<Xslt.XPath.Xdm.QName, Xslt.XPath.Xdm.ISequence>();
}

/// <summary>Compiles a stylesheet into an immutable, thread-safe <see cref="XsltExecutable"/>.</summary>
public sealed class XsltCompiler
{
    private readonly XsltCompilerOptions _options;

    public XsltCompiler(XsltCompilerOptions? options = null) { _options = options ?? new XsltCompilerOptions(); }

    /// <summary>Compiles the principal stylesheet module. Static errors raise <see cref="XsltStaticException"/> (XTSE*, XPST*).</summary>
    public XsltExecutable Compile(Uri baseUri, Stream stylesheet)
    {
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentNullException.ThrowIfNull(stylesheet);
        var model = new StylesheetCompiler(_options).Compile(baseUri, stylesheet);
        return new XsltExecutable(model);
    }
}
