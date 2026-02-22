namespace Xslt.Transform.Tests.Variables;

/// <summary>Nodes constructed by a sequence constructor are parentless roots of their own trees.</summary>
public class ParentlessNodeTests
{
    private static string Seq(string expr) =>
        T.Do($"<xsl:variable name=\"x\" as=\"node()*\"><a><b/></a>text<!--c--></xsl:variable><xsl:value-of select=\"{expr}\"/>");

    [Fact] public void ConstructedElementHasNoParent() => Assert.Equal("true", Seq("empty($x[1]/parent::node())"));
    [Fact] public void RootOfConstructedElementIsItself() => Assert.Equal("true", Seq("root($x[1]) is $x[1]"));
    [Fact] public void RootOfDescendantIsTheConstructedElement() => Assert.Equal("true", Seq("root($x[1]/b) is $x[1]"));
    [Fact] public void ConstructedTextAndCommentHaveNoParent() => Assert.Equal("true true", Seq("empty($x[2]/parent::node()), empty($x[3]/parent::node())"));

    [Fact]
    public void AbsolutePathOnParentlessElementIsDynamicError()
    {
        var xsl = T.Body("<xsl:variable name=\"x\" as=\"element()\"><a/></xsl:variable><xsl:value-of select=\"$x/(/)\"/>");
        var ex = Assert.ThrowsAny<Exception>(() => T.Out(xsl));
        Assert.Contains("XPDY0050", ex.ToString());
    }

    [Fact]
    public void PatternSlashDoesNotMatchParentlessElement() =>
        Assert.Equal("[x]", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:variable name=\"x\" as=\"element()\"><bbb/></xsl:variable><xsl:apply-templates select=\"$x\"/></xsl:template>" +
            "<xsl:template match=\"/bbb\" priority=\"5\">[wrong]</xsl:template><xsl:template match=\"bbb\">[x]</xsl:template>")));

    [Fact]
    public void FreeStandingAttributeHasNoParent() =>
        Assert.Equal("true", T.Do("<xsl:variable name=\"a\" as=\"attribute()\"><xsl:attribute name=\"n\">v</xsl:attribute></xsl:variable><xsl:value-of select=\"empty($a/parent::node())\"/>"));
}
