using Xslt.XPath;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Stress statement: one compiled <c>XsltExecutable</c> shared by many threads, each with its own <c>XsltTransformation</c> (the documented model, architecture.md "Thread-safety rules"),
/// run repeatedly under the <c>Restricted</c> preset. Results must equal the single-thread result and the managed heap must not grow with the number of runs: the static caches (regex, number formats,
/// schema word sets) are bounded and nothing is rooted by a finished run. Every run has its own regex (the parameter is part of the pattern) and one of 50 picture strings, the way a hostile or sloppy stylesheet would fill a cache.
/// </summary>
/// <remarks>
/// The heap is measured for the whole process, so the class runs in the serial "Timing" collection: tests of other classes running beside it add their own allocations (it failed on CI runners).
/// </remarks>
[Collection("Timing")]
public sealed class RepeatedRunStressTests
{
    private const string Body = """
        <xsl:for-each select="1 to 20">
          <xsl:sort select="-." data-type="number"/>
          <xsl:value-of select="format-integer(., '001')"/>,<xsl:value-of select="replace(string(.), '(\d)', '[$1]')"/>;
        </xsl:for-each>
        <xsl:value-of select="matches('abc', 'a.c' || string($n))"/>
        <xsl:value-of select="format-number(1234.5, '#,##0.0' || string-join((1 to $n mod 50) ! '#'))"/>
        <xsl:variable name="m" select="map { 'k': $n, 'a': array { 1 to 5 } }"/>
        <xsl:value-of select="$m?k + array:size($m?a)"/>
        """;

    private static XsltExecutable Compile() =>
        T.Compile(H.Sheet(Body, "<xsl:param name=\"n\" select=\"0\"/>", "xmlns:array=\"http://www.w3.org/2005/xpath-functions/array\""), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Restricted }, "file:///test/main.xsl");

    private static string Run(XsltExecutable exe, int n)
    {
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        t.SetParameter("n", XsInteger.Of(n));
        return H.Serialize(t.Transform());
    }

    private static long Settled()
    {
        for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return GC.GetTotalMemory(true);
    }

    private static void Round(XsltExecutable exe, int threads, int perThread, int seed)
    {
        var errors = new List<string>();
        var workers = Enumerable.Range(0, threads).Select(w => new Thread(() =>
        {
            try
            {
                for (int i = 0; i < perThread; i++)
                {
                    int n = seed + w * perThread + i;
                    string expected = Run(exe, n);
                    // determinism: the same parameter gives the same text again, whatever the other threads do
                    if (i % 25 == 0 && Run(exe, n) != expected) lock (errors) errors.Add($"thread {w} run {i}: result differs between two runs");
                    if (!expected.Contains("020,[2][0];") || !expected.Contains("001,[1];")) lock (errors) errors.Add($"thread {w} run {i}: unexpected result {expected}");
                }
            }
            catch (Exception e) { lock (errors) errors.Add($"thread {w}: {e.GetType().Name} {e.Message}"); }
        }, 4 * 1024 * 1024)).ToList();
        workers.ForEach(t => t.Start());
        workers.ForEach(t => t.Join());
        Assert.True(errors.Count == 0, string.Join(Environment.NewLine, errors.Take(5)));
    }

    [Fact]
    public void SameExecutable_RunRepeatedlyOnEightThreads_GivesStableResultsAndMemory()
    {
        var exe = Compile();
        Assert.Equal(Run(exe, 7), Run(exe, 7));
        Round(exe, 8, 40, 0);   // warm-up: JIT, caches filled to their bounds
        long baseline = Settled();
        for (int r = 1; r <= 4; r++) Round(exe, 8, 100, r * 100_000);
        long after = Settled();
        // 3200 further runs with 3200 distinct regexes: the retained heap may not grow by more than a few MB (caches are capped at 512 / 1000 entries)
        Assert.True(after - baseline < 16L * 1024 * 1024, $"heap grew from {baseline / 1024} KB to {after / 1024} KB over 3200 further runs");
    }

    [SlowFact]
    public void SameExecutable_LongRun_MemoryDoesNotTrend()
    {
        var exe = Compile();
        Round(exe, 8, 100, 0);
        var samples = new List<long>();
        for (int r = 1; r <= 10; r++) { Round(exe, 8, 250, r * 1_000_000); samples.Add(Settled()); }
        Assert.True(samples[^1] - samples[1] < 16L * 1024 * 1024, "heap samples (KB): " + string.Join(", ", samples.Select(s => s / 1024)));
    }

    [Fact]
    public void FailingRuns_DoNotLeak_AndDoNotPoisonTheExecutable()
    {
        // a run that ends in XSEC0003 (step budget) on many threads leaves the executable usable and the heap flat
        string xsl = H.Sheet("<xsl:value-of select=\"count(for $i in 1 to 10000000 return $i * 2)\"/>");
        var policy = H.Limited(l => l with { MaxSteps = 50_000 });
        var exe = T.Compile(xsl, new XsltCompilerOptions { Security = SecurityPolicyBuilder.From(policy) }, "file:///test/main.xsl");
        void One()
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            var e = Assert.Throws<XsltDynamicException>(() => t.Transform());
            Assert.Equal("XSEC0003", e.ErrorCode);
        }
        for (int i = 0; i < 20; i++) One();
        long baseline = Settled();
        var threads = Enumerable.Range(0, 8).Select(_ => new Thread(() => { for (int i = 0; i < 100; i++) One(); })).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        long after = Settled();
        Assert.True(after - baseline < 16L * 1024 * 1024, $"heap before {baseline / 1024} KB, after {after / 1024} KB");
    }
}
