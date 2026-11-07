namespace Xslt.Transform.Tests.EntryPointsAndStatics;

/// <summary>Text value templates (expand-text, XSLT 3.0 section 5.7.2).</summary>
public class TextValueTemplateTests
{
    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };
    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };

    private static string Out(string body, string attrs = "expand-text=\"yes\"") => T.Out(T.Body(body, attrs).Replace("version=\"2.0\"", "version=\"3.0\""), options: V30);

    [Fact]
    public void ExpandText_Yes_EvaluatesExpressions() => Assert.Equal("<r>a 3 b</r>", Out("<r>a {1+2} b</r>"));

    [Fact]
    public void ExpandText_NotSet_IsLiteral() => Assert.Equal("<r>a {1+2} b</r>", Out("<r>a {1+2} b</r>", ""));

    [Fact]
    public void ExpandText_No_OnElementOverridesStylesheet() =>
        Assert.Equal("<r>{1+2}</r>", Out("<r xsl:expand-text=\"no\">{1+2}</r>"));

    [Theory]
    [InlineData("true")]
    [InlineData("1")]
    [InlineData(" yes ")]
    public void ExpandText_BooleanSpellings(string v) => Assert.Equal("<r>3</r>", Out("<r>{1+2}</r>", $"expand-text=\"{v}\""));

    [Theory]
    [InlineData("TRUE")]
    [InlineData("")]
    [InlineData("{'yes'}")]
    public void ExpandText_BadValue_IsXTSE0020(string v) =>
        Assert.Equal("XTSE0020", T.Code(T.Body("<r/>", $"expand-text=\"{v}\"").Replace("version=\"2.0\"", "version=\"3.0\""), options: V30));

    [Fact]
    public void DoubledBraces_AreEscapes() => Assert.Equal("<r>{2+2}</r>", Out("<r>{{2+2}}</r>"));

    [Fact]
    public void DoubledBraces_WithExpandTextNo_AreKept() => Assert.Equal("<r>{{2+2}}</r>", Out("<r>{{2+2}}</r>", "expand-text=\"no\""));

    [Fact]
    public void Sequence_IsSpaceSeparated() => Assert.Equal("<r>1 2 3</r>", Out("<r>{1 to 3}</r>"));

    [Fact]
    public void EmptyExpression_IsEmptyString() => Assert.Equal("<r>xyz</r>", Out("<r>x{}y{ (: c :) }z</r>"));

    [Fact]
    public void ClosingBraceInStringAndComment() => Assert.Equal("<r>a}b</r>", Out("<r>{'a}'}{(: } :)'b'}</r>"));

    [Fact]
    public void XslText_IsExpanded() => Assert.Equal("<r>4</r>", Out("<r><xsl:text>{2+2}</xsl:text></r>"));

    [Fact]
    public void InAttributeContent_IsExpanded() => Assert.Equal("<r a=\"4\"/>", Out("<r><xsl:attribute name=\"a\">{2+2}</xsl:attribute></r>"));

    [Fact]
    public void UnclosedBrace_IsXTSE0350() =>
        Assert.Equal("XTSE0350", T.Code(T.Body("<r>{1+2</r>", "expand-text=\"yes\"").Replace("version=\"2.0\"", "version=\"3.0\""), options: V30));

    [Fact]
    public void UnmatchedClosingBrace_IsXTSE0370() =>
        Assert.Equal("XTSE0370", T.Code(T.Body("<r>1}</r>", "expand-text=\"yes\"").Replace("version=\"2.0\"", "version=\"3.0\""), options: V30));

    [Fact]
    public void Xslt20Mode_ExpandTextIsRejected() =>
        Assert.Equal("XTSE0090", T.Code(T.Body("<r>x</r>", "expand-text=\"yes\""), options: V20));

    [Fact]
    public void Xslt20Mode_BracesStayLiteral() => Assert.Equal("<r>{1+2}</r>", T.Out(T.Body("<r>{1+2}</r>"), options: V20));
}
