using Xslt.Transform.Static;

namespace Xslt.Transform.Tests.Conformance;

/// <summary>
/// The processor mode decides which XSLT elements and attributes exist (docs/xslt3-plan.md, decision 1): in XSLT 2.0 mode an
/// XSLT 3.0-only element is XTSE0010 and an XSLT 3.0-only attribute XTSE0090; nothing 3.0 may start to be accepted there.
/// XPath 3.x syntax in 2.0 mode (<c>||</c>, <c>!</c>, maps) is a later step: it needs the XPath language level of work package X0.
/// </summary>
public class VersionModeTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    [Theory]
    [InlineData("<xsl:mode name=\"m\"/>")]
    [InlineData("<xsl:accumulator name=\"a\" initial-value=\"0\"/>")]
    [InlineData("<xsl:global-context-item/>")]
    public void ThreeOnlyDeclaration_Xslt20_IsXTSE0010(string decl) =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet(decl + "<xsl:template match=\"/\">x</xsl:template>"), options: V20));

    [Theory]
    [InlineData("<xsl:iterate select=\"1\"/>")]
    [InlineData("<xsl:try>x</xsl:try>")]
    [InlineData("<xsl:map/>")]
    public void ThreeOnlyInstruction_Xslt20_IsXTSE0010(string insn) =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template match=\"/\">" + insn + "</xsl:template>"), options: V20));

    [Fact]
    public void ThreeOnlyAttributeOnKnownElement_Xslt20_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"1\" expand-text=\"yes\"/></xsl:template>"), options: V20));

    [Fact]
    public void ThreeOnlyOutputAttribute_Xslt20_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet("<xsl:output item-separator=\" \"/><xsl:template match=\"/\">x</xsl:template>"), options: V20));

    [Fact]
    public void HtmlVersion_Xslt20_StaysAccepted() =>
        // Deliberate: W3C tests output-0724 to output-0726 (spec XSLT20+) use it, see XsltSchema.
        Assert.Null(T.Code(T.Sheet("<xsl:output html-version=\"5\"/><xsl:template match=\"/\">x</xsl:template>"), options: V20));

    [Theory]
    [InlineData("<xsl:output html-version=\"5\"/>")]
    [InlineData("<xsl:output item-separator=\" \"/>")]
    public void ThreeOnlyOutputAttribute_Xslt30_IsAccepted(string decl) =>
        Assert.Null(T.Code(T.Sheet(decl + "<xsl:template match=\"/\">x</xsl:template>"), options: V30));

    [Fact]
    public void ElementAvailable_ThreeOnlyElementsAreNotAvailableInXslt20() =>
        Assert.Equal("<r>false</r>", T.Out(T.Sheet("<xsl:template match=\"/\"><r><xsl:value-of select=\"element-available('xsl:iterate')\"/></r></xsl:template>"), options: V20));

    [Fact]
    public void Schema_VersionTaggedRows_AreGatedByMode()
    {
        var d = new Dictionary<string, ElementSpec>();
        var b = new XsltSchema.Builder(d);
        b.E("old", "a ^b", ContentModel.Empty);
        b.E("new", "^c", ContentModel.Empty, since30: true);
        Assert.True(XsltSchema.Known(d["old"].Since, XsltProcessorVersion.Xslt20));
        Assert.False(XsltSchema.Known(d["new"].Since, XsltProcessorVersion.Xslt20));
        Assert.True(XsltSchema.Known(d["new"].Since, XsltProcessorVersion.Xslt30));
        Assert.True(XsltSchema.Known(d["old"].Attributes["a"].Since, XsltProcessorVersion.Xslt20));
        Assert.False(XsltSchema.Known(d["old"].Attributes["b"].Since, XsltProcessorVersion.Xslt20));
        Assert.True(XsltSchema.Known(d["old"].Attributes["b"].Since, XsltProcessorVersion.Xslt30));
    }
}
