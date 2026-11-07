using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.EntryPointsAndStatics;

/// <summary>Xsl:context-item, xsl:global-context-item, xsl:assert and the initial function entry point.</summary>
public class EntryPointTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Sheet(string decls) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"xs f\">{decls}</xsl:stylesheet>";

    private static string? Code(string decls, Action<XsltTransformation>? setup = null, XsltCompilerOptions? o = null) =>
        T.Code(Sheet(decls), setup: setup, options: o ?? V30);

    private static string Out(string decls, Action<XsltTransformation>? setup = null, XsltCompilerOptions? o = null) =>
        T.Out(Sheet(decls), setup: setup, options: o ?? V30);

    private static Action<XsltTransformation> InitialTemplate(string name = "t") => t => { t.InitialTemplate = new QName("", name); t.InitialContextItem = null; };

    // ------------------------------------------------------------------ xsl:context-item

    [Fact]
    public void ContextItem_RequiredTypeSatisfied() =>
        Assert.Equal("<out>1 2 3</out>", Out("<xsl:template name=\"t\"><out><xsl:for-each select=\"1 to 3\"><xsl:call-template name=\"c\"/></xsl:for-each></out></xsl:template>" +
            "<xsl:template name=\"c\"><xsl:context-item as=\"xs:integer\"/><xsl:sequence select=\".\"/></xsl:template>", InitialTemplate()));

    [Fact]
    public void ContextItem_WrongType_IsXTTE0590() =>
        Assert.Equal("XTTE0590", Code("<xsl:template name=\"t\"><xsl:for-each select=\"1\"><xsl:call-template name=\"c\"/></xsl:for-each></xsl:template>" +
            "<xsl:template name=\"c\"><xsl:context-item as=\"xs:string\"/><xsl:sequence select=\".\"/></xsl:template>", InitialTemplate()));

    [Fact]
    public void ContextItem_Required_NoItem_IsXTTE3090() =>
        Assert.Equal("XTTE3090", Code("<xsl:template name=\"t\"><xsl:call-template name=\"c\"/></xsl:template>" +
            "<xsl:template name=\"c\"><xsl:context-item use=\"required\"/><xsl:sequence select=\".\"/></xsl:template>", InitialTemplate()));

    [Fact]
    public void ContextItem_Optional_AcceptsNoItem() =>
        Assert.Equal("<out>x</out>", Out("<xsl:template name=\"t\"><out><xsl:call-template name=\"c\"/></out></xsl:template>" +
            "<xsl:template name=\"c\"><xsl:context-item as=\"xs:integer\" use=\"optional\"/>x</xsl:template>", InitialTemplate()));

    [Fact]
    public void ContextItem_Absent_HidesTheContextItem() =>
        Assert.Equal("XPDY0002", Code("<xsl:template name=\"t\"><xsl:for-each select=\"1\"><xsl:call-template name=\"c\"/></xsl:for-each></xsl:template>" +
            "<xsl:template name=\"c\"><xsl:context-item use=\"absent\"/><xsl:sequence select=\".\"/></xsl:template>", InitialTemplate()));

    [Theory]
    [InlineData("<xsl:context-item as=\"xs:integer?\"/>", "XTSE0020")]
    [InlineData("<xsl:context-item use=\"maybe\"/>", "XTSE0020")]
    [InlineData("<xsl:context-item as=\"xs:integer\" use=\"absent\"/>", "XTSE3088")]
    [InlineData("<xsl:context-item select=\"1\"/>", "XTSE0090")]
    [InlineData("<xsl:context-item/><xsl:context-item/>", "XTSE0010")]
    public void ContextItem_StaticErrors(string decl, string code) => Assert.Equal(code, Code($"<xsl:template name=\"t\">{decl}x</xsl:template>"));

    [Fact]
    public void ContextItem_AfterOtherContent_IsXTSE0010() =>
        Assert.Equal("XTSE0010", Code("<xsl:template name=\"t\">banana<xsl:context-item/></xsl:template>"));

    [Fact]
    public void ContextItem_AbsentOnMatchOnlyTemplate_IsXTSE0020() =>
        Assert.Equal("XTSE0020", Code("<xsl:template match=\"/\"><xsl:context-item use=\"absent\"/></xsl:template>"));

    [Fact]
    public void ContextItem_Xslt20Mode_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template name=\"t\"><xsl:context-item/>x</xsl:template>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));

    // ------------------------------------------------------------------ xsl:global-context-item

    [Fact]
    public void GlobalContextItem_Required_NoItem_IsXTDE3086() =>
        Assert.Equal("XTDE3086", Code("<xsl:global-context-item use=\"required\"/><xsl:template name=\"t\">x</xsl:template>", InitialTemplate()));

    [Fact]
    public void GlobalContextItem_WrongType_IsXTTE0590() =>
        Assert.Equal("XTTE0590", Code("<xsl:global-context-item as=\"element()\"/><xsl:template match=\"/\">x</xsl:template>"));

    [Fact]
    public void GlobalContextItem_AbsentWithType_IsXTSE3089() =>
        Assert.Equal("XTSE3089", Code("<xsl:global-context-item use=\"absent\" as=\"node()\"/><xsl:template match=\"/\">x</xsl:template>"));

    [Fact]
    public void GlobalContextItem_Twice_IsXTSE3087() =>
        Assert.Equal("XTSE3087", Code("<xsl:global-context-item/><xsl:global-context-item/><xsl:template match=\"/\">x</xsl:template>"));

    [Fact]
    public void GlobalContextItem_AtomicItemIsAccepted() =>
        Assert.Equal("<out>5</out>", Out("<xsl:global-context-item as=\"xs:integer\"/><xsl:variable name=\"g\" select=\".\"/><xsl:template name=\"t\"><out><xsl:value-of select=\"$g\"/></out></xsl:template>",
            t => { t.InitialTemplate = new QName("", "t"); t.InitialContextItem = XsInteger.Of(5); }));

    // ------------------------------------------------------------------ xsl:assert

    private static XsltCompilerOptions Enabled() => new() { ProcessorVersion = XsltProcessorVersion.Xslt30, EnableAssertions = true };

    [Fact]
    public void Assert_True_Succeeds() =>
        Assert.Equal("<out/>", Out("<xsl:template name=\"t\"><out><xsl:assert test=\"1 eq 1\">no</xsl:assert></out></xsl:template>", InitialTemplate(), Enabled()));

    [Fact]
    public void Assert_False_IsXTMM9001() =>
        Assert.Equal("XTMM9001", Code("<xsl:template name=\"t\"><out><xsl:assert test=\"1 eq 2\">message</xsl:assert></out></xsl:template>", InitialTemplate(), Enabled()));

    [Fact]
    public void Assert_False_Disabled_IsIgnored() =>
        Assert.Equal("<out/>", Out("<xsl:template name=\"t\"><out><xsl:assert test=\"1 eq 2\">message</xsl:assert></out></xsl:template>", InitialTemplate()));

    [Fact]
    public void Assert_ErrorCode_IsUsed() =>
        Assert.Equal("ABCD9999", Code("<xsl:template name=\"t\"><out><xsl:assert test=\"false()\" error-code=\"ABCD9999\"/></out></xsl:template>", InitialTemplate(), Enabled()));

    [Fact]
    public void Assert_Message_FromSelect()
    {
        var e = Assert.Throws<XsltDynamicException>(() => T.Run(Sheet("<xsl:template name=\"t\"><xsl:assert test=\"false()\" select=\"'from select'\"/></xsl:template>"), setup: InitialTemplate(), options: Enabled()));
        Assert.Contains("from select", e.Message);
    }

    [Fact]
    public void Assert_Xslt20Mode_IsXTSE0010() =>
        Assert.Equal("XTSE0010", T.Code(T.Body("<xsl:assert test=\"true()\"/>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20, EnableAssertions = true }));

    [Fact]
    public void Assert_TestAttributeIsRequired() =>
        Assert.Equal("XTSE0010", Code("<xsl:template name=\"t\"><xsl:assert/></xsl:template>"));

    // ------------------------------------------------------------------ initial function

    private const string Functions =
        "<xsl:function name=\"f:add\" visibility=\"public\"><xsl:param name=\"a\" as=\"xs:integer\"/><xsl:param name=\"b\" as=\"xs:integer\"/><xsl:sequence select=\"$a + $b\"/></xsl:function>" +
        "<xsl:function name=\"f:private\"><xsl:param name=\"a\"/><xsl:sequence select=\"$a\"/></xsl:function>" +
        "<xsl:function name=\"f:node\" visibility=\"public\"><xsl:param name=\"a\"/><r><xsl:value-of select=\"$a\"/></r></xsl:function>";

    private static XdmResult Call(string name, params ISequence[] args)
    {
        var t = T.Compile(Sheet(Functions + "<xsl:template match=\"/\"/>"), V30).CreateTransformation();
        t.InitialFunction = new QName("urn:f", name);
        foreach (var a in args) t.InitialFunctionArguments.Add(a);
        return t.Transform();
    }

    [Fact]
    public void Items_IsTheRealResult_ItemsOfTheInitialFunction_OtherwiseTheDocumentNode()
    {
        var r = Call("add", XsInteger.Of(2), XsInteger.Of(3));
        Assert.Equal(1, r.Items.Count);
        Assert.Equal("5", r.Items[0].StringValue);
        var tr = T.Run(Sheet("<xsl:template match=\"/\"><out/></xsl:template>"), "<a/>", options: V30);
        Assert.Equal(1, tr.Items.Count);
        Assert.True(((XdmNode)tr.Items[0]).Equals(tr.Root));
    }

    [Fact]
    public void SetParameter_SetsAGlobalParameterByName_AndChains()
    {
        var sheet = Sheet("<xsl:param name=\"p\"/><xsl:template match=\"/\"><out><xsl:value-of select=\"$p\"/></out></xsl:template>");
        XsltTransformation? made = null;
        var r = T.Run(sheet, "<a/>", t => { made = t; Assert.Same(t, t.SetParameter("p", XsInteger.Of(7))); }, V30);
        Assert.EndsWith("<out>7</out>", r.Serialize());
        var t = made!;
        Assert.Throws<ArgumentException>(() => t.SetParameter("", XsInteger.Of(1)));
    }

    [Fact]
    public void InitialFunction_ReturnsTheItems()
    {
        var r = Call("add", XsInteger.Of(2), XsInteger.Of(3));
        Assert.Single(r.ResultSequence!);
        Assert.Equal("5", ((IAtomicValue)r.ResultSequence![0]).StringValue);
    }

    [Fact]
    public void InitialFunction_NodeResult_IsWrappedInADocument()
    {
        var r = Call("node", XsString.Of("x"));
        Assert.Equal("<r>x</r>", r.Serialize(r.Output with { OmitXmlDeclaration = true }));
    }

    [Fact]
    public void InitialFunction_Unknown_IsXTDE0041() =>
        Assert.Equal("XTDE0041", Assert.Throws<XsltDynamicException>(() => Call("nope", XsInteger.Of(1))).ErrorCode);

    [Fact]
    public void InitialFunction_WrongArity_IsXTDE0041() =>
        Assert.Equal("XTDE0041", Assert.Throws<XsltDynamicException>(() => Call("add", XsInteger.Of(1))).ErrorCode);

    [Fact]
    public void InitialFunction_NotPublic_IsXTDE0041() =>
        Assert.Equal("XTDE0041", Assert.Throws<XsltDynamicException>(() => Call("private", XsInteger.Of(1))).ErrorCode);

    [Fact]
    public void InitialFunction_ArgumentOfWrongType_IsXPTY0004() =>
        Assert.Equal("XPTY0004", Assert.Throws<XsltDynamicException>(() => Call("add", XsString.Of("s"), XsInteger.Of(1))).ErrorCode);
}
