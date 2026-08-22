#pragma warning disable xUnit1031 // the probe child runs once per class via Lazy; blocking on it is deliberate
using SecurityFuzz;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Depth and size bombs (parser, XML, copy-of, serialization, regex, JSON, deep values) in a SUBPROCESS: a stack overflow ends the child (reported as CRASH), not the test host.
/// The probes live in tools/SecurityFuzz (<c>SecurityFuzz probe</c> runs the same set by hand). Each must end in success or XSEC0002 (or the documented syntax error code), never a crash.
/// </summary>
public sealed class NestingBombTests
{
    // One child process per mode, shared by the theory rows below.
    // The three children are started together (type initialisation) and run in parallel.
    private static readonly Task<ProbeRun> RestrictedMain = Task.Run(() => ProbeRun.Execute("restricted", 0, quick: true));
    private static readonly Task<ProbeRun> LegacyMain = Task.Run(() => ProbeRun.Execute("legacy", 0, quick: true));
    private static readonly Task<ProbeRun> RestrictedSmallStack = Task.Run(() => ProbeRun.Execute("restricted", 1024, quick: true));

    public static IEnumerable<object[]> QuickProbes() =>
        Probes.All.Where(p => !p.Slow && p.Known == null).Select(p => new object[] { p.Name });

    private static void AssertPasses(ProbeRun run, string name)
    {
        Assert.True(run.Results.TryGetValue(name, out var o), run.Describe(name));
        Assert.True(o!.Status == "PASS", run.Describe(name) + "\n" + run.Log);
    }

    [Theory, MemberData(nameof(QuickProbes))]
    public void RestrictedPolicy_MainThread(string probe) => AssertPasses(RestrictedMain.Result, probe);

    [Theory, MemberData(nameof(QuickProbes))]
    public void DefaultPolicy_MainThread(string probe) => AssertPasses(LegacyMain.Result, probe);

    [Theory, MemberData(nameof(QuickProbes))]
    public void RestrictedPolicy_OneMegabyteThreadStack(string probe) => AssertPasses(RestrictedSmallStack.Result, probe);

    [Fact]
    public void TheRunnerSurvivesAStackOverflowInTheChild()
    {
        // The self-test probe overflows the stack on purpose. If the child were this process, the test host would die here.
        var run = ProbeRun.Execute("restricted", 0, quick: true, only: "selftest-crash", includeKnown: true, timeout: TimeSpan.FromSeconds(60));
        Assert.Equal("CRASH", run.Results["selftest-crash"].Status);
    }

    [Fact]
    public void TheProbeSetCoversTheFourBombFamilies()
    {
        var groups = Probes.All.GroupBy(p => p.Group).ToDictionary(g => g.Key, g => g.Count());
        Assert.True(groups["parser"] >= 30 && groups["xml"] >= 8 && groups["recursion"] >= 8, string.Join(", ", groups));
        foreach (var name in new[] { "xpath-parens", "xquery-parens", "xml-stylesheet-nesting", "xml-source-copy-of-serialize", "xml-source-load-only", "regex-nested-groups", "parse-json-deep-arrays", "xsl-evaluate-deep" })
            Assert.Contains(Probes.All, p => p.Name == name);
    }

    /// <summary>The full set (copy-of and serialization of 20 000-deep trees, 3000-step variable chains, 100 000-deep recursion): about 15 seconds per policy.</summary>
    [SlowFact]
    public void AllProbes_Full()
    {
        foreach (var policy in new[] { "restricted", "legacy" })
        {
            var run = ProbeRun.Execute(policy, 0, quick: false);
            var bad = run.Results.Where(kv => kv.Value.Status != "PASS").Select(kv => run.Describe(kv.Key)).ToList();
            Assert.True(bad.Count == 0, policy + ":\n" + string.Join("\n", bad));
        }
    }

    /// <summary>Smoke run of the fuzz harness in a child process (seed 1 is clean for the first 4000 cases; seeds 3 and 6 reach F7 and F8). Needs the repository to find its seed corpus.</summary>
    [SlowFact]
    public void FuzzHarness_Seed1_IsClean()
    {
        string crash = Path.Combine(Path.GetTempPath(), "securityfuzz-test-" + Guid.NewGuid().ToString("N"));
        var psi = new System.Diagnostics.ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            $"\"{Path.Combine(AppContext.BaseDirectory, "SecurityFuzz.dll")}\" fuzz --seed 1 --iterations 4000 --crash-dir \"{crash}\"")
        { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        using var p = System.Diagnostics.Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEndAsync();
        p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(240_000)) { p.Kill(true); Assert.Fail("fuzz harness timed out"); }
        string text = output.Result;
        try { Assert.True(p.ExitCode == 0, text); } finally { try { Directory.Delete(crash, true); } catch (IOException) { } }
    }

    // ---------------------------------------------------------------- former known vulnerabilities (SEC11-F1, F2, F3, F5; fixed by SEC13, kept as regression tests)

    private static void AssertKnownProbe(string name)
    {
        var run = ProbeRun.Execute("restricted", 0, quick: false, only: name, includeKnown: true, timeout: TimeSpan.FromSeconds(120));
        AssertPasses(run, name);
    }

    [Fact] public void F1_DeepEqualOfNestedArrays() => AssertKnownProbe("value-deep-equal-array");
    [Fact] public void F1_FlattenOfNestedArrays() => AssertKnownProbe("value-flatten-array");
    [Fact] public void F1_SerializeJsonOfNestedArrays() => AssertKnownProbe("value-serialize-json-array");
    [Fact] public void F1_SerializeAdaptiveOfNestedArrays() => AssertKnownProbe("value-serialize-adaptive-array");
    [Fact] public void F1_AtomizeNestedArrays() => AssertKnownProbe("value-atomize-array");
    [Fact] public void F1_DeepEqualOfNestedMaps() => AssertKnownProbe("value-deep-equal-map");
    [Fact] public void F1_SerializeJsonOfNestedMaps() => AssertKnownProbe("value-serialize-json-map");
    [Fact]
    public void F1_NestedArrays_InsideAnXsltRun_1MLevels() => AssertKnownProbe("xsl-deep-array-in-run-1m");

    [Fact]
    public void F2_RegexGroupNesting() => AssertKnownProbe("regex-nested-groups");

    [Fact]
    public void F2_RegexGroupNesting_InsideAnXsltRun_3MGroups() => AssertKnownProbe("xsl-regex-nested-groups-3m");

    [Fact]
    public void F3_VariableChainMemory() => AssertKnownProbe("xsl-variable-chain-large");

    [Fact]
    public void F5_JsonObjectNesting_SmallStack()
    {
        var run = ProbeRun.Execute("restricted", 1024, quick: false, only: "parse-json-deep-objects", includeKnown: true, timeout: TimeSpan.FromSeconds(120));
        AssertPasses(run, "parse-json-deep-objects");
    }
}
