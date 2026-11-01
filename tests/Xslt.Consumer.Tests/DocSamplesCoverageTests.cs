using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Xslt.XPath.Security;

namespace Xslt.Consumer.Tests;

/// <summary>Marks a test as the mirror of the given 1-based C# blocks (in document order) of a markdown file, path relative to the repository root.</summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class DocSampleAttribute(string file, params int[] blocks) : Attribute
{
    public string File { get; } = file;
    public int[] Blocks { get; } = blocks;
}

/// <summary>
/// Keeps the consumer tests and the documents in step. Every <c>```csharp</c> block of every markdown file that has one must be (a) mirrored by a test
/// carrying <see cref="DocSampleAttribute"/> or (b) listed in <see cref="Excluded"/> with a reason, and its text must match the committed fingerprint in
/// <c>doc-samples.txt</c>. When a sample changes in a document the fingerprint test fails: change the mirroring test, then refresh the fingerprints with
/// <c>XSLT_SAMPLES_UPDATE=1 dotnet test tests/Xslt.Consumer.Tests --filter DocSamplesCoverageTests</c>.
/// </summary>
public class DocSamplesCoverageTests
{
    /// <summary>Blocks that are not samples for a consumer of the library, with the reason.</summary>
    private static readonly Dictionary<(string File, int Block), string> Excluded = new()
    {
        [("docs/extension-functions-design.md", 1)] = "design sketch: uses undefined host types (Slugger, NodePath, repo, Customer); the user guide has the compiled version",
        [("docs/extension-functions-design.md", 2)] = "design copy of the AcmeFunctions class of the user guide (ITaxService undefined); the guide's block is mirrored",
        [("docs/lim-carrier-design.md", 1)] = "design sketch of internal types (RunCarrier), not a consumer sample",
        [("docs/lim-carrier-design.md", 2)] = "design sketch of internal types (HostServices), not a consumer sample",
        [("docs/performance-optimization-notes.md", 1)] = "generic BenchmarkDotNet advice with a placeholder engine type (Xsl2Engine), not this library's API",
        [("docs/security-task-suggestion.md", 1)] = "a proposal: XsltExecutionOptions and XsltSecurityPolicy do not exist (the implemented shape is SecurityPolicyBuilder, see docs/security.md)",
        [("docs/streaming-analysis.md", 1)] = "a one-line declaration excerpt of a source file, not a sample",
    };

    private static readonly string[] Skipped = ["/.claude/", "/bin/", "/obj/", "/node_modules/", "/.git/", "/samples/.packages/", "/samples/.feed/"];

    private static string RepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Xslt.slnx"))) return dir.FullName;
        throw new InvalidOperationException("Xslt.slnx not found above " + AppContext.BaseDirectory);
    }

    /// <summary>All C# blocks of all markdown files: (relative path, 1-based index, text).</summary>
    private static List<(string File, int Block, string Text)> Blocks()
    {
        var root = RepoRoot();
        var result = new List<(string, int, string)>();
        foreach (var path in Directory.EnumerateFiles(root, "*.md", SearchOption.AllDirectories).OrderBy(p => p, StringComparer.Ordinal))
        {
            var rel = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (Skipped.Any(s => ("/" + rel).Contains(s))) continue;
            var lines = File.ReadAllText(path).Replace("\r\n", "\n").Split('\n');
            var index = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].TrimStart() != "```csharp") continue;
                var sb = new StringBuilder();
                for (i++; i < lines.Length && lines[i].TrimStart() != "```"; i++) sb.Append(lines[i]).Append('\n');
                result.Add((rel, ++index, sb.ToString().Trim()));
            }
        }
        return result;
    }

    private static string Fingerprint(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..16].ToLowerInvariant();

    private static string ManifestPath() => Path.Combine(RepoRoot(), "tests", "Xslt.Consumer.Tests", "doc-samples.txt");

    private static string Manifest() =>
        "# Fingerprints of the C# blocks of the documents (generated, see DocSamplesCoverageTests). file | block | sha256 prefix | first line\n" +
        string.Concat(Blocks().Select(b => $"{b.File} | {b.Block} | {Fingerprint(b.Text)} | {b.Text.Split('\n')[0].Trim()}\n"));

    private static HashSet<(string File, int Block)> Covered() =>
        typeof(DocSamplesCoverageTests).Assembly.GetTypes()
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static))
            .SelectMany(m => m.GetCustomAttributes<DocSampleAttribute>())
            .SelectMany(a => a.Blocks.Select(b => (a.File, b)))
            .ToHashSet();

    [Fact]
    public void EveryCSharpBlockHasATestOrAnExclusion()
    {
        var covered = Covered();
        var missing = Blocks().Where(b => !covered.Contains((b.File, b.Block)) && !Excluded.ContainsKey((b.File, b.Block)))
            .Select(b => $"{b.File} block {b.Block}: {b.Text.Split('\n')[0].Trim()}").ToList();
        Assert.True(missing.Count == 0, "C# blocks without a consumer test (add a test with [DocSample] or an entry in Excluded):\n" + string.Join("\n", missing));
    }

    [Fact]
    public void EveryTestPointsAtAnExistingBlock()
    {
        var existing = Blocks().Select(b => (b.File, b.Block)).ToHashSet();
        var dangling = Covered().Where(c => !existing.Contains(c)).Select(c => $"{c.File} block {c.Block}").ToList();
        Assert.True(dangling.Count == 0, "[DocSample] attributes that name a block that does not exist (a document lost a block?):\n" + string.Join("\n", dangling));
        var stale = Excluded.Keys.Where(k => !existing.Contains(k)).Select(k => $"{k.File} block {k.Block}").ToList();
        Assert.True(stale.Count == 0, "Excluded entries for blocks that do not exist:\n" + string.Join("\n", stale));
    }

    [Fact]
    public void DocumentsMatchTheCommittedFingerprints()
    {
        var actual = Manifest();
        if (Environment.GetEnvironmentVariable("XSLT_SAMPLES_UPDATE") == "1")
        {
            File.WriteAllText(ManifestPath(), actual, new UTF8Encoding(false));
            return;
        }
        Assert.True(File.Exists(ManifestPath()), "doc-samples.txt is missing; create it with XSLT_SAMPLES_UPDATE=1");
        var expected = File.ReadAllText(ManifestPath()).Replace("\r\n", "\n");
        if (expected == actual) return;
        var exp = expected.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var act = actual.Split('\n', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var sb = new StringBuilder("A C# block of a document was added, removed or changed. Update the mirroring test in tests/Xslt.Consumer.Tests, then run\n" +
            "  XSLT_SAMPLES_UPDATE=1 dotnet test tests/Xslt.Consumer.Tests --filter DocSamplesCoverageTests      (PowerShell: $env:XSLT_SAMPLES_UPDATE=1; ...)\n");
        foreach (var l in exp.Except(act).OrderBy(s => s, StringComparer.Ordinal)) sb.Append("- ").Append(l).Append('\n');
        foreach (var l in act.Except(exp).OrderBy(s => s, StringComparer.Ordinal)) sb.Append("+ ").Append(l).Append('\n');
        Assert.Fail(sb.ToString());
    }
}
