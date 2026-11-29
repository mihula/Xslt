using System.Buffers;
using System.Diagnostics;
using System.Text;
using Xunit.Abstractions;
using Xslt.XPath;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// RT-05 independent review of R4/R5 (the compile budget and the pooled copy buffers): the deadline reaches every compile entry point, a stopped compilation leaves nothing behind that
/// breaks the next one, the pooled buffers do not carry the text of one compilation into the next renter, and parallel compilations through the pool do not mix.
/// </summary>
[Collection("Timing")]
public sealed class Rt05CompileBudgetReviewTests(ITestOutputHelper output)
{
    private static SecurityPolicyBuilder Deadline(int ms)
    {
        var policy = SecurityPolicyBuilder.Permissive;
        policy.Limits = policy.Limits with { WallClockTimeout = TimeSpan.FromMilliseconds(ms) };
        return policy;
    }

    private static string Bounded(Action action, int seconds = 60)
    {
        string result = "HANG";
        var thread = new Thread(() =>
        {
            try { action(); result = "ok"; }
            catch (XPathErrorException e) { result = e.ErrorCode; }
            catch (Exception e) { result = e.GetType().Name; }
        }, 256 * 1024 * 1024) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(seconds)) ? result : "HANG";
    }

    private static string HugeModule() =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">" + string.Concat(Enumerable.Repeat("<!-- c -->", 6_000_000)) + "<xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";

    [Fact]
    public void Compile_TextReader_UnderADeadlineOnly_IsStopped()
    {
        string sheet = HugeModule();
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => new XsltCompiler(new XsltCompilerOptions { Security = Deadline(300) }).Compile(new StringReader(sheet)));
        output.WriteLine($"TextReader, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }

    [Fact]
    public void Compile_Stream_UnderADeadlineOnly_IsStopped()
    {
        byte[] bytes = Encoding.UTF8.GetBytes(HugeModule());
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => new XsltCompiler(new XsltCompilerOptions { Security = Deadline(300) }).Compile(new MemoryStream(bytes), new Uri("file:///test/main.xsl")));
        output.WriteLine($"Stream, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }

    [Fact]
    public void Compile_AHugeUseWhenExpression_UnderADeadlineOnly_IsStopped()
    {
        string expr = string.Join(",", Enumerable.Repeat("1", 3_000_000));
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\" use-when=\"count(({expr})) gt 0\"><out/></xsl:template></xsl:stylesheet>";
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => new XsltCompiler(new XsltCompilerOptions { Security = Deadline(300) }).Compile(sheet));
        output.WriteLine($"huge use-when, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }

    [Fact]
    public void ACompileStoppedByTheDeadline_LeavesNothingBehind_ForTheNextCompile()
    {
        var compiler = new XsltCompiler(new XsltCompilerOptions { Security = Deadline(200) });
        Assert.Equal("XSEC0003", Bounded(() => compiler.Compile(HugeModule())));
        // the same compiler, the same options: a small stylesheet compiles and runs, as if the stopped one had never been
        var exe = compiler.Compile(H.Sheet("<xsl:value-of select=\"matches('abc', 'a.c')\"/>"));
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        Assert.Equal("true", H.Serialize(t.Transform()));
        // and a compile stopped by a token does the same
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var e = Assert.Throws<Xslt.XPath.SecurityPolicyException>(() => compiler.Compile(new StringReader(H.Sheet("<out/>")), null, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        Assert.StartsWith("<out", H.Out(H.Sheet("<out/>")));
    }

    /// <summary>Every compilation copies its module through a pooled buffer; the text of a stylesheet (which may hold something the host does not want to leak) must not stay in the pool for the next renter.</summary>
    [Fact]
    public void ThePooledByteBuffer_DoesNotKeepTheStylesheetBytes()
    {
        const string marker = "SECRET-MARKER-4f1c9d";
        string sheet = H.Sheet("<out/>").Replace("<xsl:template", $"<!-- {marker} {new string('x', 90_000)} {marker} --><xsl:template");
        var exe = new XsltCompiler().Compile(new MemoryStream(Encoding.UTF8.GetBytes(sheet)), new Uri("file:///test/main.xsl"));   // default policy (Restricted): the copy goes through the pool
        Assert.NotNull(exe);
        var rented = ArrayPool<byte>.Shared.Rent(81920);
        try { Assert.DoesNotContain(marker, Encoding.UTF8.GetString(rented), StringComparison.Ordinal); }
        finally { ArrayPool<byte>.Shared.Return(rented); }
    }

    [Fact]
    public void ThePooledCharBuffer_DoesNotKeepTheStylesheetText()
    {
        const string marker = "SECRET-MARKER-77ab03";
        string sheet = H.Sheet("<out/>").Replace("<xsl:template", $"<!-- {marker} --><xsl:template");
        var exe = new XsltCompiler().Compile(new StringReader(sheet));
        Assert.NotNull(exe);
        var rented = ArrayPool<char>.Shared.Rent(8192);
        try { Assert.DoesNotContain(marker, new string(rented), StringComparison.Ordinal); }
        finally { ArrayPool<char>.Shared.Return(rented); }
    }

    [Fact]
    public void ParallelCompilations_ThroughThePool_DoNotMixTheirText()
    {
        const int threads = 6, rounds = 400;   // at most 6: the process-wide pool of large-stack workers should not grow past the 8 that LargeStackWorkersTests.SequentialRuns_ReuseWorkerThreads allows
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        var workers = Enumerable.Range(0, threads).Select(n => new Thread(() =>
        {
            try
            {
                for (int i = 0; i < rounds; i++)
                {
                    string word = $"t{n}-r{i}-" + new string((char)('a' + (n + i) % 26), 40 + (n * 7 + i) % 200);
                    // text and stream entry points, small and larger than one pool chunk (8 192 characters, 81 920 bytes)
                    string pad = i % 5 == 0 ? $"<!-- {new string('p', 100_000)} -->" : "";
                    string sheet = H.Sheet($"<xsl:text>{word}</xsl:text>").Replace("<xsl:template", pad + "<xsl:template");
                    var compiler = new XsltCompiler();
                    var exe = (i & 1) == 0 ? compiler.Compile(sheet) : compiler.Compile(new MemoryStream(Encoding.UTF8.GetBytes(sheet)), new Uri("file:///test/main.xsl"));
                    var t = exe.CreateTransformation();
                    t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
                    string got = H.Serialize(t.Transform());
                    if (got != word) failures.Add($"thread {n} round {i}: expected {word}, got {got}");
                }
            }
            catch (Exception e) { failures.Add($"thread {n}: {e.GetType().Name}: {e.Message}"); }
        }, 16 * 1024 * 1024)).ToList();
        workers.ForEach(w => w.Start());
        workers.ForEach(w => w.Join());
        Assert.Empty(failures);
    }
}
