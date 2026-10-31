using System.Diagnostics;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Xslt.Tools.Baseline;
using Xslt.Schema;
using Xslt.Schema.Loading;
using Xslt.Schema.Validation;

namespace XsdTestRunner;

/// <summary>
/// Drives the W3C XSD test suite (xsdtests, cloned OUTSIDE the repository) against the validator for XSD 1.0 and reports, per test set and per contributor
/// group, how often the validator agrees with the expected instance validity. Usage:
/// <code>XsdTestRunner [--suite DIR] [--out DIR] [--set TEXT] [--limit N] [--status accepted,stable] [--hints] [--check-baseline FILE] [--write-baseline FILE [--accept-regressions IDFILE]] [--allow-suite-change] [--allowed-skips FILE] [-v]</code>
/// The baseline is per test (a list of "set/group/test" ids that agree with the expected validity, plus the suite commit); the old count-per-set format is still read.
/// Buckets of an instance test: agree-valid, agree-invalid, false-valid (we accept, expected invalid), false-invalid (we reject, expected valid),
/// schema-blocked (our compiler rejected a schema the suite expects valid: not counted against the validator), crash, timeout, skipped (version, status, indeterminate).
/// </summary>
internal static class Program
{
    private static readonly XNamespace Ts = "http://www.w3.org/XML/2004/xml-schema-test-suite/";
    private static readonly XNamespace Xlink = "http://www.w3.org/1999/xlink";

    private sealed class Counts
    {
        public int AgreeValid, AgreeInvalid, FalseValid, FalseInvalid, SchemaBlocked, Crash, Timeout, Skipped;
        public int SchemaAgree, SchemaDisagree;
        public int Judged => AgreeValid + AgreeInvalid + FalseValid + FalseInvalid;
        public int Agree => AgreeValid + AgreeInvalid;
        public void Add(Counts o)
        {
            AgreeValid += o.AgreeValid; AgreeInvalid += o.AgreeInvalid; FalseValid += o.FalseValid; FalseInvalid += o.FalseInvalid; SchemaBlocked += o.SchemaBlocked;
            Crash += o.Crash; Timeout += o.Timeout; Skipped += o.Skipped; SchemaAgree += o.SchemaAgree; SchemaDisagree += o.SchemaDisagree;
        }
    }

    /// <summary>What each instance test did in this run (agree = pass, disagreement/crash/timeout = fail); tests without an entry were skipped, blocked or not run.</summary>
    private static readonly List<Observed> Observations = [];

    private static string ToolDir()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "tools", "XsdTestRunner");
                if (Directory.Exists(p)) return p;
            }
        return Directory.GetCurrentDirectory();
    }

    private static int Main(string[] args)
    {
        string suite = SuiteLocation.Find("XSDTESTS_PATH", "xsdtests");
        string outDir = "xsd-results";
        string? setFilter = null, checkBaseline = null, writeBaseline = null, acceptRegressions = null, allowedSkips = null;
        bool allowSuiteChange = false;
        int limit = int.MaxValue;
        var statuses = new HashSet<string>(["accepted", "stable"]);
        bool hints = true, verbose = false;
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--suite": suite = args[++i]; break;
                case "--out": outDir = args[++i]; break;
                case "--set": setFilter = args[++i]; break;
                case "--limit": limit = int.Parse(args[++i]); break;
                case "--status": statuses = [.. args[++i].Split(',')]; break;
                case "--no-hints": hints = false; break;
                case "--check-baseline": checkBaseline = args[++i]; break;
                case "--write-baseline": writeBaseline = args[++i]; break;
                case "--accept-regressions": acceptRegressions = args[++i]; break;
                case "--allowed-skips": allowedSkips = args[++i]; break;
                case "--allow-suite-change": allowSuiteChange = true; break;
                case "-v": verbose = true; break;
                default: Console.Error.WriteLine("unknown argument " + args[i]); return 2;
            }
        }
        suite = Path.GetFullPath(suite);
        if ((checkBaseline != null || writeBaseline != null) && limit != int.MaxValue) { Console.Error.WriteLine("--limit cannot be combined with --check-baseline / --write-baseline (the run would be partial)"); return 2; }
        if (!File.Exists(Path.Combine(suite, "suite.xml"))) { Console.Error.WriteLine($"suite.xml not found in {suite}: clone https://github.com/w3c/xsdtests outside the repository"); return 2; }
        Directory.CreateDirectory(outDir);

        var suiteDoc = XDocument.Load(Path.Combine(suite, "suite.xml"));
        var refs = suiteDoc.Root!.Elements(Ts + "testSetRef").Select(e => (string?)e.Attribute(Xlink + "href")).Where(h => h != null).Select(h => h!.Trim()).ToList();

        var perSet = new SortedDictionary<string, Counts>(StringComparer.Ordinal);
        var failures = new List<string>();
        var csv = new StringBuilder("set;group;test;expected;actual;status;detail\n");
        int total = 0;
        foreach (var href in refs)
        {
            if (setFilter != null && !href.Contains(setFilter, StringComparison.OrdinalIgnoreCase)) continue;
            string path = Path.Combine(suite, href.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) continue;
            XDocument doc;
            try { doc = XDocument.Load(path, LoadOptions.SetBaseUri); } catch (XmlException) { continue; }
            var root = doc.Root!;
            if (!VersionIncludes10(root)) continue;
            var counts = new Counts();
            foreach (var group in root.Elements(Ts + "testGroup"))
            {
                if (!VersionIncludes10(group)) continue;
                if (total >= limit) break;
                RunGroup(path, href, group, statuses, hints, verbose, counts, failures, csv, ref total);
            }
            perSet[href] = counts;
            Console.Error.WriteLine($"{href}: agree {counts.Agree}/{counts.Judged}, blocked {counts.SchemaBlocked}, crash {counts.Crash}");
        }

        var report = BuildReport(perSet);
        Console.WriteLine(report);
        File.WriteAllText(Path.Combine(outDir, "summary.md"), report);
        File.WriteAllText(Path.Combine(outDir, "results.csv"), csv.ToString());
        File.WriteAllLines(Path.Combine(outDir, "failures.txt"), failures);

        // Per-test gate (shared with the QT3 and XSLT runners): a baseline pass of a set that ran must agree again; skipped, blocked and not-run count as regressions.
        var ran = perSet.Keys.Select(k => k + "/").ToList();
        bool InScope(string key) => ran.Any(k => key.StartsWith(k, StringComparison.Ordinal));
        string allowFile = allowedSkips ?? Path.Combine(ToolDir(), "allowed-skips.txt");
        int exit = 0;
        var flat = perSet.ToDictionary(kv => kv.Key, kv => kv.Value.Agree);
        if (checkBaseline != null)
        {
            if (IsLegacy(checkBaseline))
            {
                var legacy = ReadLegacy(checkBaseline);
                int regress = 0;
                foreach (var (k, v) in legacy)
                    if (flat.TryGetValue(k, out int now) && now < v) { Console.WriteLine($"REGRESSION {k}: {v} -> {now}"); regress++; }
                Console.WriteLine("NOTICE: legacy count-per-set baseline (no per-test ids, no suite commit); rewrite it with --write-baseline to get the per-test gate.");
                Console.WriteLine(regress == 0 ? "baseline OK" : $"{regress} regressions");
                if (regress > 0) exit = 1;
            }
            else
            {
                exit = BaselineGate.Execute(new BaselineGate.Request
                {
                    BaselinePath = checkBaseline, Observed = Observations, InScope = InScope, Check = true,
                    AllowedSkipsFile = allowFile, AllowSuiteChange = allowSuiteChange, SuiteDir = suite,
                }, Console.Out, Console.Error);
                if (exit == 0) Console.WriteLine("baseline OK");
            }
        }
        if (writeBaseline != null)
        {
            if (checkBaseline != null && exit != 0) Console.WriteLine("baseline NOT written: the check failed (with both flags the check runs first).");
            else if (IsLegacy(writeBaseline))
            {
                // migration of the count format: ids of the old file are unknown, so only a full run may replace it and count drops need an explicit accept
                var legacy = ReadLegacy(writeBaseline);
                var drops = legacy.Where(kv => flat.TryGetValue(kv.Key, out int now) ? now < kv.Value : true).Select(kv => kv.Key).ToList();
                if (setFilter != null) { Console.Error.WriteLine("baseline NOT written: migrating the legacy count baseline needs a full run (no --set)."); exit = 1; }
                else if (drops.Count > 0 && acceptRegressions == null)
                {
                    Console.WriteLine($"baseline NOT written: {drops.Count} test set(s) lost agreements or did not run against the legacy baseline (pass --accept-regressions <file> to migrate anyway):");
                    foreach (var d in drops.Take(50)) Console.WriteLine("  REGRESSION " + d);
                    exit = 1;
                }
                else
                {
                    BaselineGate.Save(writeBaseline, Observations.Where(o => o.Outcome == Outcome.Pass).Select(o => o.Key).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList(), BaselineGate.SuiteCommit(suite));
                    Console.WriteLine($"baseline written (per-test format, migrated from the legacy count file): {writeBaseline}");
                }
            }
            else
            {
                int w = BaselineGate.Execute(new BaselineGate.Request
                {
                    BaselinePath = writeBaseline, Observed = Observations, InScope = InScope, Update = true,
                    AcceptRegressionsFile = acceptRegressions, AllowedSkipsFile = allowFile, SuiteDir = suite,
                }, Console.Out, Console.Error);
                if (w != 0) exit = w;
            }
        }
        if (checkBaseline != null || writeBaseline != null) Environment.Exit(exit);
        Environment.Exit(0);   // abandoned timeout threads must not keep the process alive
        return 0;
    }

    // "no version: all versions; otherwise a token list that must contain 1.0"
    private static bool VersionIncludes10(XElement e)
    {
        var v = (string?)e.Attribute("version");
        return v == null || v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("1.0");
    }

    private static string? ExpectedOf(XElement test)
    {
        string? best = null;
        foreach (var x in test.Elements(Ts + "expected"))
        {
            var v = (string?)x.Attribute("version");
            if (v == null) best ??= (string?)x.Attribute("validity");
            else if (v.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("1.0")) best = (string?)x.Attribute("validity");
        }
        return best;
    }

    private static string StatusOf(XElement test) => (string?)test.Element(Ts + "current")?.Attribute("status") ?? "accepted";

    private static void RunGroup(string setPath, string setName, XElement group, HashSet<string> statuses, bool hints, bool verbose, Counts counts, List<string> failures, StringBuilder csv, ref int total)
    {
        string groupName = (string?)group.Attribute("name") ?? "?";
        string dir = Path.GetDirectoryName(setPath)!;
        var schemaTests = group.Elements(Ts + "schemaTest").Where(VersionIncludes10).ToList();
        var instanceTests = group.Elements(Ts + "instanceTest").Where(VersionIncludes10).ToList();
        if (schemaTests.Count == 0) { counts.Skipped += instanceTests.Count; return; }

        var st = schemaTests[0];
        var documents = st.Elements(Ts + "schemaDocument").Select(d => (string?)d.Attribute(Xlink + "href")).Where(h => h != null)
            .Select(h => new Uri(Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(h!).Replace('/', Path.DirectorySeparatorChar))))).ToList();
        string? schemaExpected = ExpectedOf(st);

        XsdSchemaSet? schemas = null;
        bool compiled = false;
        string? compileDetail = null;
        var sw = Stopwatch.StartNew();
        try
        {
            var task = Task.Run(() =>
            {
                var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive }.UseFullChecking();
                foreach (var d in documents) c.Load(d);
                return c.Compile();
            });
            if (!task.Wait(TimeSpan.FromSeconds(30))) { counts.Timeout += instanceTests.Count; return; }
            var result = task.Result;
            compiled = !result.HasErrors;
            schemas = result.Schemas;
            compileDetail = result.Errors.FirstOrDefault()?.ToString();
        }
        catch (Exception e)
        {
            compileDetail = "compile crash: " + (e.InnerException ?? e).Message;
        }
        if (StatusOk(st, statuses) && schemaExpected is "valid" or "invalid")
        {
            if (compiled == (schemaExpected == "valid")) counts.SchemaAgree++; else counts.SchemaDisagree++;
        }

        foreach (var it in instanceTests)
        {
            total++;
            string name = (string?)it.Attribute("name") ?? "?";
            string? expected = ExpectedOf(it);
            if (!statuses.Contains(StatusOf(it)) || !StatusOk(st, statuses) || expected is not ("valid" or "invalid")) { counts.Skipped++; continue; }
            if (schemaExpected == "invalid") { counts.Skipped++; continue; }
            if (!compiled || schemas == null)
            {
                counts.SchemaBlocked++;
                csv.Append($"{setName};{groupName};{name};{expected};schema-blocked;;{Clean(compileDetail)}\n");
                continue;
            }
            var href = (string?)it.Element(Ts + "instanceDocument")?.Attribute(Xlink + "href");
            if (href == null) { counts.Skipped++; continue; }
            var file = Path.GetFullPath(Path.Combine(dir, Uri.UnescapeDataString(href).Replace('/', Path.DirectorySeparatorChar)));
            string actual, detail = "";
            try
            {
                var s = schemas;
                var task = Task.Run(() => Validate(s, file, hints));
                if (!task.Wait(TimeSpan.FromSeconds(30))) { counts.Timeout++; Observations.Add(new Observed(KeyOf(setName, groupName, name), Outcome.Fail)); csv.Append($"{setName};{groupName};{name};{expected};timeout;;\n"); continue; }
                (actual, detail) = task.Result;
            }
            catch (Exception e)
            {
                counts.Crash++;
                Observations.Add(new Observed(KeyOf(setName, groupName, name), Outcome.Fail));
                var ex = e.InnerException ?? e;
                string msg = ex.GetType().Name + ": " + ex.Message + " at " + (ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim() ?? "");
                csv.Append($"{setName};{groupName};{name};{expected};crash;;{Clean(msg)}\n");
                failures.Add($"CRASH {setName} {groupName}/{name}: {msg}");
                continue;
            }
            string bucket;
            Observations.Add(new Observed(KeyOf(setName, groupName, name), actual == expected ? Outcome.Pass : Outcome.Fail));
            if (actual == expected) { bucket = actual == "valid" ? "agree-valid" : "agree-invalid"; if (actual == "valid") counts.AgreeValid++; else counts.AgreeInvalid++; }
            else if (actual == "valid") { bucket = "false-valid"; counts.FalseValid++; failures.Add($"FALSE-VALID {setName} {groupName}/{name} ({file})"); }
            else { bucket = "false-invalid"; counts.FalseInvalid++; failures.Add($"FALSE-INVALID {setName} {groupName}/{name} ({file}): {detail}"); }
            csv.Append($"{setName};{groupName};{name};{expected};{actual};{bucket};{Clean(detail)}\n");
            if (verbose && bucket.StartsWith("false")) Console.Error.WriteLine($"{bucket} {groupName}/{name}: {detail}");
        }
    }

    private static string KeyOf(string set, string group, string test) => set + "/" + group + "/" + test;

    /// <summary>The old baseline format is a JSON object set -> agree count; the new one has a "Passing" list.</summary>
    private static bool IsLegacy(string path)
    {
        if (!File.Exists(path)) return false;
        using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(path));
        return doc.RootElement.ValueKind == System.Text.Json.JsonValueKind.Object && !doc.RootElement.EnumerateObject().Any(p => p.NameEquals("Passing") || p.Name.Equals("passing", StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, int> ReadLegacy(string path) => System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(path)) ?? [];

    private static bool StatusOk(XElement test, HashSet<string> statuses) => statuses.Contains(StatusOf(test));

    private static string Clean(string? s) => (s ?? "").Replace('\n', ' ').Replace('\r', ' ').Replace(';', ',');

    private static (string Actual, string Detail) Validate(XsdSchemaSet schemas, string file, bool hints)
    {
        var options = new SchemaValidatorOptions { AllowSchemaLocationHints = hints, Security = SchemaSecurityOptions.Permissive, BaseUri = new Uri(file).AbsoluteUri };
        var validator = new XsdValidator(schemas, options);
        try
        {
            using var stream = File.OpenRead(file);
            var result = validator.Validate(stream, new Uri(file).AbsoluteUri, buildTree: true);
            return result.IsValid ? ("valid", "") : ("invalid", result.Errors[0].ToString());
        }
        catch (XmlException e) { return ("invalid", "not well-formed: " + e.Message); }
    }

    private static string BuildReport(SortedDictionary<string, Counts> perSet)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# XSD 1.0 test suite: validator agreement");
        sb.AppendLine();
        sb.AppendLine("| test set | agree-valid | agree-invalid | false-valid | false-invalid | blocked | crash | timeout | skipped | agreement | schema tests agree |");
        sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        var groups = new SortedDictionary<string, Counts>(StringComparer.Ordinal);
        var all = new Counts();
        foreach (var (k, c) in perSet)
        {
            sb.AppendLine(Row(k, c));
            string g = k.Contains('/') ? k[..k.IndexOf('/')] : k;
            if (!groups.TryGetValue(g, out var gc)) groups[g] = gc = new Counts();
            gc.Add(c); all.Add(c);
        }
        sb.AppendLine();
        sb.AppendLine("## By contributor");
        sb.AppendLine();
        sb.AppendLine("| group | agree-valid | agree-invalid | false-valid | false-invalid | blocked | crash | timeout | skipped | agreement | schema tests agree |");
        sb.AppendLine("| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |");
        foreach (var (k, c) in groups) sb.AppendLine(Row(k, c));
        sb.AppendLine(Row("**total**", all));
        return sb.ToString();
    }

    private static string Row(string name, Counts c) =>
        $"| {name} | {c.AgreeValid} | {c.AgreeInvalid} | {c.FalseValid} | {c.FalseInvalid} | {c.SchemaBlocked} | {c.Crash} | {c.Timeout} | {c.Skipped} | " +
        (c.Judged == 0 ? "-" : $"{100.0 * c.Agree / c.Judged:F1}% ({c.Agree}/{c.Judged})") + $" | {c.SchemaAgree}/{c.SchemaAgree + c.SchemaDisagree} |";
}
