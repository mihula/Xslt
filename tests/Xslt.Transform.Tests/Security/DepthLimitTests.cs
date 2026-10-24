using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Security;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// SEC3 (finding F3): nesting depth limits. Hostile nesting must end in XSEC0002, never in a process-killing stack overflow.
/// These tests assert only the post-fix behaviour: before the fix they would have crashed the test host.
/// </summary>
public class DepthLimitTests
{
    private const int Hostile = 100_000;

    private static readonly StaticContext XPath31 = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).Build();

    private static string? XPathCode(string xpath, StaticContext? sc = null)
    {
        try { XPathExpression.Compile(xpath, sc).Evaluate(new DynamicContext(XdmTreeBuilder.Parse("<a/>").Root)); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    /// <summary>
    /// Runs on a thread with a large stack: the default limit (500) is sized for the 8 MB main-thread stack; on a 1 MB thread the stack probe
    /// ends the nesting earlier with the same error (XSEC0002), which is the intended safety net for hosts with small stacks.
    /// </summary>
    private static T OnBigStack<T>(Func<T> f)
    {
        T result = default!;
        Exception? error = null;
        var th = new Thread(() => { try { result = f(); } catch (Exception e) { error = e; } }, 64 * 1024 * 1024);
        th.Start();
        th.Join();
        if (error != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
        return result;
    }

    private static string Repeat(string s, int n) => new System.Text.StringBuilder(s.Length * n).Insert(0, s, n).ToString();

    [Fact] public void Parentheses_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("(", Hostile) + "1" + Repeat(")", Hostile)));
    [Fact] public void NestedFunctionCalls_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("abs(", Hostile) + "1" + Repeat(")", Hostile)));
    [Fact] public void NestedPredicates_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("a[", Hostile) + "1" + Repeat("]", Hostile)));
    [Fact] public void NestedIf_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("if (1) then ", Hostile) + "1 else 2"));
    [Fact] public void NestedUnary_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("-", Hostile) + "1"));
    [Fact] public void NestedInlineFunctions_100000() => Assert.Equal("XSEC0002", XPathCode(Repeat("function() { ", Hostile) + "1" + Repeat(" }", Hostile), XPath31));
    [Fact] public void NestedSequenceTypes_100000() => Assert.Equal("XSEC0002", XPathCode("1 instance of " + Repeat("array(", Hostile) + "item()" + Repeat(")", Hostile), XPath31));

    [Fact]
    public void LongOperatorChain_IsAnErrorNotACrash() =>
        // Left-deep AST: the parser loop is iterative, so the limit must come from the later passes.
        Assert.Equal("XSEC0002", XPathCode("1" + Repeat("+1", Hostile)));

    [Fact]
    public void RecursiveInlineFunction_IsAnErrorNotACrash() =>
        Assert.Equal("XSEC0002", XPathCode("let $f := function($f, $n) { $f($f, $n + 1) + 1 } return $f($f, 1)", XPath31));

    [Fact]
    public void LegitimateDepth_Works() => OnBigStack<object?>(() =>
    {
        Assert.Null(XPathCode(Repeat("(", 400) + "1" + Repeat(")", 400)));
        Assert.Null(XPathCode(Repeat("abs(", 400) + "1" + Repeat(")", 400)));
        Assert.Null(XPathCode(Repeat("a[", 200) + "1" + Repeat("]", 200)));
        return null;
    });

    [Fact]
    public void Limit_IsConfigurable() => OnBigStack<object?>(() =>
    {
        string expr = Repeat("(", 600) + "1" + Repeat(")", 600);
        Assert.Equal("XSEC0002", XPathCode(expr));
        Assert.Null(XPathCode(expr, StaticContext.Default.WithMaxExpressionDepth(1000)));
        Assert.Equal("XSEC0002", XPathCode("((1))", StaticContext.Default.WithMaxExpressionDepth(2)));
        return null;
    });

    private static string Nested(int depth) => T.Body(Repeat("<x>", depth) + Repeat("</x>", depth));

    [Fact] public void StylesheetXmlNesting_100000() => Assert.Equal("XSEC0002", T.Code(Nested(Hostile)));

    [Fact]
    public void StylesheetXmlNesting_Legitimate() => OnBigStack<object?>(() =>
    {
        Assert.Equal(Repeat("<x>", 300) + Repeat("</x>", 300), T.Out(Nested(300)).Replace("<x/>", "<x></x>"));
        Assert.Equal("XSEC0002", T.Code(Nested(300), options: new XsltCompilerOptions { MaxExpressionDepth = 100 }));
        return null;
    });

    [Fact]
    public void StylesheetDeepExpression_100000() =>
        Assert.Equal("XSEC0002", T.Code(T.Body("<xsl:value-of select=\"" + Repeat("(", Hostile) + "1" + Repeat(")", Hostile) + "\"/>")));

    [Fact]
    public void XslEvaluateDeepExpression_IsAnErrorNotACrash()
    {
        var sheet = T.Sheet("<xsl:param name=\"e\"/><xsl:template match=\"/\"><xsl:evaluate xpath=\"$e\"/></xsl:template>");
        Assert.Equal("XSEC0002", T.Code(sheet, setup: t =>
            t.Parameters[new QName("", "e")] = XsString.Of(Repeat("(", Hostile) + "1" + Repeat(")", Hostile)),
            options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30 }));
    }
}
