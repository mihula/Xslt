using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests;

/// <summary>
/// RT-05 for the XPath library alone (no stylesheet): a regular-expression match under a cancellation token or deadline runs in slices, so the token ends a catastrophic
/// match; a policy's own <c>RegexMatchTimeout</c> stays the bound; a pattern whose translation explodes is an engine limit (<c>XSEC0002</c>).
/// </summary>
public sealed class RegexCancellationTests
{
    private const string Redos = "matches('aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaab', '^(a+)+$')";

    /// <summary>The error code of <paramref name="action"/> (<c>ok</c> when none), run on its own thread; <c>HANG</c> after <paramref name="seconds"/>.</summary>
    private static string Bounded(Action action, int seconds = 30)
    {
        string result = "HANG";
        var t = new Thread(() =>
        {
            try { action(); result = "ok"; }
            catch (XPathErrorException e) { result = e.ErrorCode; }
        }) { IsBackground = true };
        t.Start();
        return t.Join(TimeSpan.FromSeconds(seconds)) ? result : "HANG";
    }

    [Fact]
    public void ACatastrophicMatch_IsStoppedByTheToken()
    {
        var expr = XPathExpression.Compile(Redos);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        Assert.Equal("XSEC0004", Bounded(() => expr.Evaluate(new DynamicContext(), cts.Token)));
    }

    [Fact]
    public void ACatastrophicMatch_IsStoppedByTheDeadline()
    {
        var expr = XPathExpression.Compile(Redos);
        var policy = SecurityPolicy.Permissive with { Limits = SecurityPolicy.Permissive.Limits with { WallClockTimeout = TimeSpan.FromMilliseconds(300) } };
        Assert.Equal("XSEC0003", Bounded(() => expr.Evaluate(null, policy)));
    }

    [Fact]
    public void ThePolicysRegexTimeout_IsNotSliced()
    {
        var expr = XPathExpression.Compile(Redos);
        var policy = SecurityPolicy.Permissive with { Limits = SecurityPolicy.Permissive.Limits with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) } };
        using var never = new CancellationTokenSource();
        Assert.Equal("XSEC0006", Bounded(() => expr.Evaluate(null, policy, never.Token)));
    }

    [Fact]
    public void AMatchWithoutAnyLimit_RunsWithoutAMatchTimeout()
    {
        // no budget, no slice: the regex built for the call has no timeout (the default path is unchanged)
        Assert.Equal(Regex_InfiniteTimeout, RegexTranslator.Get("a+", "", (TimeSpan?)null).MatchTimeout);
        Assert.Equal("true", XPathExpression.Compile("string(matches('aaa', 'a+'))").Evaluate(new DynamicContext())[0].StringValue);
    }

    private static readonly TimeSpan Regex_InfiniteTimeout = System.Text.RegularExpressions.Regex.InfiniteMatchTimeout;

    [Fact]
    public void AMatchSlowerThanOneSlice_Completes_WithTheRightAnswer()
    {
        var expr = XPathExpression.Compile("string(matches('" + new string('a', 22) + "b', '^(a+)+$'))");
        using var never = new CancellationTokenSource();
        string result = "";
        Assert.Equal("ok", Bounded(() => result = expr.Evaluate(new DynamicContext(), never.Token)[0].StringValue, 120));
        Assert.Equal("false", result);
    }

    [Fact]
    public void ARegexThatTranslatesToMoreThanTheCap_IsAnEngineLimit()
    {
        string many = string.Concat(Enumerable.Repeat(@"\P{L}", 5_000));   // the cost rule (RT-05 review, R4) refuses it; 100 of them are fine now
        var e = Assert.Throws<XPathDynamicException>(() => RegexTranslator.Get(many, ""));
        Assert.Equal("XSEC0002", e.ErrorCode);
        // a long pattern that translates to little is fine (a dot is about 55 characters once translated), and so are a hundred category escapes
        RegexTranslator.Get(string.Concat(Enumerable.Repeat(".", 5_000)), "");
        RegexTranslator.Get(string.Concat(Enumerable.Repeat(@"\p{L}", 100)), "");
        RegexTranslator.Get(string.Concat(Enumerable.Repeat(@"\P{L}", 100)), "");
    }

    [Fact]
    public void TheTranslationPollsTheBudget()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var budget = Security.ExecutionBudget.Create(null, null, cts.Token)!;
        var e = Assert.Throws<SecurityPolicyException>(() => RegexTranslator.Get(string.Concat(Enumerable.Repeat("(a|b)", 200)), "", (TimeSpan?)null, budget));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }
}
