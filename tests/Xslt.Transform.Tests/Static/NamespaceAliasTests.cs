namespace Xslt.Transform.Tests.Static;

/// <summary>XSLT 2.0 section 11.1.4: xsl:namespace-alias.</summary>
public class NamespaceAliasTests
{
    private static string Sheet(string content) =>
        $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:axsl=\"urn:alias\" xmlns:fo=\"urn:fo\" xmlns:out=\"urn:out\" exclude-result-prefixes=\"fo out\">{content}</xsl:stylesheet>";

    [Fact]
    public void LiteralNamespaceIsReplacedByTheTargetNamespaceAndPrefix() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\"/>", T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><axsl:e/></xsl:template>")));

    [Fact]
    public void AttributesInTheLiteralNamespaceAreAliasedToo() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\" out:a=\"1\"/>", T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><axsl:e axsl:a=\"1\"/></xsl:template>")));

    [Fact]
    public void UnprefixedAttributesAreNotAliased() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\" a=\"1\"/>", T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><axsl:e a=\"1\"/></xsl:template>")));

    [Fact]
    public void TheLiteralNamespaceNodeIsNotCopied()
    {
        string result = T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><axsl:e/></xsl:template>"));
        Assert.DoesNotContain("urn:alias", result);
    }

    [Fact]
    public void GeneratingAStylesheet() =>
        Assert.Equal("<xsl:stylesheet xmlns:xsl=\"" + T.XslNs + "\" version=\"2.0\"><xsl:template match=\"/\"/></xsl:stylesheet>", T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"xsl\"/>" +
            "<xsl:template match=\"/\"><axsl:stylesheet version=\"2.0\"><axsl:template match=\"/\"/></axsl:stylesheet></xsl:template>")));

    [Fact]
    public void DefaultNamespaceCanBeTheLiteralNamespace() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\"/>", T.Out(
            $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:out=\"urn:out\" xmlns=\"urn:default\">" +
            "<xsl:namespace-alias stylesheet-prefix=\"#default\" result-prefix=\"out\"/><xsl:template match=\"/\"><e/></xsl:template></xsl:stylesheet>"));

    [Fact]
    public void NoDefaultNamespaceMeansTheNullNamespace() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\"/>", T.Out(
            $"<xsl:stylesheet version=\"2.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:out=\"urn:out\">" +
            "<xsl:namespace-alias stylesheet-prefix=\"#default\" result-prefix=\"out\"/><xsl:template match=\"/\"><e/></xsl:template></xsl:stylesheet>"));

    [Fact]
    public void ElementsGeneratedByXslElementAreNotAliased() =>
        Assert.Equal("<e xmlns=\"urn:alias\"/>", T.Out(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><xsl:element name=\"e\" namespace=\"urn:alias\"/></xsl:template>")));

    [Fact]
    public void DeclarationAfterTheTemplateStillApplies() =>
        Assert.Equal("<out:e xmlns:out=\"urn:out\"/>", T.Out(Sheet(
            "<xsl:template match=\"/\"><axsl:e/></xsl:template><xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/>")));

    [Fact]
    public void ConflictingTargetsAtTheSamePrecedence_IsXTSE0810() =>
        Assert.Equal("XTSE0810", T.Code(Sheet(
            "<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"fo\"/>")));

    [Fact]
    public void HigherImportPrecedenceWins()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/imported.xsl"] = Sheet("<xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"fo\"/>"),
        };
        string main = Sheet(
            "<xsl:import href=\"imported.xsl\"/><xsl:namespace-alias stylesheet-prefix=\"axsl\" result-prefix=\"out\"/><xsl:template match=\"/\"><axsl:e/></xsl:template>");
        Assert.Equal("<out:e xmlns:out=\"urn:out\"/>", T.Out(main, options: T.Resolver(files)));
    }

    [Fact]
    public void UnboundPrefix_IsXTSE0812() =>
        Assert.Equal("XTSE0812", T.Code(Sheet("<xsl:namespace-alias stylesheet-prefix=\"nope\" result-prefix=\"out\"/>")));
}
