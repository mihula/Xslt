using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Regex31;

/// <summary>Work package X8: XPath 3.x regular expression differences, gated on the language version (2.0 stays strict).</summary>
public class Regex31Tests
{
    private const XPathLanguageVersion V20 = XPathLanguageVersion.XPath20, V30 = XPathLanguageVersion.XPath30, V31 = XPathLanguageVersion.XPath31;

    private static XdmSequence Run(string xpath, XPathLanguageVersion v) =>
        XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(v)).Evaluate((IItem?)null);

    private static string Code(string xpath, XPathLanguageVersion v)
    {
        try { Run(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private static string Value(string xpath, XPathLanguageVersion v) => X.Str(Run(xpath, v));

    [Theory]
    [InlineData(V20, "FORX0002")]
    [InlineData(V30, "NO-ERROR")]
    [InlineData(V31, "NO-ERROR")]
    public void NonCapturingGroups(XPathLanguageVersion v, string code) => Assert.Equal(code, Code("matches('ab', '(?:a)b')", v));

    [Fact]
    public void NonCapturingGroupsDoNotCount() =>
        Assert.Equal("a-b", Value("replace('ab', '(?:a)(b)', 'a-$1')", V31));

    [Theory]
    [InlineData(V20, "FORX0001")]
    [InlineData(V30, "NO-ERROR")]
    public void QFlagGatedOnVersion(XPathLanguageVersion v, string code) => Assert.Equal(code, Code("matches('a.b', 'a.b', 'q')", v));

    [Fact]
    public void QFlagIsLiteral()
    {
        Assert.Equal("true", Value("matches('x[y-z]', 'x[y-z]', 'q')", V31));
        Assert.Equal("false", Value("matches('xyz', 'x[y-z]', 'q')", V31));
        Assert.Equal("true", Value("matches('x[Y-z]', 'X[y-Z]', 'qi')", V31));
        Assert.Equal("true", Value("matches('(a', '(a', 'q')", V31));
    }

    [Fact]
    public void QFlagIgnoresDotAllAndExtended()
    {
        Assert.Equal("true", Value("matches('a b', 'a b', 'qx')", V31));
        Assert.Equal("false", Value("matches('a' || codepoints-to-string(10) || 'b', 'a.b', 'qs')", V31));
    }

    [Fact]
    public void QFlagMakesReplacementLiteral()
    {
        Assert.Equal("a[$1\\]c", Value("replace('abc', 'b', '[$1\\]', 'q')", V31));
        Assert.Equal("FORX0004", Code("replace('abc', 'b', '$x')", V31));
        Assert.Equal("NO-ERROR", Code("replace('abc', 'b', '$x', 'q')", V31));
    }

    [Fact]
    public void QFlagTokenize() => Assert.Equal("a|b|c", Value("string-join(tokenize('a.b.c', '.', 'q'), '|')", V31));

    [Fact]
    public void ReplaceZeroLengthStillError() => Assert.Equal("FORX0003", Code("replace('abc', 'x*', 'y')", V31));

    [Fact]
    public void Dollar0IsWholeMatch() => Assert.Equal("a[b]c", Value("replace('abc', 'b', '[$0]')", V31));

    [Theory]
    [InlineData(V20, "XPST0017")]
    [InlineData(V30, "NO-ERROR")]
    [InlineData(V31, "NO-ERROR")]
    public void AnalyzeStringGatedOnVersion(XPathLanguageVersion v, string code) => Assert.Equal(code, Code("analyze-string('abc', 'b')", v));

    [Fact]
    public void AnalyzeStringStructure()
    {
        Assert.Equal("analyze-string-result",
            Value("local-name(analyze-string('abc12de', '([0-9])([0-9])'))", V31));
        Assert.Equal("non-match|match|non-match",
            Value("string-join(analyze-string('abc12de', '([0-9])([0-9])')/*/local-name(), '|')", V31));
        Assert.Equal("abc|12|de",
            Value("string-join(analyze-string('abc12de', '([0-9])([0-9])')/*/string(), '|')", V31));
        Assert.Equal("1:1,2:2",
            Value("string-join(analyze-string('abc12de', '([0-9])([0-9])')/fn:match/fn:group/(@nr || ':' || .), ',')", V31));
    }

    [Fact]
    public void AnalyzeStringNestedGroups()
    {
        Assert.Equal("1,2", Value("string-join(analyze-string('ab', '((a)b)')/fn:match/fn:group/(@nr/string(), fn:group/@nr/string()), ',')", V31));
        Assert.Equal("1", Value("string(analyze-string('ab', '(a)(c)?b')/fn:match/fn:group/@nr)", V31));
    }

    [Fact]
    public void AnalyzeStringEmptyInputAndNoMatch()
    {
        Assert.Equal("0", Value("count(analyze-string('', 'b')/*)", V31));
        Assert.Equal("1", Value("count(analyze-string('aaa', 'b')/fn:non-match)", V31));
        Assert.Equal("FORX0003", Code("analyze-string('abc', 'x*')", V31));
    }

    [Fact]
    public void AnalyzeStringResultIsParentless() => Assert.Equal("0", Value("count(analyze-string('a','a')/..)", V31));

    [Theory]
    [InlineData(V20, "XPST0017")]
    [InlineData(V30, "NO-ERROR")]
    public void TokenizeOneArgGatedOnVersion(XPathLanguageVersion v, string code) => Assert.Equal(code, Code("tokenize(' a  b	c ')", v));

    [Fact]
    public void TokenizeOneArgSplitsOnWhitespace()
    {
        Assert.Equal("a|b|c", Value("string-join(tokenize(' a  b' || codepoints-to-string(9) || 'c '), '|')", V31));
        Assert.Equal("0", Value("count(tokenize('  '))", V31));
        Assert.Equal("0", Value("count(tokenize(()))", V31));
    }

    [Theory]
    [InlineData(V20, "FORX0002")]
    [InlineData(V31, "NO-ERROR")]
    public void SupplementaryPrivateUseBlocks(XPathLanguageVersion v, string code) =>
        Assert.Equal(code, Code("matches('&#xF0000;', '\\p{IsSupplementaryPrivateUseArea-A}')", v));

    [Theory]
    [InlineData(V20, "NO-ERROR")]
    [InlineData(V31, "FORX0002")]
    public void HyphenBeforeRangeIsStrictXsd10InThreeX(XPathLanguageVersion v, string code) =>
        Assert.Equal(code, Code("matches('b', '[^a-d-b-c]')", v));
}
