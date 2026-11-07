using Xunit;

namespace Xslt.Transform.Tests.Corpus;

/// <summary>Minimal repros of the findings of the stylesheet corpus (docs/conformance.md, "Corpus findings").</summary>
public class CorpusFindingsTests
{
    private const string Head = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" xmlns:app=\"urn:app\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\">";

    private static string Catch(string errors, string body = "error(QName('urn:app', 'app:E01'), 'custom')") =>
        T.Out(Head + $"<xsl:template match=\"/\"><xsl:try><xsl:sequence select=\"{body}\"/><xsl:catch errors=\"{errors}\">caught</xsl:catch><xsl:catch>other</xsl:catch></xsl:try></xsl:template></xsl:stylesheet>");

    [Theory]
    [InlineData("app:E01")]
    [InlineData("app:*")]
    [InlineData("Q{urn:app}E01")]
    [InlineData("*:E01")]
    public void CF1_NamespacedErrorCode_IsMatchedByItsExpandedName(string errors) => Assert.Equal("caught", Catch(errors));

    [Fact]
    public void CF1_NamespacedErrorCode_KeepsItsNamespaceInErrCode() =>
        Assert.Equal("urn:app E01", T.Out(Head + "<xsl:template match=\"/\"><xsl:try><xsl:sequence select=\"error(QName('urn:app', 'app:E01'))\"/>" +
            "<xsl:catch><xsl:value-of select=\"namespace-uri-from-QName($err:code), local-name-from-QName($err:code)\"/></xsl:catch></xsl:try></xsl:template></xsl:stylesheet>"));

    [Fact]
    public void CF1_ACodeInTheWrongNamespace_IsNotMatched() => Assert.Equal("other", Catch("err:E01"));

    [Fact]
    public void CF1_StandardCodes_StillMatchTheErrNamespace() => Assert.Equal("caught", Catch("err:FORG0001", "xs:integer('x')"));
}
