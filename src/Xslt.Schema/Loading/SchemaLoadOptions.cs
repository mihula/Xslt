using System.Xml;
using System.Xml.Linq;
using Xslt.XPath;
using Xslt.XPath.Security;

namespace Xslt.Schema;

/// <summary>Severity of a <see cref="SchemaDiagnostic"/>.</summary>
public enum SchemaDiagnosticSeverity
{
    /// <summary>The schema is usable; the problem is reported only.</summary>
    Warning,
    /// <summary>The schema component is invalid; the schema set is not usable.</summary>
    Error,
}

/// <summary>One message of schema loading or compilation: a deterministic id (see <see cref="SchemaErrors"/>), severity and the location in the schema document.</summary>
public sealed record SchemaDiagnostic(string Code, SchemaDiagnosticSeverity Severity, string Message, string? SourceUri, int Line, int Column)
{
    /// <summary>True when <see cref="SchemaDiagnostic.Severity"/> is <see cref="SchemaDiagnosticSeverity.Error"/>.</summary>
    public bool IsError => Severity == SchemaDiagnosticSeverity.Error;
    /// <inheritdoc/>
    public override string ToString() => $"{Severity.ToString().ToLowerInvariant()} {Code}: {Message}" + (SourceUri == null ? "" : $" ({SourceUri}" + (Line > 0 ? $":{Line}" : "") + ")");
}

/// <summary>Thrown by <see cref="SchemaCompilationResult.GetSchemaOrThrow"/> when the schema has errors.</summary>
public sealed class SchemaCompilationException(IReadOnlyList<SchemaDiagnostic> diagnostics)
    : Exception(diagnostics.FirstOrDefault(d => d.IsError)?.ToString() ?? "Schema compilation failed")
{
    /// <summary>Every diagnostic of the failed compilation (errors and warnings).</summary>
    public IReadOnlyList<SchemaDiagnostic> Diagnostics { get; } = diagnostics;

    /// <summary>The <see cref="SchemaDiagnostic.Code"/> of the first error (the one in <see cref="Exception.Message"/>), or <c>schema-compilation-failed</c> when no diagnostic is an error. The exception carries a list of diagnostics, so this is the code a host would log or branch on first, not the only one.</summary>
    public string ErrorCode { get; } = diagnostics.FirstOrDefault(d => d.IsError)?.Code ?? "schema-compilation-failed";
}

/// <summary>The outcome of <see cref="XsdSchemaCompiler.Compile"/>: a best-effort schema set (always built) and every diagnostic.</summary>
public sealed class SchemaCompilationResult(XsdSchemaSet schemas, IReadOnlyList<SchemaDiagnostic> diagnostics)
{
    /// <summary>The schema set built from the schema documents; it is always built, also when there are errors.</summary>
    public XsdSchemaSet Schemas { get; } = schemas;
    /// <summary>Every diagnostic, errors and warnings, in the order they were found.</summary>
    public IReadOnlyList<SchemaDiagnostic> Diagnostics { get; } = diagnostics;
    /// <summary>True when at least one diagnostic is an error.</summary>
    public bool HasErrors => Diagnostics.Any(d => d.IsError);
    /// <summary>The diagnostics of severity <see cref="SchemaDiagnosticSeverity.Error"/>.</summary>
    public IEnumerable<SchemaDiagnostic> Errors => Diagnostics.Where(d => d.IsError);
    /// <summary>The diagnostics of severity <see cref="SchemaDiagnosticSeverity.Warning"/>.</summary>
    public IEnumerable<SchemaDiagnostic> Warnings => Diagnostics.Where(d => !d.IsError);

    /// <summary>Returns <see cref="Schemas"/>, or throws <see cref="SchemaCompilationException"/> when <see cref="HasErrors"/>.</summary>
    public XsdSchemaSet GetSchemaOrThrow() => HasErrors ? throw new SchemaCompilationException(Diagnostics) : Schemas;
}

/// <summary>
/// Security policy of the built-in schema loader. It has the semantics of <c>SecurityPolicyBuilder</c> (<c>Xslt.Transform</c>): DOCTYPE prohibited by default,
/// local files only below the directory of the referring document (and <see cref="AllowedDirectories"/>), network off, a denied read is XSEC0001.
/// <c>Xslt.Schema</c> cannot reference <c>Xslt.Transform</c> (the dependency points the other way), so the host copies its options into this type.
/// A <see cref="XsdSchemaCompiler.Resolver"/> supplied by the host is trusted and not subject to the policy.
/// </summary>
public sealed class SchemaSecurityOptions
{
    /// <summary>How a DOCTYPE in a schema document is handled; default <see cref="DtdMode.Prohibit"/>. <see cref="DtdMode.ExternalSubset"/> is accepted and behaves like <see cref="DtdMode.InternalSubset"/>: the schema loader never loads external DTD subsets or external entities.</summary>
    public DtdMode Dtd { get; set; } = DtdMode.Prohibit;
    /// <summary>Limit on the characters produced by entity expansion when <see cref="Dtd"/> allows the internal subset; default 1,000,000.</summary>
    public long MaxCharactersFromEntities { get; set; } = 1_000_000;
    /// <summary>Which local files may be read; default <see cref="FileAccessMode.BaseRelative"/>.</summary>
    public FileAccessMode FileAccess { get; set; } = FileAccessMode.BaseRelative;
    /// <summary>Extra directories (besides the directory of the referring document) from which schema documents may be read.</summary>
    public IList<string> AllowedDirectories { get; } = [];
    /// <summary>True to allow loading schema documents over the network; default false.</summary>
    public bool AllowNetwork { get; set; }
    /// <summary>RS-02: host allow-list for network reads (exact names or <c>*.example.org</c>); with <see cref="AllowNetwork"/> and no host nothing is read from the network. Private, loopback and link-local addresses are refused whatever the list says.</summary>
    public IList<string> AllowedHosts { get; } = [];
    /// <summary>RS-02: remove absolute host paths from the messages of access denials and unreadable locations (default true; <see cref="Permissive"/> sets false).</summary>
    public bool RedactPaths { get; set; } = true;
    /// <summary>RT-09: match time limit of the <c>pattern</c> facets of the compiled schema (null, the default: none). A match that exceeds it raises XSEC0006 from the validation. The host copies <c>SecurityLimits.RegexMatchTimeout</c> here.</summary>
    public TimeSpan? RegexMatchTimeout { get; set; }

    /// <summary>Any local file is readable, DOCTYPE internal subsets are processed, the network stays off (trusted input, conformance testing).</summary>
    public static SchemaSecurityOptions Permissive => new() { Dtd = DtdMode.InternalSubset, FileAccess = FileAccessMode.Unrestricted, RedactPaths = false };

    /// <summary>
    /// The schema loader options that correspond to <paramref name="policy"/>, so a host builds one <see cref="SecurityPolicy"/> for the transformation and the schemas it loads.
    /// Mapped: <see cref="DtdMode"/> (<see cref="DtdMode.ExternalSubset"/> becomes <see cref="DtdMode.InternalSubset"/>, which is what the loader does with it), <c>Read.Files</c> to <see cref="FileAccess"/>,
    /// <c>Read.BaseDirectories</c> to <see cref="AllowedDirectories"/>, <c>Read.AllowsNetwork</c> to <see cref="AllowNetwork"/>, <c>Read.Hosts</c> to <see cref="AllowedHosts"/>, <c>Redaction.RedactPaths</c> to <see cref="RedactPaths"/>,
    /// <c>Limits.MaxEntityCharacters</c> to <see cref="MaxCharactersFromEntities"/> (null, unlimited, becomes 0, the value the XML reader reads as no cap) and <c>Limits.RegexMatchTimeout</c> to <see cref="RegexMatchTimeout"/>.
    /// Not mapped, because the schema loader has no equivalent: <c>Write</c> (the loader writes nothing), <c>Features</c>, every other limit (<c>MaxDocumentBytes</c>, <c>MaxNodes</c>, <c>MaxSteps</c>, <c>WallClockTimeout</c>, ...),
    /// and the finer <c>Read</c> rules (<c>Ports</c>, <c>MaxRedirects</c>, <c>MaxBytes</c>, <c>Timeout</c>, <c>DenyPrivateAddresses</c>, <c>FollowCrossHostRedirects</c>, <c>Custom</c>), which keep the loader's own defaults.
    /// Note that <c>Hosts</c> of the policy are copied only when the policy allows the network (a policy without http or https schemes reads nothing from the network whatever its host list says, and neither does the result).
    /// </summary>
    public static SchemaSecurityOptions From(SecurityPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var o = new SchemaSecurityOptions
        {
            Dtd = policy.Dtd == DtdMode.Prohibit ? DtdMode.Prohibit : DtdMode.InternalSubset,
            MaxCharactersFromEntities = policy.Limits.MaxEntityCharacters ?? 0,
            FileAccess = policy.Read.Files,
            AllowNetwork = policy.Read.AllowsNetwork,
            RedactPaths = policy.Redaction.RedactPaths,
            RegexMatchTimeout = policy.Limits.RegexMatchTimeout,
        };
        foreach (var d in policy.Read.BaseDirectories) o.AllowedDirectories.Add(d);
        if (o.AllowNetwork) foreach (var h in policy.Read.Hosts) o.AllowedHosts.Add(h);
        return o;
    }

    /// <summary>Returns an independent copy of these options.</summary>
    public SchemaSecurityOptions Clone()
    {
        var c = new SchemaSecurityOptions { Dtd = Dtd, MaxCharactersFromEntities = MaxCharactersFromEntities, FileAccess = FileAccess, AllowNetwork = AllowNetwork, RegexMatchTimeout = RegexMatchTimeout, RedactPaths = RedactPaths };
        foreach (var d in AllowedDirectories) c.AllowedDirectories.Add(d);
        foreach (var h in AllowedHosts) c.AllowedHosts.Add(h);
        return c;
    }
}

/// <summary>Host hook that opens a schema document: <paramref name="location"/> is the absolute URI (after the catalog), <paramref name="namespaceUri"/> the namespace being imported or null. Return null for not found. Trusted.</summary>
public delegate Stream? SchemaResolver(Uri location, string? namespaceUri);

/// <summary>
/// Maps namespaces and schema locations to the documents to load, the catalog of the loader. Entries come from <see cref="AddNamespace"/>,
/// <see cref="AddLocation"/> or an OASIS XML Catalog file (<c>uri</c>, <c>system</c> entries, relative to the catalog or its <c>xml:base</c>).
/// </summary>
public sealed class SchemaCatalog
{
    private readonly Dictionary<string, List<Uri>> _byNamespace = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Uri> _byLocation = new(StringComparer.Ordinal);

    /// <summary>Adds a document to load when the namespace is imported without (or in addition to) a schema location.</summary>
    public void AddNamespace(string namespaceUri, Uri location)
    {
        if (!_byNamespace.TryGetValue(namespaceUri, out var l)) _byNamespace[namespaceUri] = l = [];
        l.Add(location);
    }

    /// <summary>Redirects the location a schema document names (for example <c>http://www.w3.org/2001/xml.xsd</c>) to another one.</summary>
    public void AddLocation(Uri original, Uri replacement) => _byLocation[original.AbsoluteUri] = replacement;

    /// <summary>Looks up the replacement registered by <see cref="AddLocation"/> for a schema location; returns false when there is none.</summary>
    public bool TryMapLocation(Uri original, out Uri replacement) => _byLocation.TryGetValue(original.AbsoluteUri, out replacement!);

    /// <summary>The documents registered for the namespace by <see cref="AddNamespace"/> or a loaded catalog; empty when there are none.</summary>
    public IReadOnlyList<Uri> ForNamespace(string namespaceUri) => _byNamespace.TryGetValue(namespaceUri, out var l) ? l : [];

    /// <summary>Reads <c>uri</c> (name is a namespace or location), <c>system</c> (systemId is a location) and <c>rewriteURI</c>-free OASIS catalog entries.</summary>
    public void Load(Uri catalog)
    {
        var doc = XDocument.Load(catalog.AbsoluteUri, LoadOptions.SetBaseUri);
        Visit(doc.Root, catalog);
    }

    private void Visit(XElement? e, Uri baseUri)
    {
        if (e == null) return;
        XNamespace xml = XNamespace.Xml;
        if (e.Attribute(xml + "base") is { } b && Uri.TryCreate(baseUri, b.Value, out var nb)) baseUri = nb;
        string local = e.Name.LocalName;
        string? name = local switch { "uri" => (string?)e.Attribute("name"), "system" => (string?)e.Attribute("systemId"), _ => null };
        string? target = (string?)e.Attribute("uri");
        if (name != null && target != null && Uri.TryCreate(baseUri, target, out var t))
        {
            if (Uri.TryCreate(name, UriKind.Absolute, out var orig) && (orig.Scheme is "http" or "https" or "file")) { AddLocation(orig, t); AddNamespace(name, t); }
            else AddNamespace(name, t);
        }
        foreach (var c in e.Elements()) Visit(c, baseUri);
    }
}

/// <summary>
/// Reads schema documents under a <see cref="SchemaSecurityOptions"/> policy. RS-02: the decisions and the reads are those of <see cref="AccessScope"/> (the mechanism of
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
