using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Catastrophic regex, huge strings and sequences, unbounded recursion and loops, message floods and output floods under the Restricted preset (plus the limits that the host
/// chooses: the preset itself sets no step, time, string or sequence limit). Each asserts the XSEC code, that <c>xsl:try</c> does not catch it and that the run ends quickly.
/// </summary>
[Collection("Serial recursion")]
public sealed class ResourceLimitTests
{
    private static readonly TimeSpan Fast = TimeSpan.FromSeconds(30);

    private static SecurityPolicy Budget(long steps = 200_000, double seconds = 5) =>
        H.Limited(l => l with { MaxSteps = steps, WallClockTimeout = TimeSpan.FromSeconds(seconds) });

    /// <summary>Asserts the code, then that the same body inside xsl:try/xsl:catch gives the same code (not "caught").</summary>
    private static void AssertFatal(string expectedCode, string body, SecurityPolicy policy, string decls = "")
    {
        Assert.Equal(expectedCode, H.TimeBoxed(Fast, () => H.Code(H.Sheet(body, decls), policy), body));
        Assert.Equal(expectedCode, H.TimeBoxed(Fast, () => H.TryCode(body, policy, decls), "xsl:try " + body));
    }

    // ---------------------------------------------------------------- regex (F4)

    private const string Catastrophic = "matches(string-join((1 to 40) ! 'a', '') || 'b', '^(a+)+$')";

    [Fact] public void CatastrophicRegex_Matches_IsXSEC0006() => AssertFatal("XSEC0006", $"<xsl:value-of select=\"{Catastrophic}\"/>", H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) }));
    [Fact] public void CatastrophicRegex_Replace_IsXSEC0006() => AssertFatal("XSEC0006", $"<xsl:value-of select=\"replace(string-join((1 to 40) ! 'a', '') || 'b', '^(a+)+$', 'x')\"/>", H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) }));
    [Fact] public void CatastrophicRegex_Tokenize_IsXSEC0006() => AssertFatal("XSEC0006", $"<xsl:value-of select=\"tokenize(string-join((1 to 40) ! 'a', '') || 'b', '(a+)+$')\"/>", H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) }));

    [Fact]
    public void CatastrophicRegex_AnalyzeString_IsXSEC0006() =>
        AssertFatal("XSEC0006", "<xsl:analyze-string select=\"string-join((1 to 40) ! 'a', '') || 'b'\" regex=\"^(a+)+$\"><xsl:matching-substring>m</xsl:matching-substring></xsl:analyze-string>",
            H.Limited(l => l with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) }));

    [Fact]
    public void RegexTimeout_PresetDefaultIsTwoSeconds_AndStopsTheRun()
    {
        Assert.Equal(TimeSpan.FromSeconds(2), SecurityPolicy.Restricted.Limits.RegexMatchTimeout);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("XSEC0006", H.Code(H.Sheet($"<xsl:value-of select=\"{Catastrophic}\"/>"), SecurityPolicy.Restricted));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), sw.Elapsed.ToString());
    }

    [Fact]
    public void HarmlessRegex_StillWorksUnderTheTimeout() =>
        Assert.Equal("true", H.Out(H.Sheet("<xsl:value-of select=\"matches('aaa', '^(a+)+$')\"/>"), SecurityPolicy.Restricted));

    // ---------------------------------------------------------------- huge strings and sequences (F5)

    [Fact] public void HugeString_Concat_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"string-length(string-join((1 to 100000) ! 'xxxxxxxxxx', ''))\"/>", H.Limited(l => l with { MaxStringLength = 500_000 }));
    [Fact] public void HugeString_Doubling_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"string-length(fold-left(1 to 60, 'x', function($s, $i) { $s || $s }))\"/>", H.Limited(l => l with { MaxStringLength = 1_000_000 }));
    [Fact] public void HugeString_Replace_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"string-length(fold-left(1 to 60, 'xx', function($s, $i) { replace($s, 'x', 'xx') }))\"/>", H.Limited(l => l with { MaxStringLength = 1_000_000 }));
    [Fact] public void HugeSequence_Range_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"count(1 to 2000000000)\"/>", H.Limited(l => l with { MaxSequenceLength = 1_000_000 }));
    [Fact] public void HugeSequence_ForExpression_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"count(for $i in 1 to 100000 return ($i, $i, $i))\"/>", H.Limited(l => l with { MaxSequenceLength = 200_000 }));
    [Fact] public void HugeSequence_Tokenize_IsXSEC0002() => AssertFatal("XSEC0002", "<xsl:value-of select=\"count(tokenize(string-join((1 to 200000) ! 'a', ','), ','))\"/>", H.Limited(l => l with { MaxSequenceLength = 100_000 }));

    [Fact]
    public void RangeBeyondTheIntegerRange_IsRefusedWithoutAPolicy() =>
        Assert.Equal("XPDY0130", H.Code(H.Sheet("<xsl:value-of select=\"count(1 to 1000000000000)\"/>"), SecurityPolicy.Legacy));

    [Fact]
    public void LegitimateBigValues_PassTheLimits() =>
        Assert.Equal("100000", H.Out(H.Sheet("<xsl:value-of select=\"count(1 to 100000)\"/>"), H.Limited(l => l with { MaxSequenceLength = 1_000_000, MaxStringLength = 1_000_000 })));

    // ---------------------------------------------------------------- recursion and loops

    private const string NestedLoops = "<xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each>";
    private const string RecursiveFunction = "<xsl:function name=\"f:loop\"><xsl:param name=\"n\"/><xsl:sequence select=\"f:loop($n + 1) + 1\"/></xsl:function>";
    private const string RecursiveTemplate = "<xsl:template name=\"t\"><xsl:param name=\"n\" select=\"0\"/><xsl:call-template name=\"t\"><xsl:with-param name=\"n\" select=\"$n + 1\"/></xsl:call-template></xsl:template>";

    [SlowFact]
    public void InfiniteFunctionRecursion_UnderRestricted_IsStopped()
    {
        string code = H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(H.Sheet("<xsl:value-of select=\"f:loop(1)\"/>", RecursiveFunction), SecurityPolicy.Restricted), "function recursion");
        Assert.Equal("XSEC0002", code);
    }

    [SlowFact]
    public void InfiniteTemplateRecursion_UnderRestricted_IsStopped()
    {
        string code = H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.Code(H.Sheet("<xsl:call-template name=\"t\"/>", RecursiveTemplate), SecurityPolicy.Restricted), "template recursion");
        Assert.Equal("XSEC0002", code);
    }

    [SlowFact]
    public void InfiniteRecursion_UnderRestricted_IsNotCatchable() =>
        Assert.Equal("XSEC0002", H.TimeBoxed(TimeSpan.FromSeconds(60), () => H.TryCode("<xsl:value-of select=\"f:loop(1)\"/>", SecurityPolicy.Restricted, RecursiveFunction), "try recursion"));

    [Fact]
    public void InfiniteRecursion_WithAStepBudget_IsStoppedBySteps_Quickly() =>
        AssertFatal("XSEC0003", "<xsl:value-of select=\"f:loop(1)\"/>", Budget(steps: 3000), RecursiveFunction);

    [Fact]
    public void F6_MaxRecursionDepth_IsEnforced()
    {
        const string decls = "<xsl:function name=\"f:down\"><xsl:param name=\"n\"/><xsl:sequence select=\"if ($n le 0) then 0 else f:down($n - 1) + 1\"/></xsl:function>";
        var policy = H.Limited(l => l with { MaxRecursionDepth = 100 });
        Assert.Equal("XSEC0002", H.TimeBoxed(TimeSpan.FromSeconds(5), () => H.Code(H.Sheet("<xsl:value-of select=\"f:down(1000)\"/>", decls), policy), "bounded recursion"));
        Assert.Equal("100", H.Out(H.Sheet("<xsl:value-of select=\"f:down(100)\"/>", decls), policy));
    }

    /// <summary>
    /// SEC11-F11, fixed by LIM4a (the policy lives in the shared holder, so a limit costs no side-table entry per context copy) and gated by LIM5. The intent is that setting a limit
    /// does not slow the run by more than about ten percent. Two assertions, because a single timing ratio of two minima fluctuated to 14 percent on an idle machine (the 20 ms
    /// scale of the run is within the noise of the scheduler and the GC):
    /// (1) allocation, which is deterministic: the bytes allocated by a run with a step budget stay within 10 percent of a run without (the same bound as the old timing check; the
    /// quick gate holds it to 0.5 percent);
    /// (2) time, loose: the two settings are measured in alternation (so slow drift of the machine affects both alike), 25 runs each, and the minimum with the limit must be below
    /// 1.35 times the minimum without. A real slowdown of this kind (a side-table entry per context copy was about 45 percent) still fails it.
    /// If (2) fails, re-run it alone on a quiet machine before concluding; (1) and <c>HostServicesTests.CopyOfAContextWithHostSecurity_AllocatesAsMuchAsACopyOfAPlainContext</c> are the exact gates.
    /// </summary>
    [Fact]
    public void F11_SettingALimit_DoesNotSlowTheRun_MoreThanTenPercent()
    {
        string xml = "<r>" + string.Concat(Enumerable.Range(0, 20_000).Select(i => $"<i a='{i}'><c/></i>")) + "</r>";
        string sheet = H.Sheet("<xsl:apply-templates mode=\"id\"/>", "<xsl:template match=\"*\" mode=\"id\"><xsl:copy><xsl:apply-templates select=\"@*|node()\" mode=\"id\"/></xsl:copy></xsl:template><xsl:template match=\"@*\" mode=\"id\"/>");
        var exe = T.Compile(sheet);   // compile and parse once: only the run is measured
        var doc = Xslt.XPath.Xdm.XdmTreeBuilder.Parse(xml);
        var offPolicy = SecurityPolicy.Permissive;
        var onPolicy = SecurityPolicy.Permissive with { Limits = new SecurityLimits { MaxSteps = long.MaxValue / 4 } };
        (double Ms, long Bytes) Run(SecurityPolicy policy)
        {
            var t = exe.CreateTransformation();
            t.Security = SecurityPolicyBuilder.From(policy);
            t.InitialContextItem = doc.Root;
            long before = GC.GetTotalAllocatedBytes(precise: true);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            H.Serialize(t.Transform());
            double ms = sw.Elapsed.TotalMilliseconds;
            return (ms, GC.GetTotalAllocatedBytes(precise: true) - before);
        }
        for (int i = 0; i < 3; i++) { _ = Run(offPolicy); _ = Run(onPolicy); }   // warm-up (JIT, pooled run threads, buffers)
        double offMs = double.MaxValue, onMs = double.MaxValue;
        long offBytes = long.MaxValue, onBytes = long.MaxValue;
        for (int i = 0; i < 25; i++)
        {
            var off = Run(offPolicy);
            var on = Run(onPolicy);
            offMs = Math.Min(offMs, off.Ms); onMs = Math.Min(onMs, on.Ms);
            offBytes = Math.Min(offBytes, off.Bytes); onBytes = Math.Min(onBytes, on.Bytes);
        }
        Assert.True(onBytes <= offBytes * 1.10, $"allocation: off {offBytes / 1024} KB, on {onBytes / 1024} KB ({(double)onBytes / offBytes * 100 - 100:F1} %)");
        Assert.True(onMs < offMs * 1.35, $"time: off {offMs:F1} ms, on {onMs:F1} ms ({(onMs / offMs - 1) * 100:F0} %)");
    }

    [Fact]
    public void XslIterate_WithoutEnd_IsStoppedByTheStepBudget() =>
        AssertFatal("XSEC0003", "<xsl:iterate select=\"1 to 3000000\"><xsl:param name=\"s\" select=\"0\"/><xsl:next-iteration><xsl:with-param name=\"s\" select=\"$s + 1\"/></xsl:next-iteration></xsl:iterate>", Budget());

    [Fact]
    public void NestedForEach_IsStoppedByTheStepBudget() =>
        AssertFatal("XSEC0003", "<xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each>", Budget());

    [Fact]
    public void LongXPathLoop_IsStoppedByTheStepBudget() =>
        AssertFatal("XSEC0003", "<xsl:value-of select=\"count(for $i in 1 to 3000000 return $i * 2)\"/>", Budget());

    [Fact]
    public void SortOfHugeSequence_IsStoppedByTheStepBudget() =>
        AssertFatal("XSEC0003", "<xsl:for-each select=\"1 to 3000000\"><xsl:sort select=\"-.\"/>x</xsl:for-each>", Budget(steps: 100_000));

    [Fact]
    public void WallClockTimeout_StopsAnOtherwiseUnboundedRun()
    {
        var policy = H.Limited(l => l with { WallClockTimeout = TimeSpan.FromMilliseconds(400) });
        AssertFatal("XSEC0003", NestedLoops, policy);
    }

    [Fact]
    public void CancellationToken_StopsTheRun_AndIsNotCatchable()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(300);
        string xsl = H.Sheet("<xsl:try>" + NestedLoops + "<xsl:catch>caught</xsl:catch></xsl:try>");
        Assert.Equal("XSEC0004", H.TimeBoxed(Fast, () => H.Code(xsl, SecurityPolicy.Restricted, token: cts.Token), "cancel"));
    }

    [Fact]
    public void WithoutALimit_ALegitimateRunIsUnaffected() =>
        Assert.Equal("5050", H.Out(H.Sheet("<xsl:value-of select=\"sum(1 to 100)\"/>"), Budget()));

    // ---------------------------------------------------------------- message floods and output floods

    [Fact]
    public void MessageFlood_ByCount_IsXSEC0002()
    {
        int seen = 0;
        string body = "<xsl:for-each select=\"1 to 100000\"><xsl:message>m</xsl:message></xsl:for-each>";
        Assert.Equal("XSEC0002", H.TimeBoxed(Fast, () => H.Code(H.Sheet(body), SecurityPolicy.Restricted, setup: t => t.MessageHandler = _ => seen++), "message flood"));
        Assert.True(seen <= SecurityPolicy.Restricted.Limits.MaxMessages, seen.ToString());
        AssertFatal("XSEC0002", body, SecurityPolicy.Restricted);
    }

    [Fact]
    public void MessageFlood_BySize_IsXSEC0002() =>
        AssertFatal("XSEC0002", "<xsl:for-each select=\"1 to 100\"><xsl:message select=\"string-join((1 to 200000) ! 'x', '')\"/></xsl:for-each>", H.Limited(l => l with { MaxMessageCharacters = 1_000_000 }));

    [Fact]
    public void MessageTerminate_StillWorks_AndIsNotAPolicyError() =>
        Assert.Equal("XTMM9000", H.Code(H.Sheet("<xsl:message terminate=\"yes\">stop</xsl:message>"), SecurityPolicy.Restricted));

    [Fact]
    public void OutputFlood_IsXSEC0002() =>
        AssertFatal("XSEC0002", "<xsl:for-each select=\"1 to 100000\"><xsl:value-of select=\"string-join((1 to 100) ! 'x', '')\"/></xsl:for-each>", H.Limited(l => l with { MaxOutputCharacters = 1_000_000 }));

    [Fact]
    public void OutputFlood_OfEmptyElements_IsCounted() =>
        AssertFatal("XSEC0002", "<xsl:for-each select=\"1 to 200000\"><e/></xsl:for-each>", H.Limited(l => l with { MaxOutputCharacters = 500_000 }));

    [Fact]
    public void OutputFlood_ThroughResultDocument_IsXSEC0002()
    {
        var policy = H.Limited(l => l with { MaxOutputCharacters = 100_000 });
        string body = "<xsl:result-document href=\"file:///nowhere/out.xml\"><xsl:for-each select=\"1 to 100000\"><e>text text text</e></xsl:for-each></xsl:result-document>";
        Assert.Equal("XSEC0002", H.TimeBoxed(Fast, () => H.Code(H.Sheet(body), policy, setup: t => t.ResultDocumentHandler = (_, _) => { }), "result-document flood"));
    }

    [Fact]
    public void OutputBelowTheLimit_Succeeds() =>
        Assert.Equal(100.ToString(), H.Out(H.Sheet("<xsl:value-of select=\"string-length(string-join((1 to 100) ! 'x', ''))\"/>"), H.Limited(l => l with { MaxOutputCharacters = 1000 })));

    // ---------------------------------------------------------------- the presets as shipped

    [Fact]
    public void RestrictedPreset_SetsTheDocumentedLimits()
    {
        var l = SecurityPolicy.Restricted.Limits;
        Assert.Equal(500, l.MaxExpressionDepth);
        Assert.Equal(2000, l.MaxRecursionDepth);
        Assert.Equal(100_000_000, l.MaxOutputCharacters);
        Assert.Equal(1_000_000, l.MaxEntityCharacters);
        Assert.Equal(10_000, l.MaxMessages);
        Assert.Equal(10_000_000, l.MaxMessageCharacters);
        Assert.Equal(8, l.MaxNestedTransforms);
        Assert.Equal(1000, l.MaxModuleCount);   // SECTEST1-F4
        Assert.Equal(100_000_000, l.MaxSteps);   // S1
        Assert.Equal(TimeSpan.FromMinutes(5), l.WallClockTimeout);
        Assert.Equal(100_000_000, l.MaxStringLength);
        Assert.Equal(10_000_000, l.MaxSequenceLength);
    }
}
