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

    // ---------------------------------------------------------------- known vulnerabilities (skipped; remove the Skip when the finding is fixed)

    private static void AssertKnownProbe(string name)
    {
        var run = ProbeRun.Execute("restricted", 0, quick: false, only: name, includeKnown: true, timeout: TimeSpan.FromSeconds(120));
        AssertPasses(run, name);
    }

    private const string F1 = "SEC11-F1: nested arrays/maps (about 2300 levels, built with fold-left) overflow the stack of an XPath-only/XQuery host thread in deep-equal, array:flatten, data(), serialize json/adaptive; the evaluator has no recursion guard for values. XSLT runs are protected by their large stack.";

    [Fact(Skip = F1)] public void F1_DeepEqualOfNestedArrays() => AssertKnownProbe("value-deep-equal-array");
    [Fact(Skip = F1)] public void F1_FlattenOfNestedArrays() => AssertKnownProbe("value-flatten-array");
    [Fact(Skip = F1)] public void F1_SerializeJsonOfNestedArrays() => AssertKnownProbe("value-serialize-json-array");
    [Fact(Skip = F1)] public void F1_SerializeAdaptiveOfNestedArrays() => AssertKnownProbe("value-serialize-adaptive-array");
    [Fact(Skip = F1)] public void F1_AtomizeNestedArrays() => AssertKnownProbe("value-atomize-array");
    [Fact(Skip = F1)] public void F1_DeepEqualOfNestedMaps() => AssertKnownProbe("value-deep-equal-map");
    [Fact(Skip = F1)] public void F1_SerializeJsonOfNestedMaps() => AssertKnownProbe("value-serialize-json-map");
    [Fact(Skip = F1 + " Inside an XSLT run (256 MB stack) the same operations survive 200 000 levels and overflow at 1 000 000, which fold-left builds in seconds when no MaxSteps is set.")]
    public void F1_NestedArrays_InsideAnXsltRun_1MLevels() => AssertKnownProbe("xsl-deep-array-in-run-1m");

    [Fact(Skip = "SEC11-F2: the regex translator parser (RegexTranslator.Parser.ParseAtom/ParsePiece/ParseBranch) recurses once per group with no depth limit: matches('a', '((((...a))))') with 100 000 groups kills the process.")]
    public void F2_RegexGroupNesting() => AssertKnownProbe("regex-nested-groups");

    [Fact(Skip = "SEC11-F2: also inside an XSLT run (256 MB stack): a stylesheet with a regex of 3 000 000 nested groups (6 MB of text) overflows the stack; 100 000 groups survive.")]
    public void F2_RegexGroupNesting_InsideAnXsltRun_3MGroups() => AssertKnownProbe("xsl-regex-nested-groups-3m");

    [Fact(Skip = "SEC11-F3: a stylesheet with a chain of 20 000 local variables (each defined from the previous one, 400 KB of text) needs more than 3 GB and about a minute (OutOfMemoryException): memory is quadratic in the chain length.")]
    public void F3_VariableChainMemory() => AssertKnownProbe("xsl-variable-chain-large");

    [Fact(Skip = "SEC11-F5: JsonParser.ParseObject recurses to a fixed depth of 2000 (JsonParser.Value) without a stack check; on a 1 MB thread stack parse-json of 2000 nested objects overflows the stack (intermittent, depends on JIT tiering).")]
    public void F5_JsonObjectNesting_SmallStack()
    {
        var run = ProbeRun.Execute("restricted", 1024, quick: false, only: "parse-json-deep-objects", includeKnown: true, timeout: TimeSpan.FromSeconds(120));
        AssertPasses(run, "parse-json-deep-objects");
    }
}
