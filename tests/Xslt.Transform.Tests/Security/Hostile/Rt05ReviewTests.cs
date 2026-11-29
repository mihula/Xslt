using System.Diagnostics;
using System.Text;
using Xunit.Abstractions;
using Xslt.XPath;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// RT-05 independent review (adversarial): chunk-boundary inputs for the piecewise readers, results of sliced regex matches against the default path, side effects of a retried match,
/// caches after a cancelled parse, and a single parse step that no 256-read poll can interrupt.
/// </summary>
[Collection("Timing")]
public sealed class Rt05ReviewTests(ITestOutputHelper output) : IDisposable
{
    private readonly H.TempTree _tree = new();
    public void Dispose() => _tree.Dispose();

    private static string Bounded(Action action, int seconds = 30)
    {
        string result = "HANG";
        var thread = new Thread(() =>
        {
            try { action(); result = "ok"; }
            catch (XPathErrorException e) { result = e.ErrorCode; }
            catch (Exception e) { result = e.GetType().Name + ": " + e.Message; }
        }, 256 * 1024 * 1024) { IsBackground = true };
        thread.Start();
        return thread.Join(TimeSpan.FromSeconds(seconds)) ? result : "HANG";
    }

    // ------------------------------------------------------------------------- piecewise readers: chunk boundaries

    /// <summary>A reader that hands out at most <c>n</c> characters per call.</summary>
    private sealed class Dribble(string text, int n) : TextReader
    {
        private int _pos;
        public override int Read(char[] buffer, int index, int count)
        {
            int k = Math.Min(Math.Min(n, count), text.Length - _pos);
            text.CopyTo(_pos, buffer, index, k);
            _pos += k;
            return k;
        }
        public override int Read() => _pos < text.Length ? text[_pos++] : -1;
        public override int Peek() => _pos < text.Length ? text[_pos] : -1;
    }

    /// <summary>A stream that hands out at most <c>n</c> bytes per call.</summary>
    private sealed class DribbleStream(byte[] data, int n) : Stream
    {
        private int _pos;
        public override int Read(byte[] buffer, int offset, int count)
        {
            int k = Math.Min(Math.Min(n, count), data.Length - _pos);
            Array.Copy(data, _pos, buffer, offset, k);
            _pos += k;
            return k;
        }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => data.Length;
        public override long Position { get => _pos; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) { }
        public override void Write(byte[] buffer, int offset, int count) { }
    }

    private static string Sheet(string payload, string prolog = "") =>
        prolog + $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\"><out>{payload}</out></xsl:template></xsl:stylesheet>";

    private static string RunText(Func<XsltExecutable> compile)
    {
        var exe = compile();
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        return H.Serialize(t.Transform());
    }

    private static string Result(Func<string> f)
    {
        try { return f(); }
        catch (XPathErrorException e) { return "ERR " + e.ErrorCode; }
        catch (System.Xml.XmlException e) { return "XML " + e.GetType().Name; }
    }

    public static IEnumerable<object[]> Boundaries() =>
        Enumerable.Range(8185, 12).Select(i => new object[] { i }).Concat([[1], [4095], [16383], [16384], [81919], [81920]]);

    [Theory]
    [MemberData(nameof(Boundaries))]
    public void TextReader_SurrogatePairAcrossTheChunkBoundary_SameAsWithoutAToken(int pad)
    {
        // a comment of `pad` characters, then a character outside the BMP (two UTF-16 code units): the pair straddles the 8192 (and the 16384...) boundary for some pads
        string text = Sheet("😀é€𝄞x", "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n<!--" + new string('c', pad) + "-->\r\n");
        string plain = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text))));
        using var cts = new CancellationTokenSource();
        string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text), null, cts.Token)));
        string dribble = Result(() => RunText(() => new XsltCompiler().Compile(new Dribble(text, 7), null, cts.Token)));
        Assert.Equal("<out>😀é€𝄞x</out>", plain);
        Assert.Equal(plain, tokenised);
        Assert.Equal(plain, dribble);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(5)]
    public void Stream_MultiByteSplitByEveryChunkSize_SameAsWithoutAToken(int chunk)
    {
        string text = Sheet("😀é€𝄞x");
        byte[] utf8 = Encoding.UTF8.GetBytes(text);
        using var cts = new CancellationTokenSource();
        string plain = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new DribbleStream(utf8, chunk))));
        string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new DribbleStream(utf8, chunk), cts.Token)));
        Assert.Equal("<out>😀é€𝄞x</out>", plain);
        Assert.Equal(plain, tokenised);
    }

    [Theory]
    [InlineData("utf-8", true)]
    [InlineData("utf-8", false)]
    [InlineData("utf-16", true)]
    [InlineData("utf-16BE", true)]
    [InlineData("utf-32", true)]
    [InlineData("iso-8859-1", false)]
    public void Stream_BomAndDeclaredEncoding_SameAsWithoutAToken(string encoding, bool bom)
    {
        var enc = Encoding.GetEncoding(encoding.Equals("utf-16BE", StringComparison.OrdinalIgnoreCase) ? "utf-16BE" : encoding);
        string text = Sheet("é€x", $"<?xml version=\"1.0\" encoding=\"{encoding}\"?>\r\n");
        var bytes = (bom ? enc.GetPreamble() : []).Concat(enc.GetBytes(text.Replace("€", enc.CodePage == 28591 ? "e" : "€"))).ToArray();
        using var cts = new CancellationTokenSource();
        string plain = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new MemoryStream(bytes))));
        string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new DribbleStream(bytes, 3), cts.Token)));
        output.WriteLine($"{encoding} bom={bom}: {plain}");
        Assert.Equal(plain, tokenised);
    }

    [Fact]
    public void TextReader_BomCharacterAndXmlDeclarationAtTheStart_SameAsWithoutAToken()
    {
        foreach (int split in new[] { 1, 2, 5, 22, 23, 38, 39, 40, 41 })
        {
            string text = "﻿<?xml version=\"1.0\" encoding=\"windows-1250\"?>" + Sheet("ž");
            using var cts = new CancellationTokenSource();
            string plain = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text))));
            string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new Dribble(text, split), null, cts.Token)));
            Assert.Equal(plain, tokenised);
        }
    }

    [Fact]
    public void TextReader_EmptyAndWhitespaceOnly_SameErrorAsWithoutAToken()
    {
        using var cts = new CancellationTokenSource();
        foreach (var text in new[] { "", " ", "\r\n", "﻿" })
        {
            string plain = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text))));
            string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text), null, cts.Token)));
            Assert.Equal(plain, tokenised);
            Assert.NotEqual("<out/>", plain);
        }
        string plainS = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new MemoryStream([]))));
        string tokS = Result(() => RunText(() => new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), new MemoryStream([]), cts.Token)));
        Assert.Equal(plainS, tokS);
    }

    [Fact]
    public void TextReader_VeryLongSingleLine_And_CrLf_SameAsWithoutAToken()
    {
        string payload = new string('x', 5_000_000) + "\r\n" + new string('y', 10) + "\r";
        string text = Sheet("<xsl:text>" + payload + "</xsl:text>");
        using var cts = new CancellationTokenSource();
        string plain = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text))));
        string tokenised = Result(() => RunText(() => new XsltCompiler().Compile(new StringReader(text), null, cts.Token)));
        Assert.Equal(plain.Length, tokenised.Length);
        Assert.Equal(plain, tokenised);
        Assert.Contains("\n" + new string('y', 10), plain);
    }

    [Fact]
    public void Stream_IsNotClosedOrDisposedDifferently_WithAToken()
    {
        byte[] data = Encoding.UTF8.GetBytes(Sheet("x"));
        using var cts = new CancellationTokenSource();
        foreach (var token in new[] { CancellationToken.None, cts.Token })
        {
            var ms = new MemoryStream(data);
            new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), ms, token);
            bool closed = !ms.CanRead;
            output.WriteLine($"token={token.CanBeCanceled}: stream closed after Compile = {closed}");
        }
        // same behaviour with and without the token
        var a = new MemoryStream(data); new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), a);
        var b = new MemoryStream(data); new XsltCompiler().Compile(new Uri("file:///t/s.xsl"), b, cts.Token);
        Assert.Equal(a.CanRead, b.CanRead);
        Assert.Equal(a.Position, b.Position);
    }

    // ------------------------------------------------------------------------- sliced regex: side effects and results

    // 'c' matches fast, the rest ('aaaa...b') backtracks exponentially at every start position
    private static string SlowInput => "c" + new string('a', 22) + "b";   // a few seconds of backtracking: the first slices (250 ms, 500 ms ...) really time out
    private const string SlowPattern = "c|(a+)+$";

    private static (string Out, int Messages) RunCounting(string body, CancellationToken token = default, string decls = "")
    {
        int messages = 0;
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet(body, decls));   // Permissive: no RegexMatchTimeout of its own, so the slices apply under a token
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        t.MessageHandler = _ => messages++;
        var result = token == default ? t.Transform() : t.Transform(token);
        return (H.Serialize(result), messages);
    }

    [Theory]
    [InlineData("<xsl:value-of select=\"replace($s, $p, 'X')\"/>")]
    [InlineData("<xsl:value-of select=\"string-join(tokenize($s, $p), '|')\"/>")]
    [InlineData("<xsl:value-of select=\"matches($s, $p)\"/>")]
    [InlineData("<xsl:analyze-string select=\"$s\" regex=\"{$p}\"><xsl:matching-substring><xsl:message>m</xsl:message>[<xsl:value-of select=\".\"/>]</xsl:matching-substring><xsl:non-matching-substring><xsl:message>n</xsl:message>(<xsl:value-of select=\".\"/>)</xsl:non-matching-substring></xsl:analyze-string>")]
    public void SlowButSuccessfulMatch_UnderAToken_SameResultAndSameSideEffectsAsWithout(string body)
    {
        string decls = $"<xsl:variable name=\"s\" select=\"f:noisy('{SlowInput}')\"/><xsl:variable name=\"p\" select=\"'{SlowPattern}'\"/>"
            + "<xsl:function name=\"f:noisy\"><xsl:param name=\"x\"/><xsl:message>noisy</xsl:message><xsl:sequence select=\"$x\"/></xsl:function>";
        int timeouts = 0;
        EventHandler<System.Runtime.ExceptionServices.FirstChanceExceptionEventArgs> count = (_, e) => { if (e.Exception is System.Text.RegularExpressions.RegexMatchTimeoutException) Interlocked.Increment(ref timeouts); };
        var sw = Stopwatch.StartNew();
        var plain = RunCounting(body, default, decls);
        long plainMs = sw.ElapsedMilliseconds;
        Assert.Equal(0, timeouts);
        sw.Restart();
        using var never = new CancellationTokenSource();
        AppDomain.CurrentDomain.FirstChanceException += count;
        (string Out, int Messages) tokenised;
        try { tokenised = RunCounting(body, never.Token, decls); }
        finally { AppDomain.CurrentDomain.FirstChanceException -= count; }
        output.WriteLine($"plain {plainMs} ms, token {sw.ElapsedMilliseconds} ms, slices that timed out {timeouts}: {plain.Out}");
        if (!body.Contains("matches(")) Assert.True(timeouts > 0, "no slice timed out: the test does not exercise the retry");
        Assert.Equal(plain.Out, tokenised.Out);
        Assert.Equal(plain.Messages, tokenised.Messages);
    }

    // ------------------------------------------------------------------------- caches after a cancelled parse

    [Fact]
    public void ACancelledDocParse_DoesNotPoisonALaterRunOfTheSameExecutable()
    {
        string small = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 5000)) + "</r>";
        string path = _tree.File("d.xml", small);
        string uri = H.TempTree.Uri(path);
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        var exe = new XsltCompiler(options).Compile(H.Sheet($"<xsl:value-of select=\"count(doc('{uri}')//a)\"/>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main.xsl"))));
        string Run(CancellationToken token)
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            return H.Serialize(t.Transform(token));
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        Assert.Equal("XSEC0004", Bounded(() => Run(cancelled.Token)));
        Assert.Equal("5000", Run(CancellationToken.None));
        // and with a token that is cancelled in the middle of the parse of the document
        using var mid = new CancellationTokenSource();
        string big = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 600_000)) + "</r>";
        string bigUri = H.TempTree.Uri(_tree.File("big.xml", big));
        var exe2 = new XsltCompiler(options).Compile(H.Sheet($"<xsl:value-of select=\"count(doc('{bigUri}')//a)\"/>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main2.xsl"))));
        var t2 = exe2.CreateTransformation();
        t2.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        mid.CancelAfter(TimeSpan.FromMilliseconds(5));
        string first = Bounded(() => t2.Transform(mid.Token));
        output.WriteLine("mid-parse cancel: " + first);
        var t3 = exe2.CreateTransformation();
        t3.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        Assert.Equal("600000", H.Serialize(t3.Transform()));
    }

    [Fact]
    public void ACancelledXslEvaluate_DoesNotPoisonTheCacheOfTheExecutable()
    {
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        string expr = string.Join("+", Enumerable.Repeat("1", 2000));
        var exe = new XsltCompiler(options).Compile(H.Sheet($"<xsl:evaluate xpath=\"'{expr}'\"/>"));
        string Run(CancellationToken token)
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            return H.Serialize(t.Transform(token));
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        string first = Bounded(() => Run(cancelled.Token));
        output.WriteLine("cancelled evaluate: " + first);
        Assert.Equal("2000", Run(CancellationToken.None));
    }


    // ------------------------------------------------------------------------- a cancelled parse is not catchable

    [Fact]
    public void ACancelledParseXml_InsideXslTry_IsNotCatchable()
    {
        string big = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 6_000_000)) + "</r>";
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet("<xsl:try><xsl:value-of select=\"count(parse-xml($big)//a)\"/><xsl:catch>caught</xsl:catch></xsl:try>", "<xsl:param name=\"big\" as=\"xs:string\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Assert.Equal("XSEC0004", Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Parameters[new QName("", "big")] = XsString.Of(big);
            t.Transform(cts.Token);
        }));
    }

    [Fact]
    public void ACancelledDoc_InsideXslTry_IsNotCatchable()
    {
        string path = _tree.File("big.xml", "<r>" + string.Concat(Enumerable.Repeat("<a/>", 6_000_000)) + "</r>");
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet($"<xsl:try><xsl:value-of select=\"count(doc('{H.TempTree.Uri(path)}')//a)\"/><xsl:catch>caught</xsl:catch></xsl:try>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main.xsl"))));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Assert.Equal("XSEC0004", Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Transform(cts.Token);
        }));
    }

    [Fact]
    public void ANestedFnTransform_IsCompiledUnderTheTokenOfTheRun()
    {
        // fn:transform compiles a nested stylesheet that is a huge module; the cancel of the run must reach that compilation
        string huge = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">" + string.Concat(Enumerable.Repeat("<!-- c -->", 6_000_000)) + "<xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";
        string path = _tree.File("nested.xsl", huge);
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive };
        options.Security.Features |= SecurityFeatures.FnTransform;
        var exe = new XsltCompiler(options).Compile(H.Sheet($"<xsl:sequence select=\"transform(map {{ 'stylesheet-location': '{H.TempTree.Uri(path)}', 'source-node': . }})?output\"/>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main.xsl"))));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Transform(cts.Token);
        });
        output.WriteLine($"nested compile: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0004", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(3), sw.Elapsed.ToString());
    }


    [Fact]
    public void StreamAvailable_OfADocumentThatStartsWithMillionsOfComments_IsStoppedByTheToken()
    {
        // stream-available reads up to the first element: millions of comments first is a long read loop of its own
        string path = _tree.File("comments.xml", string.Concat(Enumerable.Repeat("<!--c-->", 12_000_000)) + "<r/>");   // about 100 MB: seconds to scan, so a timer that is late under load still fires first
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet($"<xsl:value-of select=\"stream-available('{H.TempTree.Uri(path)}')\"/>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main.xsl"))));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Transform(cts.Token);
        });
        output.WriteLine($"stream-available: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0004", code);
    }


    [Fact]
    public void Run_XslEvaluateOfAHugeExpression_IsStoppedByTheToken()
    {
        string expr = string.Join(",", Enumerable.Repeat("1", 3_000_000));
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet("<xsl:evaluate xpath=\"$e\"/>", "<xsl:param name=\"e\" as=\"xs:string\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Parameters[new QName("", "e")] = XsString.Of(expr);
            t.Transform(cts.Token);
        });
        output.WriteLine($"xsl:evaluate: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0004", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2.5), sw.Elapsed.ToString());
    }

    [Fact]
    public void Compile_AHugeAsAttribute_IsStoppedByTheToken()
    {
        // the sequence type of an `as` attribute is parsed as XPath: a function type with a million parameters
        string type = "function(" + string.Join(",", Enumerable.Repeat("xs:integer", 1_000_000)) + ") as item()";
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:variable name=\"v\" as=\"{type}\" select=\"()\"/><xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(sheet, null, cts.Token));
        output.WriteLine($"huge as: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0004", code);
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2.5), sw.Elapsed.ToString());
    }

    // ------------------------------------------------------------------------- a parse step that no 256-read poll can interrupt

    private sealed class Endless(string head, string unit, long limit, long cancelAfter, CancellationTokenSource cts, string tail) : Stream
    {
        private readonly byte[] _head = Encoding.UTF8.GetBytes(head), _unit = Encoding.UTF8.GetBytes(unit), _tail = Encoding.UTF8.GetBytes(tail);
        private long _pos;
        private bool _cancelled;
        public long Produced => _pos;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!_cancelled && _pos >= cancelAfter) { _cancelled = true; cts.Cancel(); }
            long body = _head.Length + limit, end = body + _tail.Length;
            if (_pos >= end) return 0;
            int n = 0;
            for (; n < count && _pos < end; n++, _pos++)
                buffer[offset + n] = _pos < _head.Length ? _head[_pos] : _pos < body ? _unit[(_pos - _head.Length) % _unit.Length] : _tail[_pos - body];
            return n;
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

    [Theory]
    [InlineData("<r>", "x", "</r>")]               // one text node
    [InlineData("<r><!--", "x", "--></r>")]        // one comment
    [InlineData("<r a=\"", "x", "\"/>")]           // one attribute value
    [InlineData("<r><![CDATA[", "x", "]]></r>")]   // one CDATA section
    public void Transform_AnInputThatIsOneEnormousNode_IsStoppedByTheToken(string head, string unit, string tail)
    {
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = SecurityPolicyBuilder.Permissive }).Compile(H.Sheet("<out/>"));
        using var cts = new CancellationTokenSource();
        var input = new Endless(head, unit, limit: 300_000_000, cancelAfter: 1 << 20, cts, tail);
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => exe.Transform(input, new Uri("file:///t/in.xml"), cts.Token), 60);
        output.WriteLine($"{head}...: {code} after {sw.ElapsedMilliseconds} ms, {input.Produced} bytes read");
        Assert.Equal("XSEC0004", code);
        Assert.True(input.Produced < 100_000_000, $"{input.Produced} bytes were read after the token was cancelled");
    }
}

/// <summary>RT-05 review: the wall-clock deadline without any token (the commit says "the token and the deadline").</summary>
[Collection("Timing")]
public sealed class Rt05DeadlineOnlyReviewTests(ITestOutputHelper output)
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

    [Fact]
    public void Compile_AHugeModule_UnderADeadlineOnly()
    {
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">" + string.Concat(Enumerable.Repeat("<!-- c -->", 6_000_000)) + "<xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";
        var sw = Stopwatch.StartNew();
        string code = Bounded(() => new XsltCompiler(new XsltCompilerOptions { Security = Deadline(300) }).Compile(sheet));
        output.WriteLine($"huge module, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }

    [Fact]
    public void Run_XslEvaluateOfAHugeExpression_UnderADeadlineOnly()
    {
        string expr = string.Join(",", Enumerable.Repeat("1", 3_000_000));
        var options = new XsltCompilerOptions { Security = Deadline(300) };
        var exe = new XsltCompiler(options).Compile(H.Sheet("<xsl:evaluate xpath=\"$e\"/>", "<xsl:param name=\"e\" as=\"xs:string\"/>"));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Parameters[new QName("", "e")] = XsString.Of(expr);
            t.Transform();
        });
        output.WriteLine($"huge xsl:evaluate, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }

    [Fact]
    public void Run_ParseXmlOfAHugeText_UnderADeadlineOnly_IsStopped()
    {
        string big = "<r>" + string.Concat(Enumerable.Repeat("<a/>", 6_000_000)) + "</r>";
        var exe = new XsltCompiler(new XsltCompilerOptions { Security = Deadline(300) }).Compile(H.Sheet("<xsl:value-of select=\"count(parse-xml($big)//a)\"/>", "<xsl:param name=\"big\" as=\"xs:string\"/>"));
        var sw = Stopwatch.StartNew();
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Parameters[new QName("", "big")] = XsString.Of(big);
            t.Transform();
        });
        output.WriteLine($"huge parse-xml, deadline 300 ms: {code} after {sw.ElapsedMilliseconds} ms");
        Assert.Equal("XSEC0003", code);
    }
}

/// <summary>RT-05 review (R5): what the deadline reaches at compile time, and what a compilation without token and deadline does not do.</summary>
public sealed class Rt05CompileBudgetTests
{
    [Fact]
    public void ACompilationWithoutTokenOrDeadline_HasNoBudget_AndWrapsNothing()
    {
        // the budget of a compilation is null unless the token or the policy's WallClockTimeout can stop it, so no reader is wrapped and nothing is polled
        Assert.Null(global::Xslt.XPath.Security.ExecutionBudget.Create(null, SecurityPolicy.Permissive.Limits.WallClockTimeout, default));
        var reader = System.Xml.XmlReader.Create(new StringReader("<a/>"));
        Assert.Same(reader, global::Xslt.XPath.Security.PollingXmlReader.Wrap(reader, (global::Xslt.XPath.Security.ExecutionBudget?)null));
    }

    [Fact]
    public void TheDefaultPolicyHasADeadline_SoItsCompilationIsInterruptible()
    {
        // Restricted (the policy of an XsltCompiler without options) sets a WallClockTimeout, so a default compilation polls: the price is one budget and a wrapper per module
        Assert.NotNull(global::Xslt.XPath.Security.ExecutionBudget.Create(null, SecurityPolicy.Restricted.Limits.WallClockTimeout, default));
    }
}
