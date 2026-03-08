namespace Xslt.Transform;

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

/// <summary>
/// Security policy of the processor: XML parsing limits, which resources the built-in loaders may read and where
/// <c>xsl:result-document</c> may write. The defaults are restrictive; see docs/security.md. Resolvers and handlers supplied by the host are trusted.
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

    /// <summary>Everything local is allowed, DTDs with external subsets are loaded; the network stays off. For trusted inputs and conformance testing.</summary>
    public static XsltSecurityOptions Permissive => new()
    {
        Dtd = DtdMode.ExternalSubset,
        FileAccess = FileAccessMode.Unrestricted,
        ResultDocumentAccess = FileAccessMode.Unrestricted,
    };

    /// <summary>An independent copy.</summary>
    public XsltSecurityOptions Clone()
    {
        var c = new XsltSecurityOptions
        {
            Dtd = Dtd, MaxCharactersFromEntities = MaxCharactersFromEntities, FileAccess = FileAccess, AllowNetwork = AllowNetwork,
            ResultDocumentAccess = ResultDocumentAccess,
        };
        foreach (var d in AllowedDirectories) c.AllowedDirectories.Add(d);
        foreach (var d in AllowedOutputDirectories) c.AllowedOutputDirectories.Add(d);
        return c;
    }
}
