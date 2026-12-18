using System.Diagnostics;
using System.Text;
using Xslt.XPath;
using Xslt.XPath.Xdm;

namespace Xslt.XQuery.Tests;

/// <summary>The XQuery compiler reads its text under the token (a reader that never ends), and a document loaded by a query is parsed under the token of the run.</summary>
[Collection("Timing")]
public sealed class CompileCancellationTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xq-cancel-" + Guid.NewGuid().ToString("N"));

    public CompileCancellationTests() => Directory.CreateDirectory(_root);

    public void Dispose() { try { Directory.Delete(_root, true); } catch (IOException) { } }

    /// <summary>An endless text of the form <c>(1,1,1,...</c> that cancels the source once <c>cancelAfter</c> bytes were read.</summary>
    private sealed class Endless(CancellationTokenSource cts, long cancelAfter) : Stream
    {
        private static readonly byte[] Unit = Encoding.UTF8.GetBytes("1,");
        private long _pos;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= cancelAfter && !cts.IsCancellationRequested) cts.Cancel();
            for (int i = 0; i < count; i++, _pos++) buffer[offset + i] = Unit[_pos % Unit.Length];
            return count;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    [Fact]
    public void Compile_ATextReaderThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        using var reader = new StreamReader(new Endless(cts, 1 << 20));
        var e = Assert.Throws<SecurityPolicyException>(() => new XQueryCompiler().Compile(reader, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Compile_AStreamThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        var e = Assert.Throws<SecurityPolicyException>(() => new XQueryCompiler().Compile(new Endless(cts, 1 << 20), null, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Evaluate_DocOfAHugeFile_IsStoppedByTheToken()
    {
        string path = Path.Combine(_root, "big.xml");
        File.WriteAllText(path, "<r>" + string.Concat(Enumerable.Repeat("<a/>", 6_000_000)) + "</r>");
        var query = new XQueryCompiler { Security = SecurityPolicyBuilder.Permissive.Build() }.Compile($"count(doc('{new Uri(path).AbsoluteUri}')//a)");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        var e = Assert.Throws<SecurityPolicyException>(() => query.Evaluate(null, SecurityPolicy.Permissive, cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
        // the token fires at 0.4 s; the bound is loose because a shared CI runner took 2.5 s, it only shows that the load did not run to the end
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"the load took {sw.Elapsed.TotalSeconds:F1} s");
    }
}
