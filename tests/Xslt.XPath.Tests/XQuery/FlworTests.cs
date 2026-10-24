using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.XQuery;

/// <summary>Package XQ2: FLWOR expressions at the XQuery 3.1 level (prolog-free, no constructors).</summary>
public class FlworTests
{
    private static string Run(string q)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XQuery31).Build();
        var r = XPathExpression.Compile(q, sc).Evaluate(new DynamicContext());
        return string.Join(" ", r.Select(i => i.StringValue));
    }

    private static string ErrorOf(string q)
    {
        try { Run(q); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "none";
    }

    [Theory]
    [InlineData("for $x in (1,2,3) return $x * 2", "2 4 6")]
    [InlineData("for $x in (1,2), $y in (10,20) return $x + $y", "11 21 12 22")]
    [InlineData("for $x at $p in ('a','b','c') return concat($x, $p)", "a1 b2 c3")]
    [InlineData("for $x allowing empty in () return count($x)", "0")]
    [InlineData("for $x allowing empty at $p in () return $p", "0")]
    [InlineData("for $x in () return 1", "")]
    [InlineData("let $a := 1, $b := $a + 1 return $a + $b", "3")]
    [InlineData("let $a := 1 let $b := $a let $c := $a + $b return $c", "2")]
    [InlineData("for $x in 1 to 5 where $x mod 2 = 1 return $x", "1 3 5")]
    [InlineData("for $x in 1 to 3 let $y := $x * $x where $y > 1 return $y", "4 9")]
    [InlineData("for $x as xs:integer in (1,2) return $x", "1 2")]
    [InlineData("let $x as xs:integer* := (1,2,3) return count($x)", "3")]
    [InlineData("for $x in 1 to 4 count $c return $x * $c", "1 4 9 16")]
    [InlineData("for $x in (3,1,2) order by $x return $x", "1 2 3")]
    [InlineData("for $x in (3,1,2) order by $x descending return $x", "3 2 1")]
    [InlineData("for $x in ('b','a','c') stable order by $x return $x", "a b c")]
    [InlineData("for $x in (2,1,3), $y in ('b','a') order by $x, $y return concat($x,$y)", "1a 1b 2a 2b 3a 3b")]
    [InlineData("for $x in (1,2,3,4) order by $x mod 2, $x descending return $x", "4 2 3 1")]
    [InlineData("for $x in ((1,'a'),(2,()),(3,'b')) return $x", "1 a 2 3 b")]
    [InlineData("for $p in (1,2,3) let $k := if ($p = 2) then () else $p order by $k empty greatest return $p", "1 3 2")]
    [InlineData("for $p in (1,2,3) let $k := if ($p = 2) then () else $p order by $k empty least return $p", "2 1 3")]
    [InlineData("for $p in (1,2,3) let $k := if ($p = 2) then () else $p order by $k descending empty least return $p", "3 1 2")]
    [InlineData("for $x in (1, xs:double('NaN'), 0) order by $x empty least return string($x)", "NaN 0 1")]
    [InlineData("for $x in (1, xs:double('NaN'), 0) order by $x empty greatest return string($x)", "0 1 NaN")]
    [InlineData("for $x in (xs:untypedAtomic('b'), 'a') order by $x return string($x)", "a b")]
    [InlineData("for $s in ('b','A','a') order by $s collation 'http://www.w3.org/2005/xpath-functions/collation/codepoint' return $s", "A a b")]
    [InlineData("for $x in 1 to 6 group by $k := $x mod 3 order by $k return concat($k, ':', string-join($x ! string(.), ','))", "0:3,6 1:1,4 2:2,5")]
    [InlineData("for $x in ('a','b','a') let $n := 1 group by $x return concat($x, sum($n))", "a2 b1")]
    [InlineData("for $x in (1, (), 2, ()) group by $k := () return count($x)", "2")]
    [InlineData("for $x in (1, 1.0, 2) group by $k := $x return count($x)", "2 1")]
    [InlineData("for $x in (1,2,3) group by $k := $x mod 2 count $c return concat($k, '/', $c)", "1/1 0/2")]
    [InlineData("for $x in (xs:double('NaN'), xs:double('NaN'), 1) group by $k := $x return count($x)", "2 1")]
    [InlineData("for $x in (1 to 3) group by $k := 'a' return concat($k, count($x))", "a3")]
    [InlineData("for $x in (1,2), $y in (1,2) group by $x return count($y)", "2 2")]
    [InlineData("for $y in 1 to 4 let $o := $y group by $y, $y := $y mod 2 return concat($y, count($o))", "12 02")]
    [InlineData("let $s := 5 for $x in (1,2) group by $k := $x mod 2 return $s", "5 5")]
    // windows
    [InlineData("for tumbling window $w in (1 to 6) start at $s when $s mod 3 = 1 end at $e when $e - $s = 2 return string-join($w ! string(.), ',')", "1,2,3 4,5,6")]
    [InlineData("for tumbling window $w in (1 to 7) start at $s when $s mod 3 = 1 end at $e when $e - $s = 2 return string-join($w ! string(.), ',')", "1,2,3 4,5,6 7")]
    [InlineData("for tumbling window $w in (1 to 7) start at $s when $s mod 3 = 1 only end at $e when $e - $s = 2 return string-join($w ! string(.), ',')", "1,2,3 4,5,6")]
    [InlineData("for sliding window $w in (1 to 5) start at $s when true() end at $e when $e - $s = 2 return string-join($w ! string(.), ',')", "1,2,3 2,3,4 3,4,5 4,5 5")]
    [InlineData("for sliding window $w in (1 to 5) start at $s when true() only end at $e when $e - $s = 2 return string-join($w ! string(.), ',')", "1,2,3 2,3,4 3,4,5")]
    [InlineData("for tumbling window $w in (2, 4, 6, 8) start $f when true() end $l when $l - $f = 2 return sum($w)", "6 14")]
    [InlineData("for tumbling window $w in (1,2,3,4,5) start $f previous $p next $n when $f mod 2 = 1 end when true() return concat(count($p), count($n), count($w))", "011 111 101")]
    [InlineData("for tumbling window $w in (1,2,3) start $f when $f = 1 return count($w)", "3")]
    [InlineData("for tumbling window $w in () start when true() return 1", "")]
    [InlineData("for tumbling window $w as xs:integer+ in (1,2) start when true() end when true() return count($w)", "1 1")]
    [InlineData("for tumbling window $w in (1,2,3,4) start $s when $s mod 2 = 0 end $e when true() count $c return concat($c, ':', sum($w))", "1:2 2:4")]
    public void Evaluates(string query, string expected) => Assert.Equal(expected, Run(query));

    [Theory]
    [InlineData("for $x as xs:string in (1,2) return $x", "XPTY0004")]
    [InlineData("let $x as xs:string := 1 return $x", "XPTY0004")]
    [InlineData("for $x as xs:integer allowing empty in () return $x", "XPTY0004")]
    [InlineData("for $x in (1, 'a') order by $x return $x", "XPTY0004")]
    [InlineData("for $x in 1 order by (1,2) return $x", "XPTY0004")]
    [InlineData("for $x in (1,2) group by $k := ($x, $x) return $k", "XPTY0004")]
    [InlineData("for $x in 1 group by $k as xs:string := $x return $k", "XPTY0004")]
    [InlineData("for $x in 1 order by $x collation 'urn:no-such-collation' return $x", "XQST0076")]
    [InlineData("for $x at $x in (1) return $x", "XQST0089")]
    [InlineData("for $x in (1) group by $y return $x", "XQST0094")]
    [InlineData("for tumbling window $w in (1) start $a at $a when true() return $w", "XQST0103")]
    [InlineData("for tumbling window $w in (1) start $s when true() end $w when true() return $w", "XQST0103")]
    [InlineData("for $x in (1) return", "XPST0003")]
    [InlineData("for $x in (1) where", "XPST0003")]
    [InlineData("for sliding window $w in (1) start when true() return $w", "XPST0003")]
    public void Errors(string query, string code) => Assert.Equal(code, ErrorOf(query));

    [Fact]
    public void XPathDialectKeepsForAndLetNodes()
    {
        var e = XPathParser.Parse("for $x in (1,2) return $x", null, false, XPathLanguageVersion.XPath31);
        Assert.IsType<Xslt.XPath.Ast.For>(e);
        var q = XPathParser.Parse("for $x in (1,2) return $x", null, false, XPathLanguageVersion.XQuery31);
        Assert.IsType<Xslt.XPath.Ast.Flwor>(q);
    }
}
