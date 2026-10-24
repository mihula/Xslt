using System.Diagnostics;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Security;
using Xslt.XPath.Tests.Functions31;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>SEC5: regex budget (XSEC0006) and string / sequence limits (XSEC0002) in the XPath functions; no policy or Permissive changes nothing.</summary>
public class Sec5LimitTests
{
    private static readonly SecurityPolicy Timeout = SecurityPolicy.Permissive with { Limits = new SecurityLimits { RegexMatchTimeout = TimeSpan.FromMilliseconds(150) } };
    private static SecurityPolicy WithLimits(SecurityLimits l) => SecurityPolicy.Permissive with { Limits = l };

    private static string Eval(string xpath, SecurityPolicy? policy, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        var ctx = new DynamicContext((IItem?)null) { Security = policy };
        return Xslt.XPath.Tests.Evaluation.X.Str(XPathExpression.Compile(xpath, F31.Sc(v)).Evaluate(ctx));
    }

    private static string Code(string xpath, SecurityPolicy? policy, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { Eval(xpath, policy, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    private const string Evil = "concat(string-join(for $i in 1 to 40 return 'a', ''), 'b')";

    [Theory]
    [InlineData("matches(" + Evil + ", '^(a+)+$')")]
    [InlineData("replace(" + Evil + ", '^(a+)+$', 'x')")]
    [InlineData("count(tokenize(" + Evil + ", '^(a+)+$'))")]
    [InlineData("count(analyze-string(" + Evil + ", '^(a+)+$')/*)")]
    public void CatastrophicRegex_HitsTheTimeout_Xsec0006(string xpath)
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0006", Code(xpath, Timeout));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), "the timeout did not stop the match: " + sw.Elapsed);
    }

    [Theory]
    [InlineData("matches(" + Evil + ", '^(a+)+$')")]
    [InlineData("replace(" + Evil + ", '^(a+)+$', 'x')")]
    [InlineData("count(tokenize(" + Evil + ", '^(a+)+$'))")]
    public void CatastrophicRegex_Xpath20_HitsTheTimeout(string xpath) =>
        Assert.Equal("XSEC0006", Code(xpath, Timeout, XPathLanguageVersion.XPath20));

    [Fact]
    public void Regex_WithoutTimeout_IsUnchanged()
    {
        const string ok = "matches('aaaa', '^(a+)+$')";
        Assert.Equal("true", Eval(ok, null));
        Assert.Equal("true", Eval(ok, SecurityPolicy.Permissive));
        Assert.Equal("true", Eval(ok, Timeout));
        Assert.Equal("a-c", Eval("replace('abc', 'b', '-')", Timeout));
        Assert.Equal("2", Eval("count(tokenize('a,b', ','))", Timeout));
    }

    [Fact]
    public void Regex_TimeoutOnlyAppliesToThePolicyThatSetsIt()
    {
        // the same pattern is cached once per time limit: a policy without limit must not inherit the timeout of another
        _ = Code("matches('aaaaaaaa', '^(a+)+$')", Timeout);
        Assert.Equal("true", Eval("matches('aaaaaaaa', '^(a+)+$')", null));
    }

    [Fact]
    public void StringLimit_Concat_StringJoin_Replace()
    {
        var p = WithLimits(new SecurityLimits { MaxStringLength = 10 });
        Assert.Equal("XSEC0002", Code("concat('123456', '123456')", p));
        Assert.Equal("XSEC0002", Code("concat('1234', '1234', '1234')", p));
        Assert.Equal("XSEC0002", Code("'123456' || '123456'", p));
        Assert.Equal("XSEC0002", Code("string-join(('123456', '123456'), '')", p));
        Assert.Equal("XSEC0002", Code("string-join(('123456', '123456'))", p));
        Assert.Equal("XSEC0002", Code("string-join(('1', '2', '3', '4', '5', '6'), '--')", p));
        Assert.Equal("XSEC0002", Code("string-join(('123456', '123456'), '')", p, XPathLanguageVersion.XPath20));
        Assert.Equal("XSEC0002", Code("replace('abcde', '.', 'xyz')", p));
        Assert.Equal("XSEC0002", Code("replace('abcde', '.', 'xyz')", p, XPathLanguageVersion.XPath20));
        Assert.Equal("123456", Eval("concat('123', '456')", p));
        Assert.Equal("1-2-3", Eval("string-join(('1', '2', '3'), '-')", p));
        Assert.Equal("xbcde", Eval("replace('abcde', 'a', 'x')", p));
    }

    [Fact]
    public void StringLimit_Unset_IsUnchanged()
    {
        string big = string.Concat(Enumerable.Repeat("0123456789", 100));
        foreach (var p in new SecurityPolicy?[] { null, SecurityPolicy.Permissive, SecurityPolicy.Legacy })
        {
            Assert.Equal("2000", Eval($"string-length(concat('{big}', '{big}'))", p));
            Assert.Equal("1-2", Eval("string-join(('1', '2'), '-')", p));
        }
    }

    [Fact]
    public void SequenceLimit_Range_Tokenize()
    {
        var p = WithLimits(new SecurityLimits { MaxSequenceLength = 100 });
        Assert.Equal("XSEC0002", Code("count(1 to 101)", p));
        Assert.Equal("XSEC0002", Code("count(1 to 1000000000000)", p));   // not XPDY0130: the policy limit comes first
        Assert.Equal("100", Eval("count(1 to 100)", p));
        Assert.Equal("3", Eval("count(tokenize('a,b,c', ','))", p));
        Assert.Equal("XSEC0002", Code("count(tokenize(string-join(for $i in 1 to 50 return 'a,a,', ''), ','))", p));
        Assert.Equal("XSEC0002", Code("count(tokenize(string-join(for $i in 1 to 50 return 'a,a,', ''), ','))", p, XPathLanguageVersion.XPath20));
    }

    [Fact]
    public void SequenceLimit_AggregatingExpressions()
    {
        var p = WithLimits(new SecurityLimits { MaxSequenceLength = 100 });
        Assert.Equal("XSEC0002", Code("count(for $i in 1 to 100, $j in 1 to 100 return $i)", p));
        Assert.Equal("XSEC0002", Code("count((1 to 100) ! (1 to 100))", p));
        Assert.Equal("XSEC0002", Code("count(((1 to 60), (1 to 60)))", p));
        Assert.Equal("100", Eval("count(for $i in 1 to 10, $j in 1 to 10 return $i)", p));
        Assert.Equal("100", Eval("count((1 to 10) ! (1 to 10))", p));
        Assert.Equal("10000", Eval("count((1 to 100) ! (1 to 100))", null));
    }

    [Fact]
    public void F5Reproducer_IsRejectedQuickly()
    {
        var p = WithLimits(new SecurityLimits { MaxSequenceLength = 1_000_000, MaxStringLength = 1_000_000 });
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0002", Code("string-join((1 to 2000000000) ! 'x')", p));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), sw.Elapsed.ToString());
    }

    [Fact]
    public void SequenceLimit_Unset_IsUnchanged()
    {
        Assert.Equal("100000", Eval("count(1 to 100000)", null));
        Assert.Equal("100000", Eval("count(1 to 100000)", SecurityPolicy.Permissive));
        Assert.Equal("XPDY0130", Code("count(1 to 1000000000000)", SecurityPolicy.Permissive));
    }
}
