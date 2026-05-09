using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Functions;

public class UserFunctionTests
{
    private const string Ns = "xmlns:my=\"urn:my\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"my xs\"";

    private static string Sheet(string functions, string body) =>
        T.Sheet(functions + $"<xsl:template match=\"/\">{body}</xsl:template>", Ns);

    [Fact]
    public void Function_IsCalledFromXPath() =>
        Assert.Equal("7", T.Out(Sheet("<xsl:function name=\"my:add\"><xsl:param name=\"a\"/><xsl:param name=\"b\"/><xsl:sequence select=\"$a + $b\"/></xsl:function>",
            "<xsl:value-of select=\"my:add(3, 4)\"/>")));

    [Fact]
    public void Function_CanBeDeclaredAfterItsUse() =>
        Assert.Equal("x", T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"my:f()\"/></xsl:template><xsl:function name=\"my:f\"><xsl:sequence select=\"'x'\"/></xsl:function>", Ns)));

    [Fact]
    public void Function_SupportsRecursion() =>
        Assert.Equal("120", T.Out(Sheet("<xsl:function name=\"my:fact\" as=\"xs:integer\"><xsl:param name=\"n\" as=\"xs:integer\"/><xsl:sequence select=\"if ($n le 1) then 1 else $n * my:fact($n - 1)\"/></xsl:function>",
            "<xsl:value-of select=\"my:fact(5)\"/>")));

    [Fact]
    public void Function_OverloadedByArity() =>
        Assert.Equal("1-2", T.Out(Sheet("<xsl:function name=\"my:f\"><xsl:sequence select=\"1\"/></xsl:function><xsl:function name=\"my:f\"><xsl:param name=\"a\"/><xsl:sequence select=\"2\"/></xsl:function>",
            "<xsl:value-of select=\"my:f(), my:f(0)\" separator=\"-\"/>")));

    [Fact]
    public void Function_ArgumentIsConvertedToTheDeclaredType() =>
        Assert.Equal("true", T.Out(Sheet("<xsl:function name=\"my:f\"><xsl:param name=\"a\" as=\"xs:double\"/><xsl:sequence select=\"$a instance of xs:double\"/></xsl:function>",
            "<xsl:value-of select=\"my:f(1)\"/>")));

    [Fact]
    public void Function_UntypedArgumentIsCast() =>
        Assert.Equal("6", T.Out(Sheet("<xsl:function name=\"my:f\"><xsl:param name=\"a\" as=\"xs:integer\"/><xsl:sequence select=\"$a + 1\"/></xsl:function>",
            "<xsl:value-of select=\"my:f(/doc)\"/>"), "<doc>5</doc>"));

    [Fact]
    public void Function_ArgumentTypeErrorIsXTTE0790() =>
        Assert.Equal("XTTE0790", T.Code(Sheet("<xsl:function name=\"my:f\"><xsl:param name=\"a\" as=\"xs:integer\"/><xsl:sequence select=\"$a\"/></xsl:function>",
            "<xsl:value-of select=\"my:f('abc')\"/>"), options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));   // XSLT 3.0: XPTY0004

    [Fact]
    public void Function_ResultTypeErrorIsXTTE0780() =>
        Assert.Equal("XTTE0780", T.Code(Sheet("<xsl:function name=\"my:f\" as=\"xs:integer\"><xsl:sequence select=\"'abc'\"/></xsl:function>",
            "<xsl:value-of select=\"my:f()\"/>")));

    [Fact]
    public void Function_CompatibilityModeTakesTheFirstItem() =>
        Assert.Equal("a", T.Out(T.Sheet("<xsl:function name=\"my:f\" version=\"1.0\"><xsl:param name=\"s\" as=\"xs:string\"/><xsl:sequence select=\"$s\"/></xsl:function><xsl:template match=\"/\"><xsl:value-of select=\"my:f(('a','b'))\"/></xsl:template>", Ns)));

    [Fact]
    public void Function_HasNoFocus() =>
        Assert.Equal("XPDY0002", T.Code(Sheet("<xsl:function name=\"my:f\"><xsl:sequence select=\".\"/></xsl:function>", "<xsl:value-of select=\"my:f()\"/>")));

    [Fact]
    public void Function_CanSeeGlobalVariables() =>
        Assert.Equal("g", T.Out(T.Sheet("<xsl:variable name=\"g\" select=\"'g'\"/><xsl:function name=\"my:f\"><xsl:sequence select=\"$g\"/></xsl:function><xsl:template match=\"/\"><xsl:value-of select=\"my:f()\"/></xsl:template>", Ns)));

    [Fact]
    public void Function_ZeroLengthTextNodesAreKept() =>
        Assert.Equal("3", T.Out(Sheet("<xsl:function name=\"my:f\"><xsl:text/><xsl:value-of select=\"''\"/><xsl:text/></xsl:function>", "<xsl:value-of select=\"count(my:f())\"/>")));

    [Fact]
    public void Function_NameWithoutPrefixIsXTSE0740() =>
        Assert.Equal("XTSE0740", T.Code(T.Sheet("<xsl:function name=\"f\"><xsl:sequence select=\"1\"/></xsl:function>")));

    [Fact]
    public void Function_ReservedNamespaceIsXTSE0080() =>
        Assert.Equal("XTSE0080", T.Code(T.Sheet("<xsl:function name=\"fn:f\" xmlns:fn=\"http://www.w3.org/2005/xpath-functions\"><xsl:sequence select=\"1\"/></xsl:function>")));

    [Fact]
    public void Function_DuplicateIsXTSE0770() =>
        Assert.Equal("XTSE0770", T.Code(T.Sheet("<xsl:function name=\"my:f\"><xsl:sequence select=\"1\"/></xsl:function><xsl:function name=\"my:f\"><xsl:sequence select=\"2\"/></xsl:function>", Ns)));

    [Fact]
    public void Function_ParamWithDefaultIsXTSE0760() =>
        Assert.Equal("XTSE0760", T.Code(T.Sheet("<xsl:function name=\"my:f\"><xsl:param name=\"a\" select=\"1\"/><xsl:sequence select=\"$a\"/></xsl:function>", Ns)));

    [Fact]
    public void Function_WrongArityIsStaticError() =>
        Assert.Equal("XPST0017", T.Code(Sheet("<xsl:function name=\"my:f\"><xsl:sequence select=\"1\"/></xsl:function>", "<xsl:value-of select=\"my:f(1)\"/>")));

    [Fact]
    public void Function_InvalidOverrideIsXTSE0020() =>
        Assert.Equal("XTSE0020", T.Code(T.Sheet("<xsl:function name=\"my:f\" override=\"c\"><xsl:sequence select=\"1\"/></xsl:function>", Ns)));

    // ---------------------------------------------------------------- xsl:document / xsl:namespace

    [Fact]
    public void Document_BuildsADocumentNode() =>
        Assert.Equal("true|<a/>", T.Out(Sheet("", "<xsl:variable name=\"d\" as=\"document-node()\"><xsl:document><a/></xsl:document></xsl:variable><xsl:value-of select=\"$d instance of document-node()\"/>|<xsl:copy-of select=\"$d\"/>")));

    [Fact]
    public void Document_AttributeChildIsXTDE0420() =>
        Assert.Equal("XTDE0420", T.CodeOfBody("<xsl:document><xsl:attribute name=\"a\">1</xsl:attribute></xsl:document>"));

    [Fact]
    public void Namespace_AddsANamespaceDeclaration() =>
        Assert.Equal("<e xmlns:p=\"urn:p\"/>", T.Do("<e><xsl:namespace name=\"p\" select=\"'urn:p'\"/></e>"));

    [Fact]
    public void Namespace_ErrorCodes()
    {
        Assert.Equal("XTDE0920", T.CodeOfBody("<e><xsl:namespace name=\"1x\" select=\"'urn:p'\"/></e>"));
        Assert.Equal("XTDE0930", T.CodeOfBody("<e><xsl:namespace name=\"p\" select=\"''\"/></e>"));
        Assert.Equal("XTDE0925", T.CodeOfBody("<e><xsl:namespace name=\"xml\" select=\"'urn:p'\"/></e>"));
        Assert.Equal("XTDE0905", T.CodeOfBody("<e><xsl:namespace name=\"p\" select=\"'http://www.w3.org/2000/xmlns/'\"/></e>"));
        Assert.Equal("XTSE0910", T.CodeOfBody("<e><xsl:namespace name=\"p\" select=\"'urn:p'\">u</xsl:namespace></e>"));
    }

    [Fact]
    public void Namespace_CanBeAFreeStandingNode() =>
        Assert.Equal("p|urn:p", T.Out(Sheet("", "<xsl:variable name=\"n\" as=\"node()\"><xsl:namespace name=\"p\" select=\"'urn:p'\"/></xsl:variable><xsl:value-of select=\"name($n), string($n)\" separator=\"|\"/>")));

    [Fact]
    public void Namespace_ConflictingElementPrefixIsRenamed()
    {
        string r = T.Do("<xsl:element name=\"p:item\" namespace=\"urn:one\"><xsl:namespace name=\"p\" select=\"'urn:two'\"/></xsl:element>");
        Assert.Contains("xmlns:p=\"urn:two\"", r);
        Assert.Contains("xmlns:p_0=\"urn:one\"", r);
        Assert.StartsWith("<p_0:item", r);
    }

    [Fact]
    public void Namespace_AttributeKeepsItsRequestedPrefix()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><out><xsl:element name=\"inner\"><xsl:attribute name=\"other:a\" namespace=\"urn:p\">1</xsl:attribute></xsl:element></out></xsl:template>", "xmlns:pfix=\"urn:p\"");
        Assert.Equal("<out xmlns:pfix=\"urn:p\"><inner xmlns:other=\"urn:p\" other:a=\"1\"/></out>", T.Out(xsl.Replace("<out>", "<out xmlns:pfix=\"urn:p\">")));
    }

    [Fact]
    public void Namespace_GeneratedPrefixesStartAtNs0() =>
        Assert.Equal("<p><e xmlns:ns0=\"urn:q\" ns0:a=\"1\"/></p>",
            T.Do("<p><xsl:element name=\"e\"><xsl:attribute name=\"a\" namespace=\"urn:q\">1</xsl:attribute></xsl:element></p>"));

    // ---------------------------------------------------------------- sequence text nodes

    [Fact]
    public void SequenceConstructor_TextNodesAreNotMerged() =>
        Assert.Equal("3", T.Do("<xsl:variable name=\"v\" as=\"item()*\"><xsl:text>a</xsl:text><xsl:text>b</xsl:text><xsl:text>c</xsl:text></xsl:variable><xsl:value-of select=\"count($v)\"/>"));

    [Fact]
    public void CopyOf_DocumentNodeIntoSequenceStaysADocument() =>
        Assert.Equal("true", T.Do("<xsl:variable name=\"v\" as=\"item()*\"><xsl:copy-of select=\".\"/></xsl:variable><xsl:value-of select=\"$v instance of document-node()\"/>"));
}
