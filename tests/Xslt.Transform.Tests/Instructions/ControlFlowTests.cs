namespace Xslt.Transform.Tests.Instructions;

/// <summary>Work package S3: xsl:iterate, xsl:try, conditional content construction, xsl:fork, xsl:message 3.0 and xsl:sequence content (XSLT 3.0 mode).</summary>
public class ControlFlowTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" xmlns:e=\"http://example.com/e\" exclude-result-prefixes=\"err xs e\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static string Do(string body, string xml = "<doc/>", string decls = "") => T.Out(Sheet(body, decls), xml, options: V30);

    private static string? Code(string body, string xml = "<doc/>", string decls = "") => T.Code(Sheet(body, decls), xml, options: V30);

    // ---------------------------------------------------------------- xsl:iterate

    [Fact]
    public void Iterate_RunningTotal() =>
        Assert.Equal("<r>1,3,6</r>", Do("<r><xsl:iterate select=\"1 to 3\"><xsl:param name=\"t\" select=\"0\"/><xsl:if test=\"$t gt 0\">,</xsl:if><xsl:value-of select=\"$t + .\"/><xsl:next-iteration><xsl:with-param name=\"t\" select=\"$t + .\"/></xsl:next-iteration></xsl:iterate></r>"));

    [Fact]
    public void Iterate_BreakEndsTheLoopAndAddsItsContent() =>
        Assert.Equal("<r>12stop</r>", Do("<r><xsl:iterate select=\"1 to 5\"><xsl:choose><xsl:when test=\". = 3\"><xsl:break>stop</xsl:break></xsl:when><xsl:otherwise><xsl:value-of select=\".\"/></xsl:otherwise></xsl:choose></xsl:iterate></r>"));

    [Fact]
    public void Iterate_BreakWithSelect() =>
        Assert.Equal("<r>1[x]</r>", Do("<r><xsl:iterate select=\"1 to 5\"><xsl:value-of select=\".\"/><xsl:if test=\". = 1\"><xsl:break select=\"'[x]'\"/></xsl:if></xsl:iterate></r>"));

    [Fact]
    public void Iterate_OnCompletionSeesTheFinalParameters() =>
        Assert.Equal("<r>ab:2</r>", Do("<r><xsl:iterate select=\"('a','b')\"><xsl:param name=\"n\" select=\"0\"/><xsl:on-completion><xsl:value-of select=\"concat(':', $n)\"/></xsl:on-completion><xsl:value-of select=\".\"/><xsl:next-iteration><xsl:with-param name=\"n\" select=\"$n + 1\"/></xsl:next-iteration></xsl:iterate></r>"));

    [Fact]
    public void Iterate_OnCompletionSkippedAfterBreak() =>
        Assert.Equal("<r>a</r>", Do("<r><xsl:iterate select=\"('a','b')\"><xsl:on-completion>done</xsl:on-completion><xsl:value-of select=\".\"/><xsl:break/></xsl:iterate></r>"));

    [Fact]
    public void Iterate_OnCompletionHasNoContextItem() =>
        Assert.Equal("XPDY0002", Code("<r><xsl:iterate select=\"1 to 2\"><xsl:on-completion><xsl:value-of select=\".\"/></xsl:on-completion></xsl:iterate></r>"));

    [Fact]
    public void Iterate_PositionAndLast() =>
        Assert.Equal("<r>1/3 2/3 3/3</r>", Do("<r><xsl:iterate select=\"1 to 3\"><xsl:if test=\"position() gt 1\"><xsl:text> </xsl:text></xsl:if><xsl:value-of select=\"position(), last()\" separator=\"/\"/></xsl:iterate></r>"));

    [Fact]
    public void Iterate_ParameterNotSuppliedKeepsItsValue() =>
        Assert.Equal("<r>0-0-0</r>", Do("<r><xsl:iterate select=\"1 to 3\"><xsl:param name=\"a\" select=\"0\"/><xsl:param name=\"b\" select=\"0\"/><xsl:if test=\". gt 1\">-</xsl:if><xsl:value-of select=\"$a\"/><xsl:next-iteration><xsl:with-param name=\"b\" select=\"$b + 1\"/></xsl:next-iteration></xsl:iterate></r>"));

    [Theory]
    [InlineData("<xsl:iterate select=\"1\"><xsl:break/><x/></xsl:iterate>", "XTSE3120")]                                  // not last
    [InlineData("<xsl:iterate select=\"1\"><xsl:for-each select=\"1\"><xsl:break/></xsl:for-each></xsl:iterate>", "XTSE3120")] // inside for-each
    [InlineData("<xsl:iterate select=\"1\"><x><xsl:break/></x></xsl:iterate>", "XTSE3120")]                                 // inside a literal result element
    [InlineData("<xsl:break/>", "XTSE0010")]                                                                                  // outside xsl:iterate
    [InlineData("<xsl:next-iteration/>", "XTSE0010")]
    [InlineData("<xsl:iterate select=\"1\"><x/><xsl:param name=\"p\"/></xsl:iterate>", "XTSE0010")]                          // param after content
    [InlineData("<xsl:iterate select=\"1\"><xsl:param name=\"p\"/><xsl:param name=\"p\"/></xsl:iterate>", "XTSE0580")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:param name=\"p\" select=\"1\"/><xsl:next-iteration><xsl:with-param name=\"q\" select=\"1\"/></xsl:next-iteration></xsl:iterate>", "XTSE3130")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:param name=\"p\" select=\"1\"/><xsl:next-iteration><xsl:with-param name=\"p\" select=\"1\"/><xsl:with-param name=\"p\" select=\"1\"/></xsl:next-iteration></xsl:iterate>", "XTSE0670")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:break select=\"1\">x</xsl:break></xsl:iterate>", "XTSE3125")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:on-completion select=\"1\">x</xsl:on-completion></xsl:iterate>", "XTSE3125")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:param name=\"p\" as=\"xs:integer\"/></xsl:iterate>", "XTSE3520")]
    public void Iterate_StaticErrors(string body, string code) => Assert.Equal(code, Code(body));

    // ---------------------------------------------------------------- xsl:try

    [Fact]
    public void Try_CatchesDynamicError() =>
        Assert.Equal("<r>caught</r>", Do("<r><xsl:try><xsl:value-of select=\"1 div 0\"/><xsl:catch>caught</xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_NoErrorKeepsTheOutput() =>
        Assert.Equal("<r>ok</r>", Do("<r><xsl:try>ok<xsl:catch>no</xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_RollsBackOutputOfTheFailedAttempt() =>
        Assert.Equal("<r><c/></r>", Do("<r><xsl:try><a b=\"1\">text</a><xsl:value-of select=\"1 div 0\"/><xsl:catch><c/></xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_RollbackOutputNo_ErrorAfterOutputIsXTDE3530() =>
        Assert.Equal("XTDE3530", T.CodeOfBody("<r><xsl:try rollback-output=\"no\"><a/><xsl:value-of select=\"1 div 0\"/><xsl:catch><c/></xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_SelectForm() =>
        Assert.Equal("<r>fallback</r>", Do("<r><xsl:try select=\"1 div 0\"><xsl:catch select=\"'fallback'\"/></xsl:try></r>"));

    [Fact]
    public void Try_ErrVariables() =>
        Assert.Equal("<r>FOAR0001|http://www.w3.org/2005/xqt-errors|true</r>", Do(
            "<r><xsl:try select=\"1 div 0\"><xsl:catch><xsl:value-of select=\"local-name-from-QName($err:code), namespace-uri-from-QName($err:code), exists($err:description)\" separator=\"|\"/></xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_FirstMatchingCatchWins() =>
        Assert.Equal("<r>zero</r>", Do(
            "<r><xsl:try select=\"1 div 0\"><xsl:catch errors=\"err:XPTY0004\" select=\"'type'\"/><xsl:catch errors=\"err:FOAR0001 err:FORG0001\" select=\"'zero'\"/><xsl:catch select=\"'any'\"/></xsl:try></r>"));

    [Fact]
    public void Try_NoMatchingCatchRethrows() =>
        Assert.Equal("FOAR0001", Code("<r><xsl:try select=\"1 div 0\"><xsl:catch errors=\"err:XPTY0004\" select=\"1\"/></xsl:try></r>"));

    [Fact]
    public void Try_WildcardNameTests() =>
        Assert.Equal("<r>a</r>", Do("<r><xsl:try select=\"1 div 0\"><xsl:catch errors=\"*:FOAR0001\" select=\"'a'\"/></xsl:try></r>"));

    [Fact]
    public void Try_ErrorInCatchPropagates() =>
        Assert.Equal("FOAR0001", Code("<r><xsl:try select=\"error()\"><xsl:catch><xsl:value-of select=\"1 div 0\"/></xsl:catch></xsl:try></r>"));

    [Fact]
    public void Try_IsNotCaughtForGlobalVariableErrors() =>
        Assert.Equal("FOAR0001", Code("<r><xsl:try><xsl:value-of select=\"$g\"/><xsl:catch>c</xsl:catch></xsl:try></r>", decls: "<xsl:variable name=\"g\" select=\"1 div 0\"/>"));

    [Fact]
    public void Try_NestedInIterateBodyIsATailPosition() =>
        Assert.Equal("<r>12</r>", Do("<r><xsl:iterate select=\"1 to 5\"><xsl:try><xsl:value-of select=\".\"/><xsl:if test=\". = 2\"><xsl:break/></xsl:if><xsl:catch/></xsl:try></xsl:iterate></r>"));

    [Theory]
    [InlineData("<xsl:try>x</xsl:try>")]                                                    // no catch
    [InlineData("<xsl:try><xsl:catch/>x</xsl:try>")]                                        // content after catch
    [InlineData("<xsl:try select=\"1\">x<xsl:catch/></xsl:try>")]                           // select and content (XTSE3140 below)
    public void Try_StaticErrors(string body) => Assert.StartsWith("XTSE", Code(body));

    // ---------------------------------------------------------------- xsl:on-empty / on-non-empty / where-populated

    [Fact]
    public void OnEmpty_RunsWhenNothingElseIsProduced() =>
        Assert.Equal("<r>none</r>", Do("<r><xsl:for-each select=\"()\"><x/></xsl:for-each><xsl:on-empty>none</xsl:on-empty></r>"));

    [Fact]
    public void OnEmpty_SkippedWhenContentExists() =>
        Assert.Equal("<r><x/></r>", Do("<r><x/><xsl:on-empty>none</xsl:on-empty></r>"));

    [Fact]
    public void OnEmpty_AttributeCountsAsContent() =>
        Assert.Equal("<r a=\"1\"/>", Do("<r><xsl:attribute name=\"a\">1</xsl:attribute><xsl:on-empty>none</xsl:on-empty></r>"));

    [Fact]
    public void OnEmpty_ZeroLengthTextCountsAsEmpty() =>
        Assert.Equal("<r>none</r>", Do("<r><xsl:value-of select=\"''\"/><xsl:on-empty>none</xsl:on-empty></r>"));

    [Fact]
    public void OnEmpty_WithSelect() =>
        Assert.Equal("<r>23</r>", Do("<r><xsl:on-empty select=\"23\"/></r>"));

    [Fact]
    public void OnNonEmpty_RunsInPlaceWhenContentExists() =>
        Assert.Equal("<r>[<x/>]</r>", Do("<r><xsl:on-non-empty>[</xsl:on-non-empty><x/><xsl:on-non-empty>]</xsl:on-non-empty></r>"));

    [Fact]
    public void OnNonEmpty_SkippedWhenEmpty() =>
        Assert.Equal("<r/>", Do("<r><xsl:for-each select=\"()\"><x/></xsl:for-each><xsl:on-non-empty>[</xsl:on-non-empty></r>"));

    [Fact]
    public void OnNonEmpty_SeesTheVariableInScopeWhereItStands() =>
        Assert.Equal("<r>1<x/></r>", Do("<r><xsl:variable name=\"v\" select=\"1\"/><xsl:on-non-empty select=\"$v\"/><x/><xsl:variable name=\"v2\" select=\"2\"/></r>"));

    [Fact]
    public void OnEmpty_InASequenceConstructorOfTemplateBody() =>
        Assert.Equal("21", Do("<xsl:on-empty select=\"21\"/>"));

    [Theory]
    [InlineData("<r><xsl:on-empty select=\"1\"/><x/></r>")]
    [InlineData("<r><xsl:on-empty select=\"1\"/>text</r>")]
    [InlineData("<r><xsl:on-empty select=\"1\">x</xsl:on-empty></r>")]
    public void OnEmpty_StaticErrors(string body) => Assert.StartsWith("XTSE", Code(body));

    [Fact]
    public void WherePopulated_DropsEmptyItems() =>
        Assert.Equal("<r><a>x</a><c><d/></c></r>", Do("<r><xsl:where-populated><b/><a>x</a><c><d/></c></xsl:where-populated></r>"));

    [Fact]
    public void WherePopulated_DropsZeroLengthAtomicsAndText() =>
        Assert.Equal("<r>23 0</r>", Do("<r><xsl:where-populated><xsl:sequence select=\"23, '', 0, xs:untypedAtomic('')\"/></xsl:where-populated></r>"));

    [Fact]
    public void WherePopulated_ElementWithOnlyAttributesIsEmpty() =>
        Assert.Equal("<r><a x=\"1\">t</a></r>", Do("<r><xsl:where-populated><a x=\"1\">t</a><b x=\"1\"/></xsl:where-populated></r>"));

    [Fact]
    public void WherePopulated_EmptyAttributeAndCommentAreDropped() =>
        Assert.Equal("<r x=\"17\"/>", Do("<r><xsl:where-populated><xsl:attribute name=\"x\" select=\"17\"/><xsl:attribute name=\"x\" select=\"''\"/><xsl:comment/></xsl:where-populated></r>"));

    // ---------------------------------------------------------------- xsl:fork

    [Fact]
    public void Fork_BranchesRunInTurn() =>
        Assert.Equal("<r>1 2 3</r>", Do("<r><xsl:fork><xsl:sequence select=\"1\"/><xsl:sequence select=\"2, 3\"/></xsl:fork></r>"));

    [Fact]
    public void Fork_ForEachGroupBranch() =>
        Assert.Equal("<r>a:2 b:1 </r>", Do("<r><xsl:fork><xsl:for-each-group select=\"('a','b','a')\" group-by=\".\"><xsl:value-of select=\"concat(current-grouping-key(), ':', count(current-group()), ' ')\"/></xsl:for-each-group></xsl:fork></r>"));

    // ---------------------------------------------------------------- xsl:message 3.0

    [Fact]
    public void Message_TerminateAcceptsBooleanValues()
    {
        Assert.Equal("XTMM9000", Code("<xsl:message terminate=\"true\">x</xsl:message>"));
        Assert.Null(Code("<xsl:message terminate=\"false\">x</xsl:message>"));
        Assert.Null(Code("<xsl:message terminate=\"0\">x</xsl:message>"));
        Assert.Equal("XTMM9000", Code("<xsl:message terminate=\"{'1'}\">x</xsl:message>"));
    }

    [Fact]
    public void Message_TerminateAcceptsOnlyYesNoInXslt20()
    {
        var xsl = T.Sheet("<xsl:template match=\"/\"><xsl:message terminate=\"true\">x</xsl:message></xsl:template>");
        Assert.Equal("XTSE0020", T.Code(xsl, options: V20));
    }

    [Fact]
    public void Message_ErrorCodeIsTheErrorOfTerminate() =>
        Assert.Equal("my-code", Code("<xsl:message terminate=\"yes\" error-code=\"e:my-code\">x</xsl:message>"));

    [Fact]
    public void Message_ErrorCodeCaughtWithItsNamespace() =>
        Assert.Equal("<r>my-code|http://example.com/e</r>", Do(
            "<r><xsl:try><xsl:message terminate=\"yes\" error-code=\"e:my-code\">x</xsl:message><xsl:catch errors=\"Q{http://example.com/e}my-code\"><xsl:value-of select=\"local-name-from-QName($err:code), namespace-uri-from-QName($err:code)\" separator=\"|\"/></xsl:catch></xsl:try></r>"));

    [Fact]
    public void Message_InvalidErrorCodeFallsBackToXTMM9000() =>
        Assert.Equal("XTMM9000", Code("<xsl:message terminate=\"yes\" error-code=\"23x\">x</xsl:message>"));

    [Fact]
    public void Message_ErrorCodeIsXTSE0090InXslt20()
    {
        var xsl = T.Sheet("<xsl:template match=\"/\"><xsl:message error-code=\"x\">x</xsl:message></xsl:template>");
        Assert.Equal("XTSE0090", T.Code(xsl, options: V20));
    }

    [Fact]
    public void Message_FreeStandingAttributeDoesNotFailInXslt30() =>
        Assert.Null(Code("<r><xsl:message select=\"/doc/@a\"/></r>", "<doc a='1'/>"));

    // ---------------------------------------------------------------- xsl:sequence with content, xsl:element/@inherit-namespaces

    [Fact]
    public void Sequence_WithContent() =>
        Assert.Equal("<r>ab</r>", Do("<r><xsl:sequence><xsl:text>a</xsl:text><xsl:text>b</xsl:text></xsl:sequence></r>"));

    [Fact]
    public void Sequence_SelectAndContentIsXTSE3185() =>
        Assert.Equal("XTSE3185", Code("<xsl:sequence select=\"1\">x</xsl:sequence>"));

    [Fact]
    public void Sequence_ContentIsXTSE0010InXslt20() =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:sequence>x</xsl:sequence></xsl:template>"), options: V20));

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData("false")]
    public void Element_InheritNamespacesIsABooleanInXslt30(string value) =>
        Assert.Null(Code($"<xsl:element name=\"a\" inherit-namespaces=\"{value}\"/>"));

    [Fact]
    public void Element_InheritNamespacesTrueIsXTSE0020InXslt20() =>
        Assert.Equal("XTSE0020", T.Code(T.Sheet("<xsl:template match=\"/\"><xsl:element name=\"a\" inherit-namespaces=\"true\"/></xsl:template>"), options: V20));

    [Fact]
    public void ValueOf_EmptyIsAllowedInXslt30() =>
        Assert.Null(Code("<r><xsl:value-of/></r>"));

    // ---------------------------------------------------------------- 2.0 mode keeps rejecting the 3.0 elements

    [Theory]
    [InlineData("<xsl:where-populated><a/></xsl:where-populated>")]
    [InlineData("<xsl:on-empty select=\"1\"/>")]
    [InlineData("<xsl:on-non-empty select=\"1\"/>")]
    [InlineData("<xsl:fork><xsl:sequence select=\"1\"/></xsl:fork>")]
    [InlineData("<xsl:iterate select=\"1\"><xsl:break/></xsl:iterate>")]
    [InlineData("<xsl:try select=\"1\"><xsl:catch/></xsl:try>")]
    public void ThreeOnlyInstructions_Xslt20_AreXTSE0010(string body) =>
        Assert.Equal("XTSE0010", T.Code(T.Sheet("<xsl:template match=\"/\">" + body + "</xsl:template>"), options: V20));
}
