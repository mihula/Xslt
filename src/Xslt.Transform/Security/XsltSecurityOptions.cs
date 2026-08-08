using Xslt.XPath.Security;

namespace Xslt.Transform;

/// <summary>
/// Mutable builder of the immutable <see cref="SecurityPolicy"/>: XML parsing limits, which resources the built-in loaders may read and where
/// <c>xsl:result-document</c> may write. <see cref="Build"/> freezes it, <see cref="ToBuilder"/> and <see cref="From"/> go back. The defaults equal
/// <see cref="SecurityPolicy.Legacy"/>; see docs/security.md. Resolvers and handlers supplied by the host are trusted.
/// </summary>
public sealed class XsltSecurityOptions
{
    /// <summary>DOCTYPE handling for every XML input (default <see cref="DtdMode.InternalSubset"/>).</summary>
    public DtdMode Dtd { get; set; } = DtdMode.InternalSubset;
    /// <summary>Maximum number of characters one document may get from entity expansion (default 1 000 000; 0 = unlimited).</summary>
    public long MaxCharactersFromEntities { get; set; } = 1_000_000;
    /// <summary>Read access to local files (default <see cref="FileAccessMode.BaseRelative"/>).</summary>
    public FileAccessMode FileAccess { get; set; } = FileAccessMode.BaseRelative;
    /// <summary>Additional directories readable under <see cref="FileAccessMode.BaseRelative"/>.</summary>
    public IList<string> AllowedDirectories { get; } = [];
    /// <summary>Permit <c>http:</c>/<c>https:</c> reads by the built-in loaders (default false).</summary>
    public bool AllowNetwork { get; set; }
    /// <summary>Where <c>xsl:result-document</c> may write local files when no result-document handler is set (default <see cref="FileAccessMode.BaseRelative"/>).</summary>
    public FileAccessMode ResultDocumentAccess { get; set; } = FileAccessMode.BaseRelative;
    /// <summary>Additional directories writable under <see cref="FileAccessMode.BaseRelative"/>.</summary>
    public IList<string> AllowedOutputDirectories { get; } = [];

    /// <summary>Resource limits carried into the policy (only <see cref="SecurityLimits.MaxEntityCharacters"/> is mirrored by <see cref="MaxCharactersFromEntities"/>; the other limits are not yet enforced).</summary>
    public SecurityLimits Limits { get; set; } = new();
    /// <summary>Enabled capabilities (default: dynamic evaluation and <c>fn:transform</c> on). <c>Network</c>, <c>ExternalDtd</c> and <c>ResultDocumentFiles</c> are derived by <see cref="Build"/>.</summary>
    public SecurityFeatures Features { get; set; } = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform;
    /// <summary>Message redaction.</summary>
    public SecurityRedaction Redaction { get; set; } = new();

    // Settings of the policy that this builder has no property of its own for (hosts, ports, redirects, ...), carried through From/Build.
    private UriPolicy _readExtras = new();
    private UriPolicy _writeExtras = new();

    /// <summary>The preset <see cref="SecurityPolicy.Permissive"/> as a builder: everything local is allowed, DTDs with external subsets are loaded; the network stays off. For trusted inputs and conformance testing.</summary>
    public static XsltSecurityOptions Permissive => From(SecurityPolicy.Permissive);

    /// <summary>A builder initialised from <paramref name="policy"/>.</summary>
    public static XsltSecurityOptions From(SecurityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var o = new XsltSecurityOptions
        {
            Dtd = policy.Dtd,
            MaxCharactersFromEntities = policy.Limits.MaxEntityCharacters ?? 0,
            FileAccess = policy.Read.Files,
            AllowNetwork = policy.Read.AllowsNetwork,
            ResultDocumentAccess = policy.Write.Files,
            Limits = policy.Limits,
            Features = policy.Features,
            Redaction = policy.Redaction,
            _readExtras = policy.Read,
            _writeExtras = policy.Write,
        };
        foreach (var d in policy.Read.BaseDirectories) o.AllowedDirectories.Add(d);
        foreach (var d in policy.Write.BaseDirectories) o.AllowedOutputDirectories.Add(d);
        return o;
    }

    /// <summary>Freezes the current settings into an immutable policy.</summary>
    public SecurityPolicy Build()
    {
        var features = Features & (SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform | SecurityFeatures.Environment | SecurityFeatures.ExtensionFunctions);
        if (AllowNetwork) features |= SecurityFeatures.Network;
        if (Dtd == DtdMode.ExternalSubset) features |= SecurityFeatures.ExternalDtd;
        if (ResultDocumentAccess != FileAccessMode.Deny) features |= SecurityFeatures.ResultDocumentFiles;
        return new SecurityPolicy
        {
            Dtd = Dtd,
            Read = _readExtras with
            {
                Files = FileAccess,
                Schemes = AllowNetwork ? (_readExtras.AllowsNetwork ? _readExtras.Schemes : UriPolicy.NetworkSchemes) : UriPolicy.FileSchemes,
                BaseDirectories = [.. AllowedDirectories],
            },
            Write = _writeExtras with { Files = ResultDocumentAccess, BaseDirectories = [.. AllowedOutputDirectories] },
            Limits = Limits with { MaxEntityCharacters = MaxCharactersFromEntities == 0 ? null : MaxCharactersFromEntities },
            Features = features,
            Redaction = Redaction,
        };
    }

    /// <summary>An independent builder with the same settings (alias of <see cref="Clone"/>).</summary>
    public XsltSecurityOptions ToBuilder() => Clone();

    /// <summary>An independent copy (kept for compatibility; see <see cref="ToBuilder"/>).</summary>
    public XsltSecurityOptions Clone()
    {
        var c = new XsltSecurityOptions
        {
            Dtd = Dtd, MaxCharactersFromEntities = MaxCharactersFromEntities, FileAccess = FileAccess, AllowNetwork = AllowNetwork,
            ResultDocumentAccess = ResultDocumentAccess, Limits = Limits, Features = Features, Redaction = Redaction,
            _readExtras = _readExtras, _writeExtras = _writeExtras,
        };
        foreach (var d in AllowedDirectories) c.AllowedDirectories.Add(d);
        foreach (var d in AllowedOutputDirectories) c.AllowedOutputDirectories.Add(d);
        return c;
    }
}
