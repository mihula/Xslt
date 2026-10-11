using Xslt.XPath.Xdm;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Templates;

public class CallTemplateTests
{
    [Fact]
    public void CallTemplate_RunsTheNamedTemplateWithTheCurrentFocus() =>
        Assert.Equal("[doc]", T.Out(T.Sheet(
            "<xsl:template match=\"/doc\">[<xsl:call-template name=\"n\"/>]</xsl:template>" +
            "<xsl:template name=\"n\"><xsl:value-of select=\"name()\"/></xsl:template>")));

    [Fact]
    public void CallTemplate_PassesParametersAndAppliesDefaults() =>
        Assert.Equal("a=1,b=dflt", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"a\" select=\"1\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:param name=\"a\"/><xsl:param name=\"b\" select=\"'dflt'\"/>a=<xsl:value-of select=\"$a\"/>,b=<xsl:value-of select=\"$b\"/></xsl:template>")));

    [Fact]
    public void CallTemplate_WithParamContent() =>
        Assert.Equal("<x/>", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"p\"><x/></xsl:with-param></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:param name=\"p\"/><xsl:copy-of select=\"$p/*\"/></xsl:template>")));

    [Fact]
    public void CallTemplate_Recursion() =>
        Assert.Equal("120", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"fact\"><xsl:with-param name=\"n\" select=\"5\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"fact\"><xsl:param name=\"n\"/><xsl:param name=\"acc\" select=\"1\"/>" +
            "<xsl:choose><xsl:when test=\"$n le 1\"><xsl:value-of select=\"$acc\"/></xsl:when>" +
            "<xsl:otherwise><xsl:call-template name=\"fact\"><xsl:with-param name=\"n\" select=\"$n - 1\"/><xsl:with-param name=\"acc\" select=\"$acc * $n\"/></xsl:call-template></xsl:otherwise></xsl:choose></xsl:template>")));

    [Fact]
    public void CallTemplate_DeepRecursionDoesNotOverflow() =>
        Assert.Equal("5000", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"count\"/></xsl:template>" +
            "<xsl:template name=\"count\"><xsl:param name=\"n\" select=\"0\"/><xsl:choose><xsl:when test=\"$n = 5000\"><xsl:value-of select=\"$n\"/></xsl:when>" +
            "<xsl:otherwise><xsl:call-template name=\"count\"><xsl:with-param name=\"n\" select=\"$n + 1\"/></xsl:call-template></xsl:otherwise></xsl:choose></xsl:template>"), options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }));

    [Fact]
    public void CallTemplate_UnknownTemplate_IsXTSE0650() =>
        Assert.Equal("XTSE0650", T.CodeOfBody("<xsl:call-template name=\"nope\"/>"));

    [Fact]
    public void CallTemplate_UndeclaredParameter_IsXTSE0680() =>
        Assert.Equal("XTSE0680", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"zz\" select=\"1\"/></xsl:call-template></xsl:template><xsl:template name=\"n\"/>")));

    [Fact]
    public void CallTemplate_DuplicateWithParam_IsXTSE0670() =>
        Assert.Equal("XTSE0670", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"><xsl:with-param name=\"a\" select=\"1\"/><xsl:with-param name=\"a\" select=\"2\"/></xsl:call-template></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:param name=\"a\"/></xsl:template>")));

    [Fact]
    public void CallTemplate_MissingRequiredParameter_IsStaticXTSE0690() =>
        Assert.Equal("XTSE0690", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\"/></xsl:template><xsl:template name=\"n\"><xsl:param name=\"a\" required=\"yes\"/></xsl:template>")));

    [Fact]
    public void ApplyTemplates_MissingRequiredParameter_IsXTDE0700() =>
        Assert.Equal("XTDE0700", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"a\" required=\"yes\"/></xsl:template>")));

    [Fact]
    public void CallTemplate_OtherChildElement_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:call-template name=\"n\">x</xsl:call-template></xsl:template><xsl:template name=\"n\"/>")));

    [Fact]
    public void NamedTemplate_CanAlsoHaveAMatchPattern() =>
        Assert.Equal("via-match|via-name", T.Out(T.Sheet(
            "<xsl:template match=\"/doc\" name=\"both\">via-<xsl:choose><xsl:when test=\"self::doc\">match</xsl:when><xsl:otherwise>name</xsl:otherwise></xsl:choose></xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"/>|<xsl:call-template name=\"both\"/></xsl:template>")));

    [Fact]
    public void InitialTemplate_CallsNamedTemplateWithGlobalParameters()
    {
        string xsl = T.Sheet("<xsl:param name=\"p\" select=\"'d'\"/><xsl:template name=\"main\">p=<xsl:value-of select=\"$p\"/></xsl:template>");
        var t = T.Compile(xsl).CreateTransformation();
        t.InitialTemplate = new QName("", "main");
        t.Parameters[new QName("", "p")] = XsString.Of("v");
        var r = t.Transform();
        Assert.Equal("p=v", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }
}
