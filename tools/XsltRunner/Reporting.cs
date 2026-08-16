using System.Text;
using System.Text.Json;

namespace XsltRunner;

public static class Reporting
{
    public static Dictionary<Status, int> Count(IEnumerable<TestResult> rs)
    {
        var d = Enum.GetValues<Status>().ToDictionary(s => s, _ => 0);
        foreach (var r in rs) d[r.Status]++;
        return d;
    }

    public static bool IsBucketSkip(TestResult r) => r.Status == Status.Skip && r.Detail.StartsWith("bucket ", StringComparison.Ordinal);

    public static string SummaryLine(IReadOnlyCollection<TestResult> rs, int level = Applicability.Level20)
    {
        var c = Count(rs);
        int failed = c[Status.Fail] + c[Status.Crash] + c[Status.Timeout];
        int bucketSkips = rs.Count(IsBucketSkip);
        return $"total={rs.Count} passed={c[Status.Pass]} failed={failed} (assert-fail={c[Status.Fail]} engine-crash={c[Status.Crash]} timeout={c[Status.Timeout]}) " +
               (c[Status.ExpectedFail] > 0 ? $"expected-fail-until-P6={c[Status.ExpectedFail]} " : "") +
               $"skipped={c[Status.Skip]} (outside bucket {Applicability.RunnableBucket(level)}={bucketSkips}, bucket {Applicability.RunnableBucket(level)} not run={c[Status.Skip] - bucketSkips})";
    }

    public static string BucketLine(IReadOnlyDictionary<Bucket, int> counts, int level = Applicability.Level20, bool schema = false) =>
        "buckets: " + string.Join(' ', Applicability.BucketsFor(level, schema).Select(b => $"{b}={counts.GetValueOrDefault(b)}")) + $" total={counts.Values.Sum()}";

    public static string SetTable(IReadOnlyCollection<TestResult> rs)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{"test-set",-48} {"run",6} {"pass",6} {"fail",6} {"crash",6} {"t/o",5} {"skip",6}");
        foreach (var g in rs.GroupBy(r => r.Set).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var c = Count(g);
            int run = g.Count() - c[Status.Skip];
            if (run == 0) continue;
            sb.AppendLine($"{g.Key,-48} {run,6} {c[Status.Pass],6} {c[Status.Fail],6} {c[Status.Crash],6} {c[Status.Timeout],5} {c[Status.Skip],6}");
        }
        return sb.ToString();
    }

    public static void WriteOutputs(string dir, IReadOnlyCollection<TestResult> rs, IReadOnlyDictionary<Bucket, int> buckets, int level = Applicability.Level20, bool schema = false)
    {
        Directory.CreateDirectory(dir);
        var ordered = rs.OrderBy(r => r.Set, StringComparer.Ordinal).ThenBy(r => r.Test, StringComparer.Ordinal).ToList();

        using (var fs = File.Create(Path.Combine(dir, "results.json")))
        using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = false }))
        {
            w.WriteStartArray();
            foreach (var r in ordered)
            {
                w.WriteStartObject();
                w.WriteString("set", r.Set); w.WriteString("test", r.Test);
                w.WriteString("status", r.Status.ToString().ToLowerInvariant());
                w.WriteString("detail", r.Detail);
                if (r.Expected.Length > 0) w.WriteString("expected", r.Expected);
                if (r.Actual.Length > 0) w.WriteString("actual", r.Actual);
                if (r.SchemaClass.Length > 0) w.WriteString("schema", r.SchemaClass);
                if (r.Bucket.Length > 0) w.WriteString("bucket", r.Bucket);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        using (var w = new StreamWriter(Path.Combine(dir, "results.csv"), false, new UTF8Encoding(false)))
        {
            w.WriteLine("set,test,status,expected,actual,detail,schema");
            foreach (var r in ordered)
                w.WriteLine(string.Join(',', Csv(r.Set), Csv(r.Test), r.Status.ToString().ToLowerInvariant(), Csv(r.Expected), Csv(r.Actual), Csv(r.Detail.Split('\n')[0]), r.SchemaClass));
        }

        File.WriteAllText(Path.Combine(dir, "failures-summary.md"), FailuresMarkdown(ordered, buckets, level, schema), new UTF8Encoding(false));
    }

    /// <summary>
    /// The schema-level tables (<c>--schema</c>): the buckets SA/SB/SC with total, applicable (run), pass, fail and skipped, then the same per schema class,
    /// then the skip reasons of the schema-dependent tests. Empty when no result carries a bucket (a run without <c>--schema</c>).
    /// </summary>
    public static string SchemaLevelTable(IReadOnlyCollection<TestResult> rs)
    {
        if (!rs.Any(r => r.Bucket.Length > 0)) return "";
        var sb = new StringBuilder();
        string Row(string name, IReadOnlyCollection<TestResult> g)
        {
            var c = Count(g);
            return $"{name,-12} {g.Count,6} {g.Count - c[Status.Skip],10} {c[Status.Pass],6} {c[Status.Fail] + c[Status.Crash] + c[Status.Timeout],6} {c[Status.Skip],6}";
        }
        sb.AppendLine($"{"bucket",-12} {"total",6} {"applicable",10} {"pass",6} {"fail",6} {"skip",6}");
        foreach (var b in new[] { "SA", "SB", "SC" })
            sb.AppendLine(Row(b, rs.Where(r => r.Bucket == b).ToList()));
        sb.AppendLine().AppendLine($"{"schema class",-12} {"total",6} {"applicable",10} {"pass",6} {"fail",6} {"skip",6}");
        foreach (var g in rs.Where(r => r.SchemaClass.Length > 0).GroupBy(r => r.SchemaClass).OrderBy(g => g.Key, StringComparer.Ordinal))
            sb.AppendLine(Row(g.Key, g.ToList()));
        var skips = rs.Where(r => r.SchemaClass.Length > 0 && r.Status == Status.Skip).GroupBy(r => r.Detail.Split('\n')[0]).OrderByDescending(g => g.Count()).Take(15).ToList();
        if (skips.Count > 0)
        {
            sb.AppendLine().AppendLine("skips of schema-class tests (top 15):");
            foreach (var g in skips) sb.AppendLine($"  {g.Count(),5}  {(g.Key.Length > 140 ? g.Key[..140] : g.Key)}");
        }
        var fails = rs.Where(r => r.Bucket == "SA" && r.Status is Status.Fail or Status.Crash or Status.Timeout).GroupBy(r => r.Actual.Length > 0 ? r.Actual : r.Status.ToString()).OrderByDescending(g => g.Count()).Take(10).ToList();
        if (fails.Count > 0)
        {
            sb.AppendLine().AppendLine("failures of SA tests by actual outcome (top 10):");
            foreach (var g in fails) sb.AppendLine($"  {g.Count(),5}  {(g.Key.Length > 140 ? g.Key[..140] : g.Key)}");
        }
        return sb.ToString();
    }

    /// <summary>Counts per schema class (see <see cref="SchemaClasses"/>): total, passed, skipped, failed. Empty when no test belongs to a class.</summary>
    public static string SchemaClassTable(IReadOnlyCollection<TestResult> rs)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"{"schema class",-12} {"total",6} {"pass",6} {"skip",6} {"fail",6}");
        bool any = false;
        foreach (var g in rs.Where(r => r.SchemaClass.Length > 0).GroupBy(r => r.SchemaClass).OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            any = true;
            sb.AppendLine($"{g.Key,-12} {g.Count(),6} {g.Count(r => r.Status is Status.Pass or Status.ExpectedFail),6} {g.Count(r => r.Status == Status.Skip),6} {g.Count(r => r.Status is Status.Fail or Status.Crash or Status.Timeout),6}");
        }
        return any ? sb.ToString() : "";
    }

    private static string Csv(string s) => s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    public static string FailuresMarkdown(IReadOnlyCollection<TestResult> rs, IReadOnlyDictionary<Bucket, int> buckets, int level = Applicability.Level20, bool schema = false)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# XSLT failures summary").AppendLine();
        sb.AppendLine("`" + BucketLine(buckets, level, schema) + "`").AppendLine();
        sb.AppendLine("`" + SummaryLine(rs, level) + "`").AppendLine();
        if (schema && SchemaLevelTable(rs) is { Length: > 0 } levelTable) sb.AppendLine("## Schema level (applicable / pass / fail per bucket and class)").AppendLine().AppendLine("```").Append(levelTable).AppendLine("```").AppendLine();
        if (SchemaClassTable(rs) is { Length: > 0 } classes) sb.AppendLine("## Schema classes").AppendLine().AppendLine("```").Append(classes).AppendLine("```").AppendLine();

        var failures = rs.Where(r => r.Status is Status.Fail or Status.Crash or Status.Timeout).ToList();
        sb.AppendLine("## Top 50 failure buckets (expected -> actual)").AppendLine();
        sb.AppendLine("| # | count | expected | actual | examples |").AppendLine("|--:|--:|---|---|---|");
        int n = 1;
        foreach (var g in failures.GroupBy(f => (f.Expected, f.Actual)).OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Expected, StringComparer.Ordinal).Take(50))
        {
            var ex = string.Join(", ", g.Take(3).Select(f => f.Key));
            sb.AppendLine($"| {n++} | {g.Count()} | {Md(g.Key.Expected)} | {Md(g.Key.Actual)} | {Md(ex)} |");
        }

        sb.AppendLine().AppendLine("## Worst 30 test sets by failed count").AppendLine();
        sb.AppendLine("| test-set | failed | run |").AppendLine("|---|--:|--:|");
        foreach (var g in rs.GroupBy(r => r.Set)
                     .Select(g => (Set: g.Key, Failed: g.Count(r => r.Status is Status.Fail or Status.Crash or Status.Timeout), Run: g.Count(r => r.Status != Status.Skip)))
                     .Where(x => x.Failed > 0).OrderByDescending(x => x.Failed).ThenBy(x => x.Set, StringComparer.Ordinal).Take(30))
            sb.AppendLine($"| {g.Set} | {g.Failed} | {g.Run} |");

        sb.AppendLine().AppendLine("## Skips by reason (top 40)").AppendLine();
        sb.AppendLine("| count | reason |").AppendLine("|--:|---|");
        foreach (var g in rs.Where(r => r.Status == Status.Skip).GroupBy(r => r.Detail.Split('\n')[0]).OrderByDescending(g => g.Count()).Take(40))
            sb.AppendLine($"| {g.Count()} | {Md(g.Key)} |");
        return sb.ToString();
    }

    private static string Md(string s) => s.Replace("|", "\\|").Replace("\n", " ");

    // ------------------------------------------------------------------ baseline

    public sealed class BaselineFile
    {
        public string Generated { get; set; } = "";
        public int Count { get; set; }
        public List<string> Passing { get; set; } = [];
    }

    public static BaselineFile? LoadBaseline(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<BaselineFile>(File.ReadAllText(path), JsonOpts) : null;

    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    /// <summary>Merges this run into the previous baseline: entries of sets that were run are replaced by the new passes.</summary>
    public static void UpdateBaseline(string path, IReadOnlyCollection<TestResult> rs)
    {
        var old = LoadBaseline(path);
        var ranSets = rs.Where(r => r.Status != Status.Skip).Select(r => r.Set).ToHashSet(StringComparer.Ordinal);
        var keep = (old?.Passing ?? []).Where(k => !ranSets.Contains(k[..k.IndexOf('/')]));
        var passing = keep.Concat(rs.Where(r => r.Status == Status.Pass).Select(r => r.Key)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var b = new BaselineFile { Generated = DateTime.UtcNow.ToString("yyyy-MM-dd"), Count = passing.Count, Passing = passing };
        File.WriteAllText(path, JsonSerializer.Serialize(b, JsonOpts) + "\n", new UTF8Encoding(false));
    }

    /// <summary>Tests that passed in the baseline but fail (fail/crash/timeout) in this run. Skipped or not-run tests are not regressions.</summary>
    public static List<string> Regressions(BaselineFile baseline, IReadOnlyCollection<TestResult> rs)
    {
        var passed = baseline.Passing.ToHashSet(StringComparer.Ordinal);
        return rs.Where(r => r.Status is Status.Fail or Status.Crash or Status.Timeout && passed.Contains(r.Key)).Select(r => r.Key).Order(StringComparer.Ordinal).ToList();
    }
}
