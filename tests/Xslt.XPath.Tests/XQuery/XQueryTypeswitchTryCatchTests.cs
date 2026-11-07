using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.XQuery;

/// <summary>Typeswitch, try/catch, string constructors, pragmas, ordered/unordered, validate, string literal references.</summary>
public class XQueryTypeswitchTryCatchTests
{
    private static string Run(string q, XPathLanguageVersion v = XPathLanguageVersion.XQuery31)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(v).Build();
        var r = XPathExpression.Compile(q, sc).Evaluate(new DynamicContext());
        return string.Join(",", r.Select(i => i.StringValue));
    }

    private static string ErrorOf(string q)
    {
        try { Run(q); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "none";
    }

    [Theory]
    [InlineData("typeswitch (1) case xs:string return 's' case xs:integer return 'i' default return 'd'", "i")]
    [InlineData("typeswitch ('a') case xs:integer | xs:string return 'is' default return 'd'", "is")]
    [InlineData("typeswitch ((1, 2)) case $x as xs:integer+ return count($x) default return 0", "2")]
    [InlineData("typeswitch (()) case xs:integer return 'i' case empty-sequence() return 'e' default return 'd'", "e")]
    [InlineData("typeswitch (1.5) case xs:integer return 'i' default $d return $d + 1", "2.5")]
    public void Typeswitch(string q, string expected)
    {
        Assert.Equal(expected, Run(q));
    }

    [Theory]
    [InlineData("try { 1 div 0 } catch * { 'caught' }", "caught")]
    [InlineData("try { 1 } catch * { 2 }", "1")]
    [InlineData("try { 1 div 0 } catch err:FOAR0001 { 'a' } catch * { 'b' }", "a")]
    [InlineData("try { error() } catch err:FOAR0001 { 'a' } catch * { 'b' }", "b")]
    [InlineData("try { 1 div 0 } catch err:XPTY0004 | err:FOAR0001 { 'u' }", "u")]
    [InlineData("try { 1 div 0 } catch *:FOAR0001 { 'l' }", "l")]
    [InlineData("try { 1 div 0 } catch err:* { 'p' }", "p")]
    [InlineData("try { 1 div 0 } catch Q{http://www.w3.org/2005/xqt-errors}FOAR0001 { 'q' }", "q")]
    [InlineData("try { 1 div 0 } catch * { $err:code }", "err:FOAR0001")]
    [InlineData("try { error(QName('urn:x', 'p:MINE'), 'boom', (1, 2)) } catch * { string($err:description) || '|' || string-join($err:value ! string(), '+') }", "boom|1+2")]
    [InlineData("try { error(QName('urn:x', 'p:code')) } catch Q{urn:x}code { namespace-uri-from-QName($err:code) }", "urn:x")]
    [InlineData("try { error() } catch * { count(($err:module, $err:line-number, $err:column-number)) }", "0")]
    [InlineData("try { try { 1 div 0 } catch err:XPTY0004 { 'inner' } } catch * { 'outer' }", "outer")]
    [InlineData("try { try { 1 div 0 } catch * { error(QName('urn:x', 'X')) } } catch Q{urn:x}X { 'rethrown' }", "rethrown")]
    [InlineData("try { 1 div 0 } catch * { }", "")]
    [InlineData("try { } catch * { 'x' }", "")]
    [InlineData("let $v := 5 return try { $v div 0 } catch * { $v }", "5")]
    public void TryCatch(string q, string expected) => Assert.Equal(expected, Run(q));

    [Fact]
    public void TryCatchDoesNotCatchUncoveredCodesOrStaticErrors()
    {
        Assert.Equal("FOAR0001", ErrorOf("try { 1 div 0 } catch err:XPTY0004 { 1 }"));
        Assert.Equal("XPST0017", ErrorOf("try { nonexistent-function() } catch * { 1 }"));
    }

    [Fact]
    public void TryCatchRestoresTheFocus()
    {
        Assert.Equal("2,2", Run("(1, 2)[. = 2] ! (try { 1 div 0 } catch * { . }, .)"));
    }

    [Fact]
    public void ErrIsPredeclaredOnlyInXQuery()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathParser.Parse("$err:code", null, false, XPathLanguageVersion.XPath31));
        Assert.Equal("XPST0081", ex.ErrorCode);
    }

    [Theory]
    [InlineData("``[Hello]``", "Hello")]
    [InlineData("``[]``", "")]
    [InlineData("``[a `{ 1 + 1 }` b]``", "a 2 b")]
    [InlineData("``[`{ (1, 2, 3) }`]``", "1 2 3")]
    [InlineData("``[`{ () }`|`{}`]``", "|")]
    [InlineData("``[ { } ` `` ]``", " { } ` `` ")]
    [InlineData("``[x `{ ``[in`{ 'ner' }`]`` }` y]``", "x inner y")]
    [InlineData("``[`{ map { 'a': '}`' }?a }`]``", "}`")]
    [InlineData("``[line1\nline2]``", "line1\nline2")]
    public void StringConstructor(string q, string expected) => Assert.Equal(expected, Run(q));

    [Fact]
    public void StringConstructorErrors()
    {
        Assert.Equal("XPST0003", ErrorOf("``[unterminated"));
        Assert.Equal("XPST0003", ErrorOf("``[`{ 1 }]``"));
        Assert.Equal("FOTY0013", ErrorOf("``[`{ map { 1: 2 } }`]``"));
    }

    [Fact]
    public void BackticksAreNotTokensAtTheXPathLevels()
    {
        var ex = Assert.Throws<XPathStaticException>(() => XPathParser.Parse("``[a]``", null, false, XPathLanguageVersion.XPath31));
        Assert.Equal("XPST0003", ex.ErrorCode);
    }

    [Theory]
    [InlineData("(# a:b #) { 1 }", "XPST0081")]
    [InlineData("declare namespace p = 'urn:p'; (# p:x #) { 1 }", "XPST0003")] // prolog is XQ1
    public void PragmaErrors(string q, string code) => Assert.Equal(code, ErrorOf(q));

    [Theory]
    [InlineData("(# Q{urn:p}x some content #) { 1 + 1 }", "2")]
    [InlineData("(# Q{urn:p}x #) { 3 }", "3")]
    [InlineData("(# Q{urn:p}x a #) (# Q{urn:p}y b #) { 4 }", "4")]
    [InlineData("1 + (# Q{urn:p}x #) { 2 }", "3")]
    [InlineData("(# Q{urn:p}x c #) { (1, 2, 3) }[2]", "2")]
    public void ExtensionExpressionYieldsItsBody(string q, string expected) => Assert.Equal(expected, Run(q));

    [Fact]
    public void ExtensionExpressionWithoutBodyIsXqst0079()
    {
        Assert.Equal("XQST0079", ErrorOf("(# Q{urn:p}x c #) { }"));
    }

    [Theory]
    [InlineData("ordered { (3, 1, 2) }", "3,1,2")]
    [InlineData("unordered { (3, 1, 2) }[1]", "3")]
    [InlineData("count(unordered { 1 to 5 }) + 1", "6")]
    [InlineData("1 + ordered { 2 }", "3")]
    [InlineData("count(unordered { })", "0")]
    public void OrderedAndUnordered(string q, string expected) => Assert.Equal(expected, Run(q));

    [Theory]
    [InlineData("validate { 1 }")]
    [InlineData("validate lax { 1 }")]
    [InlineData("validate strict { 1 }")]
    [InlineData("validate type xs:integer { 1 }")]
    public void ValidateIsXqst0075(string q) => Assert.Equal("XQST0075", ErrorOf(q));

    [Theory]
    [InlineData("'a&lt;b&gt;&amp;&quot;&apos;'", "a<b>&\"'")]
    [InlineData("\"&#65;&#x42;&#x1F600;\"", "AB\U0001F600")]
    [InlineData("'x&amp;lt;'", "x&lt;")]
    [InlineData("'it''s'", "it's")]
    public void StringLiteralReferences(string q, string expected) => Assert.Equal(expected, Run(q));

    [Theory]
    [InlineData("'&#0;'", "XQST0090")]
    [InlineData("'&#xD800;'", "XQST0090")]
    [InlineData("'&#x110000;'", "XQST0090")]
    [InlineData("'&foo;'", "XPST0003")]
    [InlineData("'a & b'", "XPST0003")]
    [InlineData("'&#xZ;'", "XPST0003")]
    public void StringLiteralReferenceErrors(string q, string code) => Assert.Equal(code, ErrorOf(q));

    [Fact]
    public void StringLiteralReferencesAreLiteralAtTheXPathLevels()
    {
        Assert.Equal("a&lt;b", Run("'a&lt;b'", XPathLanguageVersion.XPath31));
    }

    [Fact]
    public void NamesThatLookLikeKeywordsStillWorkAsPathSteps()
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();
        foreach (var q in new[] { "/try", "/ordered/unordered/validate", "try", "typeswitch" })
            XPathExpression.Compile(q, sc);
    }
}
