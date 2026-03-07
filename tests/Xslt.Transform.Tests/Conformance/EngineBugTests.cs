namespace Xslt.Transform.Tests.Conformance;

/// <summary>Regression tests for engine bugs found by the W3C XSLT suite (named after the suite test).</summary>
public class EngineBugTests
{
    // date-064: a title-case marker cut to one character keeps the capital.
    [Theory]
    [InlineData("[h][PNn,1-1]", "3P")]
    [InlineData("[h][PNn,2-2]", "3Pm")]
    [InlineData("[h][PN,1-1]", "3P")]
    [InlineData("[h][Pn,1-1]", "3p")]
    public void FormatTime_AmPmMarkerWidth(string picture, string expected) =>
        Assert.Equal(expected, T.Do($"<xsl:value-of select=\"format-time(xs:time('15:15:00'), '{picture}', 'en', (), ())\"/>",
            attrs: "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\""));

    // math-3303: round-half-to-even on a double works on its exact value, not on its 15-digit decimal rendering.
    [Theory]
    [InlineData("180.0180e0, 2", "180.02")]
    [InlineData("150.0150e0, 2", "150.01")]
    [InlineData("250.0250e0, 2", "250.03")]
    [InlineData("-250.0250e0, 2", "-250.03")]
    [InlineData("2.5e0", "2")]
    [InlineData("3.5e0", "4")]
    [InlineData("-0.5e0", "-0")]
    [InlineData("250.0e0, -2", "200")]
    [InlineData("150.0e0, -2", "200")]
    [InlineData("1.25e0, 1", "1.2")]
    public void RoundHalfToEven_OnDoubles(string args, string expected) =>
        Assert.Equal(expected, T.Do($"<xsl:value-of select=\"round-half-to-even({args})\"/>"));

    // embedded-stylesheet-001/004: standard attributes on ancestors of an embedded stylesheet module have no effect.
    private const string Embedding =
        "<doc xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\" xmlns:foo=\"urn:foo\" xsl:xpath-default-namespace=\"urn:hal\" xsl:exclude-result-prefixes=\"foo\">" +
        "<xsl:stylesheet version=\"2.0\" id=\"s\"><xsl:template match=\"/\"><out><xsl:copy-of select=\"doc/item\"/></out></xsl:template></xsl:stylesheet>" +
        "<item/></doc>";

    [Fact]
    public void EmbeddedStylesheet_AncestorXpathDefaultNamespaceHasNoEffect()
    {
        var t = T.Compile(Embedding, baseUri: "file:///test/embed.xml#s").CreateTransformation();
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc><item/></doc>").Root;
        var r = t.Transform();
        Assert.Equal("<out xmlns:foo=\"urn:foo\"><item/></out>", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    [Fact]
    public void EmbeddedStylesheet_AncestorExcludeResultPrefixesHasNoEffect()
    {
        string doc = Embedding.Replace("<out>", "<out xmlns:foo=\"urn:foo\">");
        var t = T.Compile(doc, baseUri: "file:///test/embed.xml#s").CreateTransformation();
        t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
        var r = t.Transform();
        Assert.Equal("<out xmlns:foo=\"urn:foo\"/>", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    // choose-0106: untypedAtomic = QName casts the untyped value with the in-scope namespaces of the expression.
    [Fact]
    public void UntypedAtomicComparedWithQName_UsesInScopeNamespacesOfEachExpression() =>
        Assert.Equal("Three", T.Do(
            "<xsl:variable name=\"u\" select=\"xs:untypedAtomic('my:p')\"/><xsl:variable name=\"q\" select=\"QName('urn:3', 'p')\"/>" +
            "<xsl:choose><xsl:when test=\"$u = $q\" xmlns:my=\"urn:1\">One</xsl:when><xsl:when test=\"$u = $q\" xmlns:my=\"urn:2\">Two</xsl:when>" +
            "<xsl:when test=\"$u = $q\" xmlns:my=\"urn:3\">Three</xsl:when><xsl:otherwise>Fail</xsl:otherwise></xsl:choose>",
            attrs: "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\""));
}
