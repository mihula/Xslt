using System.Xml;
using System.Xml.Linq;
using Xslt.XPath.Security;

namespace Xslt.Schema.Loading;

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

/// <summary>Which local files the built-in schema loader may read (mirrors <c>FileAccessMode</c> of the XSLT security options).</summary>
public enum SchemaFileAccess
{
    /// <summary>No schema document is read from the file system.</summary>
    Deny,
    /// <summary>Schema documents may be read from below the base directory of the including document.</summary>
    BaseRelative,
    /// <summary>Any file the process can read may be loaded (trusted input only).</summary>
    Unrestricted,
}

/// <summary>How a DOCTYPE in a schema document is handled.</summary>
public enum SchemaDtdMode
{
    /// <summary>A DOCTYPE declaration is rejected.</summary>
    Prohibit,
    /// <summary>The internal DTD subset is processed within the entity limits; external subsets are not loaded.</summary>
    InternalSubset,
}

/// <summary>
/// Security policy of the built-in schema loader. It has the semantics of <c>SecurityPolicyBuilder</c> (<c>Xslt.Transform</c>): DOCTYPE prohibited by default,
/// local files only below the directory of the referring document (and <see cref="AllowedDirectories"/>), network off, a denied read is XSEC0001.
/// <c>Xslt.Schema</c> cannot reference <c>Xslt.Transform</c> (the dependency points the other way), so the host copies its options into this type.
/// A <see cref="XsdSchemaCompiler.Resolver"/> supplied by the host is trusted and not subject to the policy.
/// </summary>
public sealed class SchemaSecurityOptions
{
    /// <summary>How a DOCTYPE in a schema document is handled; default <see cref="SchemaDtdMode.Prohibit"/>.</summary>
    public SchemaDtdMode Dtd { get; set; } = SchemaDtdMode.Prohibit;
    /// <summary>Limit on the characters produced by entity expansion when <see cref="Dtd"/> allows the internal subset; default 1,000,000.</summary>
    public long MaxCharactersFromEntities { get; set; } = 1_000_000;
    /// <summary>Which local files may be read; default <see cref="SchemaFileAccess.BaseRelative"/>.</summary>
    public SchemaFileAccess FileAccess { get; set; } = SchemaFileAccess.BaseRelative;
    /// <summary>Extra directories (besides the directory of the referring document) from which schema documents may be read.</summary>
    public IList<string> AllowedDirectories { get; } = [];
    /// <summary>True to allow loading schema documents over the network; default false.</summary>
    public bool AllowNetwork { get; set; }
    /// <summary>RT-09: match time limit of the <c>pattern</c> facets of the compiled schema (null, the default: none). A match that exceeds it raises XSEC0006 from the validation. The host copies <c>SecurityLimits.RegexMatchTimeout</c> here.</summary>
    public TimeSpan? RegexMatchTimeout { get; set; }

    /// <summary>Any local file is readable, DOCTYPE internal subsets are processed, the network stays off (trusted input, conformance testing).</summary>
    public static SchemaSecurityOptions Permissive => new() { Dtd = SchemaDtdMode.InternalSubset, FileAccess = SchemaFileAccess.Unrestricted };

    /// <summary>Returns an independent copy of these options.</summary>
    public SchemaSecurityOptions Clone()
    {
        var c = new SchemaSecurityOptions { Dtd = Dtd, MaxCharactersFromEntities = MaxCharactersFromEntities, FileAccess = FileAccess, AllowNetwork = AllowNetwork, RegexMatchTimeout = RegexMatchTimeout };
        foreach (var d in AllowedDirectories) c.AllowedDirectories.Add(d);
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

/// <summary>Reads schema documents under a <see cref="SchemaSecurityOptions"/> policy.</summary>
internal sealed class SchemaAccess(SchemaSecurityOptions options)
{
    private const int MaxNetworkBytes = 50 * 1024 * 1024;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly Lazy<HttpClient> Http = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxNetworkBytes });

    public SchemaSecurityOptions Options { get; } = options;

    public XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = Options.Dtd == SchemaDtdMode.Prohibit ? DtdProcessing.Prohibit : DtdProcessing.Parse,
        XmlResolver = null,
        MaxCharactersFromEntities = Options.MaxCharactersFromEntities,
        CloseInput = true,
        IgnoreComments = true,
        IgnoreProcessingInstructions = true,
    };

    private static string? DirectoryOf(Uri? uri)
    {
        if (uri == null || !uri.IsAbsoluteUri || !uri.IsFile || uri.Host.Length > 0) return null;
        try { return FullDirectory(Path.GetDirectoryName(uri.LocalPath)); } catch (ArgumentException) { return null; }
    }

    private static string? FullDirectory(string? dir)
    {
        if (string.IsNullOrEmpty(dir)) return null;
        try
        {
            string full = Path.GetFullPath(dir);
            return full.EndsWith(Path.DirectorySeparatorChar) ? full : full + Path.DirectorySeparatorChar;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return null; }
    }

    /// <summary>Null when <paramref name="target"/> may be read by a document at <paramref name="referrer"/>, else the reason it is denied.</summary>
    public string? DenyRead(Uri target, Uri? referrer, IEnumerable<Uri> roots)
    {
        if (target.Scheme is "http" or "https") return Options.AllowNetwork ? null : $"network access to '{target}' is not enabled";
        if (!target.IsFile) return $"the scheme of '{target}' is not supported";
        switch (Options.FileAccess)
        {
            case SchemaFileAccess.Unrestricted: return null;
            case SchemaFileAccess.Deny: return $"file access to '{target}' is denied";
        }
        if (target.Host.Length > 0) return $"'{target}' is outside the directories readable by the security policy";
        string full;
        try { full = Path.GetFullPath(target.LocalPath); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return $"'{target}' is not a valid path"; }
        var allowed = new List<string>();
        if (DirectoryOf(referrer) is { } r) allowed.Add(r);
        foreach (var x in roots) if (DirectoryOf(x) is { } d) allowed.Add(d);
        foreach (var d in Options.AllowedDirectories) if (FullDirectory(d) is { } f) allowed.Add(f);
        foreach (var a in allowed) if (full.StartsWith(a, PathComparison)) return null;
        return $"'{target}' is outside the directories readable by the security policy";
    }

    /// <summary>Opens a file or network resource after the policy check (call <see cref="DenyRead"/> first); null when missing.</summary>
    public Stream? Open(Uri uri)
    {
        if (uri.IsFile) return File.Exists(uri.LocalPath) ? File.OpenRead(uri.LocalPath) : null;
        try
        {
            using var response = Http.Value.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxNetworkBytes) return null;
            var buffer = new MemoryStream();
            using var s = response.Content.ReadAsStream();
            var chunk = new byte[81920];
            int n;
            while ((n = s.Read(chunk, 0, chunk.Length)) > 0)
            {
                buffer.Write(chunk, 0, n);
                if (buffer.Length > MaxNetworkBytes) return null;
            }
            buffer.Position = 0;
            return buffer;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { return null; }
    }
}
