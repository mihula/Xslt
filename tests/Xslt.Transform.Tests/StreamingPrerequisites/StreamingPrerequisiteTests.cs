using Xslt.XPath.Xdm;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.StreamingPrerequisites;

/// <summary>The engine pieces that streaming tests (run in memory) needed: lax validation, default-validation, xsl:fork, streaming static rules, try rollback.</summary>
public class StreamingPrerequisiteTests
{
    private static readonly XsltCompilerOptions V30 = new() { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string version, string decls) =>
        $"<xsl:stylesheet version=\"{version}\" xmlns:xsl=\"{T.XslNs}\" exclude-result-prefixes=\"f\" xmlns:f=\"urn:f\">{decls}</xsl:stylesheet>";

    private static string? Code(string decls, XsltCompilerOptions? o = null)
    {
        try { T.Run(Sheet("3.0", decls), "<a/>", options: o ?? V30).Serialize(); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private static string Out(string decls) => T.Out(Sheet("3.0", decls), "<a/>", options: V30);

    [Fact]
    public void DocumentLax_IsAcceptedAs30Strip_ButStaysXTSE1660In20Mode()
    {
        const string t = "<xsl:template match=\"/\"><xsl:variable name=\"d\"><xsl:document validation=\"lax\"><x/></xsl:document></xsl:variable><xsl:sequence select=\"name($d/*)\"/></xsl:template>";
        Assert.Equal("x", Out(t));
        Assert.Equal("XTSE1660", Code(t, V20) is { } c ? c : "none");
    }

    [Fact]
    public void DocumentStrict_IsStillXTSE1660() =>
        Assert.Equal("XTSE1660", Code("<xsl:template match=\"/\"><xsl:document validation=\"strict\"><x/></xsl:document></xsl:template>"));

    [Fact]
    public void DefaultValidationAttribute_IsAStandardAttributeOnALiteralResultElement() =>
        Assert.Equal("<r/>", Out("<xsl:template match=\"/\"><r xsl:default-validation=\"strip\"/></xsl:template>"));

    [Fact]
    public void ForkSequenceBranches_KeepResultDocumentInFinalOutputState() =>
        Assert.Equal("<o>1</o>", Out(
            "<xsl:template match=\"/\"><o><xsl:fork><xsl:sequence><xsl:result-document href=\"x.xml\"><z/></xsl:result-document></xsl:sequence>" +
            "<xsl:sequence>1</xsl:sequence></xsl:fork></o></xsl:template>"));

    [Fact]
    public void StreamableAttributeSet_MayNotUseANonStreamableOne() =>
        Assert.Equal("XTSE0730", Code(
            "<xsl:attribute-set name=\"a\" streamable=\"yes\" use-attribute-sets=\"b\"><xsl:attribute name=\"x\">1</xsl:attribute></xsl:attribute-set>" +
            "<xsl:attribute-set name=\"b\"><xsl:attribute name=\"y\">1</xsl:attribute></xsl:attribute-set><xsl:template match=\"/\"><o/></xsl:template>"));

    [Fact]
    public void StreamableAttributeSet_UsingStreamableOnes_IsFine() =>
        Assert.Null(Code(
            "<xsl:attribute-set name=\"a\" streamable=\"yes\" use-attribute-sets=\"b\"><xsl:attribute name=\"x\">1</xsl:attribute></xsl:attribute-set>" +
            "<xsl:attribute-set name=\"b\" streamable=\"yes\"><xsl:attribute name=\"y\">1</xsl:attribute></xsl:attribute-set><xsl:template match=\"/\"><o/></xsl:template>"));

    [Fact]
    public void FunctionWithStreamabilityCategoryNeedsAParameter() =>
        Assert.Equal("XTSE3155", Code("<xsl:function name=\"f:g\" streamability=\"shallow-descent\"><xsl:sequence select=\"1\"/></xsl:function><xsl:template match=\"/\"><o/></xsl:template>"));

    [Fact]
    public void TryCatchesAFunctionItemInElementContentAndRollsBack() =>
        Assert.Equal("<o>caught</o>", Out(
            "<xsl:template match=\"/\"><o><xsl:try><a><xsl:sequence select=\"1, false#0\"/></a><xsl:catch errors=\"*:XTDE0450\">caught</xsl:catch></xsl:try></o></xsl:template>"));

    [Fact]
    public void CurrentGroupingKey_IsAbsentInATemplateWithContextItemAbsent() =>
        Assert.Equal("XTDE1071", Code(
            "<xsl:template match=\"/\"><xsl:for-each-group select=\"(1,2)\" group-by=\".\"><xsl:call-template name=\"n\"/></xsl:for-each-group></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:context-item use=\"absent\"/><xsl:sequence select=\"current-grouping-key()\"/></xsl:template>"));
}
