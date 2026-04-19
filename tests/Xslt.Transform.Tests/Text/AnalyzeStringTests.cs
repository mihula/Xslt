namespace Xslt.Transform.Tests.Text;

public class AnalyzeStringTests
{
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };   // S4a: 3.0 mode accepts empty input, empty matches and (?:...) groups
    private static string Analyze(string select, string regex, string content, string flags = "") =>
        T.Do($"<out><xsl:analyze-string select=\"{select}\" regex=\"{regex}\"{(flags.Length > 0 ? $" flags=\"{flags}\"" : "")}>{content}</xsl:analyze-string></out>");

    private const string Both =
        "<xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring><xsl:non-matching-substring><xsl:value-of select=\".\"/></xsl:non-matching-substring>";

    [Fact]
    public void MatchingAndNonMatching() =>
        Assert.Equal("<out>a[b]c[b]d</out>", Analyze("'abcbd'", "b", Both));

    [Fact]
    public void MatchAtStartAndEnd() =>
        Assert.Equal("<out>[a]b[a]</out>", Analyze("'aba'", "a", Both));

    [Fact]
    public void NoMatchGivesOnlyNonMatching() =>
        Assert.Equal("<out>xyz</out>", Analyze("'xyz'", "q", Both));

    [Fact]
    public void OnlyMatchingSubstringDropsTheRest() =>
        Assert.Equal("<out>[b][b]</out>", Analyze("'abcbd'", "b", "<xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring>"));

    [Fact]
    public void OnlyNonMatchingSubstringDropsMatches() =>
        Assert.Equal("<out>acd</out>", Analyze("'abcbd'", "b", "<xsl:non-matching-substring><xsl:value-of select=\".\"/></xsl:non-matching-substring>"));

    [Fact]
    public void EmptyInputProducesNothing() =>
        Assert.Equal("<out/>", Analyze("''", "b", Both));

    [Fact]
    public void RegexGroupReturnsCapturedSubstrings() =>
        Assert.Equal("<out>0=abc 1=b</out>",
            Analyze("'abc'", "a(b)c?", "<xsl:matching-substring>0=<xsl:value-of select=\"regex-group(0)\"/> 1=<xsl:value-of select=\"regex-group(1)\"/></xsl:matching-substring>"));

    [Fact]
    public void RegexGroupOfMissingGroupIsEmptyString() =>
        Assert.Equal("<out>[b][][]</out>",
            Analyze("'b'", "(b)", "<xsl:matching-substring>[<xsl:value-of select=\"regex-group(1)\"/>][<xsl:value-of select=\"regex-group(2)\"/>][<xsl:value-of select=\"regex-group(-1)\"/>]</xsl:matching-substring>"));

    [Fact]
    public void RegexGroupOfNonParticipatingGroupIsEmptyString() =>
        Assert.Equal("<out>[a][]</out>",
            Analyze("'a'", "(a)|(b)", "<xsl:matching-substring>[<xsl:value-of select=\"regex-group(1)\"/>][<xsl:value-of select=\"regex-group(2)\"/>]</xsl:matching-substring>"));

    [Fact]
    public void RegexGroupIsEmptyInNonMatchingSubstringAndOutside() =>
        Assert.Equal("<out>[x][]</out>",
            Analyze("'ax'", "(a)", "<xsl:matching-substring/><xsl:non-matching-substring>[<xsl:value-of select=\".\"/>][<xsl:value-of select=\"regex-group(1)\"/>]</xsl:non-matching-substring>"));

    [Fact]
    public void RegexGroupIsRestoredAfterNestedAnalyzeString() =>
        Assert.Equal("<out>[a:x:a]</out>",
            Analyze("'a'", "(a)",
                "<xsl:matching-substring>[<xsl:value-of select=\"regex-group(1)\"/>:" +
                "<xsl:analyze-string select=\"'x'\" regex=\"(x)\"><xsl:matching-substring><xsl:value-of select=\"regex-group(1)\"/></xsl:matching-substring></xsl:analyze-string>" +
                ":<xsl:value-of select=\"regex-group(1)\"/>]</xsl:matching-substring>"));

    [Fact]
    public void PositionAndLastCountMatchingAndNonMatchingSubstrings() =>
        Assert.Equal("<out>1/3:a;2/3:b;3/3:c;</out>",
            Analyze("'abc'", "b",
                "<xsl:matching-substring><xsl:value-of select=\"concat(position(), '/', last(), ':', ., ';')\"/></xsl:matching-substring>" +
                "<xsl:non-matching-substring><xsl:value-of select=\"concat(position(), '/', last(), ':', ., ';')\"/></xsl:non-matching-substring>"));

    [Fact]
    public void ContextItemIsAnAtomicString() =>
        Assert.Equal("<out>string</out>",
            T.Out(T.Body("<out><xsl:analyze-string select=\"'a'\" regex=\"a\"><xsl:matching-substring>" +
                         "<xsl:value-of select=\"if (. instance of xs:string) then 'string' else 'other'\"/></xsl:matching-substring></xsl:analyze-string></out>",
                "xmlns:xs=\"http://www.w3.org/2001/XMLSchema\" exclude-result-prefixes=\"xs\"")));

    [Fact]
    public void CurrentIsTheSubstring() =>
        Assert.Equal("<out>[b]</out>",
            Analyze("'abc'", "b", "<xsl:matching-substring>[<xsl:value-of select=\"current()\"/>]</xsl:matching-substring>"));

    private const string FnNs = "xmlns:f=\"urn:f\" exclude-result-prefixes=\"f\"";

    [Fact]
    public void RegexGroupIsEmptyInsideAStylesheetFunction()
    {
        string xsl = T.Sheet(
            "<xsl:function name=\"f:g\"><xsl:sequence select=\"concat('[', regex-group(1), ']')\"/></xsl:function>" +
            "<xsl:template match=\"/\"><out><xsl:analyze-string select=\"'a'\" regex=\"(a)\"><xsl:matching-substring>" +
            "<xsl:value-of select=\"regex-group(1), f:g()\"/>:<xsl:value-of select=\"regex-group(1)\"/></xsl:matching-substring></xsl:analyze-string></out></xsl:template>", FnNs);
        Assert.Equal("<out>a []:a</out>", T.Out(xsl));
    }

    [Fact]
    public void RegexGroupSurvivesApplyTemplatesAndCallTemplate()
    {
        string xsl = T.Sheet(
            "<xsl:template match=\"e\"><xsl:value-of select=\"regex-group(1)\"/></xsl:template>" +
            "<xsl:template name=\"n\"><xsl:value-of select=\"regex-group(1)\"/></xsl:template>" +
            "<xsl:template match=\"/\"><xsl:variable name=\"e\" select=\"/doc/e\"/><out><xsl:analyze-string select=\"'a'\" regex=\"(a)\"><xsl:matching-substring>" +
            "<xsl:apply-templates select=\"$e\"/>-<xsl:call-template name=\"n\"/></xsl:matching-substring></xsl:analyze-string></out></xsl:template>");
        Assert.Equal("<out>a-a</out>", T.Out(xsl, "<doc><e/></doc>"));
    }

    [Fact]
    public void RegexGroupIsEmptyWhileAPatternIsEvaluated()
    {
        string xsl = T.Sheet(
            "<xsl:template match=\"e[. = regex-group(1)]\">matched</xsl:template>" +
            "<xsl:template match=\"/\"><xsl:variable name=\"e\" select=\"/doc/e\"/><out><xsl:analyze-string select=\"'a'\" regex=\"(a)\"><xsl:matching-substring>" +
            "<xsl:apply-templates select=\"$e\"/></xsl:matching-substring></xsl:analyze-string></out></xsl:template>");
        Assert.Equal("<out>a</out>", T.Out(xsl, "<doc><e>a</e></doc>"));
    }

    [Fact]
    public void FocusIsRestoredAfterTheInstruction()
    {
        string xsl = T.Body("<out><xsl:for-each select=\"('p','q')\"><xsl:analyze-string select=\"'xay'\" regex=\"a\"><xsl:matching-substring/></xsl:analyze-string><xsl:value-of select=\".\"/><xsl:value-of select=\"position()\"/></xsl:for-each></out>");
        Assert.Equal("<out>p1q2</out>", T.Out(xsl));
    }

    [Fact]
    public void RegexAndFlagsAreAttributeValueTemplates()
    {
        string xsl = T.Body("<xsl:variable name=\"re\" select=\"'B'\"/><out><xsl:analyze-string select=\"'abc'\" regex=\"{$re}\" flags=\"{'i'}\">" +
                            "<xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring><xsl:non-matching-substring><xsl:value-of select=\".\"/></xsl:non-matching-substring></xsl:analyze-string></out>");
        Assert.Equal("<out>a[b]c</out>", T.Out(xsl));
    }

    [Fact]
    public void FlagSTurnsDotIntoAnyCharacter() =>
        Assert.Equal("<out>[a\nb]</out>", Analyze("'a&#10;b'", "a.b", "<xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring>", "s"));

    [Fact]
    public void UntypedAtomicSelectIsAccepted() =>
        Assert.Equal("<out>[a]</out>", T.Out(T.Body("<out><xsl:analyze-string select=\"/doc/@a\" regex=\"a\"><xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring></xsl:analyze-string></out>"), "<doc a=\"a\"/>"));

    [Fact]
    public void MatchingSubstringMayContainFallbackAfterIt() =>
        Assert.Equal("<out>[a]</out>", Analyze("'a'", "a", "<xsl:matching-substring>[<xsl:value-of select=\".\"/>]</xsl:matching-substring><xsl:fallback><x/></xsl:fallback>"));

    // ---------------------------------------------------------------- errors

    [Fact]
    public void InvalidRegexIsXTDE1140() =>
        Assert.Equal("XTDE1140", T.CodeOfBody("<xsl:analyze-string select=\"'a'\" regex=\"(\"><xsl:matching-substring/></xsl:analyze-string>"));

    [Fact]
    public void NonCapturingGroupIsInvalidInXslt2() =>
        Assert.Equal("XTDE1140", T.Code(T.Body("<xsl:analyze-string select=\"'a'\" regex=\"(?:a)\"><xsl:matching-substring/></xsl:analyze-string>"), options: V20));

    [Fact]
    public void InvalidFlagsIsXTDE1145() =>
        Assert.Equal("XTDE1145", T.Code(T.Body("<xsl:analyze-string select=\"'a'\" regex=\"a\" flags=\"q\"><xsl:matching-substring/></xsl:analyze-string>"), options: V20));

    [Fact]
    public void RegexMatchingTheEmptyStringIsXTDE1150() =>
        Assert.Equal("XTDE1150", T.Code(T.Body("<xsl:analyze-string select=\"'a'\" regex=\"a*\"><xsl:matching-substring/></xsl:analyze-string>"), options: V20));

    [Fact]
    public void NumberSelectIsATypeError() =>
        Assert.Equal("XPTY0004", T.CodeOfBody("<xsl:analyze-string select=\"22\" regex=\"a\"><xsl:matching-substring/></xsl:analyze-string>"));

    [Fact]
    public void EmptySelectIsATypeError() =>
        Assert.Equal("XPTY0004", T.Code(T.Body("<xsl:analyze-string select=\"()\" regex=\"a\"><xsl:matching-substring/></xsl:analyze-string>"), options: V20));

    [Fact]
    public void SequenceSelectIsATypeError() =>
        Assert.Equal("XPTY0004", T.CodeOfBody("<xsl:analyze-string select=\"('a','b')\" regex=\"a\"><xsl:matching-substring/></xsl:analyze-string>"));

    [Fact]
    public void NeitherSubstringIsXTSE1130() =>
        Assert.Equal("XTSE1130", T.CodeOfBody("<xsl:analyze-string select=\"'a'\" regex=\"a\"/>"));

    [Fact]
    public void NonMatchingBeforeMatchingIsXTSE0010() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:analyze-string select=\"'a'\" regex=\"a\"><xsl:non-matching-substring/><xsl:matching-substring/></xsl:analyze-string>"));

    [Fact]
    public void FallbackBeforeNonMatchingIsXTSE0010() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:analyze-string select=\"'a'\" regex=\"a\"><xsl:matching-substring/><xsl:fallback/><xsl:non-matching-substring/></xsl:analyze-string>"));

    [Fact]
    public void ForeignContentIsXTSE0010() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:analyze-string select=\"'a'\" regex=\"a\"><xsl:matching-substring/><xsl:value-of select=\"1\"/></xsl:analyze-string>"));

    [Fact]
    public void MissingRegexIsXTSE0010() =>
        Assert.Equal("XTSE0010", T.CodeOfBody("<xsl:analyze-string select=\"'a'\"><xsl:matching-substring/></xsl:analyze-string>"));
}
