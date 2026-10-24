using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Functions31;

/// <summary>Helpers for the XPath 3.x function packages: evaluate at a given language version with the math prefix bound.</summary>
internal static class F31
{
    public const string MathNs = "http://www.w3.org/2005/xpath-functions/math";

    public static StaticContext Sc(XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        StaticContext.Default.WithLanguageVersion(v).WithNamespace("math", MathNs);

    public static string S(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        X.Str(XPathExpression.Compile(xpath, Sc(v)).Evaluate((IItem?)null));

    public static string Code(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { S(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }
}

public class MathFunctionTests
{
    [Theory]
    [InlineData("math:pi()", "3.141592653589793")]
    [InlineData("math:sqrt(4)", "2")]
    [InlineData("math:sqrt(-1)", "NaN")]
    [InlineData("math:sqrt(-0e0)", "-0")]
    [InlineData("math:exp(0)", "1")]
    [InlineData("math:exp10(2)", "100")]
    [InlineData("math:log(1)", "0")]
    [InlineData("math:log(0)", "-INF")]
    [InlineData("math:log10(100)", "2")]
    [InlineData("math:sin(0)", "0")]
    [InlineData("math:cos(0)", "1")]
    [InlineData("math:atan2(0, 1)", "0")]
    [InlineData("math:pow(2, 3)", "8")]
    [InlineData("math:pow(2, -1)", "0.5")]
    [InlineData("math:pow(xs:double('NaN'), 0)", "1")]
    [InlineData("math:pow(1, xs:double('NaN'))", "1")]
    [InlineData("math:pow(-2, 0.5)", "NaN")]
    [InlineData("math:pow(-0e0, -3)", "-INF")]
    [InlineData("math:asin(2)", "NaN")]
    [InlineData("count(math:sqrt(()))", "0")]
    [InlineData("count(math:pow((), 2))", "0")]
    public void Values(string xpath, string expected) => Assert.Equal(expected, F31.S(xpath));

    [Fact]
    public void ResultIsDouble() => Assert.Equal("true", F31.S("math:sqrt(4) instance of xs:double and math:sqrt(xs:float(4)) instance of xs:double"));

    [Fact]
    public void TypeErrors()
    {
        Assert.Equal("XPTY0004", F31.Code("math:sqrt('a')"));
        Assert.Equal("XPTY0004", F31.Code("math:sqrt((1, 2))"));
        Assert.Equal("XPTY0004", F31.Code("math:pow(2, ())"));
    }

    [Fact]
    public void NotAvailableInXPath20() => Assert.Equal("XPST0017", F31.Code("math:pi()", XPathLanguageVersion.XPath20));
}
