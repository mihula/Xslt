using System.Xml;

namespace Xslt.Transform.Security;

/// <summary>Raised inside resolvers (entity loading) when the policy denies an access; callers map it to <c>XSEC0001</c>.</summary>
internal sealed class AccessDeniedException(string message) : Exception(message);

internal static class AccessDenial
{
    /// <summary>The policy denial behind <paramref name="e"/> (the XML reader wraps exceptions of its resolver), or null.</summary>
    public static AccessDeniedException? Find(Exception? e)
    {
        for (; e != null; e = e.InnerException) if (e is AccessDeniedException d) return d;
        return null;
    }
}

/// <summary>A security policy bound to the base directories of one compilation or run: decides and performs reads and writes of the built-in loaders.</summary>
internal sealed class AccessScope
{
    private const int MaxNetworkBytes = 50 * 1024 * 1024;
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly Lazy<HttpClient> Http = new(() => new HttpClient { Timeout = TimeSpan.FromSeconds(30), MaxResponseContentBufferSize = MaxNetworkBytes });

    private readonly List<string> _readRoots = [];
    private readonly List<string> _writeRoots = [];

    public XsltSecurityOptions Options { get; }

    /// <param name="options">The policy (not copied: pass a private copy).</param>
    /// <param name="baseUris">Locations (file URIs of documents or stylesheets) whose directories become readable roots.</param>
    /// <param name="outputBase">The base output URI whose directory becomes the writable root.</param>
    public AccessScope(XsltSecurityOptions options, IEnumerable<string?> baseUris, Uri? outputBase = null)
    {
        Options = options;
        foreach (var b in baseUris) if (DirectoryOf(b) is { } d) _readRoots.Add(d);
        foreach (var d in options.AllowedDirectories) if (FullDirectory(d) is { } f) _readRoots.Add(f);
        if (outputBase != null && DirectoryOf(outputBase.AbsoluteUri) is { } o) _writeRoots.Add(o);
        foreach (var d in options.AllowedOutputDirectories) if (FullDirectory(d) is { } f) _writeRoots.Add(f);
    }

    private static string? DirectoryOf(string? uri)
    {
        if (uri == null || !Uri.TryCreate(uri, UriKind.Absolute, out var u) || !u.IsFile || u.Host.Length > 0) return null;
        try { return FullDirectory(Path.GetDirectoryName(u.LocalPath)); } catch (ArgumentException) { return null; }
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

    private static bool Under(string path, List<string> roots)
    {
        string full;
        try { full = Path.GetFullPath(path); } catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return false; }
        foreach (var r in roots) if (full.StartsWith(r, PathComparison)) return true;
        return false;
    }

    private static bool IsNetwork(Uri u) => u.Scheme is "http" or "https";

    /// <summary>Null when the built-in loaders may read <paramref name="uri"/> (or do not handle its scheme at all), else the reason it is denied.</summary>
    public string? DenyRead(Uri uri)
    {
        if (!uri.IsAbsoluteUri) return null;
        if (IsNetwork(uri)) return Options.AllowNetwork ? null : $"network access to '{uri}' is not enabled";
        if (!uri.IsFile) return null;
        switch (Options.FileAccess)
        {
            case FileAccessMode.Unrestricted: return null;
            case FileAccessMode.Deny: return $"file access to '{uri}' is denied";
            default:
                if (uri.Host.Length == 0 && Under(uri.LocalPath, _readRoots)) return null;
                return $"'{uri}' is outside the directories readable by the security policy";
        }
    }

    /// <summary>Null when a result document may be written to the file <paramref name="uri"/>, else the reason.</summary>
    public string? DenyWrite(Uri uri)
    {
        switch (Options.ResultDocumentAccess)
        {
            case FileAccessMode.Unrestricted: return null;
            case FileAccessMode.Deny: return $"writing result documents is denied ('{uri}')";
            default:
                if (uri.Host.Length == 0 && Under(uri.LocalPath, _writeRoots)) return null;
                return $"'{uri}' is outside the directories writable by the security policy";
        }
    }

    /// <summary>Opens a resource of a scheme the loaders handle (file, http, https) after the policy check; null for other schemes or a missing resource. Throws <see cref="AccessDeniedException"/>.</summary>
    public Stream? Open(Uri uri)
    {
        if (DenyRead(uri) is { } reason) throw new AccessDeniedException(reason);
        if (uri.IsFile) return File.Exists(uri.LocalPath) ? File.OpenRead(uri.LocalPath) : null;
        if (!IsNetwork(uri)) return null;
        try
        {
            using var response = Http.Value.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).GetAwaiter().GetResult();
            response.EnsureSuccessStatusCode();
            if (response.Content.Headers.ContentLength > MaxNetworkBytes) return null;
            var buffer = new MemoryStream();
            using (var s = response.Content.ReadAsStream())
            {
                var chunk = new byte[81920];
                int n;
                while ((n = s.Read(chunk, 0, chunk.Length)) > 0)
                {
                    buffer.Write(chunk, 0, n);
                    if (buffer.Length > MaxNetworkBytes) return null;
                }
            }
            buffer.Position = 0;
            return buffer;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or IOException) { return null; }
    }

    /// <summary>Reader settings implementing the DTD policy; external loading is routed through this scope.</summary>
    public XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = Options.Dtd == DtdMode.Prohibit ? DtdProcessing.Prohibit : DtdProcessing.Parse,
        XmlResolver = Options.Dtd == DtdMode.ExternalSubset ? new PolicyResolver(this) : null,
        MaxCharactersFromEntities = Options.MaxCharactersFromEntities,
    };

    private sealed class PolicyResolver(AccessScope scope) : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            scope.Open(absoluteUri) ?? throw new XmlException($"External resource '{absoluteUri}' cannot be loaded");
    }
}
