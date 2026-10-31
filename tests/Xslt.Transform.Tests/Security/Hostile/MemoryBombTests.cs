using System.Diagnostics;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// RT-07 (docs/security-redteam.md): memory that grows below every limit, closed under limits (an explicit limit or a budget): text and tree doubling through temporary trees,
/// and the R1 loops inside an XSLT run. Without limits (Permissive, Restricted today) the same stylesheets behave as before.
/// </summary>
[Collection("Timing")]
public sealed class MemoryBombTests
{
    private static string TextDoubling(int iterations) =>
        H.Sheet($"<xsl:iterate select=\"1 to {iterations}\"><xsl:param name=\"s\" select=\"'x'\"/>" +
                "<xsl:on-completion><out><xsl:value-of select=\"string-length($s)\"/></out></xsl:on-completion>" +
                "<xsl:next-iteration><xsl:with-param name=\"s\"><xsl:value-of select=\"$s\"/><xsl:value-of select=\"$s\"/></xsl:with-param></xsl:next-iteration></xsl:iterate>");

    private static string TreeDoubling(int iterations) =>
        H.Sheet("<xsl:variable name=\"t\" as=\"element()\"><a/></xsl:variable>" +
                $"<xsl:iterate select=\"1 to {iterations}\"><xsl:param name=\"t\" select=\"$t\"/>" +
                "<xsl:on-completion><out><xsl:value-of select=\"count($t//*)\"/></out></xsl:on-completion>" +
                "<xsl:next-iteration><xsl:with-param name=\"t\"><b><xsl:copy-of select=\"$t\"/><xsl:copy-of select=\"$t\"/></b></xsl:with-param></xsl:next-iteration></xsl:iterate>");

    private static string Num(string output) => System.Text.RegularExpressions.Regex.Match(output, @">(\d+)</out>").Groups[1].Value;

    private static SecurityPolicy Limits(Func<SecurityLimits, SecurityLimits> f) => H.Limited(f);

    [Fact]
    public void RT07_TextDoubling_EndsInXsec0002_UnderMaxStringLength()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", H.Code(TextDoubling(36), Limits(l => l with { MaxStringLength = 1_000_000 })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
    }

    [Fact]
    public void RT07_TreeDoubling_EndsInXsec0002_UnderMaxNodes()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", H.Code(TreeDoubling(30), Limits(l => l with { MaxNodes = 100_000 })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
    }

    [Fact]
    public void RT07_TreeDoubling_IntoASequence_EndsInXsec0002_UnderMaxNodes()
    {
        var xsl = H.Sheet("<xsl:iterate select=\"1 to 30\"><xsl:param name=\"t\" as=\"element()\" select=\"parse-xml('&lt;a/&gt;')/a\"/>" +
                          "<xsl:next-iteration><xsl:with-param name=\"t\" as=\"element()\"><b><xsl:copy-of select=\"$t\"/><xsl:copy-of select=\"$t\"/></b></xsl:with-param></xsl:next-iteration></xsl:iterate>");
        Assert.Equal("XSEC0002", H.Code(xsl, Limits(l => l with { MaxNodes = 100_000 })));
    }

    [Fact]
    public void RT07_DeepCopy_TicksTheBudget_NoMaxNodesNeeded()
    {
        // only a step budget is set: every node a copy writes is a step, so the doubling ends in XSEC0003 instead of running for ever
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", H.Code(TreeDoubling(30), Limits(l => l with { MaxSteps = 200_000 })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), sw.Elapsed.ToString());
    }

    [Fact]
    public void RT07_DeepCopy_IsStoppedByTheWallClock()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", H.Code(TreeDoubling(30), Limits(l => l with { WallClockTimeout = TimeSpan.FromSeconds(1) })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"overshot the timeout: {sw.Elapsed}");
    }

    [Theory]
    [InlineData("permissive")]
    [InlineData("restricted-no-limits")]
    [InlineData("restricted-unrelated-limit")]
    public void WithoutTheseLimits_SmallDoublingsRunAsBefore(string which)
    {
        SecurityPolicy policy = which switch
        {
            "permissive" => SecurityPolicy.Permissive,
            "restricted-no-limits" => SecurityPolicy.Restricted,
            _ => Limits(l => l with { MaxMessages = 10 }),
        };
        Assert.Equal("1024", Num(H.Out(TextDoubling(10), policy)));
        Assert.Equal("2047", Num(H.Out(TreeDoubling(10), policy)));
    }

    [Fact]
    public void WithLimits_BelowThem_TheSameStylesheetsSucceed()
    {
        var policy = Limits(l => l with { MaxStringLength = 1_000_000, MaxNodes = 100_000, MaxSteps = 10_000_000 });
        Assert.Equal("1024", Num(H.Out(TextDoubling(10), policy)));
        Assert.Equal("2047", Num(H.Out(TreeDoubling(10), policy)));
    }

    // ---------------------------------------------------------------- R1 inside an XSLT run

    [Theory]
    [InlineData("some $a in 1 to 9000000, $b in 1 to 9000000 satisfies $a + $b eq 0")]
    [InlineData("count((1 to 9000000) ! (. + 1))")]
    [InlineData("count((1 to 9000000)[. mod 2 = 0])")]
    [InlineData("fold-left(1 to 9000000, 0, function($a, $i) { $a + $i })")]
    public void R1_Loops_InAnXsltRun_EndInXsec0003(string expr)
    {
        var xsl = H.Sheet($"<out><xsl:value-of select=\"{H.AttrEscape(expr)}\"/></out>");
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", H.Code(xsl, Limits(l => l with { MaxSteps = 100_000 })));
        Assert.Equal("XSEC0003", H.Code(xsl, Limits(l => l with { WallClockTimeout = TimeSpan.FromMilliseconds(300) })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), sw.Elapsed.ToString());
    }

    [Fact]
    public void R1_StepsOfAnExistingStylesheet_StayWithinAGenerousBudget()
    {
        var xsl = H.Sheet("<out><xsl:value-of select=\"count(for $i in 1 to 1000 return (1 to 10)[. gt 5])\"/></out>");
        Assert.Equal("5000", Num(H.Out(xsl, Limits(l => l with { MaxSteps = 1_000_000 }))));
        Assert.Equal("5000", Num(H.Out(xsl, SecurityPolicy.Permissive)));
    }
}
