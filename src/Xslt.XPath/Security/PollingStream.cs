
namespace Xslt.XPath.Security;

/// <summary>
/// RT-05 (review): forwards reads to an inner stream and polls an execution budget or a cancellation token before each one, so that a document that is one enormous text node, comment, attribute
/// value or CDATA section (a single <c>XmlReader.Read</c>, which <see cref="PollingXmlReader"/> cannot interrupt) or that never ends still stops with <c>XSEC0004</c> (cancelled) or <c>XSEC0003</c> (deadline).
/// <see cref="Wrap(Stream, CancellationToken)"/> and <see cref="Wrap(Stream, ExecutionBudget?)"/> return the stream itself when there is nothing to poll, so a default-path load neither allocates nor reads one more flag.
/// </summary>
internal sealed class PollingStream : Stream
{
    private readonly Stream _inner;
    private readonly Action _poll;

    private PollingStream(Stream inner, Action poll) { _inner = inner; _poll = poll; }

    /// <summary><paramref name="inner"/> polled through <paramref name="budget"/>; <paramref name="inner"/> itself when the budget is null or cannot be stopped (no token, no deadline).</summary>
    public static Stream Wrap(Stream inner, ExecutionBudget? budget) => budget is { Interruptible: true } ? new PollingStream(inner, budget.Poll) : inner;

    /// <summary><paramref name="inner"/> polled for <paramref name="token"/>; <paramref name="inner"/> itself when the token cannot be cancelled.</summary>
    public static Stream Wrap(Stream inner, CancellationToken token) =>
        token.CanBeCanceled ? new PollingStream(inner, () => LimitChecks.ThrowIfCancelled(token)) : inner;

    public override int Read(byte[] buffer, int offset, int count) { _poll(); return _inner.Read(buffer, offset, count); }
    public override int Read(Span<byte> buffer) { _poll(); return _inner.Read(buffer); }
    public override int ReadByte() { _poll(); return _inner.ReadByte(); }
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) { _poll(); return _inner.ReadAsync(buffer, offset, count, cancellationToken); }
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) { _poll(); return _inner.ReadAsync(buffer, cancellationToken); }

    public override bool CanRead => _inner.CanRead;
    public override bool CanSeek => _inner.CanSeek;
    public override bool CanWrite => false;
    public override long Length => _inner.Length;
    public override long Position { get => _inner.Position; set => _inner.Position = value; }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => _inner.Seek(offset, origin);
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) _inner.Dispose();
        base.Dispose(disposing);
    }
}
