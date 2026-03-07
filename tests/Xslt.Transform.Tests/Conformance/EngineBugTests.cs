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

    // choose-0106: untypedAtomic = QName casts the untyped value with the in-scope namespaces of the expression.
    [Fact]
    public void UntypedAtomicComparedWithQName_UsesInScopeNamespacesOfEachExpression() =>
        Assert.Equal("Three", T.Do(
            "<xsl:variable name=\"u\" select=\"xs:untypedAtomic('my:p')\"/><xsl:variable name=\"q\" select=\"QName('urn:3', 'p')\"/>" +
            "<xsl:choose><xsl:when test=\"$u = $q\" xmlns:my=\"urn:1\">One</xsl:when><xsl:when test=\"$u = $q\" xmlns:my=\"urn:2\">Two</xsl:when>" +
            "<xsl:when test=\"$u = $q\" xmlns:my=\"urn:3\">Three</xsl:when><xsl:otherwise>Fail</xsl:otherwise></xsl:choose>",
            attrs: "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\""));
}
