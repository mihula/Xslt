using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Security;

/// <summary>SEC6: step budget (XSEC0003), wall-clock timeout (XSEC0003), cancellation (XSEC0004); none catchable by xsl:try; no limit, no change.</summary>
[Collection("S8 serial recursion")]
public sealed class ExecutionBudgetTests
{
    private const string Ns = "xmlns:f=\"urn:f\" exclude-result-prefixes=\"f\"";

    private static Action<XsltTransformation> Steps(long n) => t => t.Security = new SecurityPolicyBuilder { Limits = new SecurityLimits { MaxSteps = n } };

    private static string Sheet(string decls) => T.Sheet(decls, Ns).Replace("version=\"2.0\"", "version=\"3.0\"");

    private const string InfiniteTemplate =
        "<xsl:template match=\"/\"><xsl:call-template name=\"r\"/></xsl:template><xsl:template name=\"r\"><xsl:call-template name=\"r\"/><x/></xsl:template>";
    private const string InfiniteFunction =
        "<xsl:function name=\"f:r\"><xsl:param name=\"n\"/><xsl:sequence select=\"f:r($n + 1) + 1\"/></xsl:function><xsl:template match=\"/\"><xsl:value-of select=\"f:r(1)\"/></xsl:template>";
    private const string LongLoop = "<xsl:template match=\"/\"><xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each></xsl:template>";

    [Fact] public void InfiniteTemplateRecursion_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(InfiniteTemplate), setup: Steps(5000)));
    [Fact] public void InfiniteFunctionRecursion_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(InfiniteFunction), setup: Steps(5000)));
    [Fact] public void ForEach_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(LongLoop), setup: Steps(100_000)));

    [Fact]
    public void Iterate_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(
        "<xsl:template match=\"/\"><xsl:iterate select=\"1 to 2000000\"><xsl:param name=\"s\" select=\"0\"/><xsl:next-iteration><xsl:with-param name=\"s\" select=\"$s + 1\"/></xsl:next-iteration></xsl:iterate></xsl:template>"),
        setup: Steps(100_000)));

    [Fact]
    public void ApplyTemplates_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(
        "<xsl:template match=\"/\"><xsl:apply-templates select=\"//e\"/></xsl:template><xsl:template match=\"e\"/>"),
        "<r>" + string.Concat(Enumerable.Range(0, 5000).Select(_ => "<e/>")) + "</r>", Steps(1000)));

    [Fact]
    public void Sort_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(
        "<xsl:template match=\"/\"><xsl:perform-sort select=\"1 to 100000\"><xsl:sort select=\"-.\"/></xsl:perform-sort></xsl:template>"),
        setup: Steps(50_000)));

    [Fact]
    public void Key_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(
        "<xsl:key name=\"k\" match=\"e\" use=\"@i\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(key('k', '1'))\"/></xsl:template>"),
        "<r>" + string.Concat(Enumerable.Range(0, 5000).Select(i => $"<e i='{i}'/>")) + "</r>", Steps(1000)));

    [Fact]
    public void Accumulator_StepBudget() => Assert.Equal("XSEC0003", T.Code(Sheet(
        "<xsl:accumulator name=\"a\" initial-value=\"0\"><xsl:accumulator-rule match=\"e\" select=\"$value + 1\"/></xsl:accumulator><xsl:mode use-accumulators=\"#all\"/>" +
        "<xsl:template match=\"/\"><xsl:value-of select=\"accumulator-after('a')\"/></xsl:template>"),
        "<r>" + string.Concat(Enumerable.Range(0, 5000).Select(_ => "<e/>")) + "</r>", Steps(1000)));

    [Fact]
    public void BudgetNotReached_Succeeds() =>
        Assert.Equal("<x/><x/><x/>", T.Out(Sheet("<xsl:template match=\"/\"><xsl:for-each select=\"1 to 3\"><x/></xsl:for-each></xsl:template>"), setup: Steps(1000)));

    [Fact]
    public void WallClockTimeout_StopsAnInfiniteRun()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var code = T.Code(Sheet(LongLoop), setup: t => t.Security = new SecurityPolicyBuilder { Limits = new SecurityLimits { WallClockTimeout = TimeSpan.FromMilliseconds(200) } });
        Assert.Equal("XSEC0003", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
    }

    [Fact]
    public void Cancellation_BeforeStart()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var t = T.Compile(Sheet(LongLoop)).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform(cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Cancellation_MidRun()
    {
        using var cts = new CancellationTokenSource();
        var t = T.Compile(Sheet(LongLoop)).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        cts.CancelAfter(200);
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform(cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Cancellation_ViaProperty()
    {
        using var cts = new CancellationTokenSource();
        var t = T.Compile(Sheet(LongLoop)).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        t.CancellationToken = cts.Token;
        cts.CancelAfter(200);
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform());
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    private const string CatchAll = "<xsl:template match=\"/\"><xsl:try><xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each><xsl:catch><caught/></xsl:catch></xsl:try></xsl:template>";

    [Fact] public void StepBudget_IsNotCatchableByTry() => Assert.Equal("XSEC0003", T.Code(Sheet(CatchAll), setup: Steps(100_000)));

    [Fact]
    public void Cancellation_IsNotCatchableByTry()
    {
        using var cts = new CancellationTokenSource();
        var t = T.Compile(Sheet(CatchAll)).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        cts.CancelAfter(200);
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform(cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void NoLimit_RunsUnchanged()
    {
        var sheet = Sheet("<xsl:template match=\"/\"><xsl:for-each select=\"1 to 50000\"><xsl:if test=\"position() = last()\"><x/></xsl:if></xsl:for-each></xsl:template>");
        Assert.Equal("<x/>", T.Out(sheet));
        Assert.Equal("<x/>", T.Out(sheet, setup: t => t.Security = new SecurityPolicyBuilder()));
        Assert.Equal("<x/>", T.Out(sheet, setup: t => t.Security = SecurityPolicyBuilder.Permissive));
    }

    [Fact]
    public void Create_ReturnsNullWithoutLimits()
    {
        Assert.Null(ExecutionBudget.Create(new SecurityLimits()));
        Assert.Null(ExecutionBudget.Create(SecurityPolicy.Legacy.Limits, CancellationToken.None));
        Assert.Null(ExecutionBudget.Create(SecurityPolicy.Permissive.Limits));
        Assert.NotNull(ExecutionBudget.Create(5, null));
    }

    [Fact]
    public void Budget_IsShareable()
    {
        var b = ExecutionBudget.Create(10, null)!;
        for (int i = 0; i < 6; i++) b.Tick();
        Assert.Equal(4, b.RemainingSteps);
        b.Tick(3);
        Assert.Equal(1, b.RemainingSteps);
        var e = Assert.Throws<SecurityPolicyException>(() => { b.Tick(); b.Tick(); });
        Assert.Equal("XSEC0003", e.ErrorCode);
    }
}
