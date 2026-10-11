using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Instructions;

public class ConstructionTests
{
    // ---------------------------------------------------------------- literal result elements and namespaces

    [Fact]
    public void LiteralResultElement_WithAttributesAndNesting() =>
        Assert.Equal("<a x=\"1\"><b y=\"2\">t</b><c/></a>", T.Do("<a x=\"1\"><b y=\"2\">t</b><c/></a>"));

    [Fact]
    public void LiteralResultElement_DefaultNamespaceIsKept() =>
        Assert.Equal("<a xmlns=\"urn:d\"><b/></a>", T.Do("<a xmlns=\"urn:d\"><b/></a>"));

    [Fact]
    public void LiteralResultElement_PrefixedNamespaceIsDeclaredOnce() =>
        Assert.Equal("<p:a xmlns:p=\"urn:p\"><p:b/></p:a>", T.Do("<p:a xmlns:p=\"urn:p\"><p:b/></p:a>"));

    [Fact]
    public void LiteralResultElement_XsltNamespaceIsNotCopied() =>
        Assert.Equal("<a/>", T.Do("<a/>"));

    [Fact]
    public void LiteralResultElement_ExcludeResultPrefixes()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><a><b/></a></xsl:template>", "xmlns:x=\"urn:x\" xmlns:y=\"urn:y\" exclude-result-prefixes=\"x\"");
        Assert.Equal("<a xmlns:y=\"urn:y\"><b/></a>", T.Out(xsl));
    }

    [Fact]
    public void LiteralResultElement_ExcludeResultPrefixesAll()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><a/></xsl:template>", "xmlns:x=\"urn:x\" exclude-result-prefixes=\"#all\"");
        Assert.Equal("<a/>", T.Out(xsl));
    }

    [Fact]
    public void LiteralResultElement_XslExcludeResultPrefixesOnTheElement() =>
        Assert.Equal("<a/>", T.Do("<a xmlns:x=\"urn:x\" xsl:exclude-result-prefixes=\"x\"/>"));

    [Fact]
    public void LiteralResultElement_NamespaceFromStylesheetRootIsCopied()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><a/></xsl:template>", "xmlns:x=\"urn:x\"");
        Assert.Equal("<a xmlns:x=\"urn:x\"/>", T.Out(xsl));
    }

    [Fact]
    public void LiteralResultElement_UnknownXslAttribute_IsXTSE0805() =>
        Assert.Equal("XTSE0805", T.CodeOfBody("<a xsl:bogus=\"1\"/>"));

    [Fact]
    public void LiteralResultElement_ExcludePrefixNotDeclared_IsXTSE0808() =>
        Assert.Equal("XTSE0808", T.CodeOfBody("<a xsl:exclude-result-prefixes=\"nope\"/>"));

    // ---------------------------------------------------------------- xsl:element / xsl:attribute

    [Fact]
    public void Element_NameIsAValueTemplate() =>
        Assert.Equal("<item-2>x</item-2>", T.Do("<xsl:element name=\"item-{1 + 1}\">x</xsl:element>"));

    [Fact]
    public void Element_NamespaceAttribute() =>
        Assert.Equal("<a xmlns=\"urn:n\"/>", T.Do("<xsl:element name=\"a\" namespace=\"urn:n\"/>"));

    [Fact]
    public void Element_PrefixResolvedFromStylesheetScope() =>
        Assert.Equal("<p:a xmlns:p=\"urn:p\"/>", T.Do("<xsl:element name=\"p:a\" xmlns:p=\"urn:p\"/>"));

    [Fact]
    public void Element_UnprefixedNameUsesTheDefaultNamespaceInScope() =>
        Assert.Equal("<a xmlns=\"urn:d\"/>", T.Do("<xsl:element name=\"a\" xmlns=\"urn:d\"/>"));

    [Fact]
    public void Element_EmptyNamespaceUndeclaresTheDefault() =>
        Assert.Equal("<out xmlns=\"urn:d\"><a xmlns=\"\"/></out>", T.Do("<out xmlns=\"urn:d\"><xsl:element name=\"a\" namespace=\"\"/></out>"));

    [Theory]
    [InlineData("1bad", "XTDE0820")]
    [InlineData("a b", "XTDE0820")]
    [InlineData("nope:a", "XTDE0830")]
    public void Element_InvalidName(string name, string code) =>
        Assert.Equal(code, T.CodeOfBody($"<xsl:element name=\"{name}\"/>"));

    [Fact]
    public void Attribute_Constructed() =>
        Assert.Equal("<e a=\"1 2\" b=\"x\"/>", T.Do("<e><xsl:attribute name=\"a\" select=\"1, 2\"/><xsl:attribute name=\"b\">x</xsl:attribute></e>"));

    [Fact]
    public void Attribute_SeparatorAndContent() =>
        Assert.Equal("<e a=\"1-2\"/>", T.Do("<e><xsl:attribute name=\"a\" separator=\"-\"><xsl:sequence select=\"1, 2\"/></xsl:attribute></e>"));

    [Fact]
    public void Attribute_LastOneWins() =>
        Assert.Equal("<e a=\"2\"/>", T.Do("<e a=\"1\"><xsl:attribute name=\"a\">2</xsl:attribute></e>"));

    [Fact]
    public void Attribute_WithNamespace_GetsAPrefix()
    {
        string r = T.Do("<e><xsl:attribute name=\"a\" namespace=\"urn:n\">v</xsl:attribute></e>");
        Assert.Matches("^<e xmlns:ns0=\"urn:n\" ns0:a=\"v\"/>$", r);
    }

    [Fact]
    public void Attribute_WithDeclaredPrefix() =>
        Assert.Equal("<e xmlns:p=\"urn:p\" p:a=\"v\"/>", T.Do("<e><xsl:attribute name=\"p:a\" xmlns:p=\"urn:p\">v</xsl:attribute></e>"));

    [Fact]
    public void Attribute_AfterChildContent_IsXTDE0410() =>
        Assert.Equal("XTDE0410", T.CodeOfBody("<e>text<xsl:attribute name=\"a\">1</xsl:attribute></e>"));

    [Fact]
    public void Attribute_OnTheDocumentNode_IsXTDE0420() =>
        Assert.Equal("XTDE0420", T.CodeOfBody("<xsl:attribute name=\"a\">1</xsl:attribute>"));

    [Fact]
    public void Attribute_NamedXmlns_IsRejected() =>
        Assert.Equal("XTDE0855", T.CodeOfBody("<e><xsl:attribute name=\"xmlns\">u</xsl:attribute></e>"));

    [Fact]
    public void Attribute_SelectAndContent_IsXTSE0840() =>
        Assert.Equal("XTSE0840", T.CodeOfBody("<e><xsl:attribute name=\"a\" select=\"1\">x</xsl:attribute></e>"));

    // ---------------------------------------------------------------- comment / processing-instruction

    [Fact]
    public void Comment_SelectAndContent() =>
        Assert.Equal("<!--a b--><!--xy-->", T.Do("<xsl:comment select=\"'a', 'b'\"/><xsl:comment>x<xsl:text>y</xsl:text></xsl:comment>"));

    [Fact]
    public void ProcessingInstruction_Constructed() =>
        Assert.Equal("<?t d?><?u?>", T.Do("<xsl:processing-instruction name=\"t\">  d</xsl:processing-instruction><xsl:processing-instruction name=\"u\"/>"));

    [Theory]
    [InlineData("xml")]
    [InlineData("XML")]
    [InlineData("a b")]
    public void ProcessingInstruction_InvalidName_IsXTDE0890(string name) =>
        Assert.Equal("XTDE0890", T.CodeOfBody($"<xsl:processing-instruction name=\"{name}\"/>"));

    [Theory]
    [InlineData("a--b", "a- -b")]
    [InlineData("a---b", "a- - -b")]
    [InlineData("a-", "a- ")]
    [InlineData("--", "- - ")]
    [InlineData("a-b", "a-b")]
    public void Comment_HyphensAreSeparatedByASpace(string content, string expected) =>
        Assert.Equal($"<!--{expected}-->", T.Do($"<xsl:comment>{content}</xsl:comment>"));

    [Fact]
    public void Comment_ContentItemsAreSeparatedByASpace() =>
        Assert.Equal("<!--1 2 x-->", T.Do("<xsl:comment><xsl:sequence select=\"1, 2\"/><xsl:sequence select=\"'x'\"/></xsl:comment>"));

    [Fact]
    public void ProcessingInstruction_ContentItemsAreSeparatedByASpace() =>
        Assert.Equal("<?t 1 2?>", T.Do("<xsl:processing-instruction name=\"t\"><xsl:sequence select=\"1, 2\"/></xsl:processing-instruction>"));

    [Fact]
    public void ZeroLengthTextNodeSeparatesAtomicValues() =>
        Assert.Equal("1 2|12", T.Do("<xsl:sequence select=\"1, 2\"/>|<xsl:sequence select=\"1\"/><xsl:value-of select=\"''\"/><xsl:sequence select=\"2\"/>"));

    [Fact]
    public void ExtensionElementPrefixes_AreNotCopiedToTheResult()
    {
        string xsl = T.Sheet("<xsl:template match=\"/\"><a/></xsl:template>", "xmlns:ext=\"urn:ext\" extension-element-prefixes=\"ext\"");
        Assert.Equal("<a/>", T.Out(xsl));
    }

    [Fact]
    public void ApplyTemplatesWithoutSelect_AndNoContextItem_IsXPDY0002()
    {
        var t = T.Compile(T.Sheet("<xsl:template name=\"t\"><xsl:apply-templates/></xsl:template>")).CreateTransformation();
        t.InitialTemplate = new Xslt.XPath.Xdm.QName("", "t");
        Assert.Equal("XPDY0002", Assert.Throws<XsltDynamicException>(() => t.Transform()).ErrorCode);
    }

    // ---------------------------------------------------------------- copy / copy-of

    private const string Src = "<doc xmlns:n=\"urn:n\" a=\"1\"><n:x b=\"2\">t<y/></n:x><!--c--><?p d?></doc>";

    [Fact]
    public void CopyOf_CopiesSubtreeWithAttributesAndNamespaces() =>
        Assert.Equal("<n:x xmlns:n=\"urn:n\" b=\"2\">t<y/></n:x>", T.Do("<xsl:copy-of select=\"/doc/*\"/>", Src));

    [Fact]
    public void CopyOf_DocumentNodeCopiesItsChildren() =>
        Assert.Equal("<doc xmlns:n=\"urn:n\" a=\"1\"><n:x b=\"2\">t<y/></n:x><!--c--><?p d?></doc>", T.Do("<xsl:copy-of select=\"/\"/>", Src));

    [Fact]
    public void CopyOf_CopyNamespacesNo_OmitsUnusedNamespaces() =>
        Assert.Equal("<doc a=\"1\"><n:x xmlns:n=\"urn:n\" b=\"2\">t<y/></n:x><!--c--><?p d?></doc>", T.Do("<xsl:copy-of select=\"/doc\" copy-namespaces=\"no\"/>", Src));

    [Fact]
    public void CopyOf_AtomicValuesAndAttributes() =>
        Assert.Equal("<e a=\"1\">1 2</e>", T.Do("<e><xsl:copy-of select=\"/doc/@a\"/><xsl:copy-of select=\"1, 2\"/></e>", Src));

    [Fact]
    public void CopyOf_CommentAndPI() =>
        Assert.Equal("<!--c--><?p d?>", T.Do("<xsl:copy-of select=\"/doc/comment(), /doc/processing-instruction()\"/>", Src));

    [Fact]
    public void Copy_IsShallowAndRunsTheBody() =>
        Assert.Equal("<doc xmlns:n=\"urn:n\" extra=\"e\">[x]</doc>", T.Out(T.Sheet(
            "<xsl:template match=\"doc\"><xsl:copy><xsl:attribute name=\"extra\">e</xsl:attribute>[<xsl:value-of select=\"local-name(*)\"/>]</xsl:copy></xsl:template>"), Src));

    [Fact]
    public void Copy_OfTheDocumentNodeJustRunsTheBody() =>
        Assert.Equal("<r/>", T.Do("<xsl:for-each select=\"/\"><xsl:copy><r/></xsl:copy></xsl:for-each>"));

    [Fact]
    public void Copy_OfAttributeTextCommentPIAndAtomic() =>
        Assert.Equal("<e a=\"1\">t<!--c--><?p d?>5</e>", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><e><xsl:for-each select=\"/doc/@a, //text(), //comment(), //processing-instruction(), 5\"><xsl:copy/></xsl:for-each></e></xsl:template>"), Src));

    [Fact]
    public void Copy_WithoutContextItem_IsAnError()
    {
        string xsl = T.Sheet("<xsl:template name=\"t\"><xsl:copy/></xsl:template>");
        var tr = T.Compile(xsl).CreateTransformation();
        tr.InitialTemplate = new Xslt.XPath.Xdm.QName("", "t");
        Assert.Equal("XTTE0945", Assert.Throws<XsltDynamicException>(() => tr.Transform()).ErrorCode);
    }

    [Fact]
    public void IdentityTransform()
    {
        string xsl = T.Sheet("<xsl:template match=\"@*|node()\"><xsl:copy><xsl:apply-templates select=\"@*|node()\"/></xsl:copy></xsl:template>");
        string src = "<doc a=\"1\"><x b=\"2\">t<!--c--></x><y/><?p d?></doc>";
        Assert.Equal(src, T.Out(xsl, src));
    }

    // ---------------------------------------------------------------- attribute sets

    [Fact]
    public void AttributeSet_AppliedByLiteralResultElement() =>
        Assert.Equal("<e a=\"1\" b=\"2\"/>", T.Out(T.Sheet(
            "<xsl:attribute-set name=\"s\"><xsl:attribute name=\"a\">1</xsl:attribute><xsl:attribute name=\"b\" select=\"2\"/></xsl:attribute-set>" +
            "<xsl:template match=\"/\"><e xsl:use-attribute-sets=\"s\"/></xsl:template>")));

    [Fact]
    public void AttributeSet_OwnAttributesOverrideTheSet() =>
        Assert.Equal("<e a=\"own\"/>", T.Out(T.Sheet(
            "<xsl:attribute-set name=\"s\"><xsl:attribute name=\"a\">set</xsl:attribute></xsl:attribute-set>" +
            "<xsl:template match=\"/\"><e a=\"own\" xsl:use-attribute-sets=\"s\"/></xsl:template>")));

    [Fact]
    public void AttributeSet_NestedAndOnElementAndCopy() =>
        Assert.Equal("<e a=\"1\" b=\"2\"/><doc a=\"1\" b=\"2\"/>", T.Out(T.Sheet(
            "<xsl:attribute-set name=\"base\"><xsl:attribute name=\"a\">1</xsl:attribute></xsl:attribute-set>" +
            "<xsl:attribute-set name=\"s\" use-attribute-sets=\"base\"><xsl:attribute name=\"b\">2</xsl:attribute></xsl:attribute-set>" +
            "<xsl:template match=\"/\"><xsl:element name=\"e\" use-attribute-sets=\"s\"/><xsl:apply-templates select=\"/doc\"/></xsl:template>" +
            "<xsl:template match=\"doc\"><xsl:copy use-attribute-sets=\"s\"/></xsl:template>")));

    [Fact]
    public void AttributeSet_SplitAcrossDeclarationsIsMerged() =>
        Assert.Equal("<e a=\"1\" b=\"2\"/>", T.Out(T.Sheet(
            "<xsl:attribute-set name=\"s\"><xsl:attribute name=\"a\">1</xsl:attribute></xsl:attribute-set>" +
            "<xsl:attribute-set name=\"s\"><xsl:attribute name=\"b\">2</xsl:attribute></xsl:attribute-set>" +
            "<xsl:template match=\"/\"><e xsl:use-attribute-sets=\"s\"/></xsl:template>")));

    [Fact]
    public void AttributeSet_Undefined_IsXTSE0710() =>
        Assert.Equal("XTSE0710", T.Code(T.Sheet("<xsl:template match=\"/\"><e xsl:use-attribute-sets=\"nope\"/></xsl:template>")));

    [Fact]
    public void AttributeSet_Circular_IsXTSE0720() =>
        Assert.Equal("XTSE0720", T.Code(T.Sheet(
            "<xsl:attribute-set name=\"a\" use-attribute-sets=\"b\"/><xsl:attribute-set name=\"b\" use-attribute-sets=\"a\"/>" +
            "<xsl:template match=\"/\"/>")));

    // ---------------------------------------------------------------- result tree rules

    [Fact]
    public void AdjacentTextIsMergedAndEmptyTextDropped() =>
        Assert.Equal("abc", T.Do("a<xsl:text/>b<xsl:value-of select=\"''\"/>c"));

    [Fact]
    public void ResultIsADocumentNodeWithTheConstructedChildren()
    {
        var r = T.Run(T.Body("<a/>text<xsl:comment>c</xsl:comment>"));
        Assert.Equal(Xslt.XPath.Xdm.NodeKind.Document, r.Root.Kind);
        Assert.Equal(3, r.Root.Children.Count());
        Assert.True(r.Root.Equals(r.Items[0])); // not Assert.Equal: a node is a sequence of itself, which a collection comparer never finishes
    }

    [Fact]
    public void Compiled_ExecutableIsReusableAndThreadSafe()
    {
        var exe = T.Compile(T.Sheet("<xsl:template match=\"/\"><xsl:value-of select=\"/doc/@n\"/></xsl:template>"));
        var results = new string[16];
        Parallel.For(0, 16, i =>
        {
            var t = exe.CreateTransformation();
            t.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse($"<doc n='{i}'/>").Root;
            var r = t.Transform();
            results[i] = r.Serialize(r.Serialization with { OmitXmlDeclaration = true });
        });
        Assert.Equal(Enumerable.Range(0, 16).Select(i => i.ToString()), results);
    }

    [Fact]
    public void DeepRecursionOfTemplatesDoesNotOverflowTheStack()
    {
        string xsl = T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"/></xsl:template>" +
            "<xsl:template match=\"*\"><xsl:apply-templates select=\"*\"/></xsl:template>");
        string xml = string.Concat(Enumerable.Repeat("<e>", 3000)) + string.Concat(Enumerable.Repeat("</e>", 3000));
        Assert.Equal("", T.Out(xsl, "<doc>" + xml + "</doc>", options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }));
    }
}
