using System.Diagnostics;
using System.Text;
using System.Text.Json;

// Shared by Qt3Runner, XsltRunner and XsdTestRunner (linked as source: <Compile Include="..\Shared\BaselineGate.cs" />).
// Pure logic first (unit-tested in tests/XsltRunner.Tests/BaselineGateTests.cs), console orchestration at the bottom.
namespace Xslt.Tools.Baseline;

/// <summary>What a runner observed for a test id. Anything that is not a pass or an assertion failure (skipped, excluded, quarantined, filtered by applicability) is <see cref="Skip"/>.</summary>
public enum Outcome { Pass, Fail, Skip }

public readonly record struct Observed(string Key, Outcome Outcome);

/// <summary>Result of comparing a run with a baseline. A baseline pass in scope must pass again: failing, skipped and not run all count.</summary>
public sealed class Verdict
{
    /// <summary>Baseline passes that fail (assertion failure, crash, timeout) now.</summary>
    public List<string> FailRegressions { get; } = [];
    /// <summary>Baseline passes that were skipped or not run (no result at all, e.g. the test set failed to load) and are not on the allow-list.</summary>
    public List<string> SkipRegressions { get; } = [];
    /// <summary>Baseline passes skipped or not run but on the reviewed allow-list.</summary>
    public List<string> AllowedSkips { get; } = [];
    public int OutOfScope { get; set; }
    public IEnumerable<string> AllRegressions => FailRegressions.Concat(SkipRegressions).Order(StringComparer.Ordinal);
    public bool Failed => FailRegressions.Count > 0 || SkipRegressions.Count > 0;
}

public sealed class BaselineFile
{
    public string Generated { get; set; } = "";
    /// <summary>HEAD of the suite clone the baseline was produced with ("unknown" when it was no git clone; empty in files written before this field existed).</summary>
    public string? SuiteCommit { get; set; }
    public int Count { get; set; }
    public List<string> Passing { get; set; } = [];
}

public enum SuiteStatus { NotRecorded, Unknown, Same, Changed }

public static class BaselineGate
{
    private static readonly JsonSerializerOptions JsonOpts = new() { PropertyNameCaseInsensitive = true, WriteIndented = true };

    public static string SetOf(string key) { int i = key.IndexOf('/'); return i < 0 ? key : key[..i]; }
    public static string TestOf(string key) { int i = key.IndexOf('/'); return i < 0 ? "" : key[(i + 1)..]; }

    /// <summary>Every baseline pass in scope must pass in <paramref name="observed"/>; otherwise it is a regression (allow-listed skips excepted).</summary>
    public static Verdict Evaluate(IEnumerable<string> baselinePassing, IEnumerable<Observed> observed, Func<string, bool> inScope, IReadOnlySet<string> allowedSkips)
    {
        var pass = new HashSet<string>(StringComparer.Ordinal);
        var fail = new HashSet<string>(StringComparer.Ordinal);
        foreach (var o in observed)
        {
            if (o.Outcome == Outcome.Pass) pass.Add(o.Key);
            else if (o.Outcome == Outcome.Fail) fail.Add(o.Key);
        }
        var v = new Verdict();
        foreach (var key in baselinePassing.Distinct(StringComparer.Ordinal))
        {
            if (!inScope(key)) { v.OutOfScope++; continue; }
            if (pass.Contains(key)) continue;
            if (fail.Contains(key)) v.FailRegressions.Add(key);
            else if (allowedSkips.Contains(key)) v.AllowedSkips.Add(key);
            else v.SkipRegressions.Add(key);
        }
        v.FailRegressions.Sort(StringComparer.Ordinal);
        v.SkipRegressions.Sort(StringComparer.Ordinal);
        v.AllowedSkips.Sort(StringComparer.Ordinal);
        return v;
    }

    /// <summary>Regressions that are not named in the accept list (the ones that block an update).</summary>
    public static List<string> Unaccepted(Verdict v, IReadOnlySet<string> accepted) => v.AllRegressions.Where(k => !accepted.Contains(k)).ToList();

    /// <summary>New baseline content: old entries out of scope are kept, everything in scope is replaced by this run's passes.</summary>
    public static List<string> Merge(IEnumerable<string> oldPassing, IEnumerable<string> newPasses, Func<string, bool> inScope) =>
        oldPassing.Where(k => !inScope(k)).Concat(newPasses).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

    /// <summary>
    /// Parses an id list: one id per line, optional reason after the first whitespace, '#' starts a comment line. With <paramref name="requireReason"/>
    /// (the allow-list) an id without a reason is an error, so every entry carries its justification.
    /// </summary>
    public static HashSet<string> ParseIdList(IEnumerable<string> lines, bool requireReason, string source = "list")
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        int n = 0;
        foreach (var line in lines)
        {
            n++;
            var t = line.Trim();
            if (t.Length == 0 || t[0] == '#') continue;
            int i = t.IndexOfAny([' ', '\t']);
            string id = i < 0 ? t : t[..i];
            string reason = i < 0 ? "" : t[(i + 1)..].Trim();
            if (requireReason && reason.Length == 0)
                throw new FormatException($"{source} line {n}: '{id}' has no reason (format: <set/test> <reason>)");
            ids.Add(id);
        }
        return ids;
    }

    public static HashSet<string> LoadIdList(string? path, bool requireReason) =>
        path == null || !File.Exists(path) ? new HashSet<string>(StringComparer.Ordinal) : ParseIdList(File.ReadAllLines(path), requireReason, path);

    // ------------------------------------------------------------------ suite pinning

    /// <summary><c>git rev-parse HEAD</c> of the suite directory, or "unknown".</summary>
    public static string SuiteCommit(string suiteDir)
    {
        try
        {
            var psi = new ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in new[] { "-C", suiteDir, "rev-parse", "HEAD" }) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p == null) return "unknown";
            var outp = p.StandardOutput.ReadToEnd().Trim();
            p.StandardError.ReadToEnd();
            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { /* ignore */ } return "unknown"; }
            return p.ExitCode == 0 && outp.Length >= 7 && outp.All(Uri.IsHexDigit) ? outp : "unknown";
        }
        catch (Exception) { return "unknown"; }
    }

    public static SuiteStatus CompareSuite(string? recorded, string current)
    {
        if (string.IsNullOrEmpty(recorded)) return SuiteStatus.NotRecorded;
        if (recorded == "unknown" || current == "unknown") return SuiteStatus.Unknown;
        return recorded == current ? SuiteStatus.Same : SuiteStatus.Changed;
    }

    // ------------------------------------------------------------------ file io

    public static BaselineFile? Load(string path) =>
        File.Exists(path) ? JsonSerializer.Deserialize<BaselineFile>(File.ReadAllText(path), JsonOpts) : null;

    public static void Save(string path, IReadOnlyList<string> passing, string suiteCommit)
    {
        var b = new BaselineFile { Generated = DateTime.UtcNow.ToString("yyyy-MM-dd"), SuiteCommit = suiteCommit, Count = passing.Count, Passing = [.. passing] };
        File.WriteAllText(path, JsonSerializer.Serialize(b, JsonOpts) + "\n", new UTF8Encoding(false));
    }

    // ------------------------------------------------------------------ orchestration

    public sealed class Request
    {
        public required string BaselinePath { get; init; }
        public required IReadOnlyCollection<Observed> Observed { get; init; }
        public required Func<string, bool> InScope { get; init; }
        public bool Check { get; init; }
        public bool Update { get; init; }
        public string? AcceptRegressionsFile { get; init; }
        public string? AllowedSkipsFile { get; init; }
        public bool AllowSuiteChange { get; init; }
        public required string SuiteDir { get; init; }
    }

    /// <summary>
    /// The check and update flow of the runners. Exit codes: 0 ok, 1 regression / refused update / suite changed, 2 usage or I/O problem.
    /// With both flags the check runs first and a failing check refuses the update; an update on its own refuses while regressions exist
    /// unless <c>--accept-regressions</c> names every one of them.
    /// </summary>
    public static int Execute(Request r, TextWriter @out, TextWriter err)
    {
        if (!r.Check && !r.Update) return 0;
        HashSet<string> allowed, accepted;
        try
        {
            allowed = LoadIdList(r.AllowedSkipsFile, requireReason: true);
            accepted = r.AcceptRegressionsFile == null ? [] : File.Exists(r.AcceptRegressionsFile) ? LoadIdList(r.AcceptRegressionsFile, requireReason: false)
                : throw new FileNotFoundException("--accept-regressions file not found: " + r.AcceptRegressionsFile);
        }
        catch (Exception ex) when (ex is FormatException or IOException) { err.WriteLine(ex.Message); return 2; }

        var old = Load(r.BaselinePath);
        if (r.Check && old == null) { err.WriteLine($"baseline not found: {r.BaselinePath}"); return 2; }
        var verdict = old == null ? new Verdict() : Evaluate(old.Passing, r.Observed, r.InScope, allowed);
        string current = SuiteCommit(r.SuiteDir);
        int exit = 0;

        if (r.Check)
        {
            @out.WriteLine($"baseline check: {old!.Passing.Count} baseline passes, {verdict.OutOfScope} out of scope, {verdict.FailRegressions.Count} failing, {verdict.SkipRegressions.Count} skipped/not run (not allowed), {verdict.AllowedSkips.Count} allowed skips");
            Print(verdict, @out);
            if (verdict.Failed) exit = 1;
            var suite = CompareSuite(old.SuiteCommit, current);
            switch (suite)
            {
                case SuiteStatus.NotRecorded: @out.WriteLine("NOTICE: baseline records no suite commit (old format); suite pin not checked. A refresh will record it."); break;
                case SuiteStatus.Unknown: @out.WriteLine($"NOTICE: suite commit unknown (baseline {old.SuiteCommit}, now {current}); suite pin not checked."); break;
                case SuiteStatus.Changed when r.AllowSuiteChange:
                    @out.WriteLine($"WARNING: suite commit changed ({old.SuiteCommit} -> {current}); allowed by --allow-suite-change."); break;
                case SuiteStatus.Changed:
                    @out.WriteLine($"!!! SUITE CHANGED: baseline was produced with suite commit {old.SuiteCommit}, this run used {current}. The gate result is not comparable; check out the recorded commit or pass --allow-suite-change.");
                    exit = 1; break;
            }
        }

        if (r.Update)
        {
            if (r.Check && exit != 0) { @out.WriteLine("baseline NOT updated: the check failed (with both flags the check runs first)."); return exit; }
            if (r.Check && r.AcceptRegressionsFile != null) @out.WriteLine("NOTE: --accept-regressions is ignored when --check-baseline is given too; update in a separate run.");
            var blocking = r.Check ? new List<string>() : Unaccepted(verdict, accepted);
            if (!r.Check && verdict.AllowedSkips.Count > 0) @out.WriteLine($"{verdict.AllowedSkips.Count} allow-listed skipped baseline passes will leave the baseline.");
            if (blocking.Count > 0)
            {
                @out.WriteLine($"baseline NOT updated: {blocking.Count} regression(s) not named in --accept-regressions:");
                foreach (var k in blocking.Take(200)) @out.WriteLine("  REGRESSION " + k);
                if (blocking.Count > 200) @out.WriteLine($"  ... and {blocking.Count - 200} more");
                return 1;
            }
            var stale = accepted.Where(a => !verdict.AllRegressions.Contains(a)).ToList();
            foreach (var s in stale.Take(20)) @out.WriteLine("NOTICE: accepted id is not a regression in this run: " + s);
            var newPasses = r.Observed.Where(o => o.Outcome == Outcome.Pass).Select(o => o.Key);
            var merged = Merge(old?.Passing ?? [], newPasses, r.InScope);
            var recorded = old?.SuiteCommit;
            if (!r.Check && CompareSuite(recorded, current) == SuiteStatus.Changed) @out.WriteLine($"NOTICE: suite commit changes {recorded} -> {current}; the new baseline records the new commit.");
            Save(r.BaselinePath, merged, current);
            @out.WriteLine($"baseline updated: {r.BaselinePath} ({merged.Count} passes, {verdict.AllRegressions.Count(a => accepted.Contains(a))} regression(s) accepted, suite {current})");
        }
        return exit;
    }

    public static void Print(Verdict v, TextWriter w)
    {
        int shown = 0;
        foreach (var k in v.FailRegressions) { if (shown++ >= 100) break; w.WriteLine("  REGRESSION " + k); }
        foreach (var k in v.SkipRegressions) { if (shown++ >= 100) break; w.WriteLine("  REGRESSION (skipped/not run) " + k); }
        int total = v.FailRegressions.Count + v.SkipRegressions.Count;
        if (total > 100) w.WriteLine($"  ... and {total - 100} more");
    }
}
