using System.Text;
using Xslt.XPath;

namespace Xslt.Schema.Tests;

/// <summary>RT-05: the schema loader polls a cancellation token while it reads a document and while it builds the components (the XSLT compiler hands over the token of its compilation; the standalone loader has no public member for it yet).</summary>
public sealed class LoaderCancellationTests
{
    /// <summary>An endless schema document that cancels <c>cts</c> once <c>cancelAfter</c> bytes were read.</summary>
    private sealed class EndlessSchema(CancellationTokenSource cts, long cancelAfter) : Stream
    {
        private static readonly byte[] Head = Encoding.UTF8.GetBytes("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">"), Unit = Encoding.UTF8.GetBytes("<xs:element name=\"e\" type=\"xs:string\"/>");
        private long _pos;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (_pos >= cancelAfter && !cts.IsCancellationRequested) cts.Cancel();
            for (int i = 0; i < count; i++, _pos++) buffer[offset + i] = _pos < Head.Length ? Head[_pos] : Unit[(_pos - Head.Length) % Unit.Length];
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
    public void Load_ADocumentThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token };
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.Load(new EndlessSchema(cts, 1 << 20), new Uri("file:///t/s.xsd")));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Compile_ACancelledToken_StopsBeforeTheComponentsAreBuilt()
    {
        using var cts = new CancellationTokenSource();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token }.UseFullChecking();
        compiler.Add(System.Xml.Linq.XElement.Parse("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"e\" type=\"xs:string\"/></xs:schema>"));
        cts.Cancel();
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.Compile());
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Compile_WithoutAToken_IsUnchanged()
    {
        var compiler = new XsdSchemaCompiler().UseFullChecking();
        compiler.Add(System.Xml.Linq.XElement.Parse("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"e\" type=\"xs:string\"/></xs:schema>"));
        Assert.Empty(compiler.Compile().Errors);
    }
}
