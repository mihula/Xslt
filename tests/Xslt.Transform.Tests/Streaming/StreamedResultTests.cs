using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Xunit;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>T11: eligibility of the streaming result sink and byte-identical output streamed vs in memory.</summary>
public class StreamedResultTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "strmres-" + Guid.NewGuid().ToString("N")[..8]);

    public StreamedResultTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Xsl = "http://www.w3.org/1999/XSL/Transform";
    private const string Input = "<doc xmlns:p='urn:p'><item n='1'>a &amp; b &lt; c</item><item n='2'/><item n='3'>café 中 \U0001F600</item><!--c--><?pi data?></doc>";

    private static string Sheet(string output, string body, string top = "", string version = "3.0") =>
        $"<xsl:stylesheet version='{version}' xmlns:xsl='{Xsl}' xmlns:p='urn:p' xmlns:xs='http://www.w3.org/2001/XMLSchema'>{output}{top}<xsl:template match='/'>{body}</xsl:template></xsl:stylesheet>";

    private static XsltTransformation Prepare(string sheet, bool streaming, string input = Input, string version = "3.0")
    {
        var options = new XsltCompilerOptions { ProcessorVersion = version == "3.0" ? XsltProcessorVersion.Xslt30 : XsltProcessorVersion.Xslt20, StreamingExecution = streaming, Security = SecurityPolicyBuilder.Permissive };
        var t = T.Compile(sheet, options).CreateTransformation();
        t.Security = SecurityPolicyBuilder.Permissive;
        t.InitialContextItem = XdmTreeBuilder.Parse(input).Root;
        return t;
    }

    /// <summary>In-memory text (Serialize with the stylesheet parameters) and the streamed text with the info of the streamed run.</summary>
    private static (string Memory, string Streamed, StreamedTransformResult Info) Both(string sheet, string input = Input, string version = "3.0")
    {
        string mem = Prepare(sheet, false, input, version).Transform().Serialize();
        var w = new StringWriter();
        var info = Prepare(sheet, true, input, version).TransformTo(w);
        return (mem, w.ToString(), info);
    }

    private static void AssertSame(string sheet, bool expectStreamed, string? reason = null, string input = Input)
    {
        var (mem, str, info) = Both(sheet, input);
        Assert.Equal(mem, str);
        Assert.Equal(expectStreamed, info.Streamed);
        if (reason != null) Assert.Equal(reason, info.FallbackReason);
        else if (!expectStreamed) Assert.NotNull(info.FallbackReason);
    }

    private const string Copy = "<xsl:copy-of select='/doc'/>";
    private const string Lre = "<out a='1' xmlns:q='urn:q'><xsl:for-each select='/doc/item'><row i='{@n}' q:z='{.}'>{.}<empty/></row></xsl:for-each><!--k--><?t d?><xsl:text>tail</xsl:text></out>";

    // ------------------------------------------------------------------ identical output where eligible

    [Theory]
    [InlineData("<xsl:output method='xml'/>", Copy)]
    [InlineData("<xsl:output method='xml'/>", Lre)]
    [InlineData("<xsl:output method='xml' omit-xml-declaration='yes'/>", Lre)]
    [InlineData("<xsl:output method='xml' standalone='yes' version='1.1'/>", Lre)]
    [InlineData("<xsl:output method='xml' doctype-system='x.dtd' doctype-public='-//X//EN'/>", Lre)]
    [InlineData("<xsl:output method='xml' cdata-section-elements='row'/>", Lre)]
    [InlineData("<xsl:output method='xml' encoding='ISO-8859-1'/>", Copy)]
    [InlineData("<xsl:output method='xml' encoding='US-ASCII'/>", Copy)]
    [InlineData("<xsl:output method='xml' normalization-form='NFD'/>", Copy)]
    [InlineData("<xsl:output method='xml' byte-order-mark='yes'/>", Lre)]
    [InlineData("<xsl:output method='xml' item-separator='|'/>", "<xsl:sequence select='1,2,3'/><a/><a/>")]
    [InlineData("<xsl:output method='xml' omit-xml-declaration='yes'/>", "<a>x</a><xsl:text disable-output-escaping='yes'>&lt;raw/&gt;</xsl:text><b/>")]
    [InlineData("<xsl:output method='xml'/>", "<!--lead--><r/>")]
    [InlineData("<xsl:output method='xml'/>", "<xsl:text>   </xsl:text><r><xsl:text/></r>")]
    [InlineData("<xsl:output method='xml' use-character-maps='m'/><xsl:character-map name='m'><xsl:output-character character='é' string='E'/></xsl:character-map>", Copy)]
    [InlineData("<xsl:output method='xml' omit-xml-declaration='yes'/>", "<p:a xmlns:p='urn:p'><p:b/><c xmlns='urn:d'/></p:a>")]
    public void XmlMethodIsIdentical(string output, string body) => AssertSame(Sheet(output, body), true);

    [Theory]
    [InlineData("<xsl:output method='text'/>", "<xsl:value-of select='/doc/item'/>")]
    [InlineData("<xsl:output method='text' indent='yes'/>", "<xsl:value-of select='/doc/item'/><xsl:text>&#10;</xsl:text><xsl:value-of select='count(/doc/item)'/>")]
    [InlineData("<xsl:output method='text' encoding='ISO-8859-1'/>", "<xsl:text>caf&#xE9;</xsl:text>")]
    [InlineData("<xsl:output method='text' item-separator=','/>", "<xsl:sequence select=\"'a','b'\"/>")]
    public void TextMethodIsIdentical(string output, string body) => AssertSame(Sheet(output, body), true);

    [Theory]
    [InlineData("<xsl:output method='html'/>", "<html><head><title>t</title></head><body><p class='x'>a &amp; b<br/><img src='a b.png' alt='é'/></p><script>if (a &lt; b) x();</script><input checked='checked'/></body></html>")]
    [InlineData("<xsl:output method='html' html-version='5'/>", "<html><head><meta charset='utf-8'/></head><body><p>x</p></body></html>")]
    [InlineData("<xsl:output method='html' doctype-public='-//W3C//DTD HTML 4.01//EN' doctype-system='http://www.w3.org/TR/html4/strict.dtd'/>", "<html><body><br/></body></html>")]
    [InlineData("<xsl:output method='xhtml'/>", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title></head><body><br/><p/></body></html>")]
    [InlineData("<xsl:output method='xhtml' html-version='5'/>", "<html xmlns='http://www.w3.org/1999/xhtml'><head/><body><br/><hr/></body></html>")]
    public void HtmlMethodsAreIdentical(string output, string body) => AssertSame(Sheet(output, body), true);

    [Theory]
    [InlineData("<html><head><title>t</title></head><body><br/></body></html>")]
    [InlineData("<html xmlns='http://www.w3.org/1999/xhtml'><head><title>t</title></head><body><br/></body></html>")]
    [InlineData("<!--c--> <doc/>")]
    [InlineData("<xsl:text>plain</xsl:text>")]
    [InlineData("<xsl:text>  </xsl:text><HTML><body/></HTML>")]
    public void UnspecifiedMethodIsDetectedLikeInMemory(string body) => AssertSame(Sheet("", body), true);

    [Fact]
    public void EmptyResultStillHasTheXmlDeclaration() => AssertSame(Sheet("", ""), true);

    [Fact]
    public void SerializationErrorsAreTheSame()
    {
        // SEPM0004: two element children with a doctype-system
        var sheet = Sheet("<xsl:output doctype-system='a.dtd'/>", "<a/><b/>");
        var mem = Assert.Throws<XsltDynamicException>(() => Prepare(sheet, false).Transform().Serialize());
        var str = Assert.Throws<XsltDynamicException>(() => Prepare(sheet, true).TransformTo(new StringWriter()));
        Assert.Equal(mem.ErrorCode, str.ErrorCode);
    }

    [Fact]
    public void StreamOverloadEncodesWithTheSerializationEncoding()
    {
        foreach (var (enc, name) in new[] { (new UTF8Encoding(false), "UTF-8"), (Encoding.GetEncoding("ISO-8859-1"), "ISO-8859-1"), (Encoding.GetEncoding("US-ASCII"), "US-ASCII") })
        {
            var sheet = Sheet($"<xsl:output encoding='{name}'/>", Copy);
            var expected = enc.GetBytes(Prepare(sheet, false).Transform().Serialize());
            var ms = new MemoryStream();
            var info = Prepare(sheet, true).TransformTo(ms);
            Assert.True(info.Streamed);
            Assert.Equal(expected, ms.ToArray());
        }
    }

    // ------------------------------------------------------------------ eligibility

    [Theory]
    [InlineData("<xsl:output method='xml' indent='yes'/>", "indent")]
    [InlineData("<xsl:output method='html' indent='yes'/>", "indent")]
    [InlineData("<xsl:output indent='yes'/>", "indent")]
    [InlineData("<xsl:output method='json'/>", "item-method")]
    [InlineData("<xsl:output method='adaptive'/>", "item-method")]
    [InlineData("<xsl:output method='xml' build-tree='no'/>", "build-tree-no")]
    public void IneligibleOutputFallsBackWithTheSameText(string output, string reason)
    {
        var body = output.Contains("json") || output.Contains("adaptive") ? "<xsl:sequence select=\"map{'a':1}\"/>" : Lre;
        if (output.Contains("json")) body = "<xsl:sequence select=\"[1,2,map{'a':'b'}]\"/>";
        AssertSame(Sheet(output, body), false, reason);
    }

    [Fact]
    public void WithoutStreamingExecutionTheResultIsBuiltAndSerializedAfterwards()
    {
        var sheet = Sheet("<xsl:output method='xml'/>", Lre);
        var w = new StringWriter();
        var info = Prepare(sheet, false).TransformTo(w);
        Assert.False(info.Streamed);
        Assert.Equal("streaming-execution-off", info.FallbackReason);
        Assert.Equal(Prepare(sheet, false).Transform().Serialize(), w.ToString());
    }

    [Fact]
    public void Xslt20NeverStreamsTheResult()
    {
        var sheet = Sheet("<xsl:output method='xml'/>", Lre, version: "2.0");
        var (mem, str, info) = Both(sheet, version: "2.0");
        Assert.Equal(mem, str);
        Assert.False(info.Streamed);
    }

    [Fact]
    public void InitialFunctionResultIsNotStreamed()
    {
        var sheet = $"<xsl:stylesheet version='3.0' xmlns:xsl='{Xsl}' xmlns:f='urn:f'><xsl:function name='f:go' visibility='public'><out/></xsl:function></xsl:stylesheet>";
        var t = Prepare(sheet, true);
        t.InitialFunction = new Xslt.XPath.Xdm.QName("urn:f", "go", "f");
        var w = new StringWriter();
        Assert.False(t.TransformTo(w).Streamed);
        Assert.Contains("<out", w.ToString());
    }

    [Fact]
    public void ExistingOverloadsAreUnchanged()
    {
        var sheet = Sheet("<xsl:output method='xml'/>", Lre);
        var r = Prepare(sheet, true).Transform();
        Assert.False(r.IsStreamed);
        Assert.Contains("<row", r.Serialize());
    }

    // ------------------------------------------------------------------ xsl:result-document and the principal result

    private const string ResultDocs =
        "<main/><xsl:result-document href='a.xml'><a><xsl:for-each select='/doc/item'><i><xsl:value-of select='.'/></i></xsl:for-each></a></xsl:result-document>" +
        "<xsl:result-document href='b.txt' method='text'>text <xsl:value-of select='count(/doc/item)'/></xsl:result-document>" +
        "<xsl:result-document href='c.xml' indent='yes'><c><d/></c></xsl:result-document>";

    private string RunResultDocuments(bool streaming, string folder, Action<XsltTransformation>? setup = null)
    {
        var t = Prepare(Sheet("<xsl:output method='xml'/>", ResultDocs), streaming);
        t.BaseOutputUri = new Uri(Path.Combine(_dir, folder) + Path.DirectorySeparatorChar + "main.xml");
        setup?.Invoke(t);
        var w = new StringWriter();
        t.TransformTo(w);
        return w.ToString();
    }

    [Fact]
    public void ResultDocumentsOfAFileAreWrittenIncrementallyWithTheSameContent()
    {
        var m = RunResultDocuments(false, "mem");
        var s = RunResultDocuments(true, "str");
        Assert.Equal(m, s);
        foreach (var f in new[] { "a.xml", "b.txt", "c.xml" })
            Assert.Equal(File.ReadAllBytes(Path.Combine(_dir, "mem", f)), File.ReadAllBytes(Path.Combine(_dir, "str", f)));
    }

    [Fact]
    public void HostWriterReceivesEligibleResultDocumentsAndOthersGoToTheHandler()
    {
        var writers = new Dictionary<string, StringWriter>();
        var handled = new List<string>();
        RunResultDocuments(true, "host", t =>
        {
            t.ResultDocumentWriter = (uri, p) => p.Indent ? null : writers[Path.GetFileName(uri.LocalPath)] = new StringWriter();
            t.ResultDocumentHandler = (uri, r) => handled.Add(Path.GetFileName(uri.LocalPath) + ":" + r.Serialize());
        });
        Assert.Equal(["a.xml", "b.txt"], writers.Keys.OrderBy(k => k));
        Assert.Contains(">a &amp; b &lt; c</i>", writers["a.xml"].ToString());
        Assert.Equal("text 3", writers["b.txt"].ToString());
        Assert.Single(handled);
        Assert.StartsWith("c.xml:", handled[0]);
        Assert.False(Directory.Exists(Path.Combine(_dir, "host")));
    }

    [Fact]
    public void PrincipalResultThroughResultDocumentIsNotStreamedButStillWritten()
    {
        var sheet = Sheet("<xsl:output method='xml'/>", "<xsl:result-document><p><xsl:value-of select='count(/doc/item)'/></p></xsl:result-document>");
        var (mem, str, info) = Both(sheet);
        Assert.Equal(mem, str);
        Assert.Contains(">3</p>", str);
        Assert.False(info.Streamed);
    }

    [Fact]
    public void ResultDocumentWriterIsNotUsedWithoutStreamingExecution()
    {
        bool called = false;
        RunResultDocuments(false, "off", t => { t.ResultDocumentWriter = (_, _) => { called = true; return new StringWriter(); }; });
        Assert.False(called);
        Assert.True(File.Exists(Path.Combine(_dir, "off", "a.xml")));
    }

    // ------------------------------------------------------------------ try and conditional content replay into the streaming sink

    [Fact]
    public void TryCatchAndOnEmptyBuffersReplayIntoTheStreamingSink() =>
        AssertSame(Sheet("", "<out><xsl:try><a><xsl:value-of select='xs:integer(\"x\")'/></a><xsl:catch><caught/></xsl:catch></xsl:try><xsl:for-each select='/doc/none'><x/></xsl:for-each><xsl:on-empty><none/></xsl:on-empty></out>"), true);
}
