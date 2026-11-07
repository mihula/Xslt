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

    /// <summary>RT-13: runs on a thread with a stack large enough for the evaluator, so the test never depends on the host's stack.</summary>
    private static T OnBigStack<T>(Func<T> f)
    {
        T result = default!; Exception? error = null;
        var t = new Thread(() => { try { result = f(); } catch (Exception e) { error = e; } }, 256 * 1024 * 1024);
        t.Start(); t.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    [Fact]
    public void Rt13_ThreeThousandNineHundredLinkChain_CompilesAndEvaluates() =>
        Assert.Equal("3901", OnBigStack(() => Eval("1" + string.Concat(Enumerable.Repeat("+1", 3900)))));

    [Fact]
    public void Rt13_LongConcatAndOrChains_Work()
    {
        Assert.Equal("3901", OnBigStack(() => Eval("string-length('a'" + string.Concat(Enumerable.Repeat(" || 'a'", 3900)) + ")")));
        Assert.Equal("true", OnBigStack(() => Eval("false()" + string.Concat(Enumerable.Repeat(" or false()", 3000)) + " or true()")));
    }

    [Fact]
    public void Rt13_StaticCheckOfALongChain_StillFindsErrorsAtAnyPosition()
    {
        // the static check walks long chains iteratively: an unknown function or variable anywhere in the chain is still reported
        Assert.Equal("XPST0017", OnBigStack(() => ErrorCode("1" + string.Concat(Enumerable.Repeat("+1", 1000)) + "+nosuchfunction()" + string.Concat(Enumerable.Repeat("+1", 1000)))));
        Assert.Equal("XPST0017", OnBigStack(() => ErrorCode("nosuchfunction()" + string.Concat(Enumerable.Repeat("+1", 2000)))));
        Assert.Equal("XPST0017", OnBigStack(() => ErrorCode("'a'" + string.Concat(Enumerable.Repeat(" || 'a'", 100)) + " || nosuchfunction()" + string.Concat(Enumerable.Repeat(" || 'a'", 100)))));
    }

    private static string ErrorCode(string xpath)
    {
        try { Eval(xpath); }
        catch (XPathStaticException e) { return e.ErrorCode; }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }
}
