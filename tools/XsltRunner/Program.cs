using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Xslt.Tools.Baseline;

namespace XsltRunner;

public sealed class CliOptions
{
    public string Suite { get; set; } = Environment.GetEnvironmentVariable("XSLT30_PATH") ?? @"C:\Projects\_github\xslt30-test";
    public string? Set { get; set; }
    public string? Test { get; set; }
    public string Out { get; set; } = "xslt-results";
    // S9a: 20 s (was 10 s): the streaming tests parse 5 to 10 MB documents on every core, which stretches unrelated tests (number-2501) past 10 s.
    public int TimeoutMs { get; set; } = 20000;
    public bool Verbose { get; set; }
    public bool ExcludeHeavy { get; set; }
    /// <summary>P6.2-A4: run the streamability analysis for every test at level 30 (bucket G included), to measure false rejections of the analysis.</summary>
    public bool StreamabilityAll { get; set; }
    /// <summary>P6.4b: also run the W3C sweep-and-posture tests (tests/sandp, bucket S) at level 30; off by default.</summary>
    public bool IncludeSandp { get; set; }
    /// <summary>T9: level 30 differential gate: run every bucket G test in memory and with StreamingExecution, compare, report (never a regression).</summary>
    public bool StreamingExecution { get; set; }
    public bool UpdateBaseline { get; set; }
    public bool CheckBaseline { get; set; }
    public string? AcceptRegressions { get; set; }
    public string? AllowedSkips { get; set; }
    public bool AllowSuiteChange { get; set; }
    public bool CheckSurvey { get; set; }
    public bool Stub { get; set; }
    /// <summary>EX7: register <see cref="ExtensionFunctionFixtures"/> with the engine, satisfy <c>extension-function</c> dependencies by value, and also run the runner-owned mini catalog (tools/XsltRunner/extension-catalog). Off by default; never used for baselines.</summary>
    public bool ExtensionFixtures { get; set; }
    /// <summary>SC7: the schema level (<c>--schema</c>): environment schemas become <c>XsdSchemaSet</c>s, validated sources are validated, <c>schema_aware</c> tests are applicable (buckets SA, SB, SC). Off by default; never used for the existing baselines.</summary>
    public bool Schema { get; set; }
    /// <summary>XQ8: install the XQuery engine, so <c>fn:load-xquery-module</c> runs real modules (the environment resources of the test) instead of raising FOQM0006. Off by default; never used for baselines.</summary>
    public bool XQuery { get; set; }
    public string? ExcludeSet { get; set; }
    public int HeavyTimeoutMs { get; set; } = 2000;
    public int HeavyParallelism { get; set; } = Math.Min(8, Environment.ProcessorCount);
    public string? Baseline { get; set; }
    public int Parallelism { get; set; } = Environment.ProcessorCount;
    public string? SkipList { get; set; }
    /// <summary>The run level: 20 (default, the A20 gate) or 30 (XSLT 3.0 measurement with buckets F and G).</summary>
    public int Level { get; set; } = Applicability.Level20;

    public static CliOptions Parse(string[] args)
    {
        var o = new CliOptions();
        bool outGiven = false;
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"missing value for {args[i]}");
            switch (args[i])
            {
                case "--suite": o.Suite = Next(); break;
                case "--set": o.Set = Next(); break;
                case "--test": o.Test = Next(); break;
                case "--out": o.Out = Next(); outGiven = true; break;
                case "--timeout-ms": o.TimeoutMs = int.Parse(Next()); break;
                case "--verbose": o.Verbose = true; break;
                case "--exclude-heavy": o.ExcludeHeavy = true; break;
                case "--streamability-all": o.StreamabilityAll = true; break;
                case "--include-sandp": o.IncludeSandp = true; break;
                case "--streaming-execution": o.StreamingExecution = true; break;
                case "--update-baseline": o.UpdateBaseline = true; break;
                case "--check-baseline": o.CheckBaseline = true; break;
                case "--check-survey": o.CheckSurvey = true; break;
                case "--stub": o.Stub = true; break;
                case "--extension-fixtures": o.ExtensionFixtures = true; break;
                case "--schema": o.Schema = true; break;
                case "--xquery": o.XQuery = true; break;
                case "--exclude-set": o.ExcludeSet = Next(); break;
                case "--heavy-parallel": o.HeavyParallelism = int.Parse(Next()); break;
                case "--heavy-timeout-ms": o.HeavyTimeoutMs = int.Parse(Next()); break;
                case "--baseline": o.Baseline = Next(); break;
                case "--accept-regressions": o.AcceptRegressions = Next(); break;
                case "--allowed-skips": o.AllowedSkips = Next(); break;
                case "--allow-suite-change": o.AllowSuiteChange = true; break;
                case "--parallel": o.Parallelism = int.Parse(Next()); break;
                case "--skip-list": o.SkipList = Next(); break;
                case "--xslt":
                    o.Level = Next() switch { "20" => Applicability.Level20, "30" => Applicability.Level30, var v => throw new ArgumentException($"--xslt takes 20 or 30, not {v}") };
                    break;
                default: throw new ArgumentException($"unknown argument {args[i]}");
            }
        }
        if (o.Schema && !outGiven) o.Out += "-schema";
        return o;
    }
}

public static class Program
{
    private const string Usage = "XsltRunner --suite <path> [--set <name|dir|file glob>] [--test <name glob>] [--exclude-heavy] [--streamability-all] [--include-sandp] [--streaming-execution] [--out <dir>] [--timeout-ms 10000] [--verbose]\n" +
        "            [--update-baseline [--accept-regressions <idfile>]] [--check-baseline [--allow-suite-change]] [--baseline <file>] [--allowed-skips <file>] [--parallel N] [--skip-list <file>] [--check-survey] [--stub] [--extension-fixtures] [--exclude-set <glob>] [--heavy-timeout-ms 2000] [--heavy-parallel 8] [--xslt 20|30] [--schema]";

    /// <summary>Test sets that take very long (the catalog itself marks unicode-90 as "very slow"); skipped by --exclude-heavy.</summary>
    public static readonly string[] HeavySets = ["misc/unicode-90", "misc/regex-syntax-xslt20"];

    public static Regex Glob(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.CultureInvariant);

    public static bool SetMatches(Regex glob, SetRef s) => glob.IsMatch(s.Name) || glob.IsMatch(s.Dir) || glob.IsMatch(s.File);

    public static bool IsHeavy(SetRef s) => HeavySets.Contains(s.Dir, StringComparer.Ordinal);

    private static string ToolDir()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "tools", "XsltRunner");
                if (Directory.Exists(p)) return p;
            }
        return Directory.GetCurrentDirectory();
    }

    public static int Main(string[] args)
    {
        CliOptions o;
        try { o = CliOptions.Parse(args); }
        catch (Exception ex) when (ex is ArgumentException or FormatException) { Console.Error.WriteLine(ex.Message); Console.Error.WriteLine(Usage); return 2; }

        if (!File.Exists(Path.Combine(o.Suite, "catalog.xml"))) { Console.Error.WriteLine($"catalog.xml not found in {o.Suite}"); return 2; }
        var sw = Stopwatch.StartNew();
        var setGlob = o.Set == null ? null : Glob(o.Set);
        var testGlob = o.Test == null ? null : Glob(o.Test);
        var sets = Catalog.LoadSets(o.Suite).Where(s => setGlob == null || SetMatches(setGlob, s)).ToList();
        if (o.XQuery) XQueryMode.Install();   // XQ8
        var extensions = o.ExtensionFixtures ? ExtensionFunctionFixtures.Set : null;   // EX7
        if (o.ExtensionFixtures) sets.AddRange(ExtensionFixtureMode.Sets(ToolDir()).Where(s => setGlob == null || SetMatches(setGlob, s)));
        var skipList = LoadSkipList(o.SkipList ?? Path.Combine(ToolDir(), "skiplist.txt"));

        if (o.StreamingExecution && o.Level < Applicability.Level30) { Console.Error.WriteLine("--streaming-execution applies to --xslt 30 only"); return 2; }
        if (o.Level >= Applicability.Level30) AssertionEvaluator.Language = Xslt.XPath.Evaluation.XPathLanguageVersion.XPath31;
        var engine = EngineBinding.Create(o.Stub, o.Level, extensions);
        Console.WriteLine($"engine: {engine.Name}; level {o.Level}{(o.Schema ? " (schema)" : "")}; {sets.Count} test-sets");
        var schemas = o.Schema ? new SchemaEnvironments() : null;   // SC7
        var executor = new TestExecutor(engine, SupportTable.ForXsltTransform(o.Level, extensions, o.Schema), o.TimeoutMs) { StreamabilityAll = o.StreamabilityAll, Differential = o.StreamingExecution, Schema = schemas };
        // Heavy sets (misc/unicode-90) run many seconds per test; a timed-out worker keeps spinning, so they get a shorter timeout.
        var heavyExecutor = new TestExecutor(engine, SupportTable.ForXsltTransform(o.Level, extensions, o.Schema), Math.Min(o.TimeoutMs, o.HeavyTimeoutMs)) { StreamabilityAll = o.StreamabilityAll, Differential = o.StreamingExecution, Schema = schemas };
        var excludeGlob = o.ExcludeSet == null ? null : Glob(o.ExcludeSet);
        var results = new ConcurrentBag<TestResult>();
        var bucketCounts = new ConcurrentDictionary<Bucket, int>();
        var perFile = new ConcurrentDictionary<string, int[]>(StringComparer.Ordinal);
        int done = 0;
        Parallel.ForEach(sets, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, o.Parallelism) }, s =>
        {
            TestSet set;
            try { set = Catalog.LoadSet(o.Suite, s.File); }
            catch (Exception ex)
            {
                results.Add(new TestResult(s.Name, "(test-set)", Status.Crash, "cannot load test-set: " + ex.Message, "", "crash: test-set load"));
                return;
            }
            var counts = new int[Enum.GetValues<Bucket>().Length];
            // Tests of one set normally run in sequence; a heavy set (hundreds of independent, multi-second tests)
            // is spread over the cores instead, otherwise a full run takes the better part of an hour.
            void RunCase(TestCase tc)
            {
                var bucket = StreamingBucket.Classify(set, tc, o.Level, o.Schema);
                bucketCounts.AddOrUpdate(bucket, 1, (_, n) => n + 1);
                Interlocked.Increment(ref counts[(int)bucket]);
                if (testGlob != null && !testGlob.IsMatch(tc.Name)) return;
                TestResult r;
                if (excludeGlob != null && SetMatches(excludeGlob, s)) r = new TestResult(set.Name, tc.Name, Status.Skip, "excluded: --exclude-set");
                else if (o.ExcludeHeavy && IsHeavy(s)) r = new TestResult(set.Name, tc.Name, Status.Skip, "excluded: heavy test-set");
                else if (SkipReason(skipList, set.Name, tc.Name) is { } why)
                    r = new TestResult(set.Name, tc.Name, Status.Skip, "skip-list: " + why);
                else
                {
                    var started = Stopwatch.StartNew();
                    r = (IsHeavy(s) ? heavyExecutor : executor).Run(set, tc);
                    if (o.Verbose && started.ElapsedMilliseconds > 3000) Console.WriteLine($"SLOW    {r.Key} {started.ElapsedMilliseconds} ms");
                }
                r = r with { SchemaClass = SchemaClasses.Of(set, tc), Bucket = o.Schema ? bucket.ToString() : "" };
                results.Add(r);
                if (o.Verbose) Console.WriteLine($"{r.Status.ToString().ToUpperInvariant(),-7} {r.Key}  {r.Detail.Split('\n')[0]}");
            }
            if (IsHeavy(s) && o.HeavyParallelism > 1)
                Parallel.ForEach(set.Cases, new ParallelOptions { MaxDegreeOfParallelism = o.HeavyParallelism }, RunCase);
            else
                foreach (var tc in set.Cases) RunCase(tc);
            perFile[s.File] = counts;
            int n = Interlocked.Increment(ref done);
            if (!o.Verbose && n % 50 == 0) Console.Error.WriteLine($"  ... {n}/{sets.Count} test-sets");
        });

        if (o.IncludeSandp)
        {
            if (o.Level < Applicability.Level30) { Console.Error.WriteLine("--include-sandp applies to --xslt 30 only"); return 2; }
            foreach (var s in Sandp.FindSets(o.Suite).Where(s => setGlob == null || SetMatches(setGlob, s) || setGlob.IsMatch(s.File)))
            {
                if (excludeGlob != null && SetMatches(excludeGlob, s)) continue;
                var rs = Sandp.RunSet(o.Suite, s, n => testGlob == null || testGlob.IsMatch(n));
                foreach (var r in rs) results.Add(r);
                bucketCounts.AddOrUpdate(Bucket.S, rs.Count, (_, n) => n + rs.Count);
                if (o.Verbose) foreach (var r in rs) Console.WriteLine($"{r.Status.ToString().ToUpperInvariant(),-7} {r.Key}  {r.Detail.Split('\n')[0]}");
            }
        }
        var all = results.ToList();
        var buckets = Enum.GetValues<Bucket>().ToDictionary(b => b, b => bucketCounts.GetValueOrDefault(b));
        Console.WriteLine();
        Console.Write(Reporting.SetTable(all));
        Console.WriteLine();
        Console.WriteLine(Reporting.BucketLine(buckets, o.Level, o.Schema) + (o.IncludeSandp ? $" (includes bucket S sandp={buckets[Bucket.S]})" : ""));
        Console.WriteLine(Reporting.SummaryLine(all, o.Level));
        if (o.Schema) { Console.WriteLine(); Console.Write(Reporting.SchemaLevelTable(all)); }
        if (o.StreamingExecution)
        {
            var comparisons = executor.Comparisons.Concat(heavyExecutor.Comparisons).ToList();
            Console.WriteLine();
            Console.Write(StreamingDifferential.Report(comparisons));
            Directory.CreateDirectory(o.Out);
            File.WriteAllText(Path.Combine(o.Out, "streaming-differences.txt"), StreamingDifferential.Report(comparisons), new System.Text.UTF8Encoding(false));
        }
        Console.WriteLine($"elapsed {sw.Elapsed.TotalSeconds:F1}s; abandoned (timed-out) threads: {executor.AbandonedThreads + heavyExecutor.AbandonedThreads}");
        Reporting.WriteOutputs(o.Out, all, buckets, o.Level, o.Schema);
        Console.WriteLine($"wrote results.json, results.csv, failures-summary.md to {Path.GetFullPath(o.Out)}");

        int exit = 0;
        // The survey CSV describes the XSLT 2.0 run only; baseline.json gates the 2.0 run and baseline-30.json the 3.0 run.
        if (o.Level != Applicability.Level20 && o.CheckSurvey)
        {
            Console.Error.WriteLine("--check-survey applies to the default level (--xslt 20) only");
            return 2;
        }
        if (o.CheckSurvey)
        {
            var csv = Path.Combine(ToolDir(), "applicable-sets.csv");
            var diffs = Survey.Compare(csv, perFile);
            Console.WriteLine($"survey check against {csv}: {(diffs.Count == 0 ? "OK" : diffs.Count + " differences")}");
            foreach (var d in diffs.Take(50)) Console.WriteLine("  " + d);
            if (diffs.Count > 0) exit = 1;
        }

        var baselinePath = o.Baseline ?? Path.Combine(ToolDir(), o.Schema ? $"baseline-schema-{o.Level}.json" : o.Level == Applicability.Level20 ? "baseline.json" : "baseline-30.json");   // the XSLT 3.0 run has its own gate file
        // in scope: baseline passes of the sets that were selected and not excluded on purpose (--exclude-set, --exclude-heavy), narrowed by --test; sets that failed to load or ran nothing are still in scope
        var inScopeSets = sets.Where(s => !(excludeGlob != null && SetMatches(excludeGlob, s)) && !(o.ExcludeHeavy && IsHeavy(s))).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        if (o.IncludeSandp) foreach (var r in all) inScopeSets.Add(r.Set);
        int baselineExit = BaselineGate.Execute(new BaselineGate.Request
        {
            BaselinePath = baselinePath,
            Observed = Reporting.Observe(all),
            InScope = k => inScopeSets.Contains(BaselineGate.SetOf(k)) && (testGlob == null || testGlob.IsMatch(BaselineGate.TestOf(k))),
            Check = o.CheckBaseline,
            Update = o.UpdateBaseline,
            AcceptRegressionsFile = o.AcceptRegressions,
            AllowedSkipsFile = o.AllowedSkips ?? Path.Combine(ToolDir(), "allowed-skips.txt"),
            AllowSuiteChange = o.AllowSuiteChange,
            SuiteDir = o.Suite,
        }, Console.Out, Console.Error);
        if (baselineExit != 0) exit = baselineExit;
        // Timed-out workers may still be running; exit explicitly rather than waiting for them.
        Environment.Exit(exit);
        return exit;
    }

    /// <summary>The skip-list reason for a test (exact name, "set/name", or a wildcard entry such as <c>unicode90-C-*</c>), or null.</summary>
    public static string? SkipReason(Dictionary<string, string> skipList, string set, string test)
    {
        if (skipList.TryGetValue(set + "/" + test, out var why) || skipList.TryGetValue(test, out why)) return why;
        foreach (var (key, reason) in skipList)
            if (key.Contains('*') || key.Contains('?'))
                if (Glob(key).IsMatch(test) || Glob(key).IsMatch(set + "/" + test)) return reason;
        return null;
    }

    /// <summary>Optional file: one "testName reason" or "set/testName reason" per line (wildcards * and ? allowed); quarantines tests that kill the process (stack overflow).</summary>
    public static Dictionary<string, string> LoadSkipList(string path)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(path)) return d;
        foreach (var line in File.ReadAllLines(path))
        {
            var t = line.Trim();
            if (t.Length == 0 || t[0] == '#') continue;
            var i = t.IndexOf(' ');
            d[i < 0 ? t : t[..i]] = i < 0 ? "quarantined" : t[(i + 1)..].Trim();
        }
        return d;
    }
}

/// <summary>Cross-check of the per-set bucket counts against the survey CSV (applicable-sets.csv).</summary>
public static class Survey
{
    public static List<string> Compare(string csvPath, IReadOnlyDictionary<string, int[]> perFile)
    {
        var diffs = new List<string>();
        if (!File.Exists(csvPath)) { diffs.Add("survey file not found: " + csvPath); return diffs; }
        var lines = File.ReadAllLines(csvPath).Skip(1).Where(l => l.Length > 0);
        foreach (var line in lines)
        {
            var f = line.Split(',');
            // group,sub,test_set,file,total,A,B,C,D,E
            var file = f[3];
            if (!perFile.TryGetValue(file, out var c)) continue; // set not selected in this run
            var expected = f[5..10].Select(int.Parse).ToArray();
            if (!expected.SequenceEqual(c.Take(5))) diffs.Add($"{file}: survey A/B/C/D/E {string.Join('/', expected)}, runner {string.Join('/', c.Take(5))}");
        }
        return diffs;
    }
}
