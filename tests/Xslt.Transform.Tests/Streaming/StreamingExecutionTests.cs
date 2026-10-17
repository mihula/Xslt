using Xslt.Transform.Streaming.Execution;
using Xslt.XPath.Xdm;
using Xunit;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>T3: plan building (what the executor recognises), refusal reasons and identical results streamed vs in memory.</summary>
public class StreamingExecutionTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "strmexec-" + Guid.NewGuid().ToString("N")[..8]);

    public StreamingExecutionTests() => Directory.CreateDirectory(_dir);

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private const string Doc =
        "<root xmlns:p='urn:p' lang='en'>\n  <rec id='1' k='a'><a>x</a><b>10</b></rec>\n  <rec id='2'><a>y</a><b>20.5</b></rec>\n  <rec id='3' k='a'><a>z</a><b>30</b><n><m>deep</m></n></rec>\n  <other id='9'/>\n</root>";

    private string WriteDoc(string xml = Doc)
    {
        var path = Path.Combine(_dir, "in.xml");
        File.WriteAllText(path, xml);
        return new Uri(path).AbsoluteUri;
    }

    private static string Sheet(string body, string top = "") =>
        $"<xsl:stylesheet version='3.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform' xmlns:xs='http://www.w3.org/2001/XMLSchema'>{top}<xsl:param name='src'/><xsl:template name='xsl:initial-template'>{body}</xsl:template></xsl:stylesheet>";

    private static string Sd(string content) => $"<xsl:source-document href='{{$src}}' streamable='yes'>{content}</xsl:source-document>";

    private (string Out, XsltStreamingStats Stats) Run(string sheet, bool streaming, string? xml = null, Action<XsltTransformation>? setup = null)
    {
        var uri = WriteDoc(xml ?? Doc);
        var exe = T.Compile(sheet, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = streaming, Security = SecurityPolicyBuilder.Permissive });
        var t = exe.CreateTransformation();
        t.Security = SecurityPolicyBuilder.Permissive;
        t.Parameters[new Xslt.XPath.Xdm.QName("", "src")] = Xslt.XPath.Xdm.XsString.Of(uri);
        setup?.Invoke(t);
        var r = t.Transform();
        return (r.Serialize(r.Serialization with { OmitXmlDeclaration = true }), t.StreamingStats);
    }

    /// <summary>Runs in memory and streamed, asserts the same output and returns the streamed stats.</summary>
    private XsltStreamingStats Same(string sheet, string? xml = null)
    {
        var mem = Run(sheet, false, xml);
        var str = Run(sheet, true, xml);
        Assert.Equal(mem.Out, str.Out);
        Assert.False(mem.Stats.Streamed);
        return str.Stats;
    }

    // ------------------------------------------------------------------ shape 1

    [Theory]
    [InlineData("<r><xsl:value-of select='sum(/root/rec/@id)'/></r>")]
    [InlineData("<r><xsl:value-of select='count(/root/rec[@k])'/></r>")]
    [InlineData("<r><xsl:value-of select='count(//m)'/></r>")]
    [InlineData("<r><xsl:value-of select='sum(root/rec/b)'/></r>")]
    [InlineData("<r><xsl:value-of select='avg(root/rec/b)'/></r>")]
    [InlineData("<r><xsl:value-of select='max(root/rec/b)'/></r>")]
    [InlineData("<r><xsl:value-of select='min(root/rec/b)'/></r>")]
    [InlineData("<r><xsl:value-of select='exists(root/rec[@k=\"a\"])'/></r>")]
    [InlineData("<r><xsl:value-of select='empty(root/zzz)'/></r>")]
    [InlineData("<r><xsl:value-of select='root/rec/a'/></r>")]
    [InlineData("<r><xsl:value-of select='root/rec/@id'/></r>")]
    [InlineData("<r><xsl:value-of select='sum(root/nothing/@id)'/></r>")]
    [InlineData("<r><xsl:value-of select='avg(root/nothing)'/></r>")]
    [InlineData("<out><xsl:copy-of select='root/rec'/></out>")]
    [InlineData("<out><xsl:copy-of select='root/rec[@k]'/></out>")]
    public void Shape1_IsStreamedAndIdentical(string body)
    {
        var stats = Same(Sheet(Sd(body)));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
        Assert.Equal(1, stats.StreamedConstructs);
        Assert.Null(stats.RefusedReason);
    }

    [Fact]
    public void Shape1_StripSpaceStarIsHonoured()
    {
        var sheet = Sheet(Sd("<out><xsl:copy-of select='root/rec'/></out>"), "<xsl:strip-space elements='*'/>");
        var stats = Same(sheet);
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    [Fact]
    public void Shape1_OtherStripRules_Refused()
    {
        var sheet = Sheet(Sd("<out><xsl:copy-of select='root/rec'/></out>"), "<xsl:strip-space elements='rec'/>");
        Assert.Equal("strip-space-rules", Same(sheet).RefusedReason);
    }

    // ------------------------------------------------------------------ shape 2

    [Theory]
    [InlineData("<out><xsl:for-each select='root/rec'><row n='{position()}' id='{@id}'><xsl:value-of select='b * 2'/></row></xsl:for-each></out>")]
    [InlineData("<out><xsl:for-each select='/root/rec[@k=\"a\"]'><row><xsl:copy-of select='.'/></row></xsl:for-each></out>")]
    [InlineData("<out><xsl:for-each select='root/rec'><row anc='{count(ancestor::*)}' name='{name(..)}' lang='{../@lang}'><xsl:copy-of select='n'/></row></xsl:for-each></out>")]
    [InlineData("<out><xsl:for-each select='root/rec'><big><xsl:value-of select='string-join(*, \"+\")'/></big></xsl:for-each></out>")]
    [InlineData("<xsl:for-each select='root/*'><e><xsl:value-of select='local-name()'/></e></xsl:for-each>")]
    public void Shape2_IsStreamedAndIdentical(string body)
    {
        var stats = Same(Sheet(Sd(body)));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
        Assert.Null(stats.RefusedReason);
    }

    [Fact]
    public void Shape2_NamespaceOfAncestorsIsVisibleInTheWindow()
    {
        var stats = Same(Sheet(Sd("<out><xsl:for-each select='root/rec'><xsl:copy-of select='.'/><xsl:value-of select='in-scope-prefixes(.)' separator=','/></xsl:for-each></out>")));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    // ------------------------------------------------------------------ refusals (the result is still identical because the construct runs in memory)

    [Theory]
    [InlineData("<xsl:for-each select='//m'><x/></xsl:for-each>", "for-each-select-not-striding")]
    [InlineData("<xsl:for-each select='root/rec[position() = 2]'><x/></xsl:for-each>", "cursor-cannot-drive")]
    [InlineData("<xsl:value-of select='sum(//rec/b) + 1'/>", "value-of-expression")]
    [InlineData("<xsl:value-of select='root/rec/a' separator='{string(1)}'/>", "value-of-form")]
    [InlineData("<xsl:copy-of select='//m'/>", "copy-of-not-child-elements")]
    [InlineData("<xsl:variable name='v' select='1'/><xsl:value-of select='$v'/>", "instruction:xsl:variable")]
    [InlineData("<out a='{1}'><xsl:value-of select='count(root/rec)'/></out>", "literal-result-avt")]
    public void Refused_RunsInMemory_WithReason_AndTheSameResult(string content, string reason)
    {
        var stats = Same(Sheet(Sd(content)));
        Assert.False(stats.Streamed);
        Assert.Equal(reason, stats.RefusedReason);
        Assert.Equal(1, stats.RefusedReasons[reason]);
    }

    [Theory]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='position() = last()'/></x></xsl:for-each>", "window-body:last(")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='count(preceding-sibling::*)'/></x></xsl:for-each>", "window-body:preceding")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='generate-id()'/></x></xsl:for-each>", "window-body:generate-id")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='count(/root/rec)'/></x></xsl:for-each>", "window-body:user-function-or-rooted-path")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='my:f(.)' xmlns:my='urn:my'/></x></xsl:for-each>", "window-body:user-function-or-rooted-path")]
    [InlineData("<xsl:for-each select='root/rec'><xsl:apply-templates select='.'/></xsl:for-each>", "window-body:xsl:apply-templates")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='base-uri()'/></x></xsl:for-each>", "window-body:base-uri(")]
    [InlineData("<xsl:for-each select='root/rec'><x><xsl:value-of select='. is ..'/></x></xsl:for-each>", "window-body:is")]
    public void WindowBodyGuard_RefusesWhatNeedsTheRestOfTheDocument(string forEach, string reason)
    {
        var el = System.Xml.Linq.XElement.Parse($"<w xmlns:xsl='http://www.w3.org/1999/XSL/Transform'>{forEach}</w>").Elements().Single();
        Assert.Equal(reason, WindowBody.Scan(el));
    }

    [Fact]
    public void WindowBodyGuard_AcceptsPlainBodies()
    {
        var el = System.Xml.Linq.XElement.Parse("<xsl:for-each xmlns:xsl='http://www.w3.org/1999/XSL/Transform' select='/root/rec'><r id='{@id}' n='{count(ancestor::*)}'><xsl:value-of select='xs:string(b)' xmlns:xs='http://www.w3.org/2001/XMLSchema'/><xsl:copy-of select='n/m'/></r></xsl:for-each>");
        Assert.Null(WindowBody.Scan(el));
    }

    [Fact]
    public void NotDeclaredStreamable_Refused()
    {
        var sheet = Sheet("<xsl:source-document href='{$src}'><xsl:value-of select='count(root/rec)'/></xsl:source-document>");
        Assert.Equal("not-declared-streamable", Same(sheet).RefusedReason);
    }

    [Fact]
    public void SourceWithDoctype_FallsBack()
    {
        var xml = "<!DOCTYPE root [<!ELEMENT root ANY><!ENTITY e 'ent'>]><root><rec id='1'>&e;</rec></root>";
        var stats = Same(Sheet(Sd("<xsl:value-of select='root/rec'/>")), xml);
        Assert.Equal("doctype", stats.RefusedReason);
    }

    [Fact]
    public void XmlSpacePreserve_WithStripSpace_FallsBack()
    {
        var xml = "<root><rec xml:space='preserve'> <a>x</a> </rec></root>";
        var sheet = Sheet(Sd("<xsl:copy-of select='root/rec'/>"), "<xsl:strip-space elements='*'/>");
        Assert.Equal("xml-space-preserve", Same(sheet, xml).RefusedReason);
    }

    [Fact]
    public void ResolverThatCannotStream_FallsBack()
    {
        var sheet = Sheet(Sd("<xsl:value-of select='count(root/rec)'/>"));
        var uri = WriteDoc();
        var exe = T.Compile(sheet, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = true, Security = SecurityPolicyBuilder.Permissive });
        var t = exe.CreateTransformation();
        t.Security = SecurityPolicyBuilder.Permissive;
        t.Parameters[new Xslt.XPath.Xdm.QName("", "src")] = Xslt.XPath.Xdm.XsString.Of(uri);
        t.StreamResolver = _ => null;
        t.Transform();
        Assert.False(t.StreamingStats.Streamed);
        Assert.Equal("no-stream-source", t.StreamingStats.RefusedReason);
    }

    [Fact]
    public void HostDocumentResolver_WithoutStreamResolver_FallsBack()
    {
        var sheet = Sheet(Sd("<xsl:value-of select='count(root/rec)'/>"));
        var r = Run(sheet, true, setup: t => t.DocumentResolver = _ => null);
        Assert.False(r.Stats.Streamed);
        Assert.Equal("no-stream-source", r.Stats.RefusedReason);
    }

    [Fact]
    public void OptionOff_NothingRecorded_AndSameAsBefore()
    {
        var r = Run(Sheet(Sd("<xsl:value-of select='count(root/rec)'/>")), false);
        Assert.False(r.Stats.Streamed);
        Assert.Null(r.Stats.RefusedReason);
        Assert.Empty(r.Stats.RefusedReasons);
    }

    [Fact]
    public void Xslt20_IgnoresTheOption()
    {
        var xsl = "<xsl:stylesheet version='2.0' xmlns:xsl='http://www.w3.org/1999/XSL/Transform'><xsl:template match='/'>x</xsl:template></xsl:stylesheet>";
        var exe = T.Compile(xsl, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20, StreamingExecution = true });
        Assert.False(exe.Model.StreamingExecution);
    }

    // ------------------------------------------------------------------ several constructs, errors

    [Fact]
    public void SeveralItems_EachReadsTheSourceOnItsOwn()
    {
        var body = "<out><n/><xsl:text>|</xsl:text><s a='1'/><xsl:for-each select='root/rec'><i><xsl:value-of select='@id'/></i></xsl:for-each></out>";
        var stats = Same(Sheet(Sd(body)));
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
        Assert.Equal(1, stats.StreamedConstructs);   // one xsl:source-document executed streamed
    }

    [Fact]
    public void BodyError_HasTheSameCode()
    {
        // sum over a non-numeric value: FORG0006 in memory and streamed (the same library function folds the values)
        var sheet = Sheet(Sd("<xsl:value-of select='sum(root/rec/a)'/>"));
        string? Code(bool streaming) { try { Run(sheet, streaming); return null; } catch (XPathErrorException e) { return e.ErrorCode; } }
        Assert.NotNull(Code(false));
        Assert.Equal(Code(false), Code(true));
    }

    [Fact]
    public void MalformedSource_IsFODC0002_InBothModes()
    {
        var sheet = Sheet(Sd("<xsl:value-of select='count(root/rec)'/>"));
        string? Code(bool streaming) { try { Run(sheet, streaming, "<root><rec></root>"); return null; } catch (XPathErrorException e) { return e.ErrorCode; } }
        Assert.Equal("FODC0002", Code(false));
        Assert.Equal("FODC0002", Code(true));
    }

    [Fact]
    public void LargeSource_ForEachKeepsOneWindow_AndTheSameResult()
    {
        var sb = new System.Text.StringBuilder("<root>");
        for (int i = 0; i < 2000; i++) sb.Append($"<rec id='{i}'><a>v{i}</a><b>{i}</b></rec>");
        sb.Append("</root>");
        var sheet = Sheet(Sd("<out><xsl:for-each select='root/rec[@id]'><r><xsl:value-of select='@id'/></r></xsl:for-each></out>"));
        var stats = Same(sheet, sb.ToString());
        Assert.True(stats.Streamed, string.Join(",", stats.RefusedReasons.Keys));
    }

    // ------------------------------------------------------------------ plan building

    [Fact]
    public void Plan_ListsTheRecognisedInstructions()
    {
        var sheet = Sheet(Sd("<out><xsl:for-each select='root/rec'><x/></xsl:for-each></out>"));
        var exe = T.Compile(sheet, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = true });
        var sd = exe.Model.Streamability.Entries.Keys.Single(e => e.Name.LocalName == "source-document");
        var plan = StreamPlanBuilder.Build(sd, exe.Model, out var reason);
        Assert.NotNull(plan);
        Assert.Equal("", reason);
        Assert.Equal([PlanKind.ForEach], plan!.Items.Values.Select(i => i.Kind));
        Assert.True(plan.UsesWindows);
    }

    [Fact]
    public void Plan_RefusesWhenTheAnalysisRejects()
    {
        // preceding-sibling inside the consuming select: the analysis rejects, so the executor must not run it whatever its own shapes say
        var sheet = Sheet(Sd("<xsl:value-of select='count(root/rec[preceding-sibling::rec])'/>"));
        var exe = T.Compile(sheet, new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30, StreamingExecution = true });
        var sd = exe.Model.Streamability.Entries.Keys.Single(e => e.Name.LocalName == "source-document");
        Assert.Null(StreamPlanBuilder.Build(sd, exe.Model, out var reason));
        Assert.Equal("analysis-rejected", reason);
        var r = Run(sheet, true);
        Assert.False(r.Stats.Streamed);
    }
}
