using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Conformance;

/// <summary>Regression tests for the engine-side failures of the W3C XSLT suite fixed in phase 3.4, cluster C3.</summary>
public class ClusterC3Tests
{
    private const string XsAttrs = "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"";

    // ---------------------------------------------------------------- default initial template

    [Fact]
    public void DefaultInitialTemplateRunsWithoutContextItem()
    {
        string xsl = T.Sheet("<xsl:template name=\"xsl:initial-template\"><out>started</out></xsl:template>");
        Assert.Equal("<out>started</out>", T.Out(xsl, setup: t => t.InitialContextItem = null));
    }

    [Fact]
    public void DefaultInitialTemplateIsNotUsedWhenAContextItemExists()
    {
        string xsl = T.Sheet("<xsl:template name=\"xsl:initial-template\"><named/></xsl:template><xsl:template match=\"/\"><matched/></xsl:template>");
        Assert.Equal("<matched/>", T.Out(xsl));
    }

    [Fact]
    public void OtherNamesInTheXsltNamespaceStayReserved() =>
        Assert.Equal("XTSE0080", T.Code(T.Sheet("<xsl:template name=\"xsl:other\"/>")));

    // ---------------------------------------------------------------- namespace fixup

    [Fact]
    public void AttributeWithAConflictingPrefixGetsADerivedPrefix()
    {
        string r = T.Do("<out xmlns:p=\"urn:one\"><xsl:attribute name=\"p:a\" namespace=\"urn:two\">v</xsl:attribute></out>");
        Assert.Contains("xmlns:p=\"urn:one\"", r);
        Assert.Contains("xmlns:p_1=\"urn:two\"", r);
        Assert.Contains("p_1:a=\"v\"", r);
    }

    [Fact]
    public void DefaultNamespaceNodeOnAnElementInNoNamespaceIsXTDE0440() =>
        Assert.Equal("XTDE0440", T.CodeOfBody("<out><xsl:namespace name=\"\">urn:x</xsl:namespace></out>"));

    [Fact]
    public void DefaultNamespaceNodeOnAnElementInANamespaceIsAllowed() =>
        Assert.Equal("<out xmlns=\"urn:x\"/>", T.Do("<xsl:element name=\"out\" namespace=\"urn:x\"><xsl:namespace name=\"\">urn:x</xsl:namespace></xsl:element>"));

    [Fact]
    public void ParentlessDefaultNamespaceNodesCanBeConstructed() =>
        Assert.Equal("1|urn:x", T.Do("<xsl:variable name=\"n\" as=\"node()\"><xsl:namespace name=\"\">urn:x</xsl:namespace></xsl:variable><xsl:value-of select=\"count($n), string($n)\" separator=\"|\"/>"));

    // ---------------------------------------------------------------- attribute sets see only global variables

    [Fact]
    public void AttributeSetDoesNotSeeLocalVariables()
    {
        string xsl = T.Sheet(
            "<xsl:variable name=\"foo\" select=\"'global'\"/>" +
            "<xsl:attribute-set name=\"a\"><xsl:attribute name=\"v\" select=\"$foo\"/></xsl:attribute-set>" +
            "<xsl:template match=\"/\"><xsl:variable name=\"foo\" select=\"'local'\"/><out xsl:use-attribute-sets=\"a\"/></xsl:template>");
        Assert.Equal("<out v=\"global\"/>", T.Out(xsl));
    }

    [Fact]
    public void AttributeSetKeepsTheCallersFocus()
    {
        string xsl = T.Sheet(
            "<xsl:attribute-set name=\"a\"><xsl:attribute name=\"n\" select=\"name()\"/></xsl:attribute-set>" +
            "<xsl:template match=\"doc\"><out xsl:use-attribute-sets=\"a\"/></xsl:template>");
        Assert.Equal("<out n=\"doc\"/>", T.Out(xsl, "<doc/>", t => t.InitialMatchSelection = XdmSequence.Of(((XdmNode)t.InitialContextItem!).Children.First())));
    }

    // ---------------------------------------------------------------- patterns: kind tests on the child and attribute axes

    [Fact]
    public void AttributeAxisWithElementTestMatchesNothing() =>
        Assert.Equal("text", T.Out(T.Sheet(
            "<xsl:template match=\"attribute::element()\">X</xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"//e\"/></xsl:template>"),
            "<doc><e>text</e></doc>"));

    [Fact]
    public void AttributeAxisWithTextTestMatchesNothing() =>
        Assert.Equal("text", T.Out(T.Sheet(
            "<xsl:template match=\"attribute::text()\">X</xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"//e\"/></xsl:template>"),
            "<doc><e>text</e></doc>"));

    [Fact]
    public void ChildAxisWithAttributeTestMatchesNothing() =>
        Assert.Equal("v", T.Out(T.Sheet(
            "<xsl:template match=\"child::attribute()\">X</xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"//e/@a\"/></xsl:template>"),
            "<doc><e a=\"v\"/></doc>"));

    [Fact]
    public void AttributeAxisWithAttributeTestStillMatches() =>
        Assert.Equal("X", T.Out(T.Sheet(
            "<xsl:template match=\"attribute::attribute()\">X</xsl:template><xsl:template match=\"/\"><xsl:apply-templates select=\"//e/@a\"/></xsl:template>"),
            "<doc><e a=\"v\"/></doc>"));

    // ---------------------------------------------------------------- simple content (XSLT 2.0 5.7.2)

    [Fact]
    public void ValueOfDiscardsZeroLengthTextNodesBeforeJoiningAtomicValues() =>
        Assert.Equal("a||b||c|d|e", T.Do(
            "<xsl:variable name=\"z\" as=\"text()\"><xsl:text/></xsl:variable>" +
            "<xsl:value-of select=\"('a', '', 'b', '', 'c', $z, 'd', 'e')\" separator=\"|\"/>"));

    [Fact]
    public void ValueOfMergesAdjacentTextNodes() =>
        Assert.Equal("ab", T.Do("<xsl:variable name=\"v\" as=\"text()*\"><xsl:text>a</xsl:text><xsl:text>b</xsl:text></xsl:variable><xsl:value-of select=\"$v\" separator=\",\"/>"));

    [Fact]
    public void TextNodesBreakRunsOfAtomicValuesOnlyByTheSeparator() =>
        Assert.Equal("1,xy,2", T.Do("<xsl:variable name=\"v\" as=\"item()*\"><xsl:sequence select=\"1\"/><xsl:text>x</xsl:text><xsl:text>y</xsl:text><xsl:sequence select=\"2\"/></xsl:variable><xsl:value-of select=\"$v\" separator=\",\"/>"));

    [Fact]
    public void AttributeValueTemplateMergesTextNodesOfAFunctionResult()
    {
        string xsl = T.Sheet(
            "<xsl:function name=\"f:t\" as=\"text()*\" xmlns:f=\"urn:f\"><xsl:param name=\"p\"/><xsl:text/>[<xsl:value-of select=\"$p\"/>]<xsl:text/></xsl:function>" +
            "<xsl:template match=\"/\" xmlns:f=\"urn:f\"><out test=\"{f:t(0)}{f:t(1)}\"/></xsl:template>");
        Assert.Contains("test=\"[0][1]\"", T.Out(xsl));
    }

    [Fact]
    public void FunctionResultKeepsZeroLengthTextNodesAsItems() =>
        Assert.Equal("3", T.Out(T.Sheet(
            "<xsl:function name=\"f:z\" xmlns:f=\"urn:f\"><xsl:text/><xsl:value-of select=\"''\"/><xsl:text/></xsl:function>" +
            "<xsl:template match=\"/\" xmlns:f=\"urn:f\"><xsl:value-of select=\"count(f:z())\"/></xsl:template>")));

    // ---------------------------------------------------------------- xsl:message content as a node

    [Fact]
    public void MessageContentIsDeliveredAsADocumentNode()
    {
        var nodes = new List<INode>();
        var texts = new List<string>();
        T.Out(T.Body("<xsl:message>It's (<b n=\"1\">super</b>)</xsl:message>"), "<doc/>", t =>
        {
            t.MessageNodeHandler = nodes.Add;
            t.MessageHandler = texts.Add;
        });
        Assert.Equal(["It's (super)"], texts);
        var doc = Assert.Single(nodes);
        Assert.Equal(NodeKind.Document, doc.Kind);
        Assert.Equal(3, doc.Children.Count());   // "It's (", <b>, ")"
        Assert.Equal("b", doc.Children.First(c => c.Kind == NodeKind.Element).Name.Local);
    }

    // ---------------------------------------------------------------- base URI of copied elements

    [Fact]
    public void ShallowCopyOfAnElementKeepsTheBaseUriOfTheOriginal() =>
        Assert.Equal("http://example.com/xml/", T.Out(T.Sheet(
            "<xsl:template match=\"/doc/s\"><xsl:variable name=\"c\" as=\"element()\"><xsl:copy>x</xsl:copy></xsl:variable><xsl:value-of select=\"base-uri($c)\"/></xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"doc/s\"/></xsl:template>"),
            "<doc xml:base=\"http://example.com/xml/\"><s/></doc>"));

    [Fact]
    public void DeepCopyWithXmlBaseResolvesAgainstTheStaticBaseUriOfTheConstructor() =>
        Assert.Equal("http://example.org/xml/", T.Out(T.Sheet(
            "<xsl:variable name=\"c\" as=\"element()\"><xsl:copy-of select=\"/doc/s\"/></xsl:variable>" +
            "<xsl:template match=\"/\"><xsl:value-of select=\"base-uri($c)\"/></xsl:template>", "xml:base=\"http://example.org/\""),
            "<doc><s xml:base=\"xml/\"/></doc>"));

    [Fact]
    public void ParentlessAttributeHasNoBaseUri() =>
        Assert.Equal("none", T.Out(T.Sheet(
            "<xsl:variable name=\"a\" as=\"attribute()\"><xsl:attribute name=\"a\">v</xsl:attribute></xsl:variable>" +
            "<xsl:template match=\"/\"><xsl:value-of select=\"(base-uri($a), 'none')[1]\"/></xsl:template>", "xml:base=\"http://example.org/\"")));

    // ---------------------------------------------------------------- unparsed entities survive copying a document node

    [Fact]
    public void CopiedDocumentNodeKeepsTheUnparsedEntities()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-entities-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string xmlPath = Path.Combine(dir, "doc.xml");
            File.WriteAllText(xmlPath, "<?xml version=\"1.0\"?><!DOCTYPE doc [ <!NOTATION gif SYSTEM \"gif\"> <!ENTITY pic SYSTEM \"a.gif\" NDATA gif> ]><doc/>");
            string xsl = T.Body(
                "<xsl:variable name=\"p\" as=\"document-node()\"><xsl:copy-of select=\".\"/></xsl:variable>" +
                "<xsl:variable name=\"q\" as=\"document-node()\"><xsl:copy/></xsl:variable>" +
                "<xsl:for-each select=\"$p\"><xsl:value-of select=\"ends-with(unparsed-entity-uri('pic'), '/a.gif')\"/></xsl:for-each>" +
                "<xsl:for-each select=\"$q\"><xsl:value-of select=\"ends-with(unparsed-entity-uri('pic'), '/a.gif')\"/></xsl:for-each>");
            string result = T.Out(xsl, "<doc/>", t => t.InitialContextItem =
                XdmTreeBuilder.Load(new MemoryStream(File.ReadAllBytes(xmlPath)), new Uri(xmlPath).AbsoluteUri, new XdmTreeBuilderOptions { AllowDtd = true }).Root);
            Assert.Equal("truetrue", result);
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void UnparsedEntityFunctionsInATreeWithoutDocumentNodeAreErrors()
    {
        Assert.Equal("XTDE1370", T.CodeOfBody("<xsl:variable name=\"e\" as=\"element()\"><e/></xsl:variable><xsl:for-each select=\"$e\"><xsl:value-of select=\"unparsed-entity-uri('x')\"/></xsl:for-each>"));
        Assert.Equal("XTDE1380", T.CodeOfBody("<xsl:variable name=\"e\" as=\"element()\"><e/></xsl:variable><xsl:for-each select=\"$e\"><xsl:value-of select=\"unparsed-entity-public-id('x')\"/></xsl:for-each>"));
    }

    // ---------------------------------------------------------------- use-when on the module element

    [Fact]
    public void UseWhenFalseOnAnIncludedStylesheetExcludesTheWholeModule()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/inc.xsl"] = $"<xsl:stylesheet version=\"2.0\" use-when=\"false()\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\">included</xsl:template></xsl:stylesheet>",
        };
        string xsl = T.Sheet("<xsl:include href=\"inc.xsl\"/><xsl:template match=\"/\">main</xsl:template>");
        Assert.Equal("main", T.Out(xsl, options: T.Resolver(files)));
    }

    [Fact]
    public void UseWhenTrueOnAnIncludedStylesheetKeepsTheModule()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/inc.xsl"] = $"<xsl:stylesheet version=\"2.0\" use-when=\"true()\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\" priority=\"5\">included</xsl:template></xsl:stylesheet>",
        };
        string xsl = T.Sheet("<xsl:include href=\"inc.xsl\"/><xsl:template match=\"/\">main</xsl:template>");
        Assert.Equal("included", T.Out(xsl, options: T.Resolver(files)));
    }

    // ---------------------------------------------------------------- xsl:output and xsl:function attributes

    [Fact]
    public void OutputAcceptsHtmlVersionAndSuppressIndentation() =>
        Assert.Null(T.Code(T.Sheet("<xsl:output method=\"html\" html-version=\"5\" indent=\"yes\" suppress-indentation=\"p\"/><xsl:template match=\"/\"><p>x</p></xsl:template>")));

    [Fact]
    public void FunctionParameterWithRequiredNoIsXTSE0090() =>
        Assert.Equal("XTSE0090", T.Code(T.Sheet(
            "<xsl:function name=\"f:g\" xmlns:f=\"urn:f\"><xsl:param name=\"p\" required=\"no\"/><xsl:sequence select=\"1\"/></xsl:function><xsl:template match=\"/\"/>"),
            options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 }));

    // ---------------------------------------------------------------- parameter defaults

    [Fact]
    public void ParameterDefaultOfTheWrongTypeIsXTTE0600() =>
        Assert.Equal("XTTE0600", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/*\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"p\" as=\"xs:integer\" select=\"3.5\"/><xsl:value-of select=\"$p\"/></xsl:template>", XsAttrs)));

    [Fact]
    public void TypedParameterWithoutDefaultBehavesAsRequiredXTDE0610() =>
        Assert.Equal("XTDE0610", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/*\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"p\" as=\"xs:integer\"/><xsl:value-of select=\"$p\"/></xsl:template>", XsAttrs),
            options: new XsltCompilerOptions { ProcessorVersion = XsltProcessorVersion.Xslt20 })); // XSLT 3.0 reports XTDE0700 instead (the error was dropped, see Xslt30ErrorCodeTests)

    [Fact]
    public void SuppliedParameterOfTheWrongTypeIsStillXTTE0590() =>
        Assert.Equal("XTTE0590", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/*\"><xsl:with-param name=\"p\" select=\"'abc'\"/></xsl:apply-templates></xsl:template>" +
            "<xsl:template match=\"doc\"><xsl:param name=\"p\" as=\"xs:integer\"/><xsl:value-of select=\"$p\"/></xsl:template>", XsAttrs)));

    [Fact]
    public void OptionalTypedParameterWithEmptyAllowingTypeKeepsTheEmptySequence() =>
        Assert.Equal("0", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/*\"/></xsl:template><xsl:template match=\"doc\"><xsl:param name=\"p\" as=\"xs:integer*\"/><xsl:value-of select=\"count($p)\"/></xsl:template>", XsAttrs)));

    // ---------------------------------------------------------------- key() errors and backwards compatibility

    [Fact]
    public void KeyWithoutContextItemIsXTDE1270() =>
        Assert.Equal("XTDE1270", T.Code(T.Sheet(
            "<xsl:key name=\"k\" match=\"*\" use=\"'x'\"/><xsl:template name=\"t\"><xsl:value-of select=\"count(key('k', 'x'))\"/></xsl:template>"), "<doc/>",
            t => { t.InitialContextItem = null; t.InitialTemplate = new QName("", "t"); }));

    [Fact]
    public void KeyWithThreeArgumentsInATreeWithoutDocumentNodeIsXTDE1270() =>
        Assert.Equal("XTDE1270", T.Code(T.Sheet(
            "<xsl:key name=\"k\" match=\"*\" use=\"'x'\"/><xsl:template match=\"/\"><xsl:variable name=\"e\" as=\"element()\"><e/></xsl:variable><xsl:value-of select=\"count(key('k', 'x', $e))\"/></xsl:template>")));

    [Fact]
    public void BackwardsCompatibleKeyLookupOfANumberFindsTheStringValue() =>
        Assert.Equal("1", T.Out(T.Sheet(
            "<xsl:key name=\"k\" match=\"item\" use=\".\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(key('k', 1.0))\"/></xsl:template>").Replace("version=\"2.0\"", "version=\"1.0\""),
            "<doc><item>1</item><item>2</item></doc>"));

    [Fact]
    public void KeyLookupOfANumberDoesNotFindAStringValueOutsideBackwardsCompatibility() =>
        Assert.Equal("0", T.Out(T.Sheet(
            "<xsl:key name=\"k\" match=\"item\" use=\".\"/><xsl:template match=\"/\"><xsl:value-of select=\"count(key('k', 1.0))\"/></xsl:template>"),
            "<doc><item>1</item><item>2</item></doc>"));

    [Fact]
    public void BackwardsCompatibleSortKeyUsesTheFirstItem() =>
        Assert.Equal("5 4 3 2 1", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:perform-sort select=\"1 to 5\"><xsl:sort select=\"(-., 'banana')\"/></xsl:perform-sort></xsl:template>").Replace("version=\"2.0\"", "version=\"1.0\"")));

    [Fact]
    public void SortKeyOfSeveralItemsIsXTTE1020OutsideBackwardsCompatibility() =>
        Assert.Equal("XTTE1020", T.Code(T.Sheet(
            "<xsl:template match=\"/\"><xsl:perform-sort select=\"1 to 5\"><xsl:sort select=\"(-., 'banana')\"/></xsl:perform-sort></xsl:template>")));

    // ---------------------------------------------------------------- source whitespace

    [Fact]
    public void StrippedWhitespaceTextNodeAsInitialContextItemMeansNoContextItem() =>
        Assert.Equal("XPDY0002", T.Code(T.Sheet(
            "<xsl:strip-space elements=\"*\"/><xsl:variable name=\"i\" select=\".\"/><xsl:template name=\"main\"><xsl:copy-of select=\"root($i)\"/></xsl:template>"),
            "<a><b> </b><c> </c></a>",
            t =>
            {
                var b = ((XdmNode)t.InitialContextItem!).Children.First().Children.First();
                t.InitialContextItem = b.Children.First();
                t.InitialTemplate = new QName("", "main");
            }));
}
