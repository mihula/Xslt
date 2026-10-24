using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.X3;

/// <summary>Work package X3: the map:* and array:* function modules.</summary>
public class MapArrayFunctionTests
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
    [InlineData("map:size(map{1:2,3:4})", "2")]
    [InlineData("map:get(map{'a':(1,2)},'a')", "1 2")]
    [InlineData("map:contains(map{'a':1},'a')", "true")]
    [InlineData("map:keys(map:put(map{'a':1},'b',2))", "a b")]
    [InlineData("map:size(map:remove(map{'a':1,'b':2},('a','z')))", "1")]
    [InlineData("map:get(map:merge((map{'a':1},map{'a':2})),'a')", "1")]
    [InlineData("map:get(map:merge((map{'a':1},map{'a':2}),map{'duplicates':'use-last'}),'a')", "2")]
    [InlineData("map:get(map:merge((map{'a':1},map{'a':2}),map{'duplicates':'combine'}),'a')", "1 2")]
    [InlineData("map:get(map:entry('k','v'),'k')", "v")]
    [InlineData("map:for-each(map{'a':1,'b':2}, function($k,$v){$k||$v})", "a1 b2")]
    [InlineData("array:size(map:find(map{'a':[map{'a':1}]},'a'))", "2")]
    public void Maps(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("array:size([1,2,3])", "3")]
    [InlineData("array:get([1,(2,3)],2)", "2 3")]
    [InlineData("array:put([1,2],1,'x')?1", "x")]
    [InlineData("array:size(array:append([1],(2,3)))", "2")]
    [InlineData("array:subarray([1,2,3,4],2,2)?*", "2 3")]
    [InlineData("array:head([5,6])", "5")]
    [InlineData("array:tail([5,6,7])?*", "6 7")]
    [InlineData("array:reverse([1,2,3])?*", "3 2 1")]
    [InlineData("array:join(([1],[2,3]))?*", "1 2 3")]
    [InlineData("array:insert-before([1,3],2,2)?*", "1 2 3")]
    [InlineData("array:remove([1,2,3],(1,3))?*", "2")]
    [InlineData("array:flatten([1,[2,[3]],()])", "1 2 3")]
    [InlineData("array:for-each([1,2],function($x){$x*2})?*", "2 4")]
    [InlineData("array:filter([1,2,3,4],function($x){$x mod 2 = 0})?*", "2 4")]
    [InlineData("array:fold-left([1,2,3],0,function($a,$b){$a+$b})", "6")]
    [InlineData("array:fold-right([1,2,3],'',function($a,$b){$b||$a})", "321")]
    [InlineData("array:for-each-pair([1,2],[10,20,30],function($a,$b){$a+$b})?*", "11 22")]
    [InlineData("array:sort([3,1,2])?*", "1 2 3")]
    [InlineData("array:sort(['b','a','c'],(),function($s){$s})?*", "a b c")]
    [InlineData("array:sort([(1,'x'),(1,'a'),(0,'z')])?*", "0 z 1 a 1 x")]
    public void Arrays(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("array:get([1],2)", "FOAY0001")]
    [InlineData("array:head([])", "FOAY0001")]
    [InlineData("array:subarray([1,2],2,5)", "FOAY0001")]
    [InlineData("array:subarray([1,2],1,-1)", "FOAY0002")]
    [InlineData("map:merge((map{1:1},map{1:2}),map{'duplicates':'reject'})", "FOJS0003")]
    [InlineData("map:merge((),map{'duplicates':'bogus'})", "FOJS0005")]
    [InlineData("map:size(1)", "XPTY0004")]
    public void Errors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Fact]
    public void Unavailable_In_20_Mode()
    {
        var lib = Xslt.XPath.Functions.FunctionLibrary.ForVersion(XPathLanguageVersion.XPath20);
        Assert.False(lib.TryGet(new QName("http://www.w3.org/2005/xpath-functions/array", "size"), 1, out _));
        Assert.False(lib.TryGet(new QName("http://www.w3.org/2005/xpath-functions/map", "size"), 1, out _));
        Assert.True(Xslt.XPath.Functions.FunctionLibrary.ForVersion(XPathLanguageVersion.XPath31).TryGet(new QName("http://www.w3.org/2005/xpath-functions/map", "size"), 1, out _));
    }

    [Theory]
    [InlineData("map:size(1)")]
    [InlineData("array:size(1)")]
    public void Reports_XPST0017_In_20_Mode_With_Declared_Prefix(string expr)
    {
        var ctx = StaticContext.Default.WithLanguageVersion(XPathLanguageVersion.XPath20)
            .WithNamespace("map", "http://www.w3.org/2005/xpath-functions/map")
            .WithNamespace("array", "http://www.w3.org/2005/xpath-functions/array");
        var ex = Record.Exception(() => XPathExpression.Compile(expr, ctx).Evaluate((IItem?)null));
        Assert.Equal("XPST0017", ex is XPathDynamicException e ? e.ErrorCode : ex is XPathStaticException s ? s.ErrorCode : "none");
    }
}
