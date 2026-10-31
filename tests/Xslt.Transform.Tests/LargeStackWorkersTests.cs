using Xslt.Transform.Runtime;
using Xslt.Transform.Tests.Security.Hostile;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests;

/// <summary>Performance track item 1: runs execute on pooled large-stack threads instead of one new thread per <c>Transform()</c>.</summary>
public sealed class LargeStackWorkersTests
{
    [Fact]
    public void SequentialRuns_ReuseWorkerThreads()
    {
        var ids = new HashSet<int>();
        for (int i = 0; i < 40; i++) ids.Add(LargeStackWorkers.Run(() => Environment.CurrentManagedThreadId));
        Assert.DoesNotContain(Environment.CurrentManagedThreadId, ids);   // never the caller's thread
        Assert.True(ids.Count <= 8, $"40 sequential runs used {ids.Count} different threads");
    }

    [Fact]
    public async Task ConcurrentRuns_GetTheirOwnThreads()
    {
        const int n = 12;
        using var barrier = new Barrier(n);
        var ids = new int[n];
        var tasks = Enumerable.Range(0, n).Select(i => Task.Factory.StartNew(() =>
            ids[i] = LargeStackWorkers.Run(() => { barrier.SignalAndWait(TimeSpan.FromSeconds(30)); return Environment.CurrentManagedThreadId; }),
            TaskCreationOptions.LongRunning)).ToArray();
        await Task.WhenAll(tasks);
        Assert.Equal(n, ids.Distinct().Count());   // all were inside at the same time, so no thread was shared
    }

    [Fact]
    public void ExceptionIsRethrownWithItsType_AndThePoolStaysUsable()
    {
        for (int i = 0; i < 3; i++)
        {
            Assert.Throws<InvalidOperationException>(() => LargeStackWorkers.Run<int>(() => throw new InvalidOperationException("boom")));
            Assert.Equal(7, LargeStackWorkers.Run(() => 7));
        }
    }

    private static readonly AsyncLocal<int> Ambient = new();

    [Fact]
    public void ExecutionContextOfTheCallerFlows_AndDoesNotLeakIntoTheNextRun()
    {
        Ambient.Value = 7;
        Assert.Equal(7, LargeStackWorkers.Run(() => Ambient.Value));
        Ambient.Value = 0;
        Assert.Equal(0, LargeStackWorkers.Run(() => Ambient.Value));
        Ambient.Value = 9;
        Assert.Equal(1, LargeStackWorkers.Run(() => { Ambient.Value = 1; return Ambient.Value; }));
        Assert.Equal(9, Ambient.Value);                                  // the caller is unaffected
        Assert.Equal(9, LargeStackWorkers.Run(() => Ambient.Value));     // and the worker kept nothing
    }

    private const string DeepSheet = """
        <xsl:stylesheet version="3.0" xmlns:xsl="http://www.w3.org/1999/XSL/Transform" xmlns:xs="http://www.w3.org/2001/XMLSchema" xmlns:f="urn:f">
          <xsl:function name="f:depth" as="xs:integer"><xsl:param name="n" as="xs:integer"/>
            <xsl:sequence select="if ($n = 0) then 0 else 1 + f:depth($n - 1)"/></xsl:function>
          <xsl:template match="/"><xsl:value-of select="f:depth(20000)"/></xsl:template>
        </xsl:stylesheet>
        """;

    [Fact]
    public void DeepRecursion_StillWorks_OnReusedWorkers()
    {
        for (int i = 0; i < 3; i++) Assert.Equal("20000", H.Out(DeepSheet, SecurityPolicy.Legacy));
    }

    [Fact]
    public void MaxRecursionDepth_StillStopsARunawayRecursion_AndTheWorkerSurvives()
    {
        var restricted = SecurityPolicy.Restricted;   // MaxRecursionDepth 2,000
        for (int i = 0; i < 2; i++)
        {
            Assert.NotEqual("ok", H.Code(DeepSheet, restricted));
            Assert.Equal("5", H.Out(H.Sheet("<xsl:value-of select='sum(1 to 2)+2'/>"), restricted));
        }
    }
}
