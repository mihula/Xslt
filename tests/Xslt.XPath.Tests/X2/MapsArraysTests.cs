using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.X2;

/// <summary>Work package X2: map and array constructors, lookup, map/array/xs:numeric sequence types, atomization and deep-equal of arrays.</summary>
public class MapsArraysTests
{
    private static XdmSequence Run(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(v)).Evaluate((IItem?)null);

    private static string V(string xpath) => X.Str(Run(xpath));

    private static string Code(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { Run(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Theory]
    [InlineData("map{} instance of map(*)", "true")]
    [InlineData("map{'a':1}?a", "1")]
    [InlineData("map{'a':1,'b':(2,3)}?b", "2 3")]
    [InlineData("map{1:'x', 'k':'y'}?1", "x")]
    [InlineData("map{'a':1}?b => empty()", "true")]
    [InlineData("map{'a':1,'b':2}?*", "1 2")]
    [InlineData("map{'a':1}('a')", "1")]
    [InlineData("map{1:'one'}(1.0)", "one")]                   // numeric keys: same key when equal
    [InlineData("map{'a':map{'b':7}}?a?b", "7")]
    [InlineData("map{xs:double('NaN'):1}?(xs:float('NaN'))", "1")]   // NaN is the same key as NaN
    [InlineData("(map{'a':1}, map{'a':2})?a", "1 2")]
    public void MapLookup(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void DecimalAndDoubleKeysAreDifferent() =>
        Assert.Equal("true", V("map{xs:double('1.1'):1}?(xs:decimal('1.1')) => empty()"));

    [Theory]
    [InlineData("[1,2,3]?2", "2")]
    [InlineData("[1,(2,3)]?2", "2 3")]
    [InlineData("array{1,(2,3)}?3", "3")]
    [InlineData("[]?* => empty()", "true")]
    [InlineData("[1,2,3]?*", "1 2 3")]
    [InlineData("[[1,2],[3]]?1?2", "2")]
    [InlineData("[1,2,3](2)", "2")]
    [InlineData("[1,2,3]?(1 to 2)", "1 2")]
    [InlineData("(1,2)!([10,20,30]?(.))", "10 20")]
    public void ArrayLookup(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void UnaryLookupUsesContextItem() =>
        Assert.Equal("2", V("[1,2,3] ! ?2"));

    [Theory]
    [InlineData("map{'a':1,'a':2}", "XQDY0137")]
    [InlineData("[1,2]?3", "FOAY0001")]
    [InlineData("[1,2]?0", "FOAY0001")]
    [InlineData("[1,2]?a", "XPTY0004")]
    [InlineData("(1)?a", "XPTY0004")]
    [InlineData("map{(1,2):3}", "XPTY0004")]
    [InlineData("string([1])", "FOTY0014")]
    [InlineData("string(map{})", "FOTY0014")]
    [InlineData("boolean([1])", "FORG0006")]
    [InlineData("data(map{})", "FOTY0013")]
    public void Errors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Theory]
    [InlineData("data([1,(2,3),[4]])", "1 2 3 4")]
    [InlineData("[1,2] = 2", "true")]
    [InlineData("[1] + 1", "2")]
    [InlineData("[] = 1", "false")]
    [InlineData("[3] cast as xs:string", "3")]
    [InlineData("[] cast as xs:string?", "")]
    [InlineData("[1,2] castable as xs:string", "false")]
    [InlineData("count(([1,2],[3]))", "2")]
    public void ArrayAtomization(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("[1,2] instance of array(*)", "true")]
    [InlineData("[1,2] instance of array(xs:integer)", "true")]
    [InlineData("[1,'a'] instance of array(xs:integer)", "false")]
    [InlineData("[(1,2),3] instance of array(xs:integer)", "false")]
    [InlineData("[(1,2),3] instance of array(xs:integer+)", "true")]
    [InlineData("[1] instance of function(*)", "true")]
    [InlineData("[1] instance of function(xs:integer) as item()*", "true")]
    [InlineData("[1] instance of map(*)", "false")]
    [InlineData("map{} instance of map(*)", "true")]
    [InlineData("map{'a':1} instance of map(xs:string, xs:integer)", "true")]
    [InlineData("map{'a':1} instance of map(xs:integer, xs:integer)", "false")]
    [InlineData("map{'a':1} instance of map(xs:anyAtomicType, item()*)", "true")]
    [InlineData("map{'a':'b'} instance of map(xs:string, xs:integer)", "false")]
    [InlineData("map{'a':1} instance of function(xs:string) as xs:integer?", "true")]
    [InlineData("map{'a':1} instance of function(xs:string) as xs:integer", "false")]
    [InlineData("map{} instance of function(xs:integer) as empty-sequence()", "true")]
    [InlineData("map{} instance of array(*)", "false")]
    [InlineData("1 instance of xs:numeric", "true")]
    [InlineData("1e0 instance of xs:numeric", "true")]
    [InlineData("'1' instance of xs:numeric", "false")]
    [InlineData("(1, 2.5) instance of xs:numeric+", "true")]
    [InlineData("map{1:2} instance of map(xs:numeric, xs:numeric)", "true")]
    public void InstanceOf(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("xs:numeric('12') instance of xs:double", "true")]
    [InlineData("17 cast as xs:numeric", "17")]
    [InlineData("'12.5' castable as xs:numeric", "true")]
    [InlineData("'abc' castable as xs:numeric", "false")]
    public void NumericUnionCast(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Fact]
    public void TreatAsMap() => Assert.Equal("XPDY0050", Code("[1] treat as map(*)"));

    [Theory]
    [InlineData("function($m as map(*)) { $m?a }(map{'a':5})", "5")]
    [InlineData("function($a as array(xs:integer)) { $a?1 }([7])", "7")]
    [InlineData("function($f as function(xs:string) as item()*) { $f('a') }(map{'a':5})", "5")]
    [InlineData("function($n as xs:numeric) { $n }(xs:untypedAtomic('3'))", "3")]
    public void CoercionAcceptsMapsAndArrays(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("function($m as map(*)) { 1 }([1])")]
    [InlineData("function($a as array(xs:integer)) { 1 }(['a'])")]
    [InlineData("function($a as array(*)) { 1 }(map{})")]
    public void CoercionRejectsMismatches(string expr) => Assert.Equal("XPTY0004", Code(expr));

    [Theory]
    [InlineData("deep-equal([1,2],[1,2])", "true")]
    [InlineData("deep-equal([1,2],[2,1])", "false")]
    [InlineData("deep-equal([1,(2,3)],[1,(2,3)])", "true")]
    [InlineData("deep-equal(map{'a':1,'b':2},map{'b':2,'a':1})", "true")]
    [InlineData("deep-equal(map{'a':1},map{'a':2})", "false")]
    [InlineData("deep-equal(map{'a':1},[1])", "false")]
    [InlineData("deep-equal(map{1:'x'},map{1.0:'x'})", "true")]
    public void DeepEqual(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("map{'a':1}", XPathLanguageVersion.XPath20)]
    [InlineData("[1,2]", XPathLanguageVersion.XPath20)]
    [InlineData("array{1}", XPathLanguageVersion.XPath20)]
    [InlineData("(1)?a", XPathLanguageVersion.XPath20)]
    [InlineData("1 instance of map(*)", XPathLanguageVersion.XPath20)]
    [InlineData("1 instance of xs:numeric", XPathLanguageVersion.XPath20)]
    [InlineData("map{'a':1}", XPathLanguageVersion.XPath30)]
    [InlineData("[1,2]", XPathLanguageVersion.XPath30)]
    [InlineData("1 instance of array(*)", XPathLanguageVersion.XPath30)]
    public void NotAvailableBeforeXPath31(string expr, XPathLanguageVersion v) =>
        Assert.True(Code(expr, v) is "XPST0003" or "XPST0051" or "XPST0017", Code(expr, v));

    [Fact]
    public void PredeclaredPrefixesFromXPath31()
    {
        Assert.Equal("XPST0081", Code("map:foo()", XPathLanguageVersion.XPath20));
        Assert.Equal("XPST0017", Code("map:foo()"));       // the prefix is bound, the function is not (map:* belongs to X3)
        Assert.Equal("XPST0017", Code("array:foo()"));
    }
}
