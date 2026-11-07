using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.RecursionLimits;

/// <summary>Next-match inside xsl:copy select, and the recursion guard (runaway recursion is an XSLT error, not a process crash).</summary>
[CollectionDefinition("Serial recursion", DisableParallelization = true)]
public class SerialRecursionCollection { }

[Collection("Serial recursion")]
public class RecursionTests
{
    private static string? Code(string decls, string xml = "<a><b test='c'/></a>")
    {
        var sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:f=\"urn:f\">{decls}</xsl:stylesheet>";
        try { T.Run(sheet, xml, options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt30 }).Serialize(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void NextMatch_InsideCopySelect_HasNoCurrentRule() =>
        Assert.Equal("XTDE0560", Code(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"//b\"/></xsl:template>" +
            "<xsl:template match=\"b\" priority=\"2\"><xsl:copy select=\"..\"><xsl:next-match/></xsl:copy></xsl:template>"));

    [Fact]
    public void InfiniteTemplateRecursion_IsAnErrorNotACrash() =>
        Assert.Equal("XSEC0002", Code(
            "<xsl:template match=\"/\"><xsl:call-template name=\"r\"/></xsl:template>" +
            "<xsl:template name=\"r\"><xsl:call-template name=\"r\"/><x/></xsl:template>"));

    [Fact]
    public void InfiniteFunctionRecursion_IsAnErrorNotACrash() =>
        Assert.Equal("XSEC0002", Code(
            "<xsl:function name=\"f:r\"><xsl:param name=\"n\"/><xsl:sequence select=\"f:r($n + 1) + 1\"/></xsl:function>" +
            "<xsl:template match=\"/\"><xsl:value-of select=\"f:r(1)\"/></xsl:template>"));
}
