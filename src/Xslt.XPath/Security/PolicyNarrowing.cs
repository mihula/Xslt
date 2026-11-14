
namespace Xslt.XPath.Security;

/// <summary>SEC9: the building blocks of <see cref="SecurityPolicy.NarrowedBy"/>: every setting of the result allows no more than either input.</summary>
internal static class PolicyNarrowing
{
    public static UriPolicy Narrow(UriPolicy a, UriPolicy b)
    {
        if (ReferenceEquals(a, b)) return a;
        var files = (FileAccessMode)Math.Min((int)a.Files, (int)b.Files);
        Func<Uri, bool>? custom = a.Custom == null ? b.Custom : b.Custom == null ? a.Custom : u => a.Custom(u) && b.Custom(u);
        return new UriPolicy
        {
            Files = files,
            Schemes = [.. a.Schemes.Where(s => b.Schemes.Contains(s, StringComparer.OrdinalIgnoreCase))],
            Hosts = IntersectHosts(a.Hosts, b.Hosts),
            Ports = [.. a.Ports.Where(b.Ports.Contains)],
            BaseDirectories = IntersectDirectories(a, b),
            DenyPrivateAddresses = a.DenyPrivateAddresses || b.DenyPrivateAddresses,
            MaxRedirects = Math.Min(a.MaxRedirects, b.MaxRedirects),
            MaxBytes = Math.Min(a.MaxBytes, b.MaxBytes),
            Timeout = a.Timeout < b.Timeout ? a.Timeout : b.Timeout,
            FollowCrossHostRedirects = a.FollowCrossHostRedirects && b.FollowCrossHostRedirects,
            Overwrite = a.Overwrite && b.Overwrite,
            Custom = custom,
        };
    }

    public static SecurityLimits Narrow(SecurityLimits a, SecurityLimits b)
    {
        if (ReferenceEquals(a, b)) return a;
        return new SecurityLimits
        {
            MaxEntityCharacters = Min(a.MaxEntityCharacters, b.MaxEntityCharacters),
            MaxExpressionDepth = Min(a.MaxExpressionDepth, b.MaxExpressionDepth),
            MaxRecursionDepth = Min(a.MaxRecursionDepth, b.MaxRecursionDepth),
            MaxNodes = Min(a.MaxNodes, b.MaxNodes),
            MaxOutputCharacters = Min(a.MaxOutputCharacters, b.MaxOutputCharacters),
            MaxStringLength = Min(a.MaxStringLength, b.MaxStringLength),
            MaxSequenceLength = Min(a.MaxSequenceLength, b.MaxSequenceLength),
            MaxDocumentBytes = Min(a.MaxDocumentBytes, b.MaxDocumentBytes),
            RegexMatchTimeout = a.RegexMatchTimeout is { } ra ? (b.RegexMatchTimeout is { } rb && rb < ra ? rb : ra) : b.RegexMatchTimeout,
            MaxSteps = Min(a.MaxSteps, b.MaxSteps),
            WallClockTimeout = a.WallClockTimeout is { } wa ? (b.WallClockTimeout is { } wb && wb < wa ? wb : wa) : b.WallClockTimeout,
            MaxMessages = Min(a.MaxMessages, b.MaxMessages),
            MaxMessageCharacters = Min(a.MaxMessageCharacters, b.MaxMessageCharacters),
            MaxNestedTransforms = Min(a.MaxNestedTransforms, b.MaxNestedTransforms),
            MaxModuleCount = Min(a.MaxModuleCount, b.MaxModuleCount),
        };
    }

    /// <summary>The smaller of two limits, null meaning unlimited.</summary>
    private static long? Min(long? a, long? b) => a is { } x ? (b is { } y && y < x ? y : x) : b;

    private static int? Min(int? a, int? b) => a is { } x ? (b is { } y && y < x ? y : x) : b;

    private static IReadOnlyList<string> IntersectHosts(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        var result = new List<string>();
        foreach (var h in a) if (b.Any(p => Covers(p, h))) result.Add(h);
        foreach (var h in b) if (a.Any(p => Covers(p, h)) && !result.Contains(h, StringComparer.OrdinalIgnoreCase)) result.Add(h);
        return result;
    }

    /// <summary>True when every host matched by <paramref name="entry"/> is also matched by <paramref name="pattern"/> (exact or <c>*.suffix</c>).</summary>
    private static bool Covers(string pattern, string entry)
    {
        if (string.Equals(pattern, entry, StringComparison.OrdinalIgnoreCase)) return true;
        if (!pattern.StartsWith("*.", StringComparison.Ordinal)) return false;
        string suffix = pattern[1..];   // ".example.com"
        string tail = entry.StartsWith("*.", StringComparison.Ordinal) ? entry[1..] : "." + entry;
        return tail.EndsWith(suffix, StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<string> IntersectDirectories(UriPolicy a, UriPolicy b)
    {
        // Under Unrestricted the directory list means nothing, so the other side decides.
        if (a.Files == FileAccessMode.Unrestricted) return b.BaseDirectories;
        if (b.Files == FileAccessMode.Unrestricted) return a.BaseDirectories;
        var result = new List<string>();
        foreach (var d in a.BaseDirectories) if (b.BaseDirectories.Any(p => Under(d, p))) result.Add(d);
        foreach (var d in b.BaseDirectories) if (a.BaseDirectories.Any(p => Under(d, p)) && !result.Any(r => Same(r, d))) result.Add(d);
        return result;
    }

    private static string Full(string dir)
    {
        try { return Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar; }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return dir; }
    }

    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool Same(string a, string b) => string.Equals(Full(a), Full(b), PathComparison);

    private static bool Under(string child, string parent) => Full(child).StartsWith(Full(parent), PathComparison);
}
