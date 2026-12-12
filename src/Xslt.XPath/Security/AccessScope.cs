using System.Xml;


namespace Xslt.XPath.Security;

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

    /// <summary>The security error behind <paramref name="e"/> that must abort the run (a limit, timeout or cancellation, not a refused access), or null.</summary>
    public static SecurityPolicyException? FindAbort(Exception? e)
    {
        for (; e != null; e = e.InnerException) if (e is SecurityPolicyException s && s.ErrorCode != SecurityErrorCodes.AccessDenied) return s;
        return null;
    }
}

/// <summary>A security policy bound to the base directories of one compilation or run: decides and performs reads and writes of the built-in loaders.</summary>
internal sealed class AccessScope
{
    private readonly List<string> _readRoots = [];
    private readonly List<string> _writeRoots = [];   // the directory of the base output URI first, then Write.BaseDirectories from index _writeExtraStart
    private readonly int _writeExtraStart;
    private readonly int _readLocationRoots;   // the roots that come from locations (base URIs) are first in _readRoots; Read.BaseDirectories of the policy follow
    // The same roots with symbolic links and junctions resolved, computed on the first check that needs them (the default path allocates nothing).
    private List<string>? _realRead, _realWrite, _realWriteExtra;

    public SecurityPolicy Policy { get; }

    /// <summary>The execution budget of the run this scope belongs to (set by the run; null without a limit). The network fetcher links its token and deadline into an HTTP read.</summary>
    public ExecutionBudget? Budget { get; set; }

    /// <summary><paramref name="text"/> with the absolute host paths removed when the policy sets <c>RedactPaths</c>; the text itself otherwise (no work on the default path).</summary>
    public string Redact(string text) =>
        Policy.Redaction.RedactPaths ? PathRedactor.Redact(text, _readRoots.Concat(_writeRoots)) : text;

    /// <summary>As <see cref="Redact(string)"/>, and the paths the exception <paramref name="source"/> names (a file name carried by it) are redacted wherever they occur in <paramref name="text"/>.</summary>
    public string Redact(string text, Exception? source) =>
        Policy.Redaction.RedactPaths ? PathRedactor.Redact(text, _readRoots.Concat(_writeRoots), PathRedactor.PathsOf(source)) : text;

    /// <param name="policy">The (immutable) policy.</param>
    /// <param name="baseUris">Locations (file URIs of documents or stylesheets) whose directories become readable roots.</param>
    /// <param name="outputBase">The base output URI whose directory becomes the writable root.</param>
    public AccessScope(SecurityPolicy policy, IEnumerable<string?> baseUris, Uri? outputBase = null)
    {
        Policy = policy;
        foreach (var b in baseUris) if (DirectoryOf(b) is { } d) _readRoots.Add(d);
        _readLocationRoots = _readRoots.Count;
        foreach (var d in policy.Read.BaseDirectories) if (FullDirectory(d) is { } f) _readRoots.Add(f);
        if (outputBase != null && OutputRootOf(outputBase) is { } o) _writeRoots.Add(o);
        _writeExtraStart = _writeRoots.Count;
        foreach (var d in policy.Write.BaseDirectories) if (FullDirectory(d) is { } f) _writeRoots.Add(f);
    }

    /// <summary>
    /// The scope of something that runs inside <paramref name="caller"/> (a nested <c>fn:transform</c> run, the compilation of its stylesheet, a library module loaded at run time):
    /// the roots of the caller under <paramref name="policy"/>, which is the caller's policy or a narrowing of it. No URI is taken here, so nothing the nested code or its caller
    /// supplies (a base URI, a location, the base URI of a node) creates or widens a root: the directories are those of the caller's locations plus the directories of the
    /// (narrowed) policy, the writable root is the caller's.
    /// </summary>
    public AccessScope(AccessScope caller, SecurityPolicy policy)
    {
        Policy = policy;
        Budget = caller.Budget;
        for (int i = 0; i < caller._readLocationRoots; i++) _readRoots.Add(caller._readRoots[i]);
        _readLocationRoots = _readRoots.Count;
        foreach (var d in policy.Read.BaseDirectories) if (FullDirectory(d) is { } f) _readRoots.Add(f);
        for (int i = 0; i < caller._writeExtraStart; i++) _writeRoots.Add(caller._writeRoots[i]);
        _writeExtraStart = _writeRoots.Count;
        foreach (var d in policy.Write.BaseDirectories) if (FullDirectory(d) is { } f) _writeRoots.Add(f);
    }

    /// <summary>This scope when <paramref name="policy"/> is its own policy, else the scope of the same roots under <paramref name="policy"/> (see the constructor from a caller).</summary>
    public AccessScope Under(SecurityPolicy policy) => ReferenceEquals(policy, Policy) ? this : new AccessScope(this, policy);

    /// <summary>
    /// The writable root of the base output URI. The answer is a function of the URI alone when its local path is fully qualified, so the last one is kept by reference: a host that
    /// reuses one <c>BaseOutputUri</c>, and the run without one (whose default base is itself kept, see <c>ResultDocumentInstruction.DefaultBase</c>), would otherwise parse the URI and copy its path
    /// about ten times per run. A path that is only rooted (no drive letter on Windows) depends on the current drive, and one with a `~` may be a short (8.3) name that Path.GetFullPath expands against the file system; neither is kept. One immutable entry, replaced as a whole.
    /// </summary>
    private static string? OutputRootOf(Uri outputBase)
    {
        var cached = _lastOutputRoot;
        if (cached != null && ReferenceEquals(cached.Base, outputBase)) return cached.Directory;
        string? directory = DirectoryOf(outputBase.AbsoluteUri);
        if (outputBase.IsFile && Path.IsPathFullyQualified(outputBase.LocalPath) && outputBase.LocalPath.IndexOf('~') < 0) _lastOutputRoot = new OutputRootEntry(outputBase, directory);
        return directory;
    }

    private sealed class OutputRootEntry(Uri @base, string? directory)
    {
        public readonly Uri Base = @base;
        public readonly string? Directory = directory;
    }

    private static volatile OutputRootEntry? _lastOutputRoot;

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

    private static List<string> Resolved(List<string> roots, int from = 0)
    {
        var list = new List<string>(roots.Count - from);
        for (int i = from; i < roots.Count; i++) list.Add(PathGuard.ResolveRoot(roots[i]));
        return list;
    }

    private List<string> RealRead => _realRead ??= Resolved(_readRoots);
    private List<string> RealWrite => _realWrite ??= Resolved(_writeRoots);
    private List<string> RealWriteExtra => _realWriteExtra ??= Resolved(_writeRoots, _writeExtraStart);

    /// <summary>Canonicalises <paramref name="localPath"/>, resolves links and tests it against the (resolved) roots. Null reason on success, with the physical path in <paramref name="real"/>.</summary>
    private static string? Contain(string localPath, List<string> realRoots, string outside, out string real)
    {
        if (PathGuard.Resolve(localPath, out real) is { } why) return why;
        return PathGuard.Under(real, realRoots) ? null : outside;
    }

    /// <summary>The optional extra rule of the policy (it can only narrow); null when it allows or is absent.</summary>
    private static string? Custom(UriPolicy rules, Uri uri) => rules.Custom is { } f && !f(uri) ? $"'{uri}' is denied by the custom rule of the security policy" : null;

    private static bool IsNetwork(Uri u) => u.Scheme is "http" or "https";

    /// <summary>Null when the allow-list of the policy admits the network <paramref name="uri"/> (scheme, host, port), else the reason.</summary>
    private string? DenyNetwork(Uri uri)
    {
        var rules = Policy.Read;
        bool scheme = false;
        foreach (var s in rules.Schemes) if (string.Equals(s, uri.Scheme, StringComparison.OrdinalIgnoreCase)) scheme = true;
        if (!scheme) return $"network access to '{uri}' is not enabled";
        if (uri.UserInfo.Length > 0) return $"'{uri}' carries credentials";
        if (rules.Hosts.Count == 0) return $"network access to '{uri}' is not enabled: the security policy allows no host";
        string host = uri.IdnHost;
        bool hostOk = false;
        foreach (var h in rules.Hosts)
            if (h.StartsWith("*.", StringComparison.Ordinal)
                    ? host.Length > h.Length - 1 && host.EndsWith(h.AsSpan(1), StringComparison.OrdinalIgnoreCase)
                    : string.Equals(host, h, StringComparison.OrdinalIgnoreCase)) { hostOk = true; break; }
        if (!hostOk) return $"the host of '{uri}' is not in the allow-list of the security policy";
        bool portOk = rules.Ports.Count == 0 ? uri.IsDefaultPort : rules.Ports.Contains(uri.Port);
        if (!portOk) return $"the port of '{uri}' is not allowed by the security policy";
        return Custom(rules, uri);
    }

    /// <summary>Null when the built-in loaders may read <paramref name="uri"/> (or do not handle its scheme at all), else the reason it is denied.</summary>
    public string? DenyRead(Uri uri) => DenyRead(uri, out _);

    private string? DenyRead(Uri uri, out string? real)
    {
        real = null;
        if (!uri.IsAbsoluteUri) return null;
        if (IsNetwork(uri)) return Policy.Read.AllowsNetwork ? DenyNetwork(uri) : $"network access to '{uri}' is not enabled";
        if (!uri.IsFile) return null;
        switch (Policy.Read.Files)
        {
            case FileAccessMode.Unrestricted: return PathGuard.HasReservedDeviceName(uri.LocalPath) ? $"'{uri}' names a reserved device" : Custom(Policy.Read, uri);
            case FileAccessMode.Deny: return $"file access to '{uri}' is denied";
            default:
                string outside = $"'{uri}' is outside the directories readable by the security policy";
                if (uri.Host.Length != 0) return outside;
                if (Contain(uri.LocalPath, RealRead, outside, out var r) is { } reason) return reason == outside ? reason : $"'{uri}': {reason}";
                real = r;
                return Custom(Policy.Read, uri);
        }
    }

    /// <summary>Null when a result document may be written to the file <paramref name="uri"/>, else the reason.</summary>
    public string? DenyWrite(Uri uri) => DenyWrite(uri, out _);

    private string? DenyWrite(Uri uri, out string? real)
    {
        real = null;
        var rules = Policy.Write;
        if (rules.Files == FileAccessMode.Unrestricted)
        {
            if (uri.IsFile && PathGuard.HasReservedDeviceName(uri.LocalPath)) return $"'{uri}' names a reserved device";
            if (!rules.Overwrite && uri.IsFile && File.Exists(uri.LocalPath)) return $"'{uri}' exists and the security policy does not allow overwriting";
            return Custom(rules, uri);
        }
        // Deny still admits the explicitly configured output directories (and nothing else).
        if (rules.Files == FileAccessMode.Deny && _writeRoots.Count == _writeExtraStart) return $"writing result documents is denied ('{uri}')";
        string outside = $"'{uri}' is outside the directories writable by the security policy";
        if (uri.Host.Length != 0) return outside;
        if (Contain(uri.LocalPath, rules.Files == FileAccessMode.Deny ? RealWriteExtra : RealWrite, outside, out var r) is { } reason) return reason == outside ? reason : $"'{uri}': {reason}";
        if (!rules.Overwrite && File.Exists(r)) return $"'{uri}' exists and the security policy does not allow overwriting";
        real = r;
        return Custom(rules, uri);
    }

    /// <summary>Opens a resource of a scheme the loaders handle (file, http, https) after the policy check; null for other schemes or a missing resource. Throws <see cref="AccessDeniedException"/>.</summary>
    public Stream? Open(Uri uri)
    {
        var stream = OpenCore(uri);
        // MaxDocumentBytes; every stream the scope hands out is seekable (file or buffered network body), so the size is known before any parsing
        if (stream != null && Policy.Limits.MaxDocumentBytes is { } max && stream.CanSeek && stream.Length > max)
        {
            stream.Dispose();
            throw SecurityPolicyException.LimitExceeded($"The resource is larger than {max} bytes (MaxDocumentBytes)");
        }
        return stream;
    }

    private Stream? OpenCore(Uri uri)
    {
        if (DenyRead(uri, out var real) is { } reason) throw new AccessDeniedException(reason);
        if (uri.IsFile)
        {
            if (real == null) return File.Exists(uri.LocalPath) ? File.OpenRead(uri.LocalPath) : null;   // unrestricted: as before
            var kind = FileKinds.Classify(real);
            if (kind == FileKind.Missing) return null;
            // a FIFO (or other special file) below the root passes the root check and opening it blocks until a writer appears
            if (kind == FileKind.Special) throw new AccessDeniedException($"'{uri}' is not a regular file");
            var stream = new FileStream(real, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!Unchanged(uri.LocalPath, real)) { stream.Dispose(); throw new AccessDeniedException($"'{uri}' changed while it was being opened"); }
            return stream;
        }
        return IsNetwork(uri) ? NetworkFetcher.Fetch(this, uri) : null;
    }

    /// <summary>True when resolving <paramref name="original"/> again still gives <paramref name="real"/> (no link was swapped in between).</summary>
    private static bool Unchanged(string original, string real) => PathGuard.Resolve(original, out var again) == null && string.Equals(again, real, PathGuard.Comparison);

    /// <summary>Opens the file <paramref name="uri"/> for writing a result document after the policy check (creating missing directories below the allowed root; an existing file only when <c>Write.Overwrite</c>). Throws <see cref="AccessDeniedException"/>.</summary>
    public Stream OpenWrite(Uri uri)
    {
        if (DenyWrite(uri, out var real) is { } reason) throw new AccessDeniedException(reason);
        string path = real ?? uri.LocalPath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        bool create = !Policy.Write.Overwrite;
        FileStream stream;
        try { stream = new FileStream(path, create ? FileMode.CreateNew : FileMode.Create, FileAccess.Write, FileShare.Read); }
        catch (IOException) when (create && File.Exists(path)) { throw new AccessDeniedException($"'{uri}' exists and the security policy does not allow overwriting"); }
        if (real != null && !Unchanged(uri.LocalPath, real))
        {
            stream.Dispose();
            if (create) try { File.Delete(path); } catch (IOException) { }
            throw new AccessDeniedException($"'{uri}' changed while it was being opened");
        }
        return stream;
    }

    /// <summary>Reader settings implementing the DTD policy; external loading is routed through this scope.</summary>
    public XmlReaderSettings ReaderSettings() => new()
    {
        DtdProcessing = Policy.Dtd == DtdMode.Prohibit ? DtdProcessing.Prohibit : DtdProcessing.Parse,
        XmlResolver = Policy.Dtd == DtdMode.ExternalSubset ? new PolicyResolver(this) : null,
        MaxCharactersFromEntities = Policy.Limits.MaxEntityCharacters ?? 0,
    };

    private sealed class PolicyResolver(AccessScope scope) : XmlResolver
    {
        public override object? GetEntity(Uri absoluteUri, string? role, Type? ofObjectToReturn) =>
            scope.Open(absoluteUri) ?? throw new XmlException($"External resource '{absoluteUri}' cannot be loaded");
    }
}
