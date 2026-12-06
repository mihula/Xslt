using Xslt;
using Xslt.XQuery;

namespace XsltRunner;

/// <summary>
/// <c>--xquery</c> installs the XQuery engine (<c>XQueryEngine.Install</c>), so <c>fn:load-xquery-module</c> loads real modules instead of raising FOQM0006. The modules
/// are the environment <c>resource</c> entries of the running test, matched by module namespace. Never part of a baseline run: without the flag nothing is installed.
/// </summary>
internal static class XQueryMode
{
    public static bool Enabled { get; private set; }

    private static readonly AsyncLocal<Dictionary<string, string>?> Resources = new();

    public static void Install()
    {
        Enabled = true;
        XQueryEngine.Install(new ResourceResolver());
    }

    /// <summary>The module files of the test that is about to run, by namespace URI (null: none).</summary>
    public static void SetResources(Dictionary<string, string>? pathsByUri) => Resources.Value = pathsByUri;

    private sealed class ResourceResolver : IModuleResolver
    {
        public IReadOnlyList<XQueryModuleSource> Resolve(string namespaceUri, IReadOnlyList<string> locationHints, string? baseUri) =>
            Resources.Value is { } map && map.TryGetValue(namespaceUri, out var path) && File.Exists(path)
                ? [new XQueryModuleSource(File.ReadAllText(path), new Uri(path).AbsoluteUri)]
                : [];
    }
}
