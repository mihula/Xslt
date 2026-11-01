// Shared by the conformance tools and by the tests that read the external W3C suites (linked, not a project reference).
// The suites are cloned OUTSIDE the repository, next to it. The old default was a Windows path of the author's machine; on another machine (and on Linux CI)
// the suite is found as a sibling of the repository, or of one of its parents (a worktree lives below the repository).

internal static class SuiteLocation
{
    /// <summary>
    /// The directory of a suite: the environment variable when it is set, else the first existing <c>folder</c> found as a child of the current directory, of the base
    /// directory of the program or of any of their parents, else the legacy path <c>C:/Projects/_github/folder</c> (which is returned even when it does not exist,
    /// so that the message of a missing suite names a path).
    /// </summary>
    public static string Find(string envVar, string folder)
    {
        if (Environment.GetEnvironmentVariable(envVar) is { Length: > 0 } fromEnv) return fromEnv;
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            {
                var candidate = Path.Combine(d.FullName, folder);
                if (Directory.Exists(candidate)) return candidate;
            }
        return "C:/Projects/_github/" + folder;
    }
}
