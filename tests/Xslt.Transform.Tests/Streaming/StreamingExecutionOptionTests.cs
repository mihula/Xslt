using System.Xml.Linq;
using Xslt.Transform.Streaming.Analysis;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>E2-T1: the StreamingExecution option, the advisory mode of the analysis and the per-construct acceptance map.</summary>
public class StreamingExecutionOptionTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\">";
    private static readonly XNamespace Xsl = "http://www.w3.org/1999/XSL/Transform";

    private static XsltCompilerOptions Opts(bool analysis, bool execution, XsltProcessorVersion v = XsltProcessorVersion.Xslt30) =>
        new() { ProcessorVersion = v, StreamabilityAnalysis = analysis, StreamingExecution = execution };

    // grounded-consuming body: accepted
    private const string GoodSd = "<xsl:template name='good'><xsl:source-document href='a.xml' streamable='yes'><xsl:value-of select='sum(//item/@price)'/></xsl:source-document></xsl:template>";
    // a streamed node escapes into the result sequence of a variable-free body: two downward selections in one consuming operand group is fine, but a
    // roaming step (preceding) is not guaranteed-streamable
    private const string BadSd = "<xsl:template name='bad'><xsl:source-document href='a.xml' streamable='yes'><xsl:value-of select='//item[preceding-sibling::item]'/></xsl:source-document></xsl:template>";

    private static string Sheet(string body) => Head + body + "</xsl:stylesheet>";

    private static StreamabilityMap MapOf(string sheet, XsltCompilerOptions o) => T.Compile(sheet, o).Model.Streamability;

    private static StreamabilityStatus StatusOfSourceDocument(StreamabilityMap map, string templateName)
    {
        var sd = map.Entries.Keys.Single(e => e.Name == Xsl + "source-document" && e.Parent?.Attribute("name")?.Value == templateName);
        return map.Get(sd);
    }

    [Fact]
    public void DefaultIsOff() => Assert.False(new XsltCompilerOptions().StreamingExecution);

    [Fact]
    public void BothOff_NoAnalysis_EmptyMap_NoThrow()
    {
        var map = MapOf(Sheet(BadSd), Opts(false, false));
        Assert.Empty(map.Entries);
    }

    [Fact]
    public void AnalysisOn_ThrowsAsBefore()
    {
        var e = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(Sheet(BadSd), Opts(true, false)));
        Assert.Equal("XTSE3430", e.ErrorCode);
        Assert.Equal("XTSE3430", Assert.ThrowsAny<XsltStaticException>(() => T.Compile(Sheet(BadSd), Opts(true, true))).ErrorCode);
        Assert.NotNull(T.Compile(Sheet(GoodSd), Opts(true, false)));
    }

    [Fact]
    public void ExecutionOnly_DoesNotThrow_AndFillsTheMap()
    {
        var map = MapOf(Sheet(GoodSd + BadSd), Opts(false, true));
        Assert.Equal(StreamabilityStatus.Accepted, StatusOfSourceDocument(map, "good"));
        Assert.Equal(StreamabilityStatus.Rejected, StatusOfSourceDocument(map, "bad"));
    }

    [Fact]
    public void BothOn_ThrowsForRejected_MapForAccepted()
    {
        var map = MapOf(Sheet(GoodSd), Opts(true, true));
        Assert.Equal(StreamabilityStatus.Accepted, StatusOfSourceDocument(map, "good"));
    }

    [Fact]
    public void StreamableModeTemplates_AreRecorded()
    {
        const string body = "<xsl:mode streamable='yes'/>"
            + "<xsl:template match='ok'><xsl:value-of select='count(a)'/></xsl:template>"
            + "<xsl:template match='ko'><xsl:value-of select='a'/><xsl:value-of select='b'/></xsl:template>";
        var map = MapOf(Sheet(body), Opts(false, true));
        var templates = map.Entries.Where(kv => kv.Key.Name == Xsl + "template").ToDictionary(kv => kv.Key.Attribute("match")!.Value, kv => kv.Value);
        Assert.Equal(StreamabilityStatus.Accepted, templates["ok"]);
        Assert.Equal(StreamabilityStatus.Rejected, templates["ko"]);
    }

    [Fact]
    public void UnrecordedElement_IsNotAnalysed() =>
        Assert.Equal(StreamabilityStatus.NotAnalysed, StreamabilityMap.Empty.Get(new XElement("x")));

    [Fact]
    public void Xslt20_IgnoresTheOption() =>
        Assert.Empty(MapOf("<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"/>", Opts(false, true, XsltProcessorVersion.Xslt20)).Entries);
}
