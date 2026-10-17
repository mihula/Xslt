using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XQuery;
using Xslt.XPath;

namespace Xslt.XQuery.Tests;

/// <summary>Package XQ9a: static-error long tail (typed quantified bindings, annotated inline functions, leading lone slash, pragmas,
/// static checks of XQuery expression forms, built-in types in kind tests). Assertions are on error codes, not messages.</summary>
public class XQ9aStaticErrorTests
{
    private static string Run(string query)
    {
        var result = new XQueryCompiler().Compile(query).Evaluate(null, null);
        return string.Join(" ", Enumerable.Range(0, result.Count).Select(i => result[i].StringValue));
    }

    private static string Code(string query)
    {
        try { Run(query); }
        catch (XPathErrorException e) { return e.ErrorCode; }
        return "no error";
    }

    [Theory]
    [InlineData("some $a as xs:integer in (1, 2) satisfies $a = 2", "true")]
    [InlineData("every $a as xs:integer+ in (1, 2), $b as item()* in ($a, 3) satisfies $b > 0", "true")]
    [InlineData("every $a as xs:integer in (1, 2) satisfies $a = 1", "false")]
    [InlineData("some $a as xs:integer in () satisfies true()", "false")]
    [InlineData("every $a as xs:integer in () satisfies false()", "true")]
    public void TypedQuantifiedBindings(string query, string expected) => Assert.Equal(expected, Run(query));

    [Theory]
    [InlineData("some $a as xs:string in (1, 2) satisfies $a", "XPTY0004")]
    [InlineData("every $a as xs:integer in (1, 'x') satisfies true()", "XPTY0004")]
    [InlineData("some $a as xs:foo in (1, 2) satisfies $a", "XPST0051")]
    public void TypedQuantifiedErrors(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void AnnotatedInlineFunction() =>
        Assert.Equal("bar", Run("declare namespace eg = 'http://example.com'; %eg:sequential function () { 'bar' } ()"));

    [Theory]
    [InlineData("let $f := %public function($a) { $a } return $f(1)", "XQST0125")]
    [InlineData("let $f := %private function($a) { $a } return $f(1)", "XQST0125")]
    public void PublicInlineFunctionIsStaticError(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void LeadingLoneSlashBeforeConstructor() =>
        Assert.Equal("1", Run("declare variable $d := document { <a/> }; count($d[/<a/>])"));

    [Theory]
    [InlineData("declare variable $d := document { <a/> }; $d[/ < 5]")]
    [InlineData("declare variable $d := document { <a/> }; $d[/<a")]
    [InlineData("declare variable $d := document { <a/> }; $d[/<a div 3]")]
    public void LeadingLoneSlashSyntaxErrors(string query) => Assert.Equal("XPST0003", Code(query));

    [Theory]
    [InlineData("declare namespace ex = 'http://example.com/'; (#ex:p(content)#) { 1 }")]
    [InlineData("declare namespace ex = 'http://example.com/'; (#ex:p:)#) { 1 }")]
    [InlineData("declare namespace ex = 'http://example.com/'; (#ex:p(:c:)#) { 1 }")]
    public void MalformedPragmaIsSyntaxError(string query) => Assert.Equal("XPST0003", Code(query));

    [Fact]
    public void WellFormedPragma() =>
        Assert.Equal("1", Run("declare namespace ex = 'http://example.com/'; (#ex:p content #) { 1 }"));

    [Fact]
    public void ProcessingInstructionTargetMustBeNcName()
    {
        Assert.Equal("XPST0003", Code("(<?a?>)/processing-instruction(Q{}a)"));
        Assert.Equal("XPTY0004", Code("(<?a?>)/processing-instruction('1a')"));
        Assert.Equal("1", Run("count(<r><?a?></r>/processing-instruction('a'))"));
    }

    [Theory]
    [InlineData("declare function local:f() { local:nope() }; 1", "XPST0017")]
    [InlineData("typeswitch (1) case node() return $i case $i as xs:integer return 1 default return 2", "XPST0008")]
    [InlineData("for $x in (1, 2) return <a b='{$y}'>{ $x }</a>", "XPST0008")]
    [InlineData("declare function local:f() as xs:boolean { text { local:nope() } }; 1", "XPST0017")]
    [InlineData("<a>{ for $x in 1 where $q return $x }</a>", "XPST0008")]
    public void XQueryFormsAreCheckedStatically(string query, string code) => Assert.Equal(code, Code(query));

    [Fact]
    public void ErrAdditionalIsInScopeInCatch() =>
        Assert.Equal("caught 0", Run("declare namespace err = 'http://www.w3.org/2005/xqt-errors'; try { 1 div 0 } catch * { 'caught ' || count($err:additional) }"));

    [Theory]
    [InlineData("<e>{ <e foo='1'/>/attribute(foo, doesNotExist) }</e>")]
    [InlineData("<e>{ <e><b/></e>/element(foo, xs:doesNotExist) }</e>")]
    [InlineData("<a/> instance of element(*, xs:nope)")]
    public void UnknownTypeInKindTestIsXpst0008(string query) => Assert.Equal("XPST0008", Code(query));

    [Fact]
    public void AttributeAnyTypeMatches() =>
        Assert.Equal("1", Run("count(<b foo='1'/>/attribute(foo, xs:anyType))"));

    [Fact]
    public void StringConstructorInsideAttributeValue() =>
        Assert.Equal("n=10 ok", Run("declare variable $n := 10; string(<a text=\"{``[n=`{$n}` ok]``}\"/>/@text)"));
}
