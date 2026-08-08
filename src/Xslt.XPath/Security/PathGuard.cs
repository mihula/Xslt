namespace Xslt.XPath.Security;

/// <summary>SEC7: canonicalisation of local paths and symbolic link / junction resolution, used by <see cref="AccessScope"/> before a prefix test.</summary>
internal static class PathGuard
{
    public static readonly StringComparison Comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private const int MaxLinkDepth = 40;

    /// <summary>Canonical absolute form of <paramref name="localPath"/> (GetFullPath: <c>.</c>/<c>..</c> removed, 8.3 names expanded). Null reason when acceptable; UNC and device paths, NTFS streams and unparsable paths are rejected.</summary>
    public static string? Canonical(string localPath, out string full)
    {
        full = localPath;
        if (OperatingSystem.IsWindows() && (localPath.StartsWith(@"\\", StringComparison.Ordinal) || localPath.StartsWith("//", StringComparison.Ordinal)))
            return "network, UNC and device paths are not allowed";
        try { full = Path.GetFullPath(localPath); }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException) { return "the path is not valid"; }
        if (OperatingSystem.IsWindows())
        {
            if (full.StartsWith(@"\\", StringComparison.Ordinal)) return "network, UNC and device paths are not allowed";   // also what GetFullPath makes of CON, NUL, ...
            if (full.IndexOf(':', 2) >= 0) return "alternate data streams are not allowed";
        }
        foreach (var segment in full.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            if (segment == "..") return "the path is not normalised";
        return null;
    }

    /// <summary>Follows every symbolic link and junction on the path (the final element and each existing parent). Null reason on success; <paramref name="real"/> is then the physical path.</summary>
    public static string? ResolveLinks(string full, out string real, int depth = 0)
    {
        real = full;
        if (depth > MaxLinkDepth) return "too many levels of symbolic links";
        string root = Path.GetPathRoot(full) ?? "";
        string[] segments = full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
        string current = root;
        for (int i = 0; i < segments.Length; i++)
        {
            current = Path.Combine(current, segments[i]);
            try
            {
                FileSystemInfo info = Directory.Exists(current) ? new DirectoryInfo(current) : new FileInfo(current);
                if (info.LinkTarget == null)
                {
                    if (!info.Exists) break;   // nothing below a missing element can be a link
                    continue;
                }
                var target = info.ResolveLinkTarget(true);
                if (target == null) return "a symbolic link cannot be resolved";
                string next = target.FullName;
                for (int j = i + 1; j < segments.Length; j++) next = Path.Combine(next, segments[j]);
                return ResolveLinks(Path.GetFullPath(next), out real, depth + 1);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return "a symbolic link cannot be resolved";
            }
        }
        real = full;
        return null;
    }

    /// <summary>Canonical and link-free form of <paramref name="localPath"/>, or the reason it is refused.</summary>
    public static string? Resolve(string localPath, out string real)
    {
        real = localPath;
        return Canonical(localPath, out var full) ?? ResolveLinks(full, out real);
    }

    /// <summary>The physical form of a root directory (with trailing separator); the lexical form when it cannot be resolved.</summary>
    public static string ResolveRoot(string root)
    {
        string trimmed = Path.GetPathRoot(root) == root ? root : root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (Resolve(trimmed, out var real) != null) return root;
        return real.EndsWith(Path.DirectorySeparatorChar) ? real : real + Path.DirectorySeparatorChar;
    }

    public static bool Under(string real, List<string> roots)
    {
        foreach (var r in roots) if (real.StartsWith(r, Comparison)) return true;
        return false;
    }
}
