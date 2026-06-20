using Xslt.Transform.Patterns;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;

namespace Xslt.Transform.Tests.Patterns;

/// <summary>E1: <c>Pattern.UsesFocus</c> finds position()/last() inside every AST node kind, including the XPath 3.x ones.</summary>
public class PatternFocusTests
{
    private static bool Uses(string xpath) => Pattern.UsesFocus(XPathParser.Parse(xpath, null, false, XPathLanguageVersion.XPath31));

    [Theory]
    [InlineData("position()")]
    [InlineData("last() - 1")]
    [InlineData("(1, position())")]
    [InlineData("position() => string()")]
    [InlineData("(1 to 3) ! (. + position())")]
    [InlineData("last() ! string(.)")]
    [InlineData("let $x := position() return $x")]
    [InlineData("let $x := 1 return $x + last()")]
    [InlineData("map { 'a': position() }")]
    [InlineData("map { last(): 1 }")]
    [InlineData("[position(), 2]")]
    [InlineData("array { last() }")]
    [InlineData("map { 'a': 1 }?(position())")]
    [InlineData("function() { position() }()")]
    [InlineData("(function($a) { $a + last() })(1)")]
    [InlineData("concat(?, position())")]
    [InlineData("a[position() = 1]/b")]
    [InlineData("string-join((1, 2) ! string(position()), ',')")]
    public void DetectsPositionAndLast(string xpath) => Assert.True(Uses(xpath), xpath);

    [Theory]
    [InlineData("@id = 'x'")]
    [InlineData("(1, 2) ! (. + 1)")]
    [InlineData("let $x := 1 return $x")]
    [InlineData("map { 'a': 1 }")]
    [InlineData("[1, 2]")]
    [InlineData("function($a) { $a }(1)")]
    [InlineData("concat(?, 'x')")]
    [InlineData("string(.) => upper-case()")]
    public void NoFocusUse(string xpath) => Assert.False(Uses(xpath), xpath);

    private static readonly XsltCompilerOptions V30 = new() { ProcessorVersion = XsltProcessorVersion.Xslt30 };

    [Fact]
    public void ArrowWithPositionInPredicate_UsesPositionAmongSiblings() =>
        Assert.Equal("[b]", T.Out(T.Sheet(
            "<xsl:template match='/'><xsl:apply-templates select='/r/*'/></xsl:template>" +
            "<xsl:template match=\"*[position() => string() = '2']\">[<xsl:value-of select='name()'/>]</xsl:template>" +
            "<xsl:template match='*'/>"), "<r><a/><b/><c/></r>", options: V30));
}
