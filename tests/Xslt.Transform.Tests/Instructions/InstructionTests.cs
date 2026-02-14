using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Instructions;

public class InstructionTests
{
    // ---------------------------------------------------------------- value-of / text

    [Theory]
    [InlineData("<xsl:value-of select=\"1 + 2\"/>", "3")]
    [InlineData("<xsl:value-of select=\"'a', 'b', 'c'\"/>", "a b c")]
    [InlineData("<xsl:value-of select=\"'a', 'b', 'c'\" separator=\"-\"/>", "a-b-c")]
    [InlineData("<xsl:value-of select=\"()\"/>", "")]
    [InlineData("<xsl:value-of select=\"/doc/@a\"/>", "1")]
    [InlineData("<xsl:value-of select=\"/doc\"/>", "xy")]
    [InlineData("<xsl:value-of>a<xsl:text>b</xsl:text>c</xsl:value-of>", "abc")]
    [InlineData("<xsl:value-of separator=\",\"><xsl:sequence select=\"1\"/><xsl:sequence select=\"2\"/></xsl:value-of>", "1,2")]
    public void ValueOf(string body, string expected) =>
        Assert.Equal(expected, T.Do(body, "<doc a='1'><p>x</p><p>y</p></doc>"));

    [Fact]
    public void Text_PreservesWhitespaceOnlyContent() =>
        Assert.Equal("a b", T.Do("<xsl:text>a</xsl:text><xsl:text> </xsl:text><xsl:text>b</xsl:text>"));

    [Fact]
    public void Text_EscapesMarkupWhenSerialized() =>
        Assert.Equal("a&lt;b&amp;c&gt;d", T.Do("<xsl:text>a&lt;b&amp;c&gt;d</xsl:text>"));

    [Fact]
    public void WhitespaceOnlyTextInStylesheetIsStripped() =>
        Assert.Equal("<a><b/></a>", T.Do("\n  <a>\n   <b/>\n  </a>\n"));

    [Fact]
    public void XmlSpacePreserveKeepsWhitespace() =>
        Assert.Equal("<a xml:space=\"preserve\"> <b/> </a>", T.Do("<a xml:space=\"preserve\"> <b/> </a>"));

    // ---------------------------------------------------------------- if / choose

    [Theory]
    [InlineData("<xsl:if test=\"1 = 1\">yes</xsl:if>", "yes")]
    [InlineData("<xsl:if test=\"1 = 2\">yes</xsl:if>", "")]
    [InlineData("<xsl:if test=\"/doc/p\">yes</xsl:if>", "yes")]
    [InlineData("<xsl:if test=\"/doc/q\">yes</xsl:if>", "")]
    [InlineData("<xsl:if test=\"''\">yes</xsl:if>", "")]
    public void If(string body, string expected) => Assert.Equal(expected, T.Do(body, "<doc><p/></doc>"));

    [Theory]
    [InlineData("1", "one")]
    [InlineData("2", "two")]
    [InlineData("3", "other")]
    public void Choose(string n, string expected) =>
        Assert.Equal(expected, T.Do($"<xsl:choose><xsl:when test=\"{n} = 1\">one</xsl:when><xsl:when test=\"{n} = 2\">two</xsl:when><xsl:otherwise>other</xsl:otherwise></xsl:choose>"));

    [Fact]
    public void Choose_WithoutOtherwiseMayProduceNothing() =>
        Assert.Equal("", T.Do("<xsl:choose><xsl:when test=\"false()\">x</xsl:when></xsl:choose>"));

    [Theory]
    [InlineData("<xsl:choose/>")]
    [InlineData("<xsl:choose><xsl:otherwise/><xsl:when test=\"true()\"/></xsl:choose>")]
    [InlineData("<xsl:choose><xsl:when test=\"true()\"/>text</xsl:choose>")]
    [InlineData("<xsl:choose><xsl:when/></xsl:choose>")]
    public void Choose_InvalidStructure_IsXTSE0010(string body) => Assert.Equal("XTSE0010", T.CodeOfBody(body));

    // ---------------------------------------------------------------- for-each

    [Fact]
    public void ForEach_IteratesInDocumentOrderWithFocus() =>
        Assert.Equal("1/3:a;2/3:b;3/3:c;",
            T.Do("<xsl:for-each select=\"/doc/i\"><xsl:value-of select=\"position(), '/', last(), ':', string(.)\" separator=\"\"/>;</xsl:for-each>",
                "<doc><i>a</i><i>b</i><i>c</i></doc>"));

    [Fact]
    public void ForEach_RestoresOuterFocusAfterwards() =>
        Assert.Equal("[abc][doc]", T.Do(
            "<xsl:for-each select=\"/doc\">[<xsl:for-each select=\"i\"><xsl:value-of select=\".\"/></xsl:for-each>][<xsl:value-of select=\"name()\"/>]</xsl:for-each>",
            "<doc><i>a</i><i>b</i><i>c</i></doc>"));

    [Fact]
    public void ForEach_OverAtomicValues() =>
        Assert.Equal("1,4,9,", T.Do("<xsl:for-each select=\"1 to 3\"><xsl:value-of select=\". * .\"/>,</xsl:for-each>"));

    [Fact]
    public void ForEach_EmptySelectProducesNothing() =>
        Assert.Equal("", T.Do("<xsl:for-each select=\"()\">x</xsl:for-each>"));

    [Fact]
    public void ForEach_CurrentIsTheIterationItem() =>
        Assert.Equal("2,1,2,", T.Do(
            "<xsl:for-each select=\"/doc/i\"><xsl:value-of select=\"count(/doc/i[. = current()])\"/>,</xsl:for-each>",
            "<doc><i>a</i><i>b</i><i>a</i></doc>"));

    // ---------------------------------------------------------------- templates, apply-templates, built-in rules

    private const string Xml = "<doc><a id='1'>x</a><b>y<c/>z</b><!--note--><?pi data?></doc>";

    [Fact]
    public void BuiltInRules_CopyTextOfTheWholeTree() =>
        Assert.Equal("xyz", T.Out(T.Sheet(""), Xml));

    [Fact]
    public void ApplyTemplates_WithoutSelect_ProcessesChildren() =>
        Assert.Equal("<r>[x][yz]</r>", T.Out(T.Sheet(
            "<xsl:template match=\"/doc\"><r><xsl:apply-templates/></r></xsl:template>" +
            "<xsl:template match=\"a\">[<xsl:value-of select=\".\"/>]</xsl:template>" +
            "<xsl:template match=\"b\">[<xsl:value-of select=\".\"/>]</xsl:template>"), Xml));

    [Fact]
    public void ApplyTemplates_SelectAndPositionAndLast() =>
        Assert.Equal("1of3 2of3 3of3 ", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/i\"/></xsl:template>" +
            "<xsl:template match=\"i\"><xsl:value-of select=\"position(), 'of', last()\" separator=\"\"/><xsl:text> </xsl:text></xsl:template>"),
            "<doc><i/><i/><i/></doc>"));

    [Fact]
    public void Priority_MoreSpecificPatternWins() =>
        Assert.Equal("a-specific", T.Out(T.Sheet(
            "<xsl:template match=\"*\">any</xsl:template>" +
            "<xsl:template match=\"a\">a-specific</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/a\"/></xsl:template>"), Xml));

    [Fact]
    public void Priority_ExplicitPriorityBeatsDefault() =>
        Assert.Equal("star", T.Out(T.Sheet(
            "<xsl:template match=\"*\" priority=\"5\">star</xsl:template>" +
            "<xsl:template match=\"a\">a</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/a\"/></xsl:template>"), Xml));

    [Fact]
    public void Priority_TieGoesToLastTemplate() =>
        Assert.Equal("second", T.Out(T.Sheet(
            "<xsl:template match=\"a\">first</xsl:template>" +
            "<xsl:template match=\"a\">second</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/a\"/></xsl:template>"), Xml));

    // The nodes visited, in document order: doc, a, @id, "x", b, "y", c, "z", comment, pi. 'M' = the pattern matched, '.' = it did not.
    [Theory]
    [InlineData("doc", "M.........")]
    [InlineData("*", "MM..M.M...")]
    [InlineData("doc/*", ".M..M.....")]
    [InlineData("a", ".M........")]
    [InlineData("doc/a", ".M........")]
    [InlineData("/doc/a", ".M........")]
    [InlineData("/doc", "M.........")]
    [InlineData("doc//c", "......M...")]
    [InlineData("//c", "......M...")]
    [InlineData("a|c", ".M....M...")]
    [InlineData("b/c", "......M...")]
    [InlineData("a[@id='1']", ".M........")]
    [InlineData("a[@id='2']", "..........")]
    [InlineData("*[2]", "....M.....")]
    [InlineData("@id", "..M.......")]
    [InlineData("@*", "..M.......")]
    [InlineData("a/@id", "..M.......")]
    [InlineData("text()", "...M.M.M..")]
    [InlineData("a/text()", "...M......")]
    [InlineData("comment()", "........M.")]
    [InlineData("processing-instruction()", ".........M")]
    [InlineData("processing-instruction('pi')", ".........M")]
    [InlineData("processing-instruction('other')", "..........")]
    [InlineData("node()", "MM.MMMMMMM")]
    [InlineData("b/text()[1]", ".....M....")]
    [InlineData("child::a", ".M........")]
    [InlineData("element()", "MM..M.M...")]
    [InlineData("element(a)", ".M........")]
    [InlineData("attribute(id)", "..M.......")]
    [InlineData("*[@id]", ".M........")]
    [InlineData("*:c", "......M...")]
    public void PatternForms(string pattern, string expected)
    {
        string xsl = T.Sheet(
            $"<xsl:template match=\"{pattern}\" priority=\"10\">M</xsl:template>" +
            "<xsl:template match=\"node()|@*\" priority=\"-100\">.</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"//(node() | @*)\"/></xsl:template>");
        Assert.Equal(expected, T.Out(xsl, Xml));
    }

    [Fact]
    public void Attributes_AreMatchedByAttributePatterns() =>
        Assert.Equal("id=1;", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/a/@*\"/></xsl:template>" +
            "<xsl:template match=\"@id\"><xsl:value-of select=\"name(), '=', .\" separator=\"\"/>;</xsl:template>"), Xml));

    [Fact]
    public void BuiltInRule_ForAttributeCopiesValue() =>
        Assert.Equal("1", T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/a/@id\"/></xsl:template>"), Xml));

    [Fact]
    public void BuiltInRule_CommentsAndPIsProduceNothing() =>
        Assert.Equal("", T.Out(T.Sheet("<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc/comment() | /doc/processing-instruction()\"/></xsl:template>"), Xml));

    [Fact]
    public void Modes_SelectSeparateRuleSets() =>
        Assert.Equal("[default][m1][m2]", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"/><xsl:apply-templates select=\"/doc\" mode=\"m1\"/><xsl:apply-templates select=\"/doc\" mode=\"m2\"/></xsl:template>" +
            "<xsl:template match=\"doc\">[default]</xsl:template>" +
            "<xsl:template match=\"doc\" mode=\"m1\">[m1]</xsl:template>" +
            "<xsl:template match=\"doc\" mode=\"m2 m3\">[m2]</xsl:template>")));

    [Fact]
    public void Modes_AllAppliesToEveryMode() =>
        Assert.Equal("[all][all]", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"/><xsl:apply-templates select=\"/doc\" mode=\"m1\"/></xsl:template>" +
            "<xsl:template match=\"doc\" mode=\"#all\">[all]</xsl:template>")));

    [Fact]
    public void Modes_CurrentKeepsTheModeOfTheEnclosingRule() =>
        Assert.Equal("[outer:[inner]]", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\" mode=\"m\"/></xsl:template>" +
            "<xsl:template match=\"doc\" mode=\"m\">[outer:<xsl:apply-templates select=\"/doc/a\" mode=\"#current\"/>]</xsl:template>" +
            "<xsl:template match=\"a\" mode=\"m\">[inner]</xsl:template>"), Xml));

    [Fact]
    public void InitialMode_StartsInThatMode() =>
        Assert.Equal("[m]", T.Out(T.Sheet(
            "<xsl:template match=\"/\">[default]</xsl:template><xsl:template match=\"/\" mode=\"m\">[m]</xsl:template>"),
            setup: t => t.InitialMode = new QName("", "m")));

    [Fact]
    public void InitialTemplate_RunsNamedTemplateWithoutContextItem()
    {
        var exe = T.Compile(T.Sheet("<xsl:template name=\"start\">hello <xsl:value-of select=\"1 + 1\"/></xsl:template>"));
        var t = exe.CreateTransformation();
        t.InitialTemplate = new QName("", "start");
        var r = t.Transform();
        Assert.Equal("hello 2", r.Serialize(r.Serialization with { OmitXmlDeclaration = true }));
    }

    [Fact]
    public void InitialTemplate_Unknown_IsXTDE0040() =>
        Assert.Equal("XTDE0040", T.Code(T.Sheet(""), setup: t => t.InitialTemplate = new QName("", "nope")));

    [Fact]
    public void NoContextItemAndNoInitialTemplate_IsXTDE0040()
    {
        var t = T.Compile(T.Sheet("")).CreateTransformation();
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform());
        Assert.Equal("XTDE0040", e.ErrorCode);
    }

    [Fact]
    public void ApplyTemplates_NonNodeItem_IsXTTE0520() =>
        Assert.Equal("XTTE0520", T.CodeOfBody("<xsl:apply-templates select=\"1\"/>"));

    [Fact]
    public void ApplyTemplates_Params_ArePassedToTemplates() =>
        Assert.Equal("[7|d]", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:apply-templates select=\"/doc\"><xsl:with-param name=\"x\" select=\"7\"/></xsl:apply-templates></xsl:template>" +
            "<xsl:template match=\"doc\"><xsl:param name=\"x\" select=\"0\"/><xsl:param name=\"y\">d</xsl:param>[<xsl:value-of select=\"$x, $y\" separator=\"|\"/>]</xsl:template>")));

    [Fact]
    public void TemplateParam_Required_IsXTDE0700WhenMissing() =>
        Assert.Equal("XTDE0700", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:param name=\"x\" required=\"yes\"/></xsl:template>")));

    [Fact]
    public void TemplateParam_DefaultMayUseEarlierParam() =>
        Assert.Equal("2,4", T.Out(T.Sheet(
            "<xsl:template match=\"/\"><xsl:param name=\"a\" select=\"2\"/><xsl:param name=\"b\" select=\"$a * 2\"/><xsl:value-of select=\"$a, $b\" separator=\",\"/></xsl:template>")));

    [Fact]
    public void Template_TunnelParam_IsRejectedForNow() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:param name=\"a\" tunnel=\"yes\"/></xsl:template>")));

    [Fact]
    public void DocumentNodePattern_MatchesOnlyTheDocumentNode() =>
        Assert.Equal("[doc-node]", T.Out(T.Sheet("<xsl:template match=\"document-node()\">[doc-node]</xsl:template>")));

    [Fact]
    public void SlashPattern_MatchesTheDocumentNode() =>
        Assert.Equal("root", T.Out(T.Sheet("<xsl:template match=\"/\">root</xsl:template>")));

    // ---------------------------------------------------------------- variables and parameters

    [Fact]
    public void Variable_SelectAndContent() =>
        Assert.Equal("3|<e>x</e>|x", T.Do(
            "<xsl:variable name=\"n\" select=\"1 + 2\"/><xsl:variable name=\"t\"><e>x</e></xsl:variable>" +
            "<xsl:value-of select=\"$n\"/>|<xsl:copy-of select=\"$t\"/>|<xsl:value-of select=\"$t\"/>"));

    [Fact]
    public void Variable_WithoutSelectOrContent_IsEmptyString() =>
        Assert.Equal("[0]", T.Do("<xsl:variable name=\"v\"/>[<xsl:value-of select=\"string-length($v)\"/>]"));

    [Fact]
    public void Variable_ScopeEndsWithTheEnclosingConstructor() =>
        Assert.Equal("XPST0008", T.CodeOfBody("<xsl:if test=\"true()\"><xsl:variable name=\"v\" select=\"1\"/></xsl:if><xsl:value-of select=\"$v\"/>"));

    [Fact]
    public void Variable_ShadowsOuterVariableInInnerScope() =>
        Assert.Equal("1,2,1", T.Do(
            "<xsl:variable name=\"v\" select=\"1\"/><xsl:value-of select=\"$v\"/>,<xsl:if test=\"true()\"><xsl:variable name=\"v\" select=\"2\"/><xsl:value-of select=\"$v\"/></xsl:if>,<xsl:value-of select=\"$v\"/>"));

    [Fact]
    public void Variable_InForEachDoesNotAccumulateScope() =>
        Assert.Equal("2,4,6,", T.Do("<xsl:for-each select=\"1 to 3\"><xsl:variable name=\"d\" select=\". * 2\"/><xsl:value-of select=\"$d\"/>,</xsl:for-each>"));

    [Fact]
    public void Variable_InitialisedFromOtherVariableDeclaredEarlier() =>
        Assert.Equal("6", T.Do("<xsl:variable name=\"a\" select=\"2\"/><xsl:variable name=\"b\" select=\"$a * 3\"/><xsl:value-of select=\"$b\"/>"));

    [Fact]
    public void GlobalVariable_VisibleInTemplatesAndOtherGlobals() =>
        Assert.Equal("5/10", T.Out(T.Sheet(
            "<xsl:variable name=\"b\" select=\"$a * 2\"/><xsl:variable name=\"a\" select=\"5\"/>" +
            "<xsl:template match=\"/\"><xsl:value-of select=\"$a, $b\" separator=\"/\"/></xsl:template>")));

    [Fact]
    public void GlobalVariable_Circular_IsXTDE0640() =>
        Assert.Equal("XTDE0640", T.Code(T.Sheet(
            "<xsl:variable name=\"a\" select=\"$b\"/><xsl:variable name=\"b\" select=\"$a\"/><xsl:template match=\"/\"><xsl:value-of select=\"$a\"/></xsl:template>")));

    [Fact]
    public void GlobalVariable_Unused_IsNeverEvaluated() =>
        Assert.Equal("ok", T.Out(T.Sheet(
            "<xsl:variable name=\"bad\" select=\"1 div 'x'\"/><xsl:template match=\"/\">ok</xsl:template>")));

    [Fact]
    public void GlobalVariable_HasInitialContextItemAsFocus() =>
        Assert.Equal("doc", T.Out(T.Sheet(
            "<xsl:variable name=\"n\" select=\"name(/*)\"/><xsl:template match=\"/\"><xsl:value-of select=\"$n\"/></xsl:template>")));

    [Fact]
    public void GlobalParam_TakesSuppliedValueOrDefault()
    {
        string xsl = T.Sheet("<xsl:param name=\"p\" select=\"'default'\"/><xsl:template match=\"/\"><xsl:value-of select=\"$p\"/></xsl:template>");
        Assert.Equal("default", T.Out(xsl));
        Assert.Equal("given", T.Out(xsl, setup: t => t.Parameters[new QName("", "p")] = XsString.Of("given")));
    }

    [Fact]
    public void GlobalParam_RequiredAndMissing_IsXTDE0050() =>
        Assert.Equal("XTDE0050", T.Code(T.Sheet("<xsl:param name=\"p\" required=\"yes\"/><xsl:template match=\"/\"/>")));

    [Fact]
    public void GlobalVariable_Duplicate_IsXTSE0630() =>
        Assert.Equal("XTSE0630", T.Code(T.Sheet("<xsl:variable name=\"v\" select=\"1\"/><xsl:variable name=\"v\" select=\"2\"/>")));

    [Fact]
    public void Variable_BothSelectAndContent_IsXTSE0620() =>
        Assert.Equal("XTSE0620", T.CodeOfBody("<xsl:variable name=\"v\" select=\"1\">x</xsl:variable>"));

    // ---------------------------------------------------------------- sequence / message

    [Fact]
    public void Sequence_AtomicValuesAreSeparatedBySpaces() =>
        Assert.Equal("1 2 3", T.Do("<xsl:sequence select=\"1 to 3\"/>"));

    [Fact]
    public void Sequence_MixedNodesAndAtomicValues() =>
        Assert.Equal("<a/>x y<b/>", T.Do("<a/><xsl:sequence select=\"'x', 'y'\"/><b/>"));

    [Fact]
    public void Sequence_SelectedNodesAreCopiedIntoTheResult() =>
        Assert.Equal("<i>1</i><i>2</i>", T.Do("<xsl:sequence select=\"/doc/i\"/>", "<doc><i>1</i><i>2</i></doc>"));

    [Fact]
    public void Message_IsCapturedByTheHandler()
    {
        var messages = new List<string>();
        T.Run(T.Body("<xsl:message>hello <xsl:value-of select=\"1 + 1\"/></xsl:message><xsl:message select=\"'a', 'b'\"/>"),
            setup: t => t.MessageHandler = messages.Add);
        Assert.Equal(["hello 2", "a b"], messages);
    }

    [Fact]
    public void Message_TerminateYes_IsXTMM9000() =>
        Assert.Equal("XTMM9000", T.CodeOfBody("<xsl:message terminate=\"yes\">stop</xsl:message>never"));

    [Fact]
    public void Message_TerminateNo_Continues() =>
        Assert.Equal("done", T.Do("<xsl:message terminate=\"no\">m</xsl:message>done"));

    // ---------------------------------------------------------------- AVT

    [Theory]
    [InlineData("a{1+1}b", "a2b")]
    [InlineData("{{x}}", "{x}")]
    [InlineData("{'}'}", "}")]
    [InlineData("{1,2,3}", "1 2 3")]
    [InlineData("{()}", "")]
    [InlineData("x{/doc/@a}{/doc/@a}", "x11")]
    [InlineData("{'{'}", "{")]
    public void AttributeValueTemplates(string avt, string expected) =>
        Assert.Equal($"<e v=\"{expected}\"/>", T.Do($"<e v=\"{avt}\"/>", "<doc a='1'/>"));

    [Theory]
    [InlineData("{")]
    [InlineData("{1+")]
    public void AttributeValueTemplate_Malformed_IsAStaticError(string avt)
    {
        string? code = T.CodeOfBody($"<e v=\"{avt}\"/>");
        Assert.True(code is "XTSE0350" or "XPST0003", code);
    }

    [Fact]
    public void AttributeValueTemplate_UnmatchedRightCurlyBracket_IsXTSE0370() =>
        Assert.Equal("XTSE0370", T.CodeOfBody("<e v=\"a}b\"/>"));

    [Fact]
    public void AttributeValueTemplate_UndeclaredVariable_IsXPST0008() =>
        Assert.Equal("XPST0008", T.CodeOfBody("<e v=\"{$nope}\"/>"));

    [Fact]
    public void XPathSyntaxError_InSelect_IsXPST0003() =>
        Assert.Equal("XPST0003", T.CodeOfBody("<xsl:value-of select=\"1 +\"/>"));
}
