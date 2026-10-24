using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.S5b;

/// <summary>Work package S5b: xsl:evaluate (dynamic XPath).</summary>
public class EvaluateTests
{
    private static readonly XsltCompilerOptions V30 = new() { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string body, string decls = "", string attrs = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\" {attrs}>{decls}" +
        $"<xsl:template match=\"/\"><r>{body}</r></xsl:template></xsl:stylesheet>";

    private static string Out(string body, string decls = "", string xml = "<doc><a n='1'/><a n='2'/></doc>", string attrs = "") =>
        T.Out(Sheet(body, decls, attrs), xml, options: V30);

    private static string? Code(string body, string decls = "", string xml = "<doc><a n='1'/><a n='2'/></doc>") =>
        T.Code(Sheet(body, decls), xml, options: V30);

    [Fact]
    public void ConstantExpression_IsEvaluated() => Assert.Equal("<r>5</r>", Out("<xsl:evaluate xpath=\"'string(2+3)'\"/>"));

    [Fact]
    public void ContextItem_SetsTheFocus() =>
        Assert.Equal("<r>2</r>", Out("<xsl:evaluate xpath=\"'count(a)'\" context-item='/doc'/>"));

    [Fact]
    public void WithParam_BindsAVariable() =>
        Assert.Equal("<r>13</r>", Out("<xsl:evaluate xpath=\"'$p1 + $p2'\"><xsl:with-param name='p1' select='6'/><xsl:with-param name='p2' select='7'/></xsl:evaluate>"));

    [Fact]
    public void WithParamsMap_BindsVariablesAndWinsOverWithParam() =>
        Assert.Equal("<r>49</r>", Out("<xsl:evaluate xpath=\"'$p1 + $p2'\" with-params=\"map{xs:QName('p1'): 42, xs:QName('p2'): 7}\"><xsl:with-param name='p1' select='6'/></xsl:evaluate>"));

    [Fact]
    public void WithParamsKeyThatIsNotAQName_IsXTTE3165() =>
        Assert.Equal("XTTE3165", Code("<xsl:evaluate xpath=\"'$p'\" with-params=\"map{'p': 1}\"/>"));

    [Fact]
    public void StylesheetVariables_AreNotVisible() =>
        Assert.Equal("XPST0008", Code("<xsl:evaluate xpath=\"'$v'\"/>", "<xsl:variable name='v' select='1'/>"));

    [Fact]
    public void StaticError_IsXTDE3160() => Assert.Equal("XTDE3160", Code("<xsl:evaluate xpath=\"'1 +'\"/>"));

    [Fact]
    public void CurrentAndDocument_AreNotAvailable()
    {
        Assert.Equal("XTDE3160", Code("<xsl:evaluate xpath=\"'current()'\" context-item='/doc'/>"));
        Assert.Equal("XTDE3160", Code("<xsl:evaluate xpath=\"'document(&quot;x.xml&quot;)'\"/>"));
    }

    [Fact]
    public void AbsentContextItem_IsXPDY0002() => Assert.Equal("XPDY0002", Code("<xsl:evaluate xpath=\"'a'\"/>"));

    [Fact]
    public void ContextItemOfSeveralItems_IsXTTE3210() => Assert.Equal("XTTE3210", Code("<xsl:evaluate xpath=\"'.'\" context-item='1 to 2'/>"));

    [Fact]
    public void AsType_IsChecked()
    {
        Assert.Equal("<r>4</r>", Out("<xsl:evaluate xpath=\"'2+2'\" as='xs:integer'/>"));
        Assert.Equal("XPTY0004", Code("<xsl:evaluate xpath=\"'2+2'\" as='xs:string'/>"));
    }

    [Fact]
    public void PublicStylesheetFunctions_AreVisibleButPrivateOnesAreNot()
    {
        string fn(string visibility) => $"<xsl:function name='f:sq' {visibility}><xsl:param name='x'/><xsl:sequence select='$x * $x'/></xsl:function>";
        Assert.Equal("<r>25</r>", Out("<xsl:evaluate xpath=\"'f:sq(5)'\"/>", fn("visibility='public'")));
        Assert.Equal("XTDE3160", Code("<xsl:evaluate xpath=\"'f:sq(5)'\"/>", fn("")));
    }

    [Fact]
    public void FinalStylesheetFunctions_AreVisible_AndPrivateOrAbstractAreNot()
    {
        // brief S5 (XSLT 3.0 10.4.1): the functions of the package whose visibility is not private are visible; "final" is one of them
        string fn(string visibility) => $"<xsl:function name='f:sq' {visibility}><xsl:param name='x'/><xsl:sequence select='$x * $x'/></xsl:function>";
        Assert.Equal("<r>25</r>", Out("<xsl:evaluate xpath=\"'f:sq(5)'\"/>", fn("visibility='final'")));
        Assert.Equal("XTDE3160", Code("<xsl:evaluate xpath=\"'f:sq(5)'\"/>", fn("visibility='private'")));
    }

    [Fact]
    public void NamespaceContext_ProvidesThePrefixes() =>
        Assert.Equal("<r>x</r>", Out("<xsl:evaluate xpath=\"'string(/*/p:a)'\" context-item='/' namespace-context='/*'/>", xml: "<doc xmlns:p='urn:p'><p:a>x</p:a></doc>"));

    [Fact]
    public void XpathDefaultNamespace_IsUsedForUnprefixedNames() =>
        Assert.Equal("<r>x</r>", Out("<xsl:evaluate xpath=\"'string(/*/a)'\" context-item='/'/>", xml: "<doc xmlns='urn:p'><a>x</a></doc>", attrs: "xpath-default-namespace='urn:p'"));

    [Fact]
    public void Evaluate_IsUnknownInXslt20Mode() =>
        Assert.Equal("XTSE0010", T.Code(Sheet("<xsl:evaluate xpath=\"'1'\"/>").Replace("version=\"3.0\"", "version=\"2.0\""), options: V20));
}
