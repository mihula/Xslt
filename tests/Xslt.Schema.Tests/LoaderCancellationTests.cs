using System.Text;
using Xslt.XPath;

namespace Xslt.Schema.Tests;

/// <summary>The schema loader polls a cancellation token while it reads a document and while it builds the components (the XSLT compiler hands over the token of its compilation; a host that calls <c>XsdSchemaCompiler</c> directly sets the public <c>Cancellation</c>).</summary>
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

    private const string Tiny = "<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"e\" type=\"xs:string\"/></xs:schema>";

    [Fact]
    public void Load_Stream_APreCancelledToken_IsRefusedBeforeAnyRead()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token };
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.Load(new MemoryStream(Encoding.UTF8.GetBytes(Tiny)), new Uri("file:///t/s.xsd")));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Load_Uri_APreCancelledToken_IsRefusedBeforeTheFileIsOpened()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token };
        var e = Assert.Throws<SecurityPolicyException>(() => compiler.Load(new Uri("file:///does/not/exist.xsd")));   // not a schema_reference diagnostic: the token is checked first
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void Compile_APreCancelledToken_StopsEvenForASchemaWithNothingInIt()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token };
        compiler.Add(System.Xml.Linq.XElement.Parse("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/>"));
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => compiler.Compile()).ErrorCode);
    }

    [Fact]
    public void Compile_AnImportedDocumentThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token, Resolver = (uri, ns) => uri.AbsoluteUri.EndsWith("big.xsd") ? new EndlessSchema(cts, 1 << 20) : null };
        compiler.Add(System.Xml.Linq.XElement.Parse("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:include schemaLocation=\"big.xsd\"/></xs:schema>"), "file:///t/main.xsd");
        Assert.Equal("XSEC0004", Assert.Throws<SecurityPolicyException>(() => compiler.Compile()).ErrorCode);
    }

    [Fact]
    public void ATokenThatIsNeverCancelled_ChangesNothingInTheResult()
    {
        using var cts = new CancellationTokenSource();
        var compiler = new XsdSchemaCompiler { Cancellation = cts.Token }.UseFullChecking();
        compiler.Load(new MemoryStream(Encoding.UTF8.GetBytes(Tiny)), new Uri("file:///t/s.xsd"));
        var result = compiler.Compile();
        Assert.Empty(result.Errors);
    }

    /// <summary>No token, no wrapper: the default path allocates nothing for the feature (the readers are not wrapped); a token that can be cancelled does.</summary>
    [Fact]
    public void WithoutAToken_NothingIsWrapped_AndNothingIsAllocatedForIt()
    {
        long Measure(CancellationToken token)
        {
            var bytes = Encoding.UTF8.GetBytes(Tiny);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 50; i++)
            {
                var c = new XsdSchemaCompiler { Cancellation = token };
                c.Load(new MemoryStream(bytes), new Uri("file:///t/s.xsd"));
                c.Compile();
            }
            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
        using var cts = new CancellationTokenSource();
        Measure(default); Measure(cts.Token);   // warm up
        long none1 = Measure(default), none2 = Measure(default), withToken = Measure(cts.Token);
        // the two default-path runs may differ by a few bytes (a runtime-internal allocation on a CI runner: 642,832 against 642,800); the feature costs far more per run
        Assert.True(Math.Abs(none1 - none2) <= 1024, $"two default-path runs: {none1} and {none2}");
        Assert.True(withToken > Math.Max(none1, none2) + 1024, $"a cancellable token wraps the stream and the reader: {withToken} against {none1}");
        // and the wrappers themselves: a token that cannot be cancelled returns the very same objects
        using var ms = new MemoryStream();
        Assert.Same(ms, Xslt.XPath.Security.PollingStream.Wrap(ms, default(CancellationToken)));
    }
}
