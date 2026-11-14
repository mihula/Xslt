using Xslt.XPath.Xdm;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Xslt.Transform;
using static Benchmarks.Data;

namespace Benchmarks;

/// <summary>
/// The quick profile: a reduced subset of the default (non-opt-in) scenarios plus the default-off cost of the opt-in features.
/// Fixed warm-up and iteration counts (see <see cref="QuickHarness"/>) make allocated bytes the deterministic gate metric; time is informational.
/// </summary>
public static class Quick
{
    public const double Scale = 0.1;
    public const string DefaultBaselineName = "baseline-quick.json";

    private static readonly HashSet<string> Selected =
    [
        // XPath: path, predicate, string, sequence, compile
        "xp-path-descendant", "xp-path-child-steps", "xp-predicate-attr-eq", "xp-predicate-numeric", "xp-predicate-position",
        "xp-union-doc-order", "xp-string-functions", "xp-string-contains", "xp-regex-matches", "xp-distinct-values",
        "xp-sequence-nested-for", "xp-sequence-quantified", "xp-sequence-index-of", "xp-early-exit", "xp-early-exit-2", "xp-compile-only",
        // parse, compile
        "parse-flat-2mb", "parse-invoice-2mb", "parse-deep-1000", "parse-wide-2mb",
        "compile-small-stylesheet", "compile-100-templates", "compile-large-realistic",
        // XSLT
        "xs-identity-apply-templates", "xs-templates-modes", "xs-for-each", "xs-sort-numeric", "xs-sort-string", "xs-group-by",
        "xs-group-adjacent", "xs-group-starting-with", "xs-keys", "xs-number-any", "xs-number-single", "xs-format-number",
        "xs-regex-analyze-string", "xs-regex-replace", "xs-iterate",
        "xs-merge", "xs-invoice-realistic",
        // serialization
        "ser-xml", "ser-xml-indent", "ser-html", "ser-text", "ser-json",
        // stress: deep recursion and deep trees, wide document, many templates
        "st-recursion-named-template-5000", "st-recursion-function-5000", "st-deep-apply-templates-1000", "st-wide-document-apply", "st-many-templates-1000",
    ];

    public static List<Scenario> All()
    {
        var list = Scenarios.All(Scale, 0).Where(s => Selected.Contains(s.Name)).ToList();
        var missing = Selected.Where(n => list.All(s => s.Name != n)).ToList();
        if (missing.Count > 0) throw new InvalidOperationException("quick profile names not found: " + string.Join(", ", missing));

        // Quick-sized variants of the scenarios whose full-run size (20,000 items) is too slow for a per-merge profile: 2,000 items.
        void Q(string name, string decls) => list.Add(new Scenario(name, "xslt", () => RunXslt(Sheet(decls), Doc("flat", (long)(2_000_000 * Scale)))));
        Q("xs-format-datetime", "<xsl:template match='/'><out><xsl:for-each select='1 to 2000'><d><xsl:value-of select='format-dateTime(xs:dateTime(\"2025-01-01T10:00:00\") + xs:dayTimeDuration(\"PT1H\") * ., \"[Y0001]-[M01]-[D01] [H01]:[m01]\")'/></d></xsl:for-each></out></xsl:template>");
        Q("xs-format-integer", "<xsl:template match='/'><out><xsl:for-each select='1 to 2000'><d><xsl:value-of select='format-integer(., \"w\")'/></d></xsl:for-each></out></xsl:template>");
        Q("xs-maps-arrays", "<xsl:variable name='m' select='map:merge(for $i in 1 to 2000 return map { \"k\" || $i : $i })'/><xsl:template match='/'><out><xsl:for-each select='1 to 2000'><v><xsl:value-of select='$m(\"k\" || .)'/></v></xsl:for-each><xsl:value-of select='array:size(array:join(for $i in 1 to 200 return [1 to 10]))'/></out></xsl:template>");

        // Default-off cost of the opt-in features: the same stylesheet compiled and run without options vs with every opt-in option set to its default.
        const string decls = "<xsl:template match='/'><out><xsl:for-each select='/root/item'><r id='{@id}'><xsl:value-of select='@name'/></r></xsl:for-each></out></xsl:template>";
        var xsl = Sheet(decls);
        Func<Action> Cycle(Func<XsltCompilerOptions> make) => () =>
        {
            var doc = Doc("flat", (long)(2_000_000 * Scale));
            return () =>
            {
                var exe = new XsltCompiler(make()).Compile(new Uri("file:///bench/main.xsl"), new MemoryStream(Encoding.UTF8.GetBytes(xsl)));
                Transform(exe, doc)();
            };
        };
        XsltCompilerOptions Base() => new() { Security = Security(), ProcessorVersion = XsltProcessorVersion.Xslt30 };
        list.Add(new Scenario("optin-off-plain", "optin", Cycle(Base)));
        list.Add(new Scenario("optin-off-explicit", "optin", Cycle(() =>
        {
            var o = Base();
            o.EnableStreaming = false;       // streaming execution
            o.EnableStreamabilityAnalysis = false;    // streamability analysis
            o.EnableAssertions = false;         // xsl:assert
            o.ExtensionFunctions = null;        // extension function set
            o.PackageResolver = null;           // package resolution
            o.EnableSchemaAwareness = false;              // schema awareness (SC8)
            o.SchemaSet = null;
            o.SchemaResolver = null;
            return o;
        })));
        // Fixed per-Transform cost (thread hand-off, run state): 300 transformations of a one-item document (perf track item 1).
        list.Add(new Scenario("st-tiny-transforms-300", "stress", () =>
        {
            var exe = Compile(Sheet("<xsl:template match='/'><out><xsl:value-of select='/r/@a'/></out></xsl:template>"));
            var doc = XdmTreeBuilder.Parse("<r a='1'/>");
            return () => { for (int i = 0; i < 300; i++) { var t = exe.CreateTransformation(); t.InitialContextItem = doc.Root; t.Transform(); } };
        }));
        // Variable lookup with many globals (perf track item 2): 1,000 global variables, 3,000 stylesheet function calls and references to the first global.
        list.Add(new Scenario("st-globals-1000", "stress", () =>
        {
            var sb = new StringBuilder();
            for (int i = 0; i < 1000; i++) sb.Append($"<xsl:variable name='g{i}' select='{i}'/>");
            sb.Append("<xsl:function name='f:inc'><xsl:param name='x'/><xsl:sequence select='$x + 1'/></xsl:function>");
            sb.Append("<xsl:template match='/'><out><xsl:for-each select='1 to 3000'><v><xsl:value-of select='f:inc(.) + $g0 + $g999 + number(current())'/></v></xsl:for-each></out></xsl:template>");
            return RunXslt(Sheet(sb.ToString()), XdmTreeBuilder.Parse("<r/>"));
        }));
        list.Add(ExtensionBench.QuickScenario());   // EX9: the only extension function scenario of the quick profile
        return list;
    }

    /// <summary>Pairs of scenarios that must allocate the same: the default-off cost of an opt-in feature is zero.</summary>
    private static readonly (string Plain, string Off)[] ZeroCostPairs = [("optin-off-plain", "optin-off-explicit")];

    /// <summary>The policy name as written to the baseline file: null for permissive (the original baselines carry no field).</summary>
    private static string? PolicyField(string name) => name == "permissive" ? null : name;

    public static int Run(Dictionary<string, string> o)
    {
        if (o.ContainsKey("gate")) return PolicyGate(o);
        var policyName = o.GetValueOrDefault("policy", "permissive").ToLowerInvariant();
        if (!TryParsePolicy(policyName, out var policy)) { Console.Error.WriteLine("--policy must be permissive, legacy or restricted"); return 2; }
        Policy = policy;
        bool steps = o.ContainsKey("steps");
        var file = new BaselineFile
        {
            Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            Machine = $"{Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}, workstation non-concurrent GC",
            Scale = Scale,
            Profile = "quick",
            Policy = PolicyField(policyName),
            Commit = GitCommit(),
        };
        Collect(file, policyName, steps);
        int failures = file.Results.Count(r => !r.Ok);
        foreach (var (plain, off) in ZeroCostPairs)
        {
            var a = file.Results.First(r => r.Name == plain); var b = file.Results.First(r => r.Name == off);
            // Equal up to run-to-run jitter of a few hundred bytes (background JIT/tiering): 0.5 % or 1 KB.
            if (a.Ok && b.Ok && Math.Abs(a.AllocBytes - b.AllocBytes) > Math.Max(1024, a.AllocBytes / 200))
            {
                Console.WriteLine($"ZERO-COST VIOLATION: {off} allocates {b.AllocBytes} B, {plain} {a.AllocBytes} B (difference {b.AllocBytes - a.AllocBytes} B)");
                failures++;
            }
            else if (a.Ok && b.Ok) Console.WriteLine($"zero-cost check ok: {off} = {plain} = {a.AllocBytes} B");
        }

        if (o.TryGetValue("out", out var outPath)) { file.Save(outPath); Console.WriteLine($"Saved {outPath}"); }
        var baselinePath = o.GetValueOrDefault("baseline") ?? FindBaseline(policyName);
        if (o.ContainsKey("update-baseline"))
        {
            if (failures > 0) { Console.Error.WriteLine("not updating the baseline: the run has failures"); return 1; }
            file.Save(baselinePath);
            Console.WriteLine($"Baseline updated: {baselinePath} (commit {file.Commit}, {file.Created}). Orchestrator only.");
            return 0;
        }
        int rc = failures > 0 ? 1 : 0;
        if (o.ContainsKey("compare"))
        {
            if (File.Exists(baselinePath) && (BaselineFile.Load(baselinePath).Policy ?? "permissive") != policyName)
            {
                Console.Error.WriteLine($"baseline {baselinePath} was taken under policy {BaselineFile.Load(baselinePath).Policy ?? "permissive"}, this run is {policyName}");
                return 1;
            }
            double threshold = double.Parse(o.GetValueOrDefault("threshold", "0.05"), CultureInfo.InvariantCulture);
            long floor = long.Parse(o.GetValueOrDefault("floor", "4096"), CultureInfo.InvariantCulture);
            if (Compare.RunQuick(baselinePath, file, threshold, floor) > 0) rc = 1;
        }
        else PrintTable(file);
        return rc;
    }

    /// <summary>Measures every scenario under the current <see cref="Data.Policy"/> into <paramref name="file"/>; scenarios the policy itself refuses are printed and left out.</summary>
    internal static void Collect(BaselineFile file, string policyName, bool steps)
    {
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"quick profile: policy {policyName}, scale {Scale}, {QuickHarness.Warmups} warm-up + {QuickHarness.Iterations} measured iterations per scenario");
        foreach (var s in All())
        {
            var r = QuickHarness.Measure(s);
            if (!r.Ok && policyName != "permissive" && r.Error!.Contains(": XSEC", StringComparison.Ordinal))
            {
                // the policy itself refuses this scenario (for example Restricted allows 2,000 nested calls, the recursion scenarios use 5,000): a result, not a failure; left out of the profile
                Console.WriteLine($"{r.Name,-36} DENIED by policy {policyName}, not part of this profile: {r.Error}");
                GC.Collect();
                continue;
            }
            file.Results.Add(r);
            if (!r.Ok) Console.WriteLine($"{r.Name,-36} FAILED  {r.Error}");
            else if (steps) r.Steps = CountStepsOf(s);
            GC.Collect();
        }
        Console.WriteLine($"{file.Results.Count} scenarios in {sw.Elapsed.TotalSeconds:F1} s");
    }

    /// <summary>
    /// The flip gate of the brief (D1, LIM5): <c>quick --gate</c> runs the profile under Permissive and under Restricted in one process and compares the two runs, not either of them with a committed
    /// baseline (so it moves with the code and needs no baseline update). Allocation is the metric: the total of the scenarios both profiles contain may be at most <c>--margin</c> (default 0.5 percent) higher
    /// under Restricted; every scenario above it is named. Exit 1 when the margin is exceeded or a scenario fails. The sum of the minimum times is printed for information (the time gate is <c>budget --policy restricted</c>).
    /// </summary>
    private static int PolicyGate(Dictionary<string, string> o)
    {
        double margin = double.Parse(o.GetValueOrDefault("margin", "0.005"), CultureInfo.InvariantCulture);
        BaselineFile Run(string name)
        {
            TryParsePolicy(name, out var p);
            Policy = p;
            var f = new BaselineFile { Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"), Scale = Scale, Profile = "quick", Policy = PolicyField(name), Commit = GitCommit() };
            Collect(f, name, false);
            return f;
        }
        var perm = Run("permissive");
        var restr = Run("restricted");
        var common = restr.Results.Where(r => r.Ok).Join(perm.Results.Where(r => r.Ok), r => r.Name, r => r.Name, (r, p) => (R: r, P: p)).ToList();
        long sumP = common.Sum(c => c.P.AllocBytes), sumR = common.Sum(c => c.R.AllocBytes);
        double ratio = sumP > 0 ? (double)sumR / sumP - 1 : 0;
        Console.WriteLine();
        Console.WriteLine($"{"scenario",-36} {"permissive KB",14} {"restricted KB",14} {"delta %",8}");
        foreach (var (r, p) in common.Where(c => c.R.AllocBytes != c.P.AllocBytes).OrderByDescending(c => (double)c.R.AllocBytes / Math.Max(1, c.P.AllocBytes)))
            Console.WriteLine($"{r.Name,-36} {p.AllocBytes / 1024.0,14:F1} {r.AllocBytes / 1024.0,14:F1} {((double)r.AllocBytes / Math.Max(1, p.AllocBytes) - 1) * 100,8:F2}{(r.AllocBytes > p.AllocBytes * (1 + margin) && r.AllocBytes - p.AllocBytes > 1024 ? "  above the margin" : "")}");
        double minP = common.Sum(c => c.P.MinMs), minR = common.Sum(c => c.R.MinMs);
        Console.WriteLine($"{"TOTAL (common scenarios)",-36} {sumP / 1024.0,14:F1} {sumR / 1024.0,14:F1} {ratio * 100,8:F2}   ({common.Count} scenarios; minimum times {minP:F1} against {minR:F1} ms, {(minP > 0 ? (minR / minP - 1) * 100 : 0):F1} %, informational)");
        int failures = perm.Results.Count(r => !r.Ok) + restr.Results.Count(r => !r.Ok);
        bool ok = ratio <= margin && failures == 0;
        Console.WriteLine(ok ? $"GATE ok: Restricted allocates {ratio * 100:F2} % more than Permissive (margin {margin * 100:F2} %)" : $"GATE FAILED: Restricted allocates {ratio * 100:F2} % more than Permissive (margin {margin * 100:F2} %), {failures} failing scenario(s)");
        return ok ? 0 : 1;
    }

    private static void PrintTable(BaselineFile f)
    {
        bool steps = f.Results.Any(r => r.Steps != null);
        Console.WriteLine($"{"scenario",-36} {"alloc KB",11} {"median ms",10} {"min ms",10}" + (steps ? $" {"steps",14}" : ""));
        foreach (var r in f.Results.Where(r => r.Ok)) Console.WriteLine($"{r.Name,-36} {r.AllocBytes / 1024.0,11:F1} {r.MedianMs,10:F2} {r.MinMs,10:F2}" + (steps ? $" {(r.Steps is long n ? n.ToString("N0", CultureInfo.InvariantCulture) : "-"),14}" : ""));
        if (steps) Console.WriteLine($"steps: ExecutionBudget ticks of one iteration (scenarios that run no transformation show -). Largest: {f.Results.Where(r => r.Steps != null).MaxBy(r => r.Steps)?.Name} {f.Results.Max(r => r.Steps):N0}");
        Console.WriteLine("Allocated bytes are the gate metric (deterministic). Times are informational: they vary 2-4x under machine load.");
    }

    /// <summary>The baseline next to the sources (found from the current directory or the build output), else the current directory.</summary>
    public static string FindBaseline(string policy = "permissive")
    {
        var name = policy == "permissive" ? DefaultBaselineName : $"baseline-quick-{policy}.json";
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "tools", "Benchmarks")))
                    return Path.Combine(d.FullName, "tools", "Benchmarks", name);
        return name;
    }

    /// <summary>One extra iteration with a counting budget: the steps the scenario consumes (null when it runs no transformation through <see cref="Data.Transform"/>).</summary>
    private static long? CountStepsOf(Scenario s)
    {
        try
        {
            var action = s.Setup();
            Data.Steps = 0; Data.CountSteps = true;
            try { action(); } finally { Data.CountSteps = false; }
            return Data.Steps > 0 ? Data.Steps : null;
        }
        catch { return null; }
    }

    internal static string CurrentCommit() => GitCommit();

    private static string GitCommit()
    {
        try
        {
            var psi = new ProcessStartInfo("git", "rev-parse --short HEAD") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = Directory.GetCurrentDirectory() };
            using var p = Process.Start(psi)!;
            var s = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit();
            return p.ExitCode == 0 ? s : "unknown";
        }
        catch { return "unknown"; }
    }
}
