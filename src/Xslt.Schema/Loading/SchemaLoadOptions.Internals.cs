using System.Xml;
using System.Xml.Linq;
using Xslt.XPath;
using Xslt.XPath.Security;

namespace Xslt.Schema;

/// <summary>
/// Reads schema documents under a <see cref="SchemaSecurityOptions"/> policy: the decisions and the reads are those of <see cref="AccessScope"/> (the mechanism of
/// <c>xsl:import-schema</c>): links and junctions resolved, the file re-checked after open, the network only through the guarded fetcher with a host allow-list.
/// </summary>
internal sealed class SchemaAccess(SchemaSecurityOptions options)
{
    public SchemaSecurityOptions Options { get; } = options;

    private readonly SecurityPolicy _policy = ToPolicy(options);
    private readonly Dictionary<string, AccessScope> _scopes = [];

    private static SecurityPolicy ToPolicy(SchemaSecurityOptions o)
    {
        var files = o.FileAccess;
        return new SecurityPolicy
        {
            Dtd = o.Dtd == DtdMode.Prohibit ? DtdMode.Prohibit : DtdMode.InternalSubset, // ExternalSubset is not honoured by the schema loader
            Read = new UriPolicy
            {
                Files = files,
                Schemes = o.AllowNetwork ? UriPolicy.NetworkSchemes : UriPolicy.FileSchemes,
                Hosts = o.AllowedHosts.ToArray(),
                BaseDirectories = o.AllowedDirectories.ToArray(),
            },
            Write = new UriPolicy { Files = FileAccessMode.Deny, Overwrite = false },
            Limits = new SecurityLimits { MaxEntityCharacters = o.MaxCharactersFromEntities },
            Redaction = new SecurityRedaction { RedactPaths = o.RedactPaths },
        };
    }

    public XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = Options.Dtd == DtdMode.Prohibit ? DtdProcessing.Prohibit : DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = Options.MaxCharactersFromEntities,
        CloseInput = true,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    /// <summary>The scope for a read by a document at <paramref name="referrer"/>: the directories of the referrer, of the root documents and the allowed directories.</summary>
    public AccessScope ScopeFor(Uri? referrer, IReadOnlyList<Uri> roots)
    {
        string key = (referrer?.AbsoluteUri ?? "") + "|" + roots.Count;
        if (_scopes.TryGetValue(key, out var scope)) return scope;
        var bases = new List<string?>(roots.Count + 1) { referrer?.AbsoluteUri };
        foreach (var r in roots) bases.Add(r.AbsoluteUri);
        return _scopes[key] = new AccessScope(_policy, bases);
    }

    /// <summary><paramref name="text"/> without absolute host paths when <see cref="SchemaSecurityOptions.RedactPaths"/> is set.</summary>
    public string Redact(string text, AccessScope? scope = null) => Options.RedactPaths ? (scope ?? ScopeFor(null, [])).Redact(text) : text;

    /// <summary>Null when <paramref name="target"/> may be read by a document at <paramref name="referrer"/>, else the reason it is denied.</summary>
    public string? DenyRead(Uri target, Uri? referrer, IReadOnlyList<Uri> roots)
    {
        if (!(target.Scheme is "http" or "https") && !target.IsFile) return $"the scheme of '{target}' is not supported";
        return ScopeFor(referrer, roots).DenyRead(target);
    }

    /// <summary>Opens a file or network resource after the policy check; null when missing. Throws <see cref="AccessDeniedException"/> when the policy denies it (also when the file changed while it was being opened).</summary>
    public Stream? Open(Uri uri, Uri? referrer, IReadOnlyList<Uri> roots) => ScopeFor(referrer, roots).Open(uri);

    /// <summary>Opens the root document <paramref name="location"/>: its own directory is the base, everything else is as for any other read.</summary>
    public Stream? OpenRoot(Uri location) => ScopeFor(location, []).Open(location);
}
