using System.Diagnostics;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Parsing and compiling honour the cancellation token and the wall-clock deadline: the stylesheet and schema text that is read, the XML that is parsed (stylesheet modules,
/// schema documents, <c>doc()</c>, <c>fn:parse-xml</c>, the source of <c>Transform(Stream, ..., token)</c>), the XPath that is parsed and the regular expressions of static
/// and run-time expressions. Each test would hang, run out of memory or run to the end without the change; the cancel ends in <c>XSEC0004</c> (<c>XSEC0003</c> for the deadline),
/// which <c>xsl:try</c> cannot catch.
/// </summary>
[Collection("Timing")]
public sealed class CompileCancellationTests : IDisposable
{
    private readonly H.TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private const string Redos = "matches('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab', '^(a+)+$')";

    /// <summary>Runs <paramref name="action"/> on its own big-stack thread and returns its error code (<c>ok</c> when none); <c>HANG</c> when it has not ended after <paramref name="seconds"/> (the thread is abandoned).</summary>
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
        if (!thread.Join(TimeSpan.FromSeconds(seconds))) return "HANG";
        return result;
    }

    private static string UseWhenSheet(string expression) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:template match=\"/\" use-when=\"{H.AttrEscape(expression)}\"><out/></xsl:template></xsl:stylesheet>";

    private static XsltCompiler Compiler(SecurityPolicyBuilder? policy = null, Action<XsltCompilerOptions>? configure = null)
    {
        var options = new XsltCompilerOptions { Security = policy ?? SecurityPolicyBuilder.Permissive };
        configure?.Invoke(options);
        return new XsltCompiler(options);
    }

    private static void RunOnce(XsltExecutable exe, CancellationToken token, Action<XsltTransformation>? setup = null)
    {
        var t = exe.CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(t);
        t.Transform(token);
    }

    // ---------------------------------------------------------------- regular expressions

    [Fact]
    public void Compile_RedosInUseWhen_PermissivePolicy_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => Compiler().Compile(UseWhenSheet(Redos), null, cts.Token)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
    }

    [Fact]
    public void Compile_RedosInUseWhen_PermissivePolicy_IsStoppedByTheWallClock()
    {
        var policy = SecurityPolicyBuilder.Permissive;
        policy.Limits = policy.Limits with { WallClockTimeout = TimeSpan.FromMilliseconds(400) };
        Assert.Equal("XSEC0003", Bounded(() => Compiler(policy).Compile(UseWhenSheet(Redos))));
    }

    [Fact]
    public void Run_RedosInATemplate_PermissivePolicy_IsStoppedByTheToken()
    {
        var exe = Compiler().Compile(H.Sheet($"<xsl:value-of select=\"{H.AttrEscape(Redos)}\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Assert.Equal("XSEC0004", Bounded(() => RunOnce(exe, cts.Token)));
    }

    [Fact]
    public void Run_ACancelledMatch_InsideXslTry_IsNotCatchable()
    {
        var exe = Compiler().Compile(H.Sheet($"<xsl:try><xsl:value-of select=\"{H.AttrEscape(Redos)}\"/><xsl:catch>caught</xsl:catch></xsl:try>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Assert.Equal("XSEC0004", Bounded(() => RunOnce(exe, cts.Token)));
    }

    [Fact]
    public void AMatchThatTakesLongerThanASlice_StillCompletes_UnderAToken()
    {
        // Backtracking over 22 characters takes a couple of seconds: it times out the first slice and succeeds in a later one; it is neither an error nor a wrong answer.
        string slow = "matches('" + new string('a', 22) + "b', '^(a+)+$')";
        var exe = Compiler().Compile(H.Sheet($"<xsl:value-of select=\"{H.AttrEscape(slow)}\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        string result = "";
        string code = Bounded(() =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            result = H.Serialize(t.Transform(cts.Token));
        }, 120);
        Assert.Equal("ok", code);
        Assert.Equal("false", result);
    }

    [Fact]
    public void ThePolicysOwnRegexTimeout_StaysTheBound_EvenWithAToken()
    {
        var policy = SecurityPolicyBuilder.Permissive;
        policy.Limits = policy.Limits with { RegexMatchTimeout = TimeSpan.FromMilliseconds(300) };
        var exe = Compiler(policy).Compile(H.Sheet($"<xsl:value-of select=\"{H.AttrEscape(Redos)}\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        Assert.Equal("XSEC0006", Bounded(() => RunOnce(exe, cts.Token)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnExpandingRegex_IsAnEngineLimit_NotAHang(bool inUseWhen)
    {
        // 5 000 category escapes are far above the cost limit of the translator (one the P{L} escape is about 7 500 characters and 1 024 surrogate blocks; 1 000 of them are accepted); building the .NET regex from them took seconds.
        string expansion = "matches('x', string-join(for $i in 1 to 5000 return '\\P{L}', ''))";
        string code = Bounded(() => { if (inUseWhen) Compiler().Compile(UseWhenSheet(expansion)); else H.Out(H.Sheet($"<xsl:value-of select=\"{H.AttrEscape(expansion)}\"/>")); }, 20);
        Assert.Equal("XSEC0002", code);
    }

    [Fact]
    public void AnExpandingRegex_InsideXslTry_IsNotCatchable() =>
        Assert.Equal("XSEC0002", H.TryCode("<xsl:value-of select=\"matches('x', string-join(for $i in 1 to 5000 return '\\P{L}', ''))\"/>"));

    [Fact]
    public void ARegexOfNormalSize_WithManyCategoryEscapes_StillCompiles()
    {
        string pattern = string.Concat(Enumerable.Repeat("\\p{L}", 30));
        Assert.Equal("false", H.Out(H.Sheet($"<xsl:value-of select=\"matches('x', '{pattern}')\"/>")));
    }

    // ---------------------------------------------------------------- reading the text

    /// <summary>An endless, or very long, stream: the bytes of <c>head</c>, then <c>unit</c> repeated (<c>limit</c> bytes of it, then <c>tail</c>); the token source is cancelled once <c>cancelAfter</c> bytes were handed out.</summary>
    private sealed class Endless(string head, string unit, long limit = long.MaxValue, long cancelAfter = 0, CancellationTokenSource? cts = null, string tail = "") : Stream
    {
        private readonly byte[] _head = Encoding.UTF8.GetBytes(head), _unit = Encoding.UTF8.GetBytes(unit), _tail = Encoding.UTF8.GetBytes(tail);
        private long _pos;
        private bool _cancelled;

        public override int Read(byte[] buffer, int offset, int count)
        {
            if (!_cancelled && cts != null && _pos >= cancelAfter) { _cancelled = true; cts.Cancel(); }
            long body = limit == long.MaxValue ? long.MaxValue : _head.Length + limit;
            long end = body == long.MaxValue ? long.MaxValue : body + _tail.Length;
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

    private static string Head => $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\">";

    [Fact]
    public void Compile_AStreamThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        var stream = new Endless(Head, "<!-- x -->", cancelAfter: 1 << 20, cts: cts);
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => Compiler().Compile(new Uri("file:///test/main.xsl"), stream, cts.Token)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
    }

    [Fact]
    public void Compile_ATextReaderThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        var reader = new StreamReader(new Endless(Head, "<!-- x -->", cancelAfter: 1 << 20, cts: cts));
        Assert.Equal("XSEC0004", Bounded(() => Compiler().Compile(reader, null, cts.Token)));
    }

    [Fact]
    public void Compile_AnIncludedModuleThatNeverEnds_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        string main = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:include href=\"endless.xsl\"/></xsl:stylesheet>";
        var compiler = Compiler(configure: o => o.StylesheetResolver = uri => uri.AbsoluteUri.EndsWith("endless.xsl", StringComparison.Ordinal) ? new Endless(Head, "<!-- x -->", cancelAfter: 1 << 20, cts: cts) : null);
        Assert.Equal("XSEC0004", Bounded(() => compiler.Compile(main, new Uri("file:///test/main.xsl"), cts.Token)));
    }

    [Fact]
    public void Compile_AnEndlessSchemaDocument_IsStoppedByTheToken()
    {
        using var cts = new CancellationTokenSource();
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:import-schema namespace=\"urn:s\" schema-location=\"s.xsd\"/><xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";
        var compiler = Compiler(configure: o =>
        {
            o.EnableSchemaAwareness = true;
            o.SchemaResolver = (location, ns) => location.AbsoluteUri.EndsWith("s.xsd", StringComparison.Ordinal)
                ? new Endless("<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" targetNamespace=\"urn:s\">", "<xs:simpleType name=\"t\"><xs:restriction base=\"xs:string\"/></xs:simpleType>", cancelAfter: 1 << 20, cts: cts) : null;
        });
        Assert.Equal("XSEC0004", Bounded(() => compiler.Compile(sheet, new Uri("file:///test/main.xsl"), cts.Token)));
    }

    // ---------------------------------------------------------------- parsing

    private const int Elements = 6_000_000;   // about 24 MB: seconds to parse, so that a parse that ignores the token is clearly slower than the bound

    private static string BigXml => "<r>" + string.Concat(Enumerable.Repeat("<a/>", Elements)) + "</r>";

    private static void AssertPrompt(Stopwatch sw, string what) => Assert.True(sw.Elapsed < TimeSpan.FromSeconds(2.5), $"{what} took {sw.Elapsed.TotalSeconds:F1} s");

    [Fact]
    public void Compile_AHugeStylesheetModule_IsStoppedByTheToken()
    {
        // 6 million comments: one parse of the module takes several seconds.
        string sheet = Head + string.Concat(Enumerable.Repeat("<!-- c -->", Elements)) + "<xsl:template match=\"/\"><out/></xsl:template></xsl:stylesheet>";
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => Compiler().Compile(sheet, null, cts.Token)));
        AssertPrompt(sw, "the module parse");
    }

    [Fact]
    public void Compile_ParseXmlOfAHugeTextInAStaticExpression_IsStoppedByTheToken()
    {
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:param name=\"big\" static=\"yes\" as=\"xs:string\"/><xsl:template match=\"/\" use-when=\"count(parse-xml($big)//a) gt 0\"><out/></xsl:template></xsl:stylesheet>";
        var compiler = Compiler(configure: o => o.StaticParameters[new QName("", "big")] = XsString.Of(BigXml));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => compiler.Compile(sheet, null, cts.Token)));
        AssertPrompt(sw, "parse-xml in use-when");
    }

    [Fact]
    public void Run_DocOfAHugeFile_IsStoppedByTheToken()
    {
        string path = _tree.File("big.xml", BigXml);
        var exe = Compiler().Compile(H.Sheet($"<xsl:value-of select=\"count(doc('{H.TempTree.Uri(path)}')//a)\"/>"), new Uri(H.TempTree.Uri(Path.Combine(_tree.Root, "main.xsl"))));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => RunOnce(exe, cts.Token)));
        AssertPrompt(sw, "doc()");
    }

    [Fact]
    public void Run_ParseXmlOfAHugeText_IsStoppedByTheToken()
    {
        var exe = Compiler().Compile(H.Sheet("<xsl:value-of select=\"count(parse-xml($big)//a)\"/>", "<xsl:param name=\"big\" as=\"xs:string\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => RunOnce(exe, cts.Token, t => t.Parameters[new QName("", "big")] = XsString.Of(BigXml))));
        AssertPrompt(sw, "parse-xml");
    }

    [Fact]
    public void Transform_TheInputStream_IsParsedUnderTheToken()
    {
        var exe = Compiler().Compile(H.Sheet("<out/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(400));
        var input = new Endless("<r>", "<a/>", limit: 400_000_000, tail: "</r>");
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => exe.Transform(input, new Uri("file:///test/in.xml"), cts.Token)));
        AssertPrompt(sw, "the input parse");
    }

    [Fact]
    public void Compile_AnXPathOfAHugeSize_InTheStylesheet_IsStoppedByTheToken()
    {
        // a long sequence constructor: the parser polls the token (every 256 tokens) while it reads the expression
        string expr = string.Join(",", Enumerable.Repeat("1", 3_000_000));
        string sheet = H.Sheet($"<xsl:value-of select=\"count(({expr}))\"/>");
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));   // a fast CI runner parsed the whole expression in under 400 ms
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0004", Bounded(() => Compiler().Compile(sheet, null, cts.Token)));
        AssertPrompt(sw, "the XPath parse");
    }
}
