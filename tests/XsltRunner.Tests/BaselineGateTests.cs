using Xslt.Tools.Baseline;

namespace XsltRunner.Tests;

/// <summary>GH1: the baseline gate shared by Qt3Runner, XsltRunner and XsdTestRunner (tools/Shared/BaselineGate.cs).</summary>
public class BaselineGateTests : IDisposable
{
    private readonly string _dir = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "gh1-" + Guid.NewGuid().ToString("N"))).FullName;
    public void Dispose()
    {
        try
        {
            foreach (var f in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);   // git objects are read-only
            Directory.Delete(_dir, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static readonly IReadOnlySet<string> None = new HashSet<string>();
    private static Observed P(string k) => new(k, Outcome.Pass);
    private static Observed F(string k) => new(k, Outcome.Fail);
    private static Observed S(string k) => new(k, Outcome.Skip);

    [Fact]
    public void FailSkipAndNotRun_AreRegressions_ExtraFailuresAreNot()
    {
        var v = BaselineGate.Evaluate(["s/a", "s/b", "s/c", "s/d", "s/e"], [P("s/a"), F("s/b"), S("s/c"), F("s/x")], _ => true, None);
        Assert.Equal(["s/b"], v.FailRegressions);
        Assert.Equal(["s/c", "s/d", "s/e"], v.SkipRegressions);
        Assert.True(v.Failed);
    }

    [Fact]
    public void AllowList_ExcusesSkipAndNotRun_ButNotFailures()
    {
        var allowed = new HashSet<string> { "s/c", "s/d", "s/b" };
        var v = BaselineGate.Evaluate(["s/a", "s/b", "s/c", "s/d"], [P("s/a"), F("s/b"), S("s/c")], _ => true, allowed);
        Assert.Equal(["s/b"], v.FailRegressions);
        Assert.Empty(v.SkipRegressions);
        Assert.Equal(["s/c", "s/d"], v.AllowedSkips);
    }

    [Fact]
    public void OutOfScope_IsNeitherRegressionNorRemoved()
    {
        bool InScope(string k) => BaselineGate.SetOf(k) == "s1";
        var v = BaselineGate.Evaluate(["s1/a", "s2/a"], [P("s1/a")], InScope, None);
        Assert.False(v.Failed);
        Assert.Equal(1, v.OutOfScope);
        Assert.Equal(["s1/a", "s2/a"], BaselineGate.Merge(["s1/gone", "s2/a"], ["s1/a"], InScope));
    }

    [Fact]
    public void SetKeysSplitAtTheFirstSlash()
    {
        Assert.Equal("set", BaselineGate.SetOf("set/test/with/slash"));
        Assert.Equal("test/with/slash", BaselineGate.TestOf("set/test/with/slash"));
    }

    [Fact]
    public void Unaccepted_ListsOnlyRegressionsMissingFromTheAcceptList()
    {
        var v = BaselineGate.Evaluate(["s/a", "s/b", "s/c"], [F("s/a"), S("s/b"), F("s/c")], _ => true, None);
        Assert.Equal(["s/b"], BaselineGate.Unaccepted(v, new HashSet<string> { "s/a", "s/c", "s/unrelated" }));
    }

    [Fact]
    public void IdList_ParsesCommentsAndRequiresReasonsForTheAllowList()
    {
        var lines = new[] { "# header", "", "s/a  flaky on CI # why", "  s/b\treason two", "s/c" };
        Assert.Equal(["s/a", "s/b", "s/c"], BaselineGate.ParseIdList(lines, requireReason: false).Order());
        var ex = Assert.Throws<FormatException>(() => BaselineGate.ParseIdList(lines, requireReason: true, "allowed-skips.txt"));
        Assert.Contains("s/c", ex.Message);
        Assert.Contains("allowed-skips.txt line 5", ex.Message);
        Assert.Equal(["s/a"], BaselineGate.ParseIdList(["s/a reason"], requireReason: true));
    }

    [Theory]
    [InlineData(null, "abc", SuiteStatus.NotRecorded)]
    [InlineData("", "abc", SuiteStatus.NotRecorded)]
    [InlineData("unknown", "abc", SuiteStatus.Unknown)]
    [InlineData("abc", "unknown", SuiteStatus.Unknown)]
    [InlineData("abc", "abc", SuiteStatus.Same)]
    [InlineData("abc", "def", SuiteStatus.Changed)]
    public void CompareSuite(string? recorded, string current, SuiteStatus expected) => Assert.Equal(expected, BaselineGate.CompareSuite(recorded, current));

    [Fact]
    public void SuiteCommit_IsUnknownOutsideAGitClone() => Assert.Equal("unknown", BaselineGate.SuiteCommit(_dir));

    // ------------------------------------------------------------------ the check / update flow

    private string Baseline(params string[] passing)
    {
        var path = Path.Combine(_dir, "baseline.json");
        BaselineGate.Save(path, passing, "unknown");
        return path;
    }

    private (int Exit, string Out) Run(string baseline, IReadOnlyCollection<Observed> observed, bool check, bool update, string? accept = null, string? allowed = null, Func<string, bool>? scope = null)
    {
        var o = new StringWriter();
        int exit = BaselineGate.Execute(new BaselineGate.Request
        {
            BaselinePath = baseline, Observed = observed, InScope = scope ?? (_ => true), Check = check, Update = update,
            AcceptRegressionsFile = accept, AllowedSkipsFile = allowed, SuiteDir = _dir,
        }, o, new StringWriter());
        return (exit, o.ToString());
    }

    private string WriteFile(string name, params string[] lines)
    {
        var p = Path.Combine(_dir, name);
        File.WriteAllLines(p, lines);
        return p;
    }

    [Fact]
    public void Check_FailsOnASkippedBaselinePass_AndPassesWhenAllowListed()
    {
        var b = Baseline("s/a", "s/b");
        var run = new[] { P("s/a"), S("s/b") };
        var (exit, text) = Run(b, run, check: true, update: false);
        Assert.Equal(1, exit);
        Assert.Contains("REGRESSION (skipped/not run) s/b", text);
        Assert.Equal(0, Run(b, run, true, false, allowed: WriteFile("allow.txt", "s/b  quarantined, see issue 1")).Exit);
        Assert.Equal(2, Run(b, run, true, false, allowed: WriteFile("bad.txt", "s/b")).Exit);   // allow-list entry without a reason is rejected
    }

    [Fact]
    public void Check_FailsWhenASetIsMissingEntirely_LikeASetLoadCrash()
    {
        var b = Baseline("s1/a", "s2/a");
        var (exit, text) = Run(b, [P("s1/a"), new Observed("s2/(test-set)", Outcome.Fail)], check: true, update: false);
        Assert.Equal(1, exit);
        Assert.Contains("s2/a", text);
    }

    [Fact]
    public void Update_RefusesWhileRegressionsExist_AndLeavesTheFileUntouched()
    {
        var b = Baseline("s/a", "s/b");
        var before = File.ReadAllText(b);
        var (exit, text) = Run(b, [P("s/a"), F("s/b"), P("s/new")], check: false, update: true);
        Assert.Equal(1, exit);
        Assert.Contains("REGRESSION s/b", text);
        Assert.Equal(before, File.ReadAllText(b));
    }

    [Fact]
    public void Update_AcceptsExplicitlyNamedRegressions_AndRecordsHeaderFields()
    {
        var b = Baseline("s/a", "s/b", "s/c");
        var accept = WriteFile("accept.txt", "# reviewed", "s/b");
        // s/c regresses too and is not named: still refused
        Assert.Equal(1, Run(b, [P("s/a"), F("s/b"), S("s/c")], false, true, accept).Exit);
        var (exit, _) = Run(b, [P("s/a"), F("s/b"), P("s/c"), P("s/new")], false, true, accept);
        Assert.Equal(0, exit);
        var file = BaselineGate.Load(b)!;
        Assert.Equal(["s/a", "s/c", "s/new"], file.Passing);
        Assert.Equal(3, file.Count);
        Assert.Equal("unknown", file.SuiteCommit);
        Assert.Equal(DateTime.UtcNow.ToString("yyyy-MM-dd"), file.Generated);
    }

    [Fact]
    public void BothFlags_CheckRunsFirst_AndAFailingCheckRefusesTheUpdate()
    {
        var b = Baseline("s/a", "s/b");
        var before = File.ReadAllText(b);
        var (exit, text) = Run(b, [P("s/a"), F("s/b"), P("s/new")], check: true, update: true, accept: WriteFile("accept.txt", "s/b"));
        Assert.Equal(1, exit);
        Assert.Contains("baseline NOT updated", text);
        Assert.Equal(before, File.ReadAllText(b));
        // a clean check lets the update through
        Assert.Equal(0, Run(b, [P("s/a"), P("s/b"), P("s/new")], true, true).Exit);
        Assert.Contains("s/new", BaselineGate.Load(b)!.Passing);
    }

    [Fact]
    public void Update_OutOfScopeEntriesSurvive_ARunOfOneSetKeepsTheOthers()
    {
        var b = Baseline("s1/a", "s2/a");
        Assert.Equal(0, Run(b, [P("s1/a"), P("s1/b")], false, true, scope: k => BaselineGate.SetOf(k) == "s1").Exit);
        Assert.Equal(["s1/a", "s1/b", "s2/a"], BaselineGate.Load(b)!.Passing);
    }

    [Fact]
    public void OldBaselineWithoutSuiteCommit_IsStillLoadable_AndChecksOnceWithANotice()
    {
        var b = Path.Combine(_dir, "old.json");
        File.WriteAllText(b, "{\n  \"Generated\": \"2026-11-12\",\n  \"Count\": 1,\n  \"Passing\": [\n    \"s/a\"\n  ]\n}\n");
        var (exit, text) = Run(b, [P("s/a")], true, false);
        Assert.Equal(0, exit);
        Assert.Contains("records no suite commit", text);
        Assert.Null(BaselineGate.Load(b)!.SuiteCommit);
    }

    [Fact]
    public void SuiteChange_FailsTheCheckUnlessAllowed()
    {
        var gitDir = Path.Combine(_dir, "suite");
        Directory.CreateDirectory(gitDir);
        string Git(params string[] a)
        {
            var psi = new System.Diagnostics.ProcessStartInfo("git") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = gitDir };
            foreach (var x in a) psi.ArgumentList.Add(x);
            using var p = System.Diagnostics.Process.Start(psi)!;
            var o = p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd(); p.WaitForExit();
            return o;
        }
        try { Git("init", "-q"); } catch (System.ComponentModel.Win32Exception) { return; }   // no git on this machine
        File.WriteAllText(Path.Combine(gitDir, "f.txt"), "1");
        Git("add", "."); Git("-c", "user.name=t", "-c", "user.email=t@t", "commit", "-q", "-m", "one");
        var commit = BaselineGate.SuiteCommit(gitDir);
        Assert.Matches("^[0-9a-f]{40}", commit);

        var b = Path.Combine(_dir, "pinned.json");
        BaselineGate.Save(b, ["s/a"], new string('0', 40));
        var o = new StringWriter();
        BaselineGate.Request Req(bool allow) => new() { BaselinePath = b, Observed = [P("s/a")], InScope = _ => true, Check = true, AllowSuiteChange = allow, SuiteDir = gitDir };
        Assert.Equal(1, BaselineGate.Execute(Req(false), o, new StringWriter()));
        Assert.Contains("SUITE CHANGED", o.ToString());
        Assert.Equal(0, BaselineGate.Execute(Req(true), new StringWriter(), new StringWriter()));

        BaselineGate.Save(b, ["s/a"], commit);
        Assert.Equal(0, BaselineGate.Execute(Req(false), new StringWriter(), new StringWriter()));
    }
}
