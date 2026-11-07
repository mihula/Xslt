using Xunit;

namespace Xslt.Transform.Tests.GroupingAndSequences;

public class GroupingAndErrorsTests
{
    private static readonly XsltCompilerOptions Xslt20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet30(string body, string attrs = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" {attrs}>{body}</xsl:stylesheet>";

    private static string Run30(string body) => T.Out(Sheet30($"<xsl:output method=\"text\"/><xsl:template match=\"/\">{body}</xsl:template>"));

    [Fact]
    public void CompositeGroupByKeepsTheWholeKeySequence()
    {
        string r = Run30("<xsl:for-each-group select=\"(1,2,3,4,5,6)\" group-by=\". mod 2, . mod 3\" composite=\"yes\">[<xsl:value-of select=\"current-grouping-key()\"/>:<xsl:value-of select=\"current-group()\"/>]</xsl:for-each-group>");
        Assert.Equal("[1 1:1][0 2:2][1 0:3][0 1:4][1 2:5][0 0:6]", r);
    }

    [Fact]
    public void CompositeGroupAdjacentComparesSequences()
    {
        string r = Run30("<xsl:for-each-group select=\"('a','a','b','b','a')\" group-adjacent=\".,'x'\" composite=\"yes\">[<xsl:value-of select=\"current-group()\"/>]</xsl:for-each-group>");
        Assert.Equal("[a a][b b][a]", r);
    }

    [Fact]
    public void AtomicPopulationWithGroupStartingWith()
    {
        string r = Run30("<xsl:for-each-group select=\"('a',1,2,'b',3)\" group-starting-with=\".[. instance of xs:string]\">[<xsl:value-of select=\"current-group()\"/>]</xsl:for-each-group>");
        Assert.Equal("[a 1 2][b 3]", r);
    }

    [Fact]
    public void CurrentGroupOutsideGroupingIsAnErrorIn30AndEmptyIn20()
    {
        string body = "<xsl:template match=\"/\"><xsl:value-of select=\"count(current-group())\"/></xsl:template>";
        Assert.Equal("XTDE1061", T.Code(Sheet30(body)));
        Assert.Equal("0", T.Out(T.Sheet(body), options: Xslt20));
    }

    [Fact]
    public void CurrentGroupThroughAFunctionItemIsAnError()
    {
        string body = "<xsl:variable name=\"f\" select=\"current-group#0\"/><xsl:template match=\"/\"><xsl:for-each-group select=\"1 to 3\" group-by=\". mod 2\"><xsl:value-of select=\"$f()\"/></xsl:for-each-group></xsl:template>";
        Assert.Equal("XTDE1061", T.Code(Sheet30(body)));
    }

    [Fact]
    public void ConflictingStripAndPreserveSpaceIsXTSE0270In30()
    {
        string body = "<xsl:strip-space elements=\"a b\"/><xsl:preserve-space elements=\"b\"/><xsl:template match=\"/\"/>";
        Assert.Equal("XTSE0270", T.Code(Sheet30(body)));
        Assert.Null(T.Code(T.Sheet(body), options: Xslt20));
    }

    [Fact]
    public void CatchSeesModuleAndLineOfTheFailingInstruction()
    {
        string xsl = Sheet30("<xsl:template match=\"/\">\n<xsl:try>\n<xsl:value-of select=\"1 div 0\"/>\n<xsl:catch><xsl:value-of select=\"$err:line-number\"/>|<xsl:value-of select=\"ends-with($err:module, 'main.xsl')\"/></xsl:catch></xsl:try></xsl:template><xsl:output method=\"text\"/>");
        Assert.Equal("3|true", T.Out(xsl));
    }

    [Fact]
    public void RollbackOutputNoWithWrittenOutputIsXTDE3530()
    {
        string body = "<out><xsl:try rollback-output=\"no\"><xsl:for-each select=\"1 to 600\"><a/></xsl:for-each><xsl:value-of select=\"1 div 0\"/><xsl:catch><c/></xsl:catch></xsl:try></out>";
        Assert.Equal("XTDE3530", T.Code(Sheet30($"<xsl:template match=\"/\">{body}</xsl:template>")));
    }

    [Fact]
    public void MessageContentErrorDoesNotFailTheTransformation()
    {
        var messages = new List<string>();
        string xsl = Sheet30("<xsl:template match=\"/\"><out><xsl:message><xsl:value-of select=\"1 div 0\"/></xsl:message></out></xsl:template>");
        Assert.StartsWith("<out", T.Out(xsl, setup: t => t.MessageHandler = messages.Add));
        Assert.Single(messages);
    }

    [Fact]
    public void TerminatingMessageContentIsTheErrorValue()
    {
        string xsl = Sheet30("<xsl:template match=\"/\"><xsl:try><xsl:message terminate=\"yes\"><m>hi</m></xsl:message><xsl:catch><xsl:value-of select=\"$err:value/m\"/></xsl:catch></xsl:try></xsl:template><xsl:output method=\"text\"/>");
        Assert.Equal("hi", T.Out(xsl));
    }

    [Fact]
    public void ZeroLengthStringsCountAsEmptyForOnEmptyAndMapsAndArraysForWherePopulated()
    {
        string r = Run30("<out><xsl:value-of select=\"''\"/><xsl:on-empty select=\"'E'\"/></out>");
        Assert.Equal("E", r);
        string w = Run30("<xsl:variable name=\"v\" as=\"item()*\"><xsl:where-populated><xsl:sequence select=\"[[], ()]\"/></xsl:where-populated></xsl:variable><xsl:value-of select=\"count($v)\"/>");
        Assert.Equal("0", w);
    }

    [Fact]
    public void MisplacedOnCompletionIsReportedBeforeAttributeErrorsOfEarlierSiblings()
    {
        string body = "<xsl:template match=\"/\"><out><xsl:iterate select=\"1\"><xsl:param name=\"p\" select=\"0\" bogus=\"x\"/></xsl:iterate><xsl:on-completion/></out></xsl:template>";
        Assert.Equal("XTSE0010", T.Code(Sheet30(body)));
    }
}
