using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>The operator-chain budget counts applied chain links of one expression: primaries without postfix operators are free.</summary>
public sealed class ChainBudgetTests
{
    private static string Eval(string xpath) => Xslt.XPath.Tests.Evaluation.X.Str(XPathExpression.Compile(xpath, Xslt.XPath.Tests.Functions31.F31.Sc(XPathLanguageVersion.XPath31)).Evaluate(new DynamicContext((IItem?)null)));

    [Fact]
    public void LongFlatSequence_Works() => Assert.Equal("10000", Eval("count((" + string.Join(",", Enumerable.Range(1, 10000)) + "))"));

    [Fact]
    public void ManyCalls_AsArguments_Work() => Assert.Equal("3000", Eval("count((" + string.Join(",", Enumerable.Repeat("abs(1)", 3000)) + "))"));

    [Fact]
    public void LongChain_IsXSEC0002() => Assert.Equal("XSEC0002", ErrorCode(string.Join("+", Enumerable.Repeat("1", 4500))));

    [Fact]
    public void LongPostfixChain_IsXSEC0002() => Assert.Equal("XSEC0002", ErrorCode("(1)" + string.Concat(Enumerable.Repeat("(1)", 4500))));

    private static string ErrorCode(string xpath)
    {
        try { Eval(xpath); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }
}
