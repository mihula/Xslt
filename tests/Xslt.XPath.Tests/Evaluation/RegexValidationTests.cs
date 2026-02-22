namespace Xslt.XPath.Tests.Evaluation;

public class RegexValidationTests
{
    [Theory]
    [InlineData("matches('a', 'a{')")]
    [InlineData("matches('a', 'a}')")]
    [InlineData("matches('a', 'a]')")]
    [InlineData("matches('a', '*a')")]
    [InlineData("matches('a', 'a**')")]
    [InlineData("matches('a', 'a{,3}')")]
    [InlineData("matches('a', 'a{3,2}')")]
    [InlineData("matches('a', 'a{x}')")]
    [InlineData("matches('a', '(a')")]
    [InlineData("matches('a', 'a)')")]
    [InlineData("matches('a', '(?=a)')")]
    [InlineData("matches('a', '\\2(a)')")]
    [InlineData("matches('aa', '(a\\1)')")]
    [InlineData("matches('aa', '(a)\\2')")]
    [InlineData("matches('a', '[a')")]
    [InlineData("matches('a', '[]')")]
    [InlineData("matches('a', '[z-a]')")]
    [InlineData("matches('a', '[0-9-.]')")]
    [InlineData("matches('a', '[a[b]]')")]
    [InlineData("matches('a', '\\q')")]
    [InlineData("matches('a', '\\')")]
    [InlineData("matches('a', '\\p{Xx}')")]
    [InlineData("matches('a', '\\p')")]
    [InlineData("matches('a', '[\\1]')")]
    [InlineData("replace('abcd', '(a)\\2(b)', '')")]
    [InlineData("tokenize('abc', 'a{2,1}')")]
    public void InvalidPattern_RaisesFORX0002(string expr) => Assert.Equal("FORX0002", X.Code(expr));

    [Theory]
    [InlineData("matches('a', 'a', 'z')")]
    [InlineData("matches('a', 'a', 'ii q')")]
    public void InvalidFlags_RaiseFORX0001(string expr) => Assert.Equal("FORX0001", X.Code(expr));

    [Theory]
    [InlineData("matches('#abc#1', '^(#)abc\\11$')", "true")]            // \11 with one group is \1 followed by '1'
    [InlineData("matches('aXa', '(a)X\\1')", "true")]
    [InlineData("matches('abcdefghiabcdefghia0a1', '(a)(b)(c)(d)(e)(f)(g)(h)(i)\\1\\2\\3\\4\\5\\6\\7\\8\\9\\10\\11')", "true")]
    [InlineData("matches('abab', '(ab)\\1')", "true")]
    [InlineData("matches('aB', '(a)\\1', 'i')", "false")]
    [InlineData("matches('aA', '(a)\\1', 'i')", "true")]
    [InlineData("matches('a-b', '[a\\-b]+')", "true")]
    [InlineData("matches('-', '[-a]')", "true")]
    [InlineData("matches('-', '[a-]')", "true")]
    [InlineData("matches('b', '[a-z-[aeiou]]')", "true")]
    [InlineData("matches('e', '[a-z-[aeiou]]')", "false")]
    // XSD Part 2 [16]: charClassSub ::= ( posCharGroup | negCharGroup ) '-' charClassExpr, so [^a-z-[aeiou]] is (not a-z) minus aeiou.
    [InlineData("matches('e', '[^a-z-[aeiou]]')", "false")]
    [InlineData("matches('B', '[^a-z-[aeiou]]')", "true")]
    [InlineData("matches('{', '\\{')", "true")]
    [InlineData("matches('a', 'a{1}')", "true")]
    [InlineData("matches('aaa', '^a{2,}$')", "true")]
    [InlineData("matches('aaa', '^a+?$')", "true")]
    [InlineData("replace('aaa', 'a+?', 'b')", "bbb")]
    [InlineData("matches('hello world', 'hello\\ sworld', 'x')", "true")]
    [InlineData("matches('hello world', '\\p{ IsBasicLatin}+', 'x')", "true")]
    [InlineData("matches('hello world', '\\p{ I s B a s i c L a t i n }+', 'x')", "true")]
    [InlineData("matches('ab', 'a b', 'x')", "true")]
    [InlineData("matches(' ', '[ ]', 'x')", "true")]
    public void ValidPatterns(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("matches('m', '\\p{Lu}', 'i')", "false")]
    [InlineData("matches('m', '\\P{Lu}', 'i')", "true")]
    [InlineData("matches('M', 'm', 'i')", "true")]
    [InlineData("matches('M', '[a-z]', 'i')", "true")]
    [InlineData("matches('M', '[^a-z]', 'i')", "false")]
    [InlineData("matches('M', '[a-z]')", "false")]
    public void CaseInsensitive_AppliesToLiteralsAndRangesNotCategories(string expr, string expected) =>
        Assert.Equal(expected, X.S(expr));

    [Fact]
    public void Multiline_CaretDoesNotMatchAfterTrailingNewline()
    {
        Assert.Equal("false", X.S("matches(concat('abcd', codepoints-to-string(10), 'defg', codepoints-to-string(10)), '^$', 'm')"));
        Assert.Equal("true", X.S("matches(concat('ab', codepoints-to-string(10), 'cd'), '^c', 'm')"));
        Assert.Equal("true", X.S("matches(concat('ab', codepoints-to-string(10), 'cd'), 'b$', 'm')"));
        Assert.Equal("false", X.S("matches(concat('ab', codepoints-to-string(10), 'cd'), 'b$')"));
    }

    [Fact]
    public void DotAndNegatedClass_MatchWholeCodePoint()
    {
        Assert.Equal("true", X.S("matches(codepoints-to-string((97, 119127, 98)), '^a.b$')"));
        Assert.Equal("a###b", X.S("replace(codepoints-to-string((97, 119127, 98)), '[^ab]', '###')"));
        Assert.Equal("true", X.S("matches(codepoints-to-string((97, 119127, 98)), 'a[𝅖-𝅘]b')"));
        Assert.Equal("false", X.S("matches(codepoints-to-string((97, 119127, 98)), 'a[𝅘𝅥𝅮-𝅰]b')"));
        Assert.Equal("true", X.S("matches(codepoints-to-string((97, 119127, 98)), 'a𝅗{1}b')"));
        Assert.Equal("false", X.S("matches(codepoints-to-string((97, 10, 98)), 'a.b')"));
        Assert.Equal("true", X.S("matches(codepoints-to-string((97, 10, 98)), 'a.b', 's')"));
    }
}
