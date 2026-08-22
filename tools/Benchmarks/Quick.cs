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
        "xp-sequence-nested-for", "xp-sequence-quantified", "xp-sequence-index-of", "xp-compile-only",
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
        XsltCompilerOptions Base() => new() { Security = XsltSecurityOptions.Permissive, ProcessorVersion = XsltProcessorVersion.Xslt30 };
        list.Add(new Scenario("optin-off-plain", "optin", Cycle(Base)));
        list.Add(new Scenario("optin-off-explicit", "optin", Cycle(() =>
        {
            var o = Base();
            o.StreamingExecution = false;       // streaming execution
            o.StreamabilityAnalysis = false;    // streamability analysis
            o.EnableAssertions = false;         // xsl:assert
            o.ExtensionFunctions = null;        // extension function set
            o.PackageResolver = null;           // package resolution
            o.SchemaAware = false;              // schema awareness (SC8)
            o.SchemaSet = null;
            o.SchemaResolver = null;
            return o;
        })));
        list.Add(ExtensionBench.QuickScenario());   // EX9: the only extension function scenario of the quick profile
        return list;
    }

    /// <summary>Pairs of scenarios that must allocate the same: the default-off cost of an opt-in feature is zero.</summary>
    private static readonly (string Plain, string Off)[] ZeroCostPairs = [("optin-off-plain", "optin-off-explicit")];

    public static int Run(Dictionary<string, string> o)
    {
        var file = new BaselineFile
        {
            Created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"),
            Machine = $"{Environment.ProcessorCount} cores, {RuntimeInformation.OSDescription.Trim()}, {RuntimeInformation.FrameworkDescription}, workstation non-concurrent GC",
            Scale = Scale,
            Profile = "quick",
            Commit = GitCommit(),
        };
        var sw = Stopwatch.StartNew();
        Console.WriteLine($"quick profile: scale {Scale}, {QuickHarness.Warmups} warm-up + {QuickHarness.Iterations} measured iterations per scenario");
        foreach (var s in All())
        {
            var r = QuickHarness.Measure(s);
            file.Results.Add(r);
            if (!r.Ok) Console.WriteLine($"{r.Name,-36} FAILED  {r.Error}");
            GC.Collect();
        }
        Console.WriteLine($"{file.Results.Count} scenarios in {sw.Elapsed.TotalSeconds:F1} s");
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
        var baselinePath = o.GetValueOrDefault("baseline") ?? FindBaseline();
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
            double threshold = double.Parse(o.GetValueOrDefault("threshold", "0.05"), CultureInfo.InvariantCulture);
            long floor = long.Parse(o.GetValueOrDefault("floor", "4096"), CultureInfo.InvariantCulture);
            if (Compare.RunQuick(baselinePath, file, threshold, floor) > 0) rc = 1;
        }
        else PrintTable(file);
        return rc;
    }

    private static void PrintTable(BaselineFile f)
    {
        Console.WriteLine($"{"scenario",-36} {"alloc KB",11} {"median ms",10}");
        foreach (var r in f.Results.Where(r => r.Ok)) Console.WriteLine($"{r.Name,-36} {r.AllocBytes / 1024.0,11:F1} {r.MedianMs,10:F2}");
        Console.WriteLine("Allocated bytes are the gate metric (deterministic). Times are informational: they vary 2-4x under machine load.");
    }

    /// <summary>The baseline next to the sources (found from the current directory or the build output), else the current directory.</summary>
    public static string FindBaseline()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "tools", "Benchmarks")))
                    return Path.Combine(d.FullName, "tools", "Benchmarks", DefaultBaselineName);
        return DefaultBaselineName;
    }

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
