using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Independent review 2 (docs/security-review-2.md), the XQuery side of SECREV2-1 (general comparison) and SECREV2-4 (constructors); bounded to a few seconds.</summary>
public sealed class SecurityReview2Tests
{
    private static SecurityPolicy Limited(Func<SecurityLimits, SecurityLimits> limits) => SecurityPolicy.Restricted with { Limits = limits(SecurityPolicy.Restricted.Limits) };

    private static string Run(SecurityPolicy policy, string query)
    {
        try { return string.Join(" ", new XQueryCompiler { Security = policy }.Compile(query).Evaluate(new XQueryContext()).Select(i => i.StringValue)); }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void SECREV2_1_RelationalGeneralComparison_IsStopped()
    {
        const string query = "let $a := (1 to 300000) ! (. * 1), $b := (-300000 to -1) ! (. * 1) return $a < $b";
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0003", Run(SecurityPolicy.Restricted, query));   // steps
        Assert.Equal("XSEC0003", Run(Limited(l => l with { MaxSteps = null, WallClockTimeout = TimeSpan.FromSeconds(2) }), query));   // wall clock
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"ended after {sw.Elapsed}");
    }

    [Fact]
    public void SECREV2_1_SmallComparisons_AreUnchanged()
    {
        Assert.Equal("true false true", Run(SecurityPolicy.Restricted, "((1 to 50) ! (. * 1)) > ((-50 to -1) ! (. * 1)), (1 to 50) ! (. * 1) < 0, (1, 2, 3) < (3, 4)"));
    }

    [Fact]
    public void SECREV2_4_ElementConstructors_CountAgainstMaxNodesForTheWholeRun()
    {
        var policy = Limited(l => l with { MaxNodes = 1000 });
        Assert.Equal("XSEC0002", Run(policy, "count(for $i in 1 to 2000 return <a><b/><c/></a>)"));
        Assert.Equal("XSEC0002", Run(policy, "count(for $i in 1 to 2000 return element a { element b {} })"));
        Assert.Equal("XSEC0002", Run(policy, "count(for $i in 1 to 2000 return document { <a/> })"));
        Assert.Equal("200", Run(policy, "count(for $i in 1 to 200 return <a><b/><c/></a>)"));
    }

    [Fact]
    public void SECREV2_4_MaxNodesAlone_GivesTheRunACounter()
    {
        var policy = SecurityPolicy.Restricted with { Limits = new SecurityLimits { MaxNodes = 1000 } };
        Assert.Equal("XSEC0002", Run(policy, "count(for $i in 1 to 2000 return <a><b/><c/></a>)"));
    }

    [Fact]
    public void SECREV2_4_ConstructorsWithoutALimit_AreNotCounted()
    {
        Assert.Equal("6000", Run(SecurityPolicy.Permissive, "count((for $i in 1 to 2000 return <a><b/><c/></a>)/descendant-or-self::*)"));
    }
}
