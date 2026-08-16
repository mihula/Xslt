using Xslt.XPath.Extensions;

namespace XsltRunner.Tests;

/// <summary>
/// Package EX7: the runner's extension-function fixture mode. The default support table keeps the <c>extension-function</c> dependency
/// unsupported (so the baselines cannot move); the fixture table satisfies exactly the functions the fixtures register; the runner-owned mini
/// catalog passes completely through the real runner path (catalog parser, dependency filter, executor, assertions) in fixture mode and is
/// skipped completely without it.
/// </summary>
public class ExtensionFixtureModeTests
{
    private const string Fx = ExtensionFunctionFixtures.Namespace;

    private static Dependency Ext(string? value) => new("extension-function", value);

    private static string ToolDir()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
        {
            var p = Path.Combine(d.FullName, "tools", "XsltRunner");
            if (Directory.Exists(p)) return p;
        }
        throw new DirectoryNotFoundException("tools/XsltRunner not found above " + AppContext.BaseDirectory);
    }

    // ---------------------------------------------------------------- the support table

    [Theory]
    [InlineData(Applicability.Level20)]
    [InlineData(Applicability.Level30)]
    public void DefaultTable_ExtensionFunctionDependencyIsUnsupportedWhateverTheValue(int level)
    {
        var t = SupportTable.ForXsltTransform(level);
        Assert.Contains("extension-function", t.Unsupported);
        Assert.False(t.ValueRules.ContainsKey("extension-function"));
        foreach (var v in new[] { $"Q{{{Fx}}}slug#1", "Q{http://relaxng.org/ns/structure/1.0}schema-report#1", null })
        {
            Assert.False(t.IsSupported(Ext(v)));
            Assert.NotNull(Applicability.RuntimeSkipReason([Ext(v)], t));
        }
        // satisfied="false" (the test needs the function to be absent) is run
        Assert.Null(Applicability.RuntimeSkipReason([new Dependency("extension-function", $"Q{{{Fx}}}slug#1", false)], t));
    }

    [Fact]
    public void DefaultTable_IsTheSameWithAnExplicitNullSet()
    {
        var a = SupportTable.ForXsltTransform(Applicability.Level30);
        var b = SupportTable.ForXsltTransform(Applicability.Level30, null);
        Assert.Equal(a.Unsupported.Order(StringComparer.Ordinal), b.Unsupported.Order(StringComparer.Ordinal));
        Assert.Equal(a.ValueRules.Keys.Order(StringComparer.Ordinal), b.ValueRules.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void UnsupportedEntry_ReasonNamesWhoSuppliesTheFunctions()
    {
        var entry = SupportTable.UnsupportedEntries.Single(e => e.Name == "extension-function");
        Assert.DoesNotContain("S8 if decided", entry.Owner);
        Assert.Contains("host", entry.Owner);
        Assert.Contains("--extension-fixtures", entry.Owner);
    }

    [Theory]
    [InlineData(Applicability.Level20)]
    [InlineData(Applicability.Level30)]
    public void FixtureTable_SatisfiesExactlyTheRegisteredNamesAndArities(int level)
    {
        var t = SupportTable.ForXsltTransform(level, ExtensionFunctionFixtures.Set);
        Assert.True(t.IsSupported(Ext($"Q{{{Fx}}}slug#1")));
        Assert.True(t.IsSupported(Ext($"Q{{{Fx}}}join#1")));
        Assert.True(t.IsSupported(Ext($"Q{{{Fx}}}join#2")));
        Assert.True(t.IsSupported(Ext($" Q{{{Fx}}}slug#1 ")));
        Assert.False(t.IsSupported(Ext($"Q{{{Fx}}}join#3")));
        Assert.False(t.IsSupported(Ext($"Q{{{Fx}}}nope#1")));
        Assert.False(t.IsSupported(Ext("Q{http://relaxng.org/ns/structure/1.0}schema-report#1")));   // the one vendor function of the W3C suite
        Assert.False(t.IsSupported(Ext(null)));
        Assert.Null(Applicability.RuntimeSkipReason([Ext($"Q{{{Fx}}}slug#1")], t));
        Assert.StartsWith("dependency: extension-function=", Applicability.RuntimeSkipReason([Ext("Q{http://relaxng.org/ns/structure/1.0}schema-report#1")], t));
        // every other part of the profile is unchanged
        var d = SupportTable.ForXsltTransform(level);
        Assert.Equal(d.Unsupported.Where(n => n != "extension-function").Order(StringComparer.Ordinal), t.Unsupported.Where(n => n != "extension-function").Order(StringComparer.Ordinal));
    }

    [Fact]
    public void WhatCatalog010NeedsIsNotInTheFixtures()
    {
        // the only W3C test with this dependency needs the RELAX NG function: fixture mode flips 0 suite tests
        Assert.DoesNotContain(ExtensionFunctionFixtures.DependencyKeys(ExtensionFunctionFixtures.Set), k => k.Contains("relaxng", StringComparison.Ordinal));
    }

    // ---------------------------------------------------------------- the mini catalog end to end

    private static List<(TestSet Set, TestCase Case)> MiniCatalog() =>
        ExtensionFixtureMode.Sets(ToolDir()).Select(s => Catalog.LoadSet("unused", s.File)).SelectMany(set => set.Cases.Select(c => (set, c))).ToList();

    [Fact]
    public void MiniCatalog_IsDiscoveredAndEveryTestNeedsAnExtensionFunction()
    {
        var cases = MiniCatalog();
        Assert.True(cases.Count >= 20, "mini catalog has " + cases.Count + " tests");
        Assert.All(cases, c => Assert.Contains(Applicability.Merge(c.Set, c.Case), d => d.Name == "extension-function" && d.Value != null));
        // every dependency value is a function the fixtures really register
        var keys = ExtensionFunctionFixtures.DependencyKeys(ExtensionFunctionFixtures.Set);
        Assert.All(cases.SelectMany(c => Applicability.Merge(c.Set, c.Case)).Where(d => d.Name == "extension-function"), d => Assert.Contains(d.Value!, keys));
        Assert.Equal(cases.Count, cases.Select(c => c.Case.Name).Distinct().Count());
    }

    [Theory]
    [InlineData(Applicability.Level20)]
    [InlineData(Applicability.Level30)]
    public void MiniCatalog_DefaultModeSkipsEveryTestOnTheDependency(int level)
    {
        var executor = new TestExecutor(EngineBinding.Create(false, level), SupportTable.ForXsltTransform(level), 20000);
        foreach (var (set, tc) in MiniCatalog())
        {
            var r = executor.Run(set, tc);
            Assert.Equal(Status.Skip, r.Status);
            Assert.True(r.Detail.StartsWith("dependency: extension-function=", StringComparison.Ordinal) || r.Detail.StartsWith("bucket", StringComparison.Ordinal), tc.Name + ": " + r.Detail);
        }
    }

    [Theory]
    [InlineData(Applicability.Level20, 14)]
    [InlineData(Applicability.Level30, 24)]
    public void MiniCatalog_FixtureModeRunsAndPassesEveryApplicableTest(int level, int expectedRun)
    {
        var ext = ExtensionFunctionFixtures.Set;
        var executor = new TestExecutor(EngineBinding.Create(false, level, ext), SupportTable.ForXsltTransform(level, ext), 20000);
        var results = MiniCatalog().Select(c => executor.Run(c.Set, c.Case)).ToList();
        var bad = results.Where(r => r.Status is not (Status.Pass or Status.Skip)).Select(r => $"{r.Key}: {r.Status} {r.Detail}").ToList();
        Assert.Empty(bad);
        Assert.Equal(expectedRun, results.Count(r => r.Status == Status.Pass));
        // what is skipped at level 20 is skipped for the XSLT version only (the bucket), never for the dependency
        Assert.All(results.Where(r => r.Status == Status.Skip), r => Assert.StartsWith("bucket C", r.Detail));
    }

    [Fact]
    public void FixtureEngine_RegistersTheSetOnlyWhenAsked()
    {
        var withSet = EngineBinding.Create(false, Applicability.Level30, ExtensionFunctionFixtures.Set);
        var without = EngineBinding.Create(false, Applicability.Level30);
        var (set, tc) = MiniCatalog().First(c => c.Case.Name == "extfx-001");
        // the same test through the engine: with the set it passes, without it the stylesheet is XPST0017 (the dependency filter is what keeps it from running by default)
        Assert.Equal(Status.Pass, new TestExecutor(withSet, SupportTable.ForXsltTransform(Applicability.Level30, ExtensionFunctionFixtures.Set), 20000).Run(set, tc).Status);
        var forced = new SupportTable { Level = Applicability.Level30 };   // an empty profile: the dependency is "supported", so the test runs on an engine without the set
        var r = new TestExecutor(without, forced, 20000).Run(set, tc);
        Assert.Equal(Status.Fail, r.Status);
        Assert.Contains("XPST0017", r.Detail);
    }
}
