namespace Xslt.Transform.Tests.Static;

/// <summary>XSLT 2.0 sections 3.8 and 3.9: backwards-compatible and forwards-compatible behavior (two independent flags).</summary>
public class CompatibilityTests
{
    private static string Stylesheet(string version, string content, string attrs = "") =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" xmlns:ext=\"urn:ext\" exclude-result-prefixes=\"ext\" {attrs}>{content}</xsl:stylesheet>";

    private const string Items = "<doc><i>1</i><i>2</i><i>3</i></doc>";

    // ------------------------------------------------------------------ backwards-compatible behavior

    [Fact]
    public void ValueOf_FirstItemOnly_InBackwardsCompatibleMode() =>
        Assert.Equal("1", T.Out(Stylesheet("1.0", "<xsl:template match=\"/\"><xsl:value-of select=\"/doc/i\"/></xsl:template>"), Items));

    [Fact]
    public void ValueOf_AllItems_In20Mode() =>
        Assert.Equal("1 2 3", T.Out(Stylesheet("2.0", "<xsl:template match=\"/\"><xsl:value-of select=\"/doc/i\"/></xsl:template>"), Items));

    [Fact]
    public void ValueOf_SeparatorSwitchesTheFirstItemRuleOff() =>
        Assert.Equal("1,2,3", T.Out(Stylesheet("1.0", "<xsl:template match=\"/\"><xsl:value-of select=\"/doc/i\" separator=\",\"/></xsl:template>"), Items));

    [Fact]
    public void AttributeValueTemplate_FirstItemOnly_InBackwardsCompatibleMode() =>
        Assert.Equal("<e v=\"1\"/>", T.Out(Stylesheet("1.0", "<xsl:template match=\"/\"><e v=\"{/doc/i}\"/></xsl:template>"), Items));

    [Fact]
    public void AttributeValueTemplate_AllItems_In20Mode() =>
        Assert.Equal("<e v=\"1 2 3\"/>", T.Out(Stylesheet("2.0", "<xsl:template match=\"/\"><e v=\"{/doc/i}\"/></xsl:template>"), Items));

    [Fact]
    public void VersionOnAnInnerElementEnablesTheModeForThatSubtreeOnly() =>
        Assert.Equal("[1][1 2 3]", T.Out(Stylesheet("2.0",
            "<xsl:template match=\"/\">[<xsl:value-of select=\"/doc/i\" version=\"1.0\"/>][<xsl:value-of select=\"/doc/i\"/>]</xsl:template>"), Items));

    [Fact]
    public void Version20OnAnInnerElementDisablesTheModeAgain() =>
        Assert.Equal("[1 2 3]", T.Out(Stylesheet("1.0",
            "<xsl:template match=\"/\">[<xsl:value-of select=\"/doc/i\" version=\"2.0\"/>]</xsl:template>"), Items));

    [Fact]
    public void LiteralResultElementUsesXslVersion() =>
        Assert.Equal("<r><a>1</a><b>1 2 3</b></r>", T.Out(Stylesheet("2.0",
            "<xsl:template match=\"/\"><r><a xsl:version=\"1.0\"><xsl:value-of select=\"/doc/i\"/></a><b><xsl:value-of select=\"/doc/i\"/></b></r></xsl:template>"), Items));

    [Fact]
    public void XPathComparisonRulesFollowTheMode()
    {
        // In compatibility mode a string is compared with a number as numbers; in 2.0 mode that is a type error.
        string test = "<xsl:template match=\"/\"><xsl:value-of select=\"'1.0' = 1\"/></xsl:template>";
        Assert.Equal("true", T.Out(Stylesheet("1.0", test)));
        Assert.Equal("XPTY0004", T.Code(Stylesheet("2.0", test)));
    }

    [Fact]
    public void XsltOutputVersionIsNotACompatibilityVersion() =>
        Assert.Equal("1 2 3", T.Out(Stylesheet("2.0",
            "<xsl:output version=\"1.0\"/><xsl:template match=\"/\"><xsl:value-of select=\"/doc/i\"/></xsl:template>"), Items));

    [Fact]
    public void UnknownFunction_IsOnlyAnErrorWhenEvaluated_InBackwardsCompatibleMode()
    {
        string sheet = Stylesheet("1.0",
            "<xsl:template match=\"/\"><xsl:if test=\"false()\"><xsl:value-of select=\"ext:fancy(1)\"/></xsl:if>ok</xsl:template>");
        Assert.Equal("ok", T.Out(sheet));
    }

    [Fact]
    public void UnknownFunction_Evaluated_IsXTDE1425() =>
        Assert.Equal("XTDE1425", T.Code(Stylesheet("1.0", "<xsl:template match=\"/\"><xsl:value-of select=\"ext:fancy(1)\"/></xsl:template>")));

    [Fact]
    public void UnknownFunction_In20Mode_IsAStaticError() =>
        Assert.Equal("XPST0017", T.Code(Stylesheet("2.0", "<xsl:template match=\"/\"><xsl:if test=\"false()\"><xsl:value-of select=\"ext:fancy(1)\"/></xsl:if></xsl:template>")));

    [Fact]
    public void UnknownFunctionInTheStandardNamespace_IsAlwaysAStaticError() =>
        Assert.Equal("XPST0017", T.Code(Stylesheet("1.0", "<xsl:template match=\"/\"><xsl:value-of select=\"nonsense(1)\"/></xsl:template>")));

    [Fact]
    public void SeveralUnknownFunctionsInOneExpression() =>
        Assert.Equal("ok", T.Out(Stylesheet("1.0",
            "<xsl:template match=\"/\"><xsl:if test=\"false()\"><xsl:value-of select=\"ext:a(1) + ext:b(2) + ext:a(3, 4)\"/></xsl:if>ok</xsl:template>")));

    [Fact]
    public void CallTemplate_UndeclaredParameter_IsIgnoredInBackwardsCompatibleMode() =>
        Assert.Equal("ok", T.Out(Stylesheet("1.0",
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"unwanted\" select=\"1\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\">ok</xsl:template>")));

    [Fact]
    public void CallTemplate_UndeclaredParameter_Is_XTSE0680_In20Mode() =>
        Assert.Equal("XTSE0680", T.Code(Stylesheet("2.0",
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"unwanted\" select=\"1\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\">ok</xsl:template>")));

    // ------------------------------------------------------------------ forwards-compatible behavior

    [Fact]
    public void UnknownTopLevelElementIsIgnored() =>
        Assert.Equal("ok", T.Out(Stylesheet("4.0", "<xsl:future-declaration a=\"1\"><xsl:template/></xsl:future-declaration><xsl:template match=\"/\">ok</xsl:template>")));

    [Fact]
    public void UnknownTopLevelElement_In20Mode_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(Stylesheet("2.0", "<xsl:future-declaration/><xsl:template match=\"/\">ok</xsl:template>")));

    [Fact]
    public void KnownInstructionAtTopLevelIsIgnored_InForwardsMode() =>
        Assert.Equal("ok", T.Out(Stylesheet("4.0", "<xsl:value-of select=\"1\"/><xsl:template match=\"/\">ok</xsl:template>")));

    [Fact]
    public void UnknownAttributeIsIgnored() =>
        Assert.Equal("ok", T.Out(Stylesheet("4.0", "<xsl:template match=\"/\" future=\"x\" xsl:another=\"y\"><xsl:value-of select=\"'ok'\" bogus=\"1\"/></xsl:template>")));

    [Fact]
    public void UnknownAttribute_In20Mode_IsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(Stylesheet("2.0", "<xsl:template match=\"/\" future=\"x\">ok</xsl:template>")));

    [Fact]
    public void UnknownInstructionWithFallback_EvaluatesTheFallbackOnly() =>
        Assert.Equal("<r>one</r>", T.Out(Stylesheet("4.0",
            "<xsl:template match=\"/\"><r><xsl:future-instruction a=\"1\"><sibling/><xsl:fallback>one</xsl:fallback></xsl:future-instruction></r></xsl:template>")));

    [Fact]
    public void UnknownInstructionWithSeveralFallbacks_ConcatenatesThem() =>
        Assert.Equal("<r>onetwo</r>", T.Out(Stylesheet("4.0",
            "<xsl:template match=\"/\"><r><xsl:future><xsl:fallback>one</xsl:fallback><xsl:fallback>two</xsl:fallback></xsl:future></r></xsl:template>")));

    [Fact]
    public void UnknownInstructionWithoutFallback_IsXTSE0010_EvenInForwardsMode() =>
        Assert.Equal("XTSE0010", T.Code(Stylesheet("4.0", "<xsl:template match=\"/\"><xsl:future/></xsl:template>")));

    [Fact]
    public void UnknownInstruction_In20Mode_IsXTSE0010_EvenWithFallback() =>
        Assert.Equal("XTSE0010", T.Code(Stylesheet("2.0", "<xsl:template match=\"/\"><xsl:future><xsl:fallback>x</xsl:fallback></xsl:future></xsl:template>")));

    [Fact]
    public void ForwardsMode_DoesNotEnableXPathCompatibilityMode()
    {
        string test = "<xsl:template match=\"/\"><xsl:value-of select=\"'1.0' = 1\"/></xsl:template>";
        Assert.Equal("XPTY0004", T.Code(Stylesheet("4.0", test)));
    }

    [Fact]
    public void BackwardsAndForwardsFlagsAreIndependent() =>
        // Inside a 3.0 stylesheet a version="1.0" element is backwards-compatible and no longer forwards-compatible.
        Assert.Equal("XTSE0090", T.Code(Stylesheet("4.0", "<xsl:template match=\"/\"><xsl:value-of select=\"1\" version=\"1.0\" bogus=\"x\"/></xsl:template>")));

    [Fact]
    public void XslFallbackEvaluatedAsAnOrdinaryInstructionDoesNothing() =>
        Assert.Equal("ok", T.Out(Stylesheet("2.0", "<xsl:template match=\"/\">ok<xsl:fallback>never</xsl:fallback></xsl:template>")));

    [Theory]
    [InlineData("abc")]
    [InlineData("2.0e3")]
    [InlineData("")]
    public void InvalidVersion_IsXTSE0110(string version) =>
        Assert.Equal("XTSE0110", T.Code(Stylesheet(version, "<xsl:template match=\"/\">x</xsl:template>")));

    // ------------------------------------------------------------------ extension instructions

    [Fact]
    public void ExtensionInstructionWithFallback_UsesTheFallback() =>
        Assert.Equal("<r>fell back</r>", T.Out(Stylesheet("2.0",
            "<xsl:template match=\"/\"><r><ext:magic><xsl:fallback>fell back</xsl:fallback></ext:magic></r></xsl:template>",
            "extension-element-prefixes=\"ext\"")));

    [Fact]
    public void ExtensionInstructionWithoutFallback_IsXTDE1450_WhenEvaluated() =>
        Assert.Equal("XTDE1450", T.Code(Stylesheet("2.0",
            "<xsl:template match=\"/\"><ext:magic/></xsl:template>", "extension-element-prefixes=\"ext\"")));

    [Fact]
    public void ExtensionInstructionWithoutFallback_IsNotAnErrorWhenNotEvaluated() =>
        Assert.Equal("ok", T.Out(Stylesheet("2.0",
            "<xsl:template match=\"/\"><xsl:if test=\"false()\"><ext:magic/></xsl:if>ok</xsl:template>", "extension-element-prefixes=\"ext\"")));

    [Fact]
    public void ElementsOfAnExtensionNamespace_AreNotLiteralResultElements() =>
        Assert.Equal("XTDE1450", T.Code(Stylesheet("2.0", "<xsl:template match=\"/\"><r><ext:x/></r></xsl:template>", "extension-element-prefixes=\"ext\"")));

    [Fact]
    public void WithoutExtensionDeclaration_TheElementIsLiteral() =>
        Assert.Equal("<r><ext:x xmlns:ext=\"urn:ext\"/></r>", T.Out(Stylesheet("2.0", "<xsl:template match=\"/\"><r><ext:x/></r></xsl:template>")));

    [Fact]
    public void ExtensionPrefixWithoutBinding_IsXTSE1430() =>
        Assert.Equal("XTSE1430", T.Code(Stylesheet("2.0", "<xsl:template match=\"/\">x</xsl:template>", "extension-element-prefixes=\"nope\"")));
}
