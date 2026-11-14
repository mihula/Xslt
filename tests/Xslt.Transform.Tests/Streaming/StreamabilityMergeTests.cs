using Xslt.Transform.Streaming.Analysis;
using Xunit;

namespace Xslt.Transform.Tests.Streaming;

/// <summary>P6.3-C3: xsl:merge and xsl:merge-source (19.8.4, 15.4), and the current-group rule of xsl:source-document, end to end.</summary>
public class StreamabilityMergeTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private static readonly XsltCompilerOptions On = new() { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreamabilityAnalysis = true };

    private static void Accepts(string sheet) => Assert.NotNull(T.Compile(sheet, On));

    private static void Rejects(string sheet, string rule)
    {
        var e = Assert.ThrowsAny<XsltStaticException>(() => T.Compile(sheet, On));
        Assert.Equal("XTSE3430", e.ErrorCode);
        Assert.Contains(rule + ":", e.Message);
    }

    private static string Merge(string sourceAttributes, string select = "events/event") =>
        Head + "<xsl:template match='/'><out><xsl:merge>" +
        $"<xsl:merge-source for-each-source=\"'a.xml'\" select=\"{select}\" {sourceAttributes}><xsl:merge-key select='@t'/></xsl:merge-source>" +
        "<xsl:merge-action><xsl:copy-of select='current-merge-group()'/></xsl:merge-action></xsl:merge></out></xsl:template></xsl:stylesheet>";

    [Fact]
    public void StreamableMergeSource_WithStridingSelect_IsAccepted() => Accepts(Merge("streamable='yes'"));

    [Fact]
    public void StreamableMergeSource_WithCrawlingSelect_IsRejected() => Rejects(Merge("streamable='yes'", "log//record"), "si-merge-source");

    [Fact]
    public void StreamableMergeSource_WithSortBeforeMerge_IsRejected() => Rejects(Merge("streamable='yes' sort-before-merge='yes'"), "si-merge-source");

    [Fact]
    public void StreamableMergeSource_WithSortBeforeMergeNo_IsAccepted() => Accepts(Merge("streamable='yes' sort-before-merge='no'"));

    [Fact]
    public void NonStreamableMergeSource_IsNeverRejected()
    {
        Accepts(Merge("streamable='no'", "log//record"));
        Accepts(Merge("sort-before-merge='yes'", "log//record"));
    }

    [Fact]
    public void MergeInStreamedContext_WithStreamedForEachSource_IsNotStreamable()
    {
        // for-each-source must be grounded and motionless (19.8.4): here it navigates the streamed context node, so the merge is roaming and free-ranging.
        var sheet = Head + "<xsl:mode streamable='yes'/><xsl:template match='item'><xsl:merge><xsl:merge-source for-each-source='string(.)' select='a'><xsl:merge-key select='.'/></xsl:merge-source>" +
                    "<xsl:merge-action><xsl:sequence select='1'/></xsl:merge-action></xsl:merge></xsl:template></xsl:stylesheet>";
        Rejects(sheet, "st-template");
    }

    [Fact]
    public void MergeInStreamedContext_WithMotionlessSources_IsAccepted()
    {
        var sheet = Head + "<xsl:mode streamable='yes'/><xsl:template match='item'><xsl:merge><xsl:merge-source for-each-source=\"'a.xml'\" select='a'><xsl:merge-key select='.'/></xsl:merge-source>" +
                    "<xsl:merge-action><xsl:sequence select='1'/></xsl:merge-action></xsl:merge></xsl:template></xsl:stylesheet>";
        Accepts(sheet);
    }

    [Fact]
    public void SourceDocumentInsideGroupUsingCurrentGroup_IsNotStreamable()
    {
        // 19.8.4 (1): current-group() of a for-each-group that encloses the xsl:source-document makes it roaming and free-ranging.
        var sheet = Head + "<xsl:mode streamable='yes'/><xsl:template match='item'><xsl:for-each-group select='a' group-by='.'>" +
                    "<xsl:source-document href='x.xml' streamable='yes'><xsl:sequence select='count(current-group())'/></xsl:source-document></xsl:for-each-group></xsl:template></xsl:stylesheet>";
        // Since C1 the enclosing for-each-group is analysed too: group-by over a streamed select is rejected by si-for-each-group.
        Rejects(sheet, "si-for-each-group");
    }
    private static string GroupWithSourceDocument(string select) =>
        Head + "<xsl:mode streamable='yes'/><xsl:template match='Orders'><xsl:for-each-group select=\"" + select + "\" group-adjacent='@n'>" +
        "<xsl:source-document href='x.xml' streamable='yes'><xsl:sequence select='count(current-group())'/></xsl:source-document></xsl:for-each-group></xsl:template></xsl:stylesheet>";

    [Fact]
    public void SourceDocumentInsideGroupOverGroundedSelect_UsingCurrentGroup_IsAccepted() =>
        // P6.4c (si-group-051, 062): the group of a grounded select (copy-of()) holds no streamed node.
        Accepts(GroupWithSourceDocument("Order/copy-of()"));

    [Fact]
    public void SourceDocumentInsideGroupOverStreamedSelect_UsingCurrentGroup_IsStillNotStreamable() =>
        Rejects(GroupWithSourceDocument("Order"), "sf-count");
}
