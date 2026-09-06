using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.RegularExpressions;
using Xslt.Tools.Baseline;
using Xslt.XPath.Evaluation;

namespace Qt3Runner;

public sealed class CliOptions
{
    public string Suite { get; set; } = Environment.GetEnvironmentVariable("QT3_PATH") ?? @"C:\Projects\_github\qt3tests";
    public string? Set { get; set; }
    public string? Test { get; set; }
    public string Out { get; set; } = "qt3-results";
    public int TimeoutMs { get; set; } = 5000;
    public bool Verbose { get; set; }
    public bool UpdateBaseline { get; set; }
    public bool CheckBaseline { get; set; }
    public string? AcceptRegressions { get; set; }
    public string? AllowedSkips { get; set; }
    public bool AllowSuiteChange { get; set; }
    public string? Baseline { get; set; }
    public int Parallelism { get; set; } = Environment.ProcessorCount;
    public string? SkipList { get; set; }
    public Xp10Mode Xp10 { get; set; }
    /// <summary>XPath level to run (20, 30 or 31). 20 reproduces the frozen XPath 2.0 gate.</summary>
    public XPathLanguageVersion LanguageVersion { get; set; } = XPathLanguageVersion.XPath20;
    /// <summary>Engine behind the level: <c>expression</c> (XPathExpression; the default at the XPath levels) or <c>xquery</c> (Xslt.XQuery adapter; the default at the XQuery level, where prolog-bearing queries need it).</summary>
    public string? Engine { get; set; }
    private bool _outGiven;
    /// <summary>Run test sets of work packages that have not landed too (raw state at levels 30 and 31).</summary>
    public bool IncludeUnlanded { get; set; }
    /// <summary>SC7: the schema level (<c>--schema</c>): environment schemas become <c>XsdSchemaSet</c>s, validated sources are validated, schema dependencies are applicable. Off by default.</summary>
    public bool Schema { get; set; }

    public static CliOptions Parse(string[] args)
    {
        var o = new CliOptions();
        for (int i = 0; i < args.Length; i++)
        {
            string Next() => i + 1 < args.Length ? args[++i] : throw new ArgumentException($"missing value for {args[i]}");
            switch (args[i])
            {
                case "--suite": o.Suite = Next(); break;
                case "--set": o.Set = Next(); break;
                case "--test": o.Test = Next(); break;
                case "--out": o.Out = Next(); o._outGiven = true; break;
                case "--timeout-ms": o.TimeoutMs = int.Parse(Next()); break;
                case "--verbose": o.Verbose = true; break;
                case "--update-baseline": o.UpdateBaseline = true; break;
                case "--check-baseline": o.CheckBaseline = true; break;
                case "--baseline": o.Baseline = Next(); break;
                case "--accept-regressions": o.AcceptRegressions = Next(); break;
                case "--allowed-skips": o.AllowedSkips = Next(); break;
                case "--allow-suite-change": o.AllowSuiteChange = true; break;
                case "--parallel": o.Parallelism = int.Parse(Next()); break;
                case "--skip-list": o.SkipList = Next(); break;
                case "--xpath":
                    o.LanguageVersion = Next() switch
                    {
                        "20" => XPathLanguageVersion.XPath20,
                        "30" => XPathLanguageVersion.XPath30,
                        "31" => XPathLanguageVersion.XPath31,
                        var bad => throw new ArgumentException($"--xpath expects 20, 30 or 31, not {bad}"),
                    };
                    break;
                case "--xquery":
                    o.LanguageVersion = Next() switch
                    {
                        "31" => XPathLanguageVersion.XQuery31,
                        var bad => throw new ArgumentException($"--xquery expects 31, not {bad}"),
                    };
                    break;
                case "--engine":
                    o.Engine = Next() switch { "expression" => "expression", "xquery" => "xquery", var bad => throw new ArgumentException($"--engine expects expression or xquery, not {bad}") };
                    break;
                case "--include-unlanded": o.IncludeUnlanded = true; break;
                case "--schema": o.Schema = true; break;
                case "--xp10-compat": o.Xp10 = Xp10Mode.Tagged; break;
                case "--xp10-compat-all": o.Xp10 = Xp10Mode.All; break;
                default: throw new ArgumentException($"unknown argument {args[i]}");
            }
        }
        // one results directory per level: qt3-results (2.0), qt3-results-30, qt3-results-31, qt3-results-xq31
        if (!o._outGiven && o.LanguageVersion != XPathLanguageVersion.XPath20) o.Out = "qt3-results-" + Program.LevelName(o.LanguageVersion);
        if (!o._outGiven && o.Schema) o.Out = (o.LanguageVersion == XPathLanguageVersion.XPath20 ? "qt3-results" : "qt3-results-" + Program.LevelName(o.LanguageVersion)) + "-schema";
        return o;
    }
}

public static class Program
{
    private const string Usage = "Qt3Runner --suite <path> [--set <name-or-glob>] [--test <name-or-glob>] [--out <dir>] [--timeout-ms 5000] [--verbose]\n" +
        "          [--update-baseline [--accept-regressions <idfile>]] [--check-baseline [--allow-suite-change]] [--baseline <file>] [--allowed-skips <file>] [--parallel N] [--skip-list <file>] [--xp10-compat | --xp10-compat-all] [--xpath 20|30|31 [--include-unlanded] | --xquery 31 [--engine expression|xquery]] [--schema]";

    /// <summary>The level's file-name stem: 30, 31 or xq31.</summary>
    public static string LevelName(XPathLanguageVersion level) => level == XPathLanguageVersion.XQuery31 ? "xq31" : ((int)level).ToString();

    public static Regex Glob(string pattern) =>
        new("^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.CultureInvariant);

    /// <summary>baseline.json for the 2.0 gate, baseline-30.json / baseline-31.json for the other levels (a 3.x run never touches the 2.0 gate file); the schema level has its own files, baseline-schema-20/30/31/xq31.json.</summary>
    public static string DefaultBaselinePath(XPathLanguageVersion level = XPathLanguageVersion.XPath20, bool schema = false)
    {
        var file = schema ? $"baseline-schema-{LevelName(level)}.json" : level == XPathLanguageVersion.XPath20 ? "baseline.json" : $"baseline-{LevelName(level)}.json";
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "tools", "Qt3Runner", file);
                if (Directory.Exists(Path.GetDirectoryName(p))) return p;
            }
        return Path.GetFullPath(file);
    }

    public static int Main(string[] args)
    {
        CliOptions o;
        try { o = CliOptions.Parse(args); }
        catch (Exception ex) when (ex is ArgumentException or FormatException) { Console.Error.WriteLine(ex.Message); Console.Error.WriteLine(Usage); return 2; }

        if (!File.Exists(Path.Combine(o.Suite, "catalog.xml"))) { Console.Error.WriteLine($"catalog.xml not found in {o.Suite}"); return 2; }
        var sw = Stopwatch.StartNew();
        var catalog = Catalog.Load(o.Suite);
        var support = new SupportTable { Xp10 = o.Xp10, LanguageVersion = o.LanguageVersion, IncludeUnlanded = o.IncludeUnlanded, SchemaLevel = o.Schema };

        var setGlob = o.Set == null ? null : Glob(o.Set);
        var testGlob = o.Test == null ? null : Glob(o.Test);
        var sets = catalog.Sets.Where(s => setGlob == null || setGlob.IsMatch(s.Name) || setGlob.IsMatch(s.File)).ToList();
        var skipList = LoadSkipList(o.SkipList);

        IQueryEngine engine = (o.Engine ?? (support.XQueryLevel ? "xquery" : "expression")) == "xquery" ? new XQueryEngineAdapter() : new ExpressionEngine();
        var schemas = o.Schema ? new SchemaEnvironments() : null;   // SC7
        var executor = new TestExecutor(catalog, support, o.TimeoutMs, engine) { Schema = schemas };
        TestResult Tag(TestSet s, TestCase c, TestResult r)
        {
            r = r with { SchemaClass = SchemaClasses.Of(catalog, s, c) };
            return support.XQueryLevel ? r with { Bucket = XQueryLevel.Classify(s, c, support, r) } : r;
        }
        var results = new ConcurrentBag<TestResult>();
        int done = 0;
        var timedOut = new ConcurrentBag<(TestSet Set, TestCase Case)>();
        Parallel.ForEach(sets, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, o.Parallelism) }, s =>
        {
            TestSet set;
            try { set = Catalog.LoadSet(o.Suite, s.File); }
            catch (Exception ex)
            {
                results.Add(new TestResult(s.Name, "(test-set)", Status.Crash, "cannot load test-set: " + ex.Message, "", "crash: test-set load"));
                return;
            }
            foreach (var tc in set.Cases)
            {
                if (testGlob != null && !testGlob.IsMatch(tc.Name)) continue;
                var r = skipList.TryGetValue(tc.Name, out var why)
                    ? new TestResult(set.Name, tc.Name, Status.Skip, "skip-list: " + why)
                    : executor.Run(set, tc);
                if (r.Status == Status.Timeout) { timedOut.Add((set, tc)); continue; }
                r = Tag(set, tc, r);
                results.Add(r);
                if (o.Verbose) Console.WriteLine($"{r.Status.ToString().ToUpperInvariant(),-7} {r.Key}  {r.Detail.Split('\n')[0]}");
            }
            int n = Interlocked.Increment(ref done);
            if (!o.Verbose && n % 50 == 0) Console.Error.WriteLine($"  ... {n}/{sets.Count} test-sets");
        });

        // A test that timed out while the machine was busy with the parallel pass gets one more try on its own, with six times the budget.
        // A test that is really too slow (or loops) still times out, so nothing is excused; only CPU contention is factored out.
        if (!timedOut.IsEmpty)
        {
            var patient = new TestExecutor(catalog, support, o.TimeoutMs * 6, engine) { Schema = schemas };
            foreach (var (set, tc) in timedOut.OrderBy(t => t.Set.Name).ThenBy(t => t.Case.Name))
            {
                var r = Tag(set, tc, patient.Run(set, tc));
                results.Add(r);
                if (o.Verbose) Console.WriteLine($"RETRY   {r.Status.ToString().ToUpperInvariant(),-7} {r.Key}");
            }
        }

        var all = results.ToList();
        Console.WriteLine();
        Console.Write(Reporting.SetTable(all));
        Console.WriteLine();
        Console.WriteLine(Reporting.SummaryLine(all));
        if (support.XQueryLevel) { Console.WriteLine(); Console.Write(Reporting.BucketTable(all)); }
        if (o.Schema) { Console.WriteLine(); Console.Write(Reporting.SchemaLevelTable(all)); }
        Console.WriteLine($"elapsed {sw.Elapsed.TotalSeconds:F1}s; abandoned (timed-out) threads: {executor.AbandonedThreads}");
        Reporting.WriteOutputs(o.Out, all);
        Console.WriteLine($"wrote results.json, results.csv, failures-summary.md to {Path.GetFullPath(o.Out)}");

        var baselinePath = o.Baseline ?? DefaultBaselinePath(o.LanguageVersion, o.Schema);
        var selected = sets.Select(x => x.Name).ToHashSet(StringComparer.Ordinal);
        int exit = Xslt.Tools.Baseline.BaselineGate.Execute(new BaselineGate.Request
        {
            BaselinePath = baselinePath,
            Observed = Reporting.Observe(all),
            // in scope: baseline passes of the selected test sets (and of the selected tests with --test); a set that failed to load or ran nothing is still in scope
            InScope = k => selected.Contains(BaselineGate.SetOf(k)) && (testGlob == null || testGlob.IsMatch(BaselineGate.TestOf(k))),
            Check = o.CheckBaseline,
            Update = o.UpdateBaseline,
            AcceptRegressionsFile = o.AcceptRegressions,
            AllowedSkipsFile = o.AllowedSkips ?? Path.Combine(Path.GetDirectoryName(DefaultBaselinePath())!, "allowed-skips.txt"),
            AllowSuiteChange = o.AllowSuiteChange,
            SuiteDir = o.Suite,
        }, Console.Out, Console.Error);
        // Timed-out workers may still be running; exit explicitly rather than waiting for them.
        Environment.Exit(exit);
        return exit;
    }

    /// <summary>Optional file: one "testName reason" per line; used to quarantine tests that kill the process (e.g. stack overflow).</summary>
    private static Dictionary<string, string> LoadSkipList(string? explicitPath)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        var path = explicitPath ?? Path.Combine(Path.GetDirectoryName(DefaultBaselinePath())!, "skiplist.txt");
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
