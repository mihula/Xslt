using System.Diagnostics;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Tests.Functions31;
using Xslt.XPath.Xdm;
using Xslt.XQuery;

namespace Xslt.XPath.Tests;

/// <summary>
/// R1 (security brief step 4c): quantified expressions, the simple map, predicate filters, dynamic calls of inline functions and XQuery FLWOR tuples consume the execution budget,
/// so MaxSteps and the wall clock bound them. RT-07 (array and integer sizes under the limits) and RT-08 (the clock is polled at function calls and every 16 steps).
/// Without limits nothing changes: the same expressions give the same results and the context carries no limits.
/// </summary>
public class R1BudgetTests
{
    private static DynamicContext Context(SecurityLimits limits, out ExecutionBudget? budget)
    {
        var policy = SecurityPolicy.Permissive with { Limits = limits };
        budget = ExecutionBudget.Create(limits);
        var ctx = new DynamicContext((IItem?)null);
        ctx.Host = HostServices.ForRun(null, new SecurityState(policy), RunLimits.For(limits, budget));
        return ctx;
    }

    private static string XPath(string xpath, SecurityLimits? limits, Action<DynamicContext>? setup = null)
    {
        DynamicContext ctx;
        if (limits == null) ctx = new DynamicContext((IItem?)null);
        else ctx = Context(limits, out _);
        setup?.Invoke(ctx);
        try { return Xslt.XPath.Tests.Evaluation.X.Str(XPathExpression.Compile(xpath, F31.Sc(XPathLanguageVersion.XPath31)).Evaluate(ctx)); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
    }

    private static string XQuery(string query, SecurityLimits? limits)
    {
        DynamicContext ctx;
        if (limits == null) ctx = new DynamicContext((IItem?)null);
        else ctx = Context(limits, out _);
        try { return string.Join(" ", new XQueryCompiler().Compile(query).Evaluate(ctx).Select(i => i.StringValue)); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
    }

    private static readonly SecurityLimits Steps = new() { MaxSteps = 100_000 };

    public static IEnumerable<object[]> XPathLoops() =>
    [
        ["quantified", "some $a in 1 to 9000000, $b in 1 to 9000000 satisfies $a + $b eq 0"],
        ["quantified-every", "every $a in 1 to 9000000 satisfies $a gt 0"],
        ["simple-map", "count((1 to 9000000) ! (. + 1))"],
        ["filter", "count((1 to 9000000)[. mod 2 = 0])"],
        ["filter-position", "count((1 to 9000000)[position() lt last()])"],
        ["dynamic-call-fold", "fold-left(1 to 9000000, 0, function($a, $i) { $a + $i })"],
        ["dynamic-call-for-each", "count(for-each(1 to 9000000, function($i) { $i }))"],
        ["dynamic-call-direct", "let $f := function($i) { $i } return count(for $i in 1 to 9000000 return $f($i))"],
    ];

    [Theory, MemberData(nameof(XPathLoops))]
    public void XPathLoop_EndsInXsec0003_UnderMaxSteps(string name, string xpath)
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", XPath(xpath, Steps));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"{name}: the step budget did not stop the loop: {sw.Elapsed}");
    }

    [Theory, MemberData(nameof(XPathLoops))]
    public void XPathLoop_EndsInXsec0003_UnderTheWallClock(string name, string xpath)
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", XPath(xpath, new SecurityLimits { WallClockTimeout = TimeSpan.FromMilliseconds(300) }));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"{name}: the wall clock did not stop the loop: {sw.Elapsed}");
    }

    public static IEnumerable<object[]> XQueryLoops() =>
    [
        ["flwor-for-for", "for $a in 1 to 9000000, $b in 1 to 9000000 where $a + $b eq 0 return $a"],
        ["flwor-let-count", "count(for $a in 1 to 9000000 let $b := $a + 1 where $b lt 0 return $b)"],
        ["flwor-where-false", "count(for $a in (1 to 9000000) where false() return $a)"],
        ["flwor-order-by", "count(for $a in 1 to 9000000 order by $a descending return $a)"],
        ["flwor-window", "count(for tumbling window $w in (1 to 9000000) start $s when true() return count($w))"],
    ];

    [Theory, MemberData(nameof(XQueryLoops))]
    public void XQueryFlwor_EndsInXsec0003_UnderMaxSteps(string name, string query)
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", XQuery(query, Steps));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"{name}: {sw.Elapsed}");
    }

    [Fact]
    public void XQueryFlwor_EndsInXsec0003_UnderTheWallClock()
    {
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", XQuery("for $a in 1 to 9000000, $b in 1 to 9000000 where $a + $b eq 0 return $a", new SecurityLimits { WallClockTimeout = TimeSpan.FromMilliseconds(300) }));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), sw.Elapsed.ToString());
    }

    [Fact]
    public void XQueryFlwor_ResultIsBoundedByMaxSequenceLength()
    {
        Assert.Equal("XSEC0002", XQuery("for $a in 1 to 1000 return ($a, $a)", new SecurityLimits { MaxSequenceLength = 500 }));
        Assert.Equal("XSEC0002", XQuery("for $a in 1 to 1000 order by $a return $a", new SecurityLimits { MaxSequenceLength = 500 }));
    }

    [Fact]
    public void InlineFunctionRecursion_CountsTowardsMaxRecursionDepth()
    {
        const string q = "let $f := function($f, $n) { $f($f, $n + 1) } return $f($f, 1)";
        Assert.Equal("XSEC0002", XPath(q, new SecurityLimits { MaxRecursionDepth = 100 }));
        Assert.Equal("XSEC0003", XPath(q, new SecurityLimits { MaxSteps = 50 }));
        // below the depth limit the same shape runs
        Assert.Equal("10", XPath("let $f := function($f, $n) { if ($n ge 10) then $n else $f($f, $n + 1) } return $f($f, 1)", new SecurityLimits { MaxRecursionDepth = 100 }));
    }

    [Fact]
    public void StepsAreCounted_OneForEachIteration()
    {
        // 1000 iterations of each construct cost at least 1000 steps, and a budget just above that lets them through
        foreach (var xp in new[] { "count((1 to 1000) ! .)", "count((1 to 1000)[. gt 0])", "count(for-each(1 to 1000, function($i) { $i }))", "(every $a in 1 to 1000 satisfies $a gt 0)" })
        {
            Assert.Equal("XSEC0003", XPath(xp, new SecurityLimits { MaxSteps = 900 }));
            Assert.NotEqual("XSEC0003", XPath(xp, new SecurityLimits { MaxSteps = 100_000 }));
        }
    }

    // ---------------------------------------------------------------- default path unchanged

    [Fact]
    public void WithoutLimits_ResultsAreUnchanged_AndTheContextCarriesNone()
    {
        Assert.Null(new DynamicContext((IItem?)null).Limits);
        Assert.Null(Context(new SecurityLimits(), out var budget).Limits);
        Assert.Null(budget);
        Assert.Equal("true", XPath("some $a in 1 to 3 satisfies $a eq 2", null));
        Assert.Equal("false", XPath("every $a in 1 to 3 satisfies $a eq 2", null));
        Assert.Equal("2 4", XPath("(1 to 5)[. mod 2 = 0]", null));
        Assert.Equal("2 3", XPath("(1 to 2) ! (. + 1)", null));
        Assert.Equal("6", XPath("fold-left(1 to 3, 0, function($a, $i) { $a + $i })", null));
        Assert.Equal("1000000", XPath("count((1 to 1000000) ! .)", null));
        Assert.Equal("10", XPath("let $f := function($f, $n) { if ($n ge 10) then $n else $f($f, $n + 1) } return $f($f, 1)", null));
        Assert.Equal("4 6", XQuery("for $a in 1 to 3 where $a gt 1 return $a * 2", null));
        // a sequence limit on its own sets no budget, and loops still run
        Assert.Equal("true", XPath("some $a in 1 to 3 satisfies $a eq 2", new SecurityLimits { MaxSequenceLength = 1000 }));
    }

    // ---------------------------------------------------------------- RT-07: array sizes

    [Fact]
    public void RT07_ArrayJoinDoubling_EndsInXsec0002()
    {
        var sw = Stopwatch.StartNew();
        const string q = "array:size(fold-left(1 to 34, [1], function($a, $i) { array:join(($a, $a)) }))";
        Assert.Equal("XSEC0002", XPath(q, new SecurityLimits { MaxSequenceLength = 100_000 }));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
        Assert.Equal("32", XPath("array:size(fold-left(1 to 5, [1], function($a, $i) { array:join(($a, $a)) }))", null));
    }

    [Fact]
    public void RT07_ArrayAppendAndInsertBefore_AreBounded()
    {
        var l = new SecurityLimits { MaxSequenceLength = 50 };
        Assert.Equal("XSEC0002", XPath("array:size(fold-left(1 to 100, [], function($a, $i) { array:append($a, $i) }))", l));
        Assert.Equal("XSEC0002", XPath("array:size(fold-left(1 to 100, [], function($a, $i) { array:insert-before($a, 1, $i) }))", l));
        Assert.Equal("40", XPath("array:size(fold-left(1 to 40, [], function($a, $i) { array:append($a, $i) }))", l));
        Assert.Equal("100", XPath("array:size(fold-left(1 to 100, [], function($a, $i) { array:append($a, $i) }))", null));
    }

    // ---------------------------------------------------------------- RT-08

    [Fact]
    public void RT08_IntegerSquaring_EndsInXsec0002()
    {
        var sw = Stopwatch.StartNew();
        const string q = "string-length(string(fold-left(1 to 26, 10, function($a, $i) { $a * $a })))";
        Assert.Equal("XSEC0002", XPath(q, new SecurityLimits { MaxStringLength = 10_000 }));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), sw.Elapsed.ToString());
        // under the limit, and without one, the arithmetic is exact
        Assert.Equal("17", XPath("string-length(string(fold-left(1 to 4, 10, function($a, $i) { $a * $a })))", new SecurityLimits { MaxStringLength = 10_000 }));
        Assert.Equal("65", XPath("string-length(string(fold-left(1 to 6, 10, function($a, $i) { $a * $a })))", null));
        Assert.Equal("1" + new string('0', 256), XPath("string(fold-left(1 to 8, 10, function($a, $i) { $a * $a }))", null));
    }

    [Fact]
    public void RT08_FewExpensiveSteps_EndWithinTheTimeout()
    {
        // 200 calls of about 100 ms each and far fewer than 1024 steps: the old poll interval would have run all of them
        const string q = "sum(for $i in 1 to 200 return string-length(translate($big, 'x', 'y')))";
        var big = new XsString(new string('x', 20_000_000));
        var sw = Stopwatch.StartNew();
        Assert.Equal("XSEC0003", XPath(q, new SecurityLimits { WallClockTimeout = TimeSpan.FromMilliseconds(500) }, ctx => ctx.SetVariable(new QName("", "big"), big)));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"the run overshot the timeout: {sw.Elapsed}");
    }

    [Fact]
    public void RT08_PollIntervalIsSmall() => Assert.True(ExecutionBudget.PollInterval <= 16);
}
