using Xslt.Transform.Compilation;

namespace Xslt.Transform;

/// <summary>A compiled stylesheet. Immutable and safe to share between threads; each run uses its own <see cref="XsltTransformation"/>.</summary>
public sealed class XsltExecutable
{
    internal StylesheetModel Model { get; }

    internal XPath.Security.SecurityPolicy Policy { get; }
    internal string? BaseUri { get; }
    /// <summary>The options the stylesheet was compiled with (the package resolver, for fn:transform), when known.</summary>
    internal XsltCompilerOptions? Options { get; init; }
    internal bool HasDefaultInitialTemplate => Model.NamedTemplates.ContainsKey(new Xslt.XPath.Xdm.QName(XsltNs.Uri, "initial-template", "xsl"));

    internal XsltExecutable(StylesheetModel model, XPath.Security.SecurityPolicy policy, string? baseUri) { Model = model; Policy = policy; BaseUri = baseUri; }

    private StreamabilityReport? _streamability;

    /// <summary>
    /// The streamability verdicts of this stylesheet's constructs (XSLT 3.0): which template rules of streamable modes, accumulators and <c>xsl:source-document</c>
    /// instructions the analysis accepts. Empty unless the stylesheet was compiled at XSLT 3.0 with <see cref="XsltCompilerOptions.StreamabilityAnalysis"/> or
    /// <see cref="XsltCompilerOptions.StreamingExecution"/> set; with only the latter nothing is thrown for a rejected construct, the report says so.
    /// </summary>
    public StreamabilityReport Streamability => _streamability ??= StreamabilityReport.From(Model.Streamability);

    /// <summary>Creates the per-run state (cheap).</summary>
    public XsltTransformation CreateTransformation() => new(this);
}
