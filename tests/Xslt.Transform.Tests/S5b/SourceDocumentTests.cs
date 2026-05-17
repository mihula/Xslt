using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.S5b;

/// <summary>Work package S5b: xsl:source-document (non-streaming) and the start-at attribute of xsl:number.</summary>
public class SourceDocumentTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\">{decls}" +
        $"<xsl:template match=\"/\"><r>{body}</r></xsl:template></xsl:stylesheet>";

    private static Action<XsltTransformation> Docs => t =>
        t.DocumentResolver = uri => uri == "file:///test/in.xml" ? XdmTreeBuilder.Parse("<d><i>1</i><i>2</i><i>3</i></d>").Root : null;

    private static string Out(string body, string decls = "") => T.Out(Sheet(body, decls), setup: Docs, options: V30);

    private static string? Code(string body, string decls = "") => T.Code(Sheet(body, decls), setup: Docs, options: V30);

    [Fact]
    public void LoadsTheDocumentAndEvaluatesTheBodyWithItAsContext() =>
        Assert.Equal("<r>6</r>", Out("<xsl:source-document href='in.xml'><xsl:value-of select='sum(d/i)'/></xsl:source-document>"));

    [Fact]
    public void Streamable_IsAcceptedAndRunsNonStreaming() =>
        Assert.Equal("<r>3</r>", Out("<xsl:source-document href='in.xml' streamable='yes'><xsl:value-of select='count(d/i)'/></xsl:source-document>"));

    [Fact]
    public void XslStream_RunsLikeSourceDocumentWithFallbackBehaviour() =>
        Assert.Equal("<r>6</r>", Out("<xsl:stream href='in.xml'><xsl:value-of select='sum(d/i)'/></xsl:stream>"));

    [Fact]
    public void HrefIsAnAvt() =>
        Assert.Equal("<r>3</r>", Out("<xsl:variable name='u' select=\"'in'\"/><xsl:source-document href='{$u}.xml'><xsl:value-of select='count(d/i)'/></xsl:source-document>"));

    [Fact]
    public void TemplatesCanBeAppliedToTheDocument() =>
        Assert.Equal("<r><d><i>1</i><i>2</i><i>3</i></d></r>",
            Out("<xsl:source-document href='in.xml'><xsl:apply-templates mode='m'/></xsl:source-document>",
                "<xsl:mode name='m' on-no-match='shallow-copy'/>"));

    [Fact]
    public void UseAccumulators_MakesTheNamedAccumulatorsApplicable()
    {
        string accs = "<xsl:accumulator name='n' initial-value='0'><xsl:accumulator-rule match='i' select='$value + 1'/></xsl:accumulator>";
        Assert.Equal("<r>3</r>", Out("<xsl:source-document href='in.xml' use-accumulators='n'><xsl:value-of select=\"d/i[3]/accumulator-after('n')\"/></xsl:source-document>", accs));
        Assert.Equal("XTDE3362", Code("<xsl:source-document href='in.xml'><xsl:value-of select=\"d/i[3]/accumulator-after('n')\"/></xsl:source-document>", accs));
    }

    [Fact]
    public void MissingDocument_IsAnError() =>
        Assert.Equal("FODC0002", Code("<xsl:source-document href='nothing.xml'><xsl:sequence select='.'/></xsl:source-document>"));

    [Fact]
    public void SchemaTypes_AreNotSupported()
    {
        Assert.Equal("XTSE1660", T.Code(Sheet("<xsl:source-document href='in.xml' validation='strict'/>"), options: V30));
        Assert.Equal("XTSE1660", T.Code(Sheet("<xsl:source-document href='in.xml' type='xs:string'/>"), options: V30));
        // lax and preserve are allowed for a processor that is not schema-aware (they do nothing here).
        Assert.Null(T.Code(Sheet("<xsl:source-document href='in.xml' validation='lax'/>"), setup: Docs, options: V30));
        Assert.Null(T.Code(Sheet("<xsl:source-document href='in.xml' validation='preserve'/>"), setup: Docs, options: V30));
    }

    [Fact]
    public void SourceDocument_IsUnknownInXslt20Mode() =>
        Assert.Equal("XTSE0010", T.Code(Sheet("<xsl:source-document href='in.xml'/>").Replace("version=\"3.0\"", "version=\"2.0\""), options: V20));

    // ---------------------------------------------------------------- xsl:number start-at

    private static string Number(string attrs, string value = "position()") =>
        T.Out(Sheet($"<xsl:for-each select='1 to 3'><xsl:number value='{value}' {attrs}/>,</xsl:for-each>"), options: V30);

    [Fact]
    public void StartAt_ShiftsThePlaceMarkers()
    {
        Assert.Equal("<r>0,1,2,</r>", Number("start-at='0'"));
        Assert.Equal("<r>5,6,7,</r>", Number("start-at='{5}'"));
    }

    [Fact]
    public void StartAt_ListIsAppliedPositionally() =>
        Assert.Equal("<r>10.22.34</r>", T.Out(Sheet("<xsl:number value='(1, 2, 3)' start-at='10 21 32'/>"), options: V30));

    [Fact]
    public void StartAt_InvalidValue_IsXTSE0020() => Assert.Equal("XTSE0020", T.Code(Sheet("<xsl:number value='1' start-at='1..2'/>"), options: V30));

    [Fact]
    public void StartAt_IsIgnoredByAForwardsCompatibleStylesheetInXslt20Mode() =>
        Assert.Equal("<r>1</r>", T.Out(Sheet("<xsl:number value='1' start-at='5'/>"), options: V20));

    [Fact]
    public void StartAt_IsRejectedInXslt20Mode() =>
        Assert.Equal("XTSE0090", T.Code(Sheet("<xsl:number value='1' start-at='0'/>").Replace("version=\"3.0\"", "version=\"2.0\""), options: V20));
}
