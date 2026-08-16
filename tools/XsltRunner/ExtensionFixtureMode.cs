namespace XsltRunner;

/// <summary>
/// EX7: the runner-owned mini conformance catalog of host extension functions (<c>tools/XsltRunner/extension-catalog</c>), in the W3C catalog
/// format, run only with <c>--extension-fixtures</c>. Every test needs an <c>extension-function</c> dependency that
/// <see cref="ExtensionFunctionFixtures"/> satisfies, so without the flag the dependency rule skips them, like the one vendor test of the suite.
/// </summary>
public static class ExtensionFixtureMode
{
    /// <summary>The directory of the mini catalog beside the tool's sources (<paramref name="toolDir"/> is <c>tools/XsltRunner</c>).</summary>
    public static string CatalogDir(string toolDir) => Path.Combine(toolDir, "extension-catalog");

    /// <summary>The catalog's test-sets; <see cref="SetRef.File"/> is an absolute path (<c>Path.Combine</c> in <see cref="Catalog.LoadSet"/> keeps it).</summary>
    public static IEnumerable<SetRef> Sets(string toolDir)
    {
        var dir = CatalogDir(toolDir);
        if (!Directory.Exists(dir)) yield break;
        foreach (var e in Catalog.LoadSets(dir))
            yield return e with { File = Path.GetFullPath(Path.Combine(dir, e.File)).Replace('\\', '/') };
    }
}
