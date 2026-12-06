using Xslt.XPath;

namespace Xslt;

/// <summary>
/// Mutable builder of the immutable <see cref="SecurityPolicy"/>, shared by XSLT, XQuery and schema loading: XML parsing limits, which resources the built-in loaders may read and where
/// <c>xsl:result-document</c> may write. <see cref="Build"/> freezes it, <see cref="ToBuilder"/> and <see cref="From"/> go back.
/// An empty builder is <b>not</b> secure: the property defaults of <c>new SecurityPolicyBuilder()</c> equal <see cref="SecurityPolicy.Legacy"/> (the unrestricted behaviour of a host without a policy). Start from
/// <see cref="Restricted"/> (<c>SecurityPolicyBuilder.Restricted</c>) for untrusted input; <c>XsltCompilerOptions.Security</c> itself starts from <c>Restricted</c>; see docs/security.md.
/// <para><b>Footgun:</b> <c>new XsltCompilerOptions { Security = new SecurityPolicyBuilder { AllowNetwork = true } }</c> replaces the <c>Restricted</c> default by an empty (Legacy) builder with one
/// tweak: no limits, no redaction, <c>xsl:evaluate</c>, <c>fn:transform</c> and result-document files on. Assigning a new builder means taking over every setting; begin with <see cref="Restricted"/> instead.</para>
/// Resolvers and handlers supplied by the host are trusted.
/// </summary>
public sealed class SecurityPolicyBuilder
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

    /// <summary>The remaining read rules of the policy (hosts, ports, private-address block, redirects, <c>MaxBytes</c>, <c>Timeout</c>, <c>Custom</c>). <c>Files</c>, <c>Schemes</c> and <c>BaseDirectories</c> of the value are ignored: <see cref="Build"/> takes them from the builder properties above. Network reads need <c>Hosts</c>.</summary>
    public UriPolicy ReadRules { get => _readExtras; set => _readExtras = value ?? throw new ArgumentNullException(nameof(value)); }
    /// <summary>The remaining write rules of the policy (<c>Overwrite</c>, <c>Custom</c>); <c>Files</c> and <c>BaseDirectories</c> are taken from the builder properties.</summary>
    public UriPolicy WriteRules { get => _writeExtras; set => _writeExtras = value ?? throw new ArgumentNullException(nameof(value)); }

    /// <summary>Resource limits carried into the policy (<see cref="SecurityLimits.MaxEntityCharacters"/> is also mirrored by <see cref="MaxCharactersFromEntities"/>; the other limits are set on this value and enforced as described on <see cref="SecurityLimits"/>).</summary>
    public SecurityLimits Limits { get; set; } = DefaultLimits;
    /// <summary>Enabled capabilities (default: dynamic evaluation and <c>fn:transform</c> on). <c>Network</c>, <c>ExternalDtd</c> and <c>ResultDocumentFiles</c> are derived by <see cref="Build"/>.</summary>
    public SecurityFeatures Features { get; set; } = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform | SecurityFeatures.LoadXQueryModule;
    /// <summary>Message redaction.</summary>
    public SecurityRedaction Redaction { get; set; } = DefaultRedaction;

    // Settings of the policy that this builder has no property of its own for (hosts, ports, redirects, ...), carried through From/Build.
    private UriPolicy _readExtras = DefaultUri;
    private UriPolicy _writeExtras = DefaultUri;
    // Shared immutable defaults: a builder allocates none of them (the records are immutable).
    private static readonly UriPolicy DefaultUri = new();
    private static readonly SecurityLimits DefaultLimits = new();
    private static readonly SecurityRedaction DefaultRedaction = new();
    private SecurityPolicy? _source;   // the policy this builder was created from; returned by Build() while nothing was changed (no allocation)

    /// <summary>The preset <see cref="SecurityPolicy.Permissive"/> as a builder: everything local is allowed, DTDs with external subsets are loaded; the network stays off. For trusted inputs and conformance testing.</summary>
    public static SecurityPolicyBuilder Permissive => From(SecurityPolicy.Permissive);

    /// <summary>The preset <see cref="SecurityPolicy.Restricted"/> as a builder: the secure preset for untrusted stylesheets and documents (the default of <c>XsltCompilerOptions.Security</c>).</summary>
    public static SecurityPolicyBuilder Restricted => From(SecurityPolicy.Restricted);

    /// <summary>The preset <see cref="SecurityPolicy.Legacy"/> as a builder: the behaviour of an unrestricted host (files below the base directories for reading and writing, no limits, dynamic evaluation and <c>fn:transform</c> on).</summary>
    public static SecurityPolicyBuilder Legacy => From(SecurityPolicy.Legacy);

    /// <summary>A builder initialised from <paramref name="policy"/>.</summary>
    /// <param name="policy">The policy whose settings the builder starts with.</param>
    /// <returns>A new builder.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> is <c>null</c>.</exception>
    public static SecurityPolicyBuilder From(SecurityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var o = new SecurityPolicyBuilder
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
            _source = policy,
        };
        foreach (var d in policy.Read.BaseDirectories) o.AllowedDirectories.Add(d);
        foreach (var d in policy.Write.BaseDirectories) o.AllowedOutputDirectories.Add(d);
        return o;
    }

    /// <summary>Freezes the current settings into an immutable policy.</summary>
    public SecurityPolicy Build()
    {
        var features = Features & (SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform | SecurityFeatures.LoadXQueryModule | SecurityFeatures.Environment | SecurityFeatures.ExtensionFunctions);
        if (AllowNetwork) features |= SecurityFeatures.Network;
        if (Dtd == DtdMode.ExternalSubset) features |= SecurityFeatures.ExternalDtd;
        if (ResultDocumentAccess != FileAccessMode.Deny) features |= SecurityFeatures.ResultDocumentFiles;
        var schemes = AllowNetwork ? (_readExtras.AllowsNetwork ? _readExtras.Schemes : UriPolicy.NetworkSchemes) : UriPolicy.FileSchemes;
        if (_source is { } src && Unchanged(src, features, schemes)) return src;
        return new SecurityPolicy
        {
            Dtd = Dtd,
            Read = _readExtras with
            {
                Files = FileAccess,
                Schemes = schemes,
                BaseDirectories = [.. AllowedDirectories],
            },
            Write = _writeExtras with { Files = ResultDocumentAccess, BaseDirectories = [.. AllowedOutputDirectories] },
            Limits = Limits with { MaxEntityCharacters = MaxCharactersFromEntities == 0 ? null : MaxCharactersFromEntities },
            Features = features,
            Redaction = Redaction,
        };
    }

    private bool Unchanged(SecurityPolicy s, SecurityFeatures features, object? schemes) =>
        Dtd == s.Dtd && FileAccess == s.Read.Files && ResultDocumentAccess == s.Write.Files && features == s.Features
        && ReferenceEquals(Limits, s.Limits) && ReferenceEquals(Redaction, s.Redaction)
        && MaxCharactersFromEntities == (s.Limits.MaxEntityCharacters ?? 0)
        && ReferenceEquals(_readExtras, s.Read) && ReferenceEquals(_writeExtras, s.Write)
        && ReferenceEquals(schemes, s.Read.Schemes)
        && AllowedDirectories.SequenceEqual(s.Read.BaseDirectories) && AllowedOutputDirectories.SequenceEqual(s.Write.BaseDirectories);

    /// <summary>An independent builder with the same settings (alias of <see cref="Clone"/>).</summary>
    public SecurityPolicyBuilder ToBuilder() => Clone();

    /// <summary>An independent copy (kept for compatibility; see <see cref="ToBuilder"/>).</summary>
    public SecurityPolicyBuilder Clone()
    {
        var c = new SecurityPolicyBuilder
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
