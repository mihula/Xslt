using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Conformance;

/// <summary>
/// <see cref="XsltCompilerOptions.ProcessorVersion"/>: where XSLT 2.0 and 3.0 differ, the selected version decides.
/// The default (3.0) is the engine's long-standing behaviour; <see cref="XsltProcessorVersion.Xslt20"/> is what the 2.0 conformance run uses.
/// </summary>
public class ProcessorVersionTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private const string InitialSheet =
        "<xsl:template name=\"t\"><xsl:param name=\"p\" required=\"yes\"/><r><xsl:value-of select=\"$p\"/></r></xsl:template>" +
        "<xsl:template name=\"u\"><r>u</r></xsl:template>";

    private static void Supply(XsltTransformation t) =>
        t.TemplateParameters[new QName("", "p")] = XsInteger.Of(5);

    [Fact]
    public void DefaultIsXslt30() => Assert.Equal(XsltProcessorVersion.Xslt30, new XsltCompilerOptions().ProcessorVersion);

    // The default is the processor mode, not the stylesheet's version attribute: a version="2.0" stylesheet (T.Sheet writes one) may use 3.0 constructs
    // under the default and gets the 2.0 static errors only when the host asks for Xslt20 (docs/xslt-architecture.md, "XSLT 2.0 versus 3.0 behaviour").
    [Fact]
    public void Version20Stylesheet_UsesXslt30Rules_ByDefault_AndXslt20Rules_OnRequest()
    {
        string sheet = T.Body("<xsl:iterate select=\"1 to 3\"><xsl:value-of select=\"(., 10) ! string(.)\" separator=\"\"/></xsl:iterate>");
        Assert.StartsWith("<xsl:stylesheet version=\"2.0\"", sheet);
        Assert.Equal("110210310", T.Out(sheet));
        Assert.Equal("XTSE0010", T.Code(sheet, options: V20));
    }

    [Fact]
    public void InitialTemplateWithSuppliedParameter_Default_Works() =>
        Assert.Equal("<r>5</r>", T.Out(T.Sheet(InitialSheet), setup: t => { t.InitialTemplate = new QName("", "t"); Supply(t); }));

    [Fact]
    public void InitialTemplateDeclaringRequiredParameter_Xslt20_IsXTDE0060EvenWhenSupplied() =>
        Assert.Equal("XTDE0060", T.Code(T.Sheet(InitialSheet), setup: t => { t.InitialTemplate = new QName("", "t"); Supply(t); }, options: V20));

    [Fact]
    public void InitialTemplateWithoutRequiredParameter_Xslt20_Works() =>
        Assert.Equal("<r>u</r>", T.Out(T.Sheet(InitialSheet), setup: t => t.InitialTemplate = new QName("", "u"), options: V20));

    [Fact]
    public void InitialModeAndInitialTemplate_Default_Works() =>
        Assert.Equal("<r>u</r>", T.Out(T.Sheet(InitialSheet + "<xsl:template match=\"/\" mode=\"m\">x</xsl:template>"),
            setup: t => { t.InitialTemplate = new QName("", "u"); t.InitialMode = new QName("", "m"); }));

    [Fact]
    public void InitialModeAndInitialTemplate_Xslt20_IsXTDE0047() =>
        Assert.Equal("XTDE0047", T.Code(T.Sheet(InitialSheet + "<xsl:template match=\"/\" mode=\"m\">x</xsl:template>"),
            setup: t => { t.InitialTemplate = new QName("", "u"); t.InitialMode = new QName("", "m"); }, options: V20));

    [Fact]
    public void DefaultInitialTemplateWithoutExplicitOne_Xslt20_IsNotXTDE0047() =>
        // No initial template was requested by the host, so there is no conflict with the initial mode.
        Assert.Null(T.Code(T.Sheet("<xsl:template match=\"/\">x</xsl:template>"), setup: t => t.InitialMode = new QName("", "#default"), options: V20));

    private const string FunctionRequired =
        "<xsl:function name=\"f:g\" xmlns:f=\"urn:f\"><xsl:param name=\"x\" required=\"yes\"/><xsl:sequence select=\"$x\"/></xsl:function>" +
        "<xsl:template match=\"/\" xmlns:f=\"urn:f\"><xsl:value-of select=\"f:g(1)\"/></xsl:template>";

    [Fact]
    public void RequiredYesOnFunctionParameter_Default_Works() => Assert.Equal("1", T.Out(T.Sheet(FunctionRequired)));

    [Fact]
    public void RequiredYesOnFunctionParameter_Xslt20_IsXTSE0090() => Assert.Equal("XTSE0090", T.Code(T.Sheet(FunctionRequired), options: V20));

    [Fact]
    public void RequiredNoOnFunctionParameter_IsXTSE0090In20AndXTSE0020In30()
    {
        // The attribute does not exist in 2.0 (XTSE0090); in 3.0 it exists and only "yes" is allowed (W3C test function-0120b: XTSE0020).
        string sheet = FunctionRequired.Replace("required=\"yes\"", "required=\"no\"");
        Assert.Equal("XTSE0020", T.Code(T.Sheet(sheet)));
        Assert.Equal("XTSE0090", T.Code(T.Sheet(sheet), options: V20));
    }

    private const string QNameFromString =
        "<xsl:param name=\"q\" select=\"'p:thing'\"/><xsl:template match=\"/\" xmlns:p=\"urn:p\"><xsl:value-of select=\"namespace-uri-from-QName(xs:QName($q))\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"/></xsl:template>";

    [Fact]
    public void QNameConstructorOnRunTimeString_Default_Works() => Assert.Equal("urn:p", T.Out(T.Sheet(QNameFromString)));

    [Fact]
    public void QNameConstructorOnRunTimeString_Xslt20_IsXPTY0004() => Assert.Equal("XPTY0004", T.Code(T.Sheet(QNameFromString), options: V20));

    [Fact]
    public void QNameConstructorOnLiteral_Xslt20_Works() =>
        Assert.Equal("urn:p", T.Out(T.Sheet(QNameFromString.Replace("xs:QName($q)", "xs:QName('p:thing')")), options: V20));

    private static string UseWhenProbe(string fn) =>
        T.Sheet($"<xsl:template match=\"/\"><a xsl:use-when=\"function-available('{fn}')\"/><xsl:value-of select=\"function-available('{fn}')\"/></xsl:template>");

    [Theory]
    [InlineData("current")]
    [InlineData("key")]
    [InlineData("current-group")]
    [InlineData("unparsed-entity-uri")]
    public void CurrentKeyAndFriends_AreNotAvailableInUseWhen_ButAreAtRunTime(string fn)
    {
        foreach (var o in new[] { null, V20 })
            Assert.Equal("true", T.Out(UseWhenProbe(fn), options: o));   // no <a/>: use-when is false; run-time function-available is true
    }

    [Fact]
    public void GenerateIdInUseWhen_FollowsTheVersion()
    {
        Assert.Equal("<a/>true", T.Out(UseWhenProbe("generate-id")));
        Assert.Equal("true", T.Out(UseWhenProbe("generate-id"), options: V20));
    }

    [Fact]
    public void SystemPropertyIsAvailableInUseWhen() =>
        Assert.Equal("<a/>true", T.Out(UseWhenProbe("system-property")));

    private static string DocumentWithFragment(string fragment) =>
        T.Body("<out><xsl:copy-of select=\"document('doc.xml#" + fragment + "')\"/></out>");

    [Fact]
    public void DocumentFragmentThatIsNoNCName_Default_IsXTDE1160() =>
        Assert.Equal("XTDE1160", T.Code(DocumentWithFragment("123"), setup: t => t.DocumentResolver = _ => null));

    [Fact]
    public void DocumentFragmentThatIsNoNCName_Xslt20_IsXTRE1160() =>
        Assert.Equal("XTRE1160", T.Code(DocumentWithFragment("123"), setup: t => t.DocumentResolver = _ => null, options: V20));

    [Fact]
    public void DocumentFragmentThatIsAnNCName_Xslt20_StillRecovers() =>
        Assert.Equal("<out/>", T.Out(DocumentWithFragment("abc"), setup: t => t.DocumentResolver = _ => null, options: V20));

    [Fact]
    public void DeepEqualComparesNamespaceNodesByNameAndValue()
    {
        string body =
            "<xsl:variable name=\"n1\" as=\"node()\"><xsl:namespace name=\"a\">urn:a</xsl:namespace></xsl:variable>" +
            "<xsl:variable name=\"n2\" as=\"node()\"><xsl:namespace name=\"a\">urn:a</xsl:namespace></xsl:variable>" +
            "<xsl:variable name=\"n3\" as=\"node()\"><xsl:namespace name=\"b\">urn:a</xsl:namespace></xsl:variable>" +
            "<xsl:variable name=\"n4\" as=\"node()\"><xsl:namespace name=\"a\">urn:b</xsl:namespace></xsl:variable>" +
            "<xsl:value-of select=\"deep-equal($n1, $n2), deep-equal($n1, $n3), deep-equal($n1, $n4), deep-equal($n1, 'x')\"/>";
        Assert.Equal("true false false false", T.Do(body));
    }
}
