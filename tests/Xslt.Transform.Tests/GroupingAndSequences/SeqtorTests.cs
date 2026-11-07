using Xunit;

namespace Xslt.Transform.Tests.GroupingAndSequences;

public class SeqtorTests
{
    private static string Run30(string body) =>
        T.Out($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xsl:output method=\"text\"/><xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>");

    [Fact]
    public void TwoEmptyStringsInATemporaryTreeAreSeparatedBySpace()
    {
        string r = Run30(@"<xsl:variable name=""v""><xsl:sequence select=""''""/><xsl:sequence select=""''""/></xsl:variable>[<xsl:value-of select=""$v""/>]");
        Assert.Equal("[ ]", r);
    }

    [Fact]
    public void TextNodesInSimpleContentMergeWithoutSeparator()
    {
        string r = Run30(@"<xsl:variable name=""t"" as=""text()""><xsl:text> </xsl:text></xsl:variable><xsl:variable name=""c""><xsl:comment><xsl:sequence select=""$t""/><xsl:value-of select=""'|'""/><xsl:sequence select=""$t""/></xsl:comment></xsl:variable><xsl:value-of select=""string($c/comment())""/>");
        Assert.Equal(" | ", r);
    }
}
