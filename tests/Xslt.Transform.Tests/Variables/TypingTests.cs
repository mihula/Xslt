using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Variables;

public class TypingTests
{
    private const string My = "xmlns:my=\"urn:my\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"my xs\"";

    // ---------------------------------------------------------------- as on variables

    [Fact]
    public void Variable_AsConvertsUntypedToDeclaredType() =>
        Assert.Equal("true", T.Do("<xsl:variable name=\"v\" as=\"xs:integer\"><xsl:value-of select=\"'5'\"/></xsl:variable><xsl:value-of select=\"$v instance of xs:integer\"/>", attrs: My));

    [Fact]
    public void Variable_AsPromotesIntegerToDouble() =>
        Assert.Equal("true", T.Do("<xsl:variable name=\"v\" as=\"xs:double\" select=\"1\"/><xsl:value-of select=\"$v instance of xs:double\"/>", attrs: My));

    [Fact]
    public void Variable_AsMismatchIsXTTE0570() =>
        Assert.Equal("XTTE0570", T.CodeOfBody("<xsl:variable name=\"v\" as=\"xs:integer\" select=\"'abc'\"/>x"));

    [Fact]
    public void Variable_AsWithoutContentIsTheEmptySequence() =>
        Assert.Equal("0", T.Do("<xsl:variable name=\"v\" as=\"xs:string*\"/><xsl:value-of select=\"count($v)\"/>", attrs: My));

    [Fact]
    public void Variable_AsRequiredTypeWithoutContentIsXTTE0570() =>
        Assert.Equal("XTTE0570", T.CodeOfBody("<xsl:variable name=\"v\" as=\"xs:string\"/>x"));

    [Fact]
    public void Variable_AsWithContentIsASequenceNotATree() =>
        Assert.Equal("a,b", T.Do("<xsl:variable name=\"v\" as=\"item()*\"><xsl:sequence select=\"'a'\"/><xsl:sequence select=\"'b'\"/></xsl:variable><xsl:value-of select=\"$v\" separator=\",\"/>"));

    [Fact]
    public void Variable_ZeroLengthTextNodeSurvivesInASequence() =>
        Assert.Equal("3", T.Do("<xsl:variable name=\"v\" as=\"item()*\"><xsl:text/><xsl:value-of select=\"''\"/><xsl:text/></xsl:variable><xsl:value-of select=\"count($v)\"/>"));

    [Fact]
    public void Variable_CardinalityIsChecked() =>
        Assert.Equal("XTTE0570", T.CodeOfBody("<xsl:variable name=\"v\" as=\"text()\"><xsl:text>a</xsl:text><xsl:text>b</xsl:text></xsl:variable>x"));

    [Fact]
    public void Variable_UnknownTypeIsAStaticError() =>
        Assert.Equal("XPST0051", T.CodeOfBody("<xsl:variable name=\"v\" as=\"xs:nonsense\" select=\"1\"/>x"));

    [Fact]
    public void GlobalVariable_AsIsEnforced() =>
        Assert.Equal("XTTE0570", T.Code(T.Sheet("<xsl:variable name=\"g\" as=\"xs:integer\" select=\"'x'\"/><xsl:template match=\"/\"><xsl:value-of select=\"$g\"/></xsl:template>", My)));

    // ---------------------------------------------------------------- parameters

    [Fact]
    public void WithParam_AsMismatchIsXTTE0590() =>
        Assert.Equal("XTTE0590", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:call-template name=\"t\"><xsl:with-param name=\"p\" select=\"'x'\" as=\"xs:integer\"/></xsl:call-template></xsl:template><xsl:template name=\"t\"><xsl:param name=\"p\"/></xsl:template>", My)));

    [Fact]
    public void TemplateParam_AsConvertsTheSuppliedValue() =>
        Assert.Equal("true", T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:call-template name=\"t\"><xsl:with-param name=\"p\" select=\"/doc\"/></xsl:call-template></xsl:template><xsl:template name=\"t\"><xsl:param name=\"p\" as=\"xs:integer\"/><xsl:value-of select=\"$p instance of xs:integer\"/></xsl:template>", My), "<doc>5</doc>"));

    [Fact]
    public void TemplateParam_SuppliedValueOfWrongTypeIsXTTE0590() =>
        Assert.Equal("XTTE0590", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:call-template name=\"t\"><xsl:with-param name=\"p\" select=\"'x'\"/></xsl:call-template></xsl:template><xsl:template name=\"t\"><xsl:param name=\"p\" as=\"xs:integer\"/></xsl:template>", My)));

    [Fact]
    public void GlobalParam_HostValueIsConverted()
    {
        string xsl = T.Sheet("<xsl:param name=\"g\" as=\"xs:integer\"/><xsl:template match=\"/\"><xsl:value-of select=\"$g + 1\"/></xsl:template>", My);
        Assert.Equal("6", T.Out(xsl, setup: t => t.Parameters[new QName("", "g")] = new XsUntypedAtomic("5")));
        Assert.Equal("XTTE0590", T.Code(xsl, setup: t => t.Parameters[new QName("", "g")] = new XsString("x")));
    }

    [Fact]
    public void RequiredParamWithDefaultIsStaticError() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:param name=\"p\" required=\"yes\" select=\"1\"/></xsl:template>")));

    [Fact]
    public void Template_AsResultIsChecked()
    {
        Assert.Equal("XTTE0505", T.Code(T.Sheet("<xsl:template match=\"/\" as=\"xs:integer\">abc</xsl:template>", My)));
        Assert.Equal("5", T.Out(T.Sheet("<xsl:template match=\"/\" as=\"xs:integer\"><xsl:sequence select=\"5\"/></xsl:template>", My)));
    }

    // ---------------------------------------------------------------- tunnel parameters

    private const string Tunnel =
        "<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"><xsl:with-param name=\"t\" select=\"'T'\" tunnel=\"yes\"/><xsl:with-param name=\"o\" select=\"'O'\"/></xsl:apply-templates></xsl:template>" +
        "<xsl:template match=\"doc\"><xsl:param name=\"o\" select=\"'none'\"/><xsl:value-of select=\"$o\"/><xsl:apply-templates select=\"*\"/></xsl:template>" +
        "<xsl:template match=\"e\"><xsl:param name=\"t\" tunnel=\"yes\" select=\"'default'\"/><xsl:param name=\"o\" select=\"'none'\"/>|<xsl:value-of select=\"$t\"/>|<xsl:value-of select=\"$o\"/></xsl:template>";

    [Fact]
    public void Tunnel_PassesThroughIntermediateTemplates() =>
        Assert.Equal("O|T|none", T.Out(T.Sheet(Tunnel), "<doc><e/></doc>"));

    [Fact]
    public void Tunnel_WithParamOverridesForCalleesOnly()
    {
        string xsl = T.Sheet(Tunnel + "<xsl:template match=\"x\"><xsl:apply-templates select=\"e\"><xsl:with-param name=\"t\" select=\"'X'\" tunnel=\"yes\"/></xsl:apply-templates>/<xsl:apply-templates select=\"e\"/></xsl:template>");
        Assert.Equal("O|T|none", T.Out(xsl, "<doc><e/></doc>"));
        Assert.Equal("O|X|none/|T|none", T.Out(xsl.Replace("select=\"*\"", "select=\"x\""), "<doc><x><e/></x></doc>"));
    }

    [Fact]
    public void Tunnel_RequiredMissingIsXTDE0700() =>
        Assert.Equal("XTDE0700", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"t\" tunnel=\"yes\" required=\"yes\"/></xsl:template>")));

    [Fact]
    public void Tunnel_ExemptFromCallTemplateParameterChecks()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><xsl:call-template name=\"t\"><xsl:with-param name=\"extra\" select=\"1\" tunnel=\"yes\"/></xsl:call-template></xsl:template><xsl:template name=\"t\"><xsl:param name=\"r\" tunnel=\"yes\" required=\"yes\"/>ok</xsl:template>");
        Assert.Equal("ok", T.Out(xsl, setup: t => t.TunnelParameters[new QName("", "r")] = new XsString("v")));
    }

    [Fact]
    public void Tunnel_InitialTunnelParametersAreVisible()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><xsl:param name=\"t\" tunnel=\"yes\"/><xsl:value-of select=\"$t\"/></xsl:template>");
        Assert.Equal("init", T.Out(xsl, setup: t => t.TunnelParameters[new QName("", "t")] = new XsString("init")));
    }

    [Fact]
    public void Tunnel_NotVisibleInsideFunctions()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"doc\"><xsl:with-param name=\"t\" select=\"1\" tunnel=\"yes\"/></xsl:apply-templates></xsl:template>" +
            "<xsl:function name=\"my:f\"><xsl:apply-templates select=\"$doc\"/></xsl:function>" +
            "<xsl:variable name=\"doc\" select=\"/doc\"/>" +
            "<xsl:template match=\"doc\"><xsl:param name=\"t\" tunnel=\"yes\" select=\"'none'\"/><xsl:value-of select=\"$t\"/><xsl:value-of select=\"my:g()\"/></xsl:template>" +
            "<xsl:function name=\"my:g\"><xsl:apply-templates select=\"$doc/e\" mode=\"m\"/></xsl:function>" +
            "<xsl:template match=\"e\" mode=\"m\"><xsl:param name=\"t\" tunnel=\"yes\" select=\"'none'\"/><xsl:value-of select=\"$t\"/></xsl:template>", My);
        Assert.Equal("1none", T.Out(xsl, "<doc><e/></doc>"));
    }

    // ---------------------------------------------------------------- built-in rules pass parameters on

    [Fact]
    public void BuiltInRulesPassParametersOn() =>
        Assert.Equal("P", T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates><xsl:with-param name=\"p\" select=\"'P'\"/></xsl:apply-templates></xsl:template><xsl:template match=\"e\"><xsl:param name=\"p\"/><xsl:value-of select=\"$p\"/></xsl:template>"), "<doc><e/></doc>"));
}
