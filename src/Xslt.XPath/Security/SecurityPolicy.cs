using Xslt.XPath.Security;
namespace Xslt.XPath;

/// <summary>How a DOCTYPE in a stylesheet, source or <c>document()</c> input is handled.</summary>
public enum DtdMode
{
    /// <summary>A DOCTYPE is an error.</summary>
    Prohibit,
    /// <summary>The internal subset is processed (entities, ID attributes); external DTD subsets and external entities are never loaded. The default.</summary>
    InternalSubset,
    /// <summary>External DTD subsets and external entities are loaded, subject to the file and network policy.</summary>
    ExternalSubset,
}

/// <summary>Which local files may be read or written.</summary>
public enum FileAccessMode
{
    /// <summary>No access.</summary>
    Deny,
    /// <summary>Only below the base directories (see docs/security.md) and the explicitly allowed directories. The default.</summary>
    BaseRelative,
    /// <summary>Any local path.</summary>
    Unrestricted,
}

/// <summary>Capabilities the policy can switch on or off as a whole. The members <see cref="Network"/>, <see cref="ExternalDtd"/> and <see cref="ResultDocumentFiles"/> mirror other settings and are kept consistent by the builder.</summary>
[Flags]
public enum SecurityFeatures
{
    /// <summary>Nothing enabled.</summary>
    None = 0,
    /// <summary><c>xsl:evaluate</c>.</summary>
    DynamicEvaluation = 1,
    /// <summary><c>fn:transform</c>.</summary>
    FnTransform = 2,
    /// <summary>Network reads (derived from <see cref="UriPolicy.Schemes"/> by the builder).</summary>
    Network = 4,
    /// <summary>External DTD subsets and entities (derived from <see cref="SecurityPolicy.Dtd"/> by the builder).</summary>
    ExternalDtd = 8,
    /// <summary>Writing <c>xsl:result-document</c> files (derived from <see cref="SecurityPolicy.Write"/> by the builder).</summary>
    ResultDocumentFiles = 16,
    /// <summary>Reserved: the policy carries the flag but the engine does not read it. <c>fn:environment-variable</c> is controlled by the host's environment hook, which supplies no variables by default.</summary>
    Environment = 32,
    /// <summary>Reserved: the policy carries the flag but the engine does not read it. Host extension functions are exposed by registering a set (docs/extension-functions.md); no set, or an empty one, exposes nothing.</summary>
    ExtensionFunctions = 64,
    /// <summary><c>fn:load-xquery-module</c> (dynamic code: it compiles and runs query text found at run time). Off in <see cref="SecurityPolicy.Restricted"/>.</summary>
    LoadXQueryModule = 128,
}

/// <summary>Rules for reading or writing resources by URI. Immutable; <c>with</c> creates a modified copy. Every setting is enforced by the built-in loaders (see docs/security.md).</summary>
public sealed record UriPolicy
{
    internal static readonly IReadOnlyList<string> FileSchemes = ["file"];
    internal static readonly IReadOnlyList<string> NetworkSchemes = ["file", "http", "https"];

    /// <summary>Local file access mode.</summary>
    public FileAccessMode Files { get; init; } = FileAccessMode.BaseRelative;
    /// <summary>Schemes the built-in loaders may handle (default <c>file</c>; <c>http</c>/<c>https</c> mean network access).</summary>
    public IReadOnlyList<string> Schemes { get; init; } = FileSchemes;
    /// <summary>Allowed hosts for network access, exact or <c>*.suffix</c> (<c>*.example.com</c> matches subdomains, not <c>example.com</c>). Empty: no host is allowed, so enabling the network schemes alone reads nothing.</summary>
    public IReadOnlyList<string> Hosts { get; init; } = [];
    /// <summary>Allowed ports for network access; empty means the scheme default only.</summary>
    public IReadOnlyList<int> Ports { get; init; } = [];
    /// <summary>Extra directories accessible under <see cref="FileAccessMode.BaseRelative"/>.</summary>
    public IReadOnlyList<string> BaseDirectories { get; init; } = [];
    /// <summary>Block loopback, link-local, private, multicast and metadata addresses; checked after DNS resolution on the address actually connected. Set false for intranet or local test servers.</summary>
    public bool DenyPrivateAddresses { get; init; } = true;
    /// <summary>Maximum redirect hops, 0 = none; every hop is checked against the rules again.</summary>
    public int MaxRedirects { get; init; } = 3;
    /// <summary>Maximum bytes read from one network resource.</summary>
    public long MaxBytes { get; init; } = 50L * 1024 * 1024;
    /// <summary>Timeout of one network read, including redirects and the body.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
    /// <summary>Allow a redirect to another host (it must pass the host allow-list as well). Default false: same host only.</summary>
    public bool FollowCrossHostRedirects { get; init; }
    /// <summary>Writing only: replace an existing file. Default true (the behaviour before SEC7); <see cref="SecurityPolicy.Restricted"/> sets false (an existing file is never overwritten).</summary>
    public bool Overwrite { get; init; } = true;
    /// <summary>Optional extra rule evaluated last; returning false denies. It can only narrow the other rules.</summary>
    public Func<Uri, bool>? Custom { get; init; }

    /// <summary>True when <see cref="Schemes"/> contains <c>http</c> or <c>https</c>.</summary>
    public bool AllowsNetwork
    {
        get
        {
            foreach (var s in Schemes) if (s is "http" or "https") return true;
            return false;
        }
    }

    /// <summary>
    /// Value equality: two policies built separately with the same settings are equal. The lists (<see cref="Schemes"/>, <see cref="Hosts"/>, <see cref="Ports"/>, <see cref="BaseDirectories"/>) compare element by element
    /// in order (host and directory names exactly as written), <see cref="Custom"/> by delegate equality (the same method and target); the record's generated equality would compare the list objects by reference.
    /// </summary>
    public bool Equals(UriPolicy? other) =>
        other is not null
        && Files == other.Files && DenyPrivateAddresses == other.DenyPrivateAddresses && MaxRedirects == other.MaxRedirects && MaxBytes == other.MaxBytes
        && Timeout == other.Timeout && FollowCrossHostRedirects == other.FollowCrossHostRedirects && Overwrite == other.Overwrite
        && Equals(Custom, other.Custom)
        && Schemes.SequenceEqual(other.Schemes, StringComparer.Ordinal) && Hosts.SequenceEqual(other.Hosts, StringComparer.Ordinal)
        && Ports.SequenceEqual(other.Ports) && BaseDirectories.SequenceEqual(other.BaseDirectories, StringComparer.Ordinal);

    /// <inheritdoc cref="Equals(UriPolicy?)"/>
    public override int GetHashCode()
    {
        var h = new HashCode();
        h.Add(Files); h.Add(DenyPrivateAddresses); h.Add(MaxRedirects); h.Add(MaxBytes); h.Add(Timeout); h.Add(FollowCrossHostRedirects); h.Add(Overwrite); h.Add(Custom);
        foreach (var s in Schemes) h.Add(s, StringComparer.Ordinal);
        foreach (var s in Hosts) h.Add(s, StringComparer.Ordinal);
        foreach (var p in Ports) h.Add(p);
        foreach (var s in BaseDirectories) h.Add(s, StringComparer.Ordinal);
        return h.ToHashCode();
    }
}

/// <summary>Resource limits; null means unlimited. Every limit is enforced (see docs/security.md, "Resource limits" and "Execution budget"); a limit that is exceeded raises XSEC0002, except <see cref="MaxSteps"/> and <see cref="WallClockTimeout"/> (XSEC0003) and <see cref="RegexMatchTimeout"/> (XSEC0006).</summary>
public sealed record SecurityLimits
{
    /// <summary>Characters one document may get from entity expansion.</summary>
    public long? MaxEntityCharacters { get; init; } = 1_000_000;
    /// <summary>Nesting depth of expressions and stylesheet elements. The XSLT compiler enforces the smaller of this and <c>XsltCompilerOptions.MaxExpressionDepth</c>; XPath and XQuery compilation take the depth from <c>StaticContext.WithMaxExpressionDepth</c>, not from the policy.</summary>
    public int? MaxExpressionDepth { get; init; }
    /// <summary>Depth of template and function recursion (enforced by the execution budget; exceeding it is XSEC0002).</summary>
    public int? MaxRecursionDepth { get; init; }
    /// <summary>Nodes per document and run (enforced for loaded documents, constructed trees and parsed text; exceeding it is XSEC0002).</summary>
    public long? MaxNodes { get; init; }
    /// <summary>Characters of output per run (enforced by SEC5).</summary>
    public long? MaxOutputCharacters { get; init; }
    /// <summary>Length of a string (enforced by SEC5).</summary>
    public long? MaxStringLength { get; init; }
    /// <summary>Length of a sequence (enforced by SEC5).</summary>
    public long? MaxSequenceLength { get; init; }
    /// <summary>Bytes of one input document (enforced when a resource is opened and for XML text given to <c>fn:parse-xml</c>; exceeding it is XSEC0002).</summary>
    public long? MaxDocumentBytes { get; init; }
    /// <summary>Regular expression match timeout (enforced by SEC5).</summary>
    public TimeSpan? RegexMatchTimeout { get; init; }
    /// <summary>Evaluation steps (enforced since SEC6).</summary>
    public long? MaxSteps { get; init; }
    /// <summary>Wall-clock time of a run (enforced since SEC6).</summary>
    public TimeSpan? WallClockTimeout { get; init; }
    /// <summary>Number of <c>xsl:message</c> outputs (and extension-function messages) per run; exceeding it is XSEC0002 (enforced since SEC9).</summary>
    public long? MaxMessages { get; init; }
    /// <summary>Total characters of message text per run; exceeding it is XSEC0002 (enforced since SEC9).</summary>
    public long? MaxMessageCharacters { get; init; }
    /// <summary>Nesting depth of <c>fn:transform</c> runs inside one another; exceeding it is XSEC0002 (enforced since SEC9). Each nested run is a thread with a large stack, so a stylesheet that transforms itself must be bounded.</summary>
    public int? MaxNestedTransforms { get; init; }
    /// <summary>Number of stylesheet modules one compilation may load (the principal module plus every <c>xsl:include</c> and <c>xsl:import</c>, each occurrence counted, so a module included twice counts twice); exceeding it is XSEC0002 (SECTEST1-F4). A module that two others both include is legal and its declarations are repeated, so an include "diamond" of depth n loads 2^n modules; this limit bounds it. <see cref="SecurityPolicy.Restricted"/> sets 1 000; <see cref="SecurityPolicy.Legacy"/> and <see cref="SecurityPolicy.Permissive"/> leave it unset.</summary>
    public int? MaxModuleCount { get; init; }

    /// <summary>
    /// True when any limit other than the entity cap is set. Only then do the copies that <see cref="Xslt.XPath.DynamicContext"/> makes (focus, variables,
    /// function bodies) carry the policy: a copy costs a side-table entry, which the default path (no such limit) must not pay.
    /// </summary>
    internal bool HasEvaluationLimits =>
        MaxExpressionDepth != null || MaxRecursionDepth != null || MaxNodes != null || MaxOutputCharacters != null || MaxStringLength != null
        || MaxSequenceLength != null || MaxDocumentBytes != null || RegexMatchTimeout != null || MaxSteps != null || WallClockTimeout != null;
}

/// <summary>What error messages may reveal.</summary>
public sealed record SecurityRedaction
{
    /// <summary>Replace absolute host paths in error messages, warnings and <c>xsl:message</c> text that leave the engine (enforced since SEC9, see docs/security.md).</summary>
    public bool RedactPaths { get; init; }
}

/// <summary>
/// Immutable security policy shared by XPath, XQuery and XSLT: DTD handling, what the built-in loaders may read and write, resource limits,
/// feature switches and message redaction. Build one with <c>SecurityPolicyBuilder.Build()</c> or take a preset: <see cref="Restricted"/> (secure),
/// <see cref="Permissive"/> (trusted input, conformance runners) and <see cref="Legacy"/> (the behaviour before the policy existed). See docs/security.md.
/// </summary>
public sealed record SecurityPolicy
{
    private const SecurityFeatures LegacyFeatures = SecurityFeatures.DynamicEvaluation | SecurityFeatures.FnTransform | SecurityFeatures.ResultDocumentFiles | SecurityFeatures.LoadXQueryModule;

    /// <summary>DOCTYPE handling for every XML input.</summary>
    public DtdMode Dtd { get; init; } = DtdMode.InternalSubset;
    /// <summary>Rules for reading.</summary>
    public UriPolicy Read { get; init; } = new();
    /// <summary>Rules for writing result documents.</summary>
    public UriPolicy Write { get; init; } = new();
    /// <summary>Resource limits.</summary>
    public SecurityLimits Limits { get; init; } = new();
    /// <summary>Enabled capabilities.</summary>
    public SecurityFeatures Features { get; init; } = LegacyFeatures;
    /// <summary>Message redaction.</summary>
    public SecurityRedaction Redaction { get; init; } = new();

    /// <summary>
    /// The intersection of this policy and <paramref name="other"/>: the result allows only what both allow (the more restrictive file mode, the smaller limit, the features both
    /// enable, the intersection of schemes, hosts, ports and directories, path redaction if either asks). A nested run (<c>fn:transform</c>) uses the policy of its caller
    /// narrowed by anything it brings of its own, so it can never widen it. Returns <c>this</c> when <paramref name="other"/> is the same object.
    /// </summary>
    public SecurityPolicy NarrowedBy(SecurityPolicy other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (ReferenceEquals(this, other)) return this;
        return new SecurityPolicy
        {
            Dtd = (DtdMode)Math.Min((int)Dtd, (int)other.Dtd),
            Read = PolicyNarrowing.Narrow(Read, other.Read),
            Write = PolicyNarrowing.Narrow(Write, other.Write),
            Limits = PolicyNarrowing.Narrow(Limits, other.Limits),
            Features = Features & other.Features,
            Redaction = new SecurityRedaction { RedactPaths = Redaction.RedactPaths || other.Redaction.RedactPaths },
        };
    }

    /// <summary>The behaviour before the policy existed (the defaults of <c>new SecurityPolicyBuilder()</c>): internal DTD subset, files below the base directories for reading and writing, no network, no limits except the 1 000 000 entity characters, dynamic evaluation on.</summary>
    public static SecurityPolicy Legacy { get; } = new();

    /// <summary>Secure preset for untrusted stylesheets and documents: internal DTD subset, reads below the base directories without network, no result-document files, <c>xsl:evaluate</c> and <c>fn:transform</c> off, limits set (enforced progressively by SEC5 to SEC10), paths redacted.</summary>
    public static SecurityPolicy Restricted { get; } = new()
    {
        Dtd = DtdMode.InternalSubset,
        Read = new UriPolicy { Files = FileAccessMode.BaseRelative },
        Write = new UriPolicy { Files = FileAccessMode.Deny, Overwrite = false },
        Limits = new SecurityLimits
        {
            MaxEntityCharacters = 1_000_000, MaxExpressionDepth = 500, MaxRecursionDepth = 2000, MaxNodes = 10_000_000,
            MaxOutputCharacters = 100_000_000, RegexMatchTimeout = TimeSpan.FromSeconds(2),
            MaxSteps = 100_000_000, WallClockTimeout = TimeSpan.FromMinutes(5), MaxStringLength = 100_000_000, MaxSequenceLength = 10_000_000,   // S1 (brief 3, step 5)
            MaxMessages = 10_000, MaxMessageCharacters = 10_000_000, MaxNestedTransforms = 8, MaxModuleCount = 1000,
        },
        Features = SecurityFeatures.None,
        Redaction = new SecurityRedaction { RedactPaths = true },
    };

    /// <summary>Trusted input and conformance testing: external DTD subsets, any local file for reading and writing, dynamic evaluation on, no limits except the entity cap; the network stays off.</summary>
    public static SecurityPolicy Permissive { get; } = new()
    {
        Dtd = DtdMode.ExternalSubset,
        Read = new UriPolicy { Files = FileAccessMode.Unrestricted },
        Write = new UriPolicy { Files = FileAccessMode.Unrestricted },
        Features = LegacyFeatures | SecurityFeatures.ExternalDtd,
    };
}
