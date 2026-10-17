using System.Text;
using Xslt.Transform.Tests.Security.Hostile;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// LIM4a (docs/lim-carrier-design.md 2.4 and 3.6): what the security state, the budget and the limits of an XSLT run look like from the global context and from its copies.
/// Tests 1 to 10 pin behaviour that must not move (they were written against main first); the R3=B clause (copies of a run see its policy) is the one intended change.
/// </summary>
[Collection("S8 serial recursion")]
public sealed class Lim4aRunTests : IDisposable
{
    private const string Plain = "<xsl:template match=\"/\"><r/></xsl:template>";
    private readonly H.TempTree _tree = new();

    public void Dispose() => _tree.Dispose();

    private static SecurityPolicy WithLimits(Func<SecurityLimits, SecurityLimits> f, SecurityPolicy? basis = null) => H.Limited(f, basis ?? SecurityPolicy.Permissive);

    /// <summary>Runs a trivial stylesheet and returns the global context of the run (built as XsltTransformation.RunCore builds it).</summary>
    private static DynamicContext RootOf(SecurityPolicy policy, ExecutionBudget? shared = null, string sheet = Plain)
    {
        var t = T.Compile(T.Sheet(sheet, "").Replace("version=\"2.0\"", "version=\"3.0\"")).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        t.Security = SecurityPolicyBuilder.From(policy);
        if (shared != null) t.SharedBudget = shared;
        t.Transform();
        return t.RunGlobalContext!;
    }

    private static DynamicContext Copy(DynamicContext c) => c.WithFocus(null, 1, 1);

    // ---- 1, rewritten by R3=B (on main it asserted that the copies of a run without limits see no policy: RunWithoutLimits_RootSeesPolicy_CopiesDoNot, green on main, removed here)
    [Fact]
    public void RunWithoutLimits_RootSeesPolicy_CopiesSeeItToo()
    {
        foreach (var policy in new[] { SecurityPolicy.Legacy, SecurityPolicy.Permissive })
        {
            var root = RootOf(policy);
            Assert.Same(policy, root.Security);
            Assert.True(root.SecurityState!.XsltRun);
            foreach (var copy in new[] { Copy(root), root.WithVariable(new QName("", "v"), Seq.Empty), root.CloneWithStatic(root.Static), root.ForBody(root.Static, [], []) })
            {
                Assert.Same(policy, copy.Security);
                Assert.Same(root.SecurityState, copy.SecurityState);
            }
        }
    }

    // ---- 2
    [Fact]
    public void RunWithLimit_EveryCopySeesTheSameState()
    {
        var root = RootOf(WithLimits(l => l with { MaxExpressionDepth = 500 }));
        var copy = Copy(root);
        Assert.NotNull(root.SecurityState);
        Assert.Same(root.SecurityState, copy.SecurityState);
        Assert.Same(root.SecurityState, Copy(copy).SecurityState);
        Assert.True(root.SecurityState!.XsltRun);
    }

    // ---- 3
    [Fact]
    public void RunWithBudget_CopiesTickTheRunBudget_Exactly()
    {
        var budget = ExecutionBudget.Create(100_000, null)!;
        var root = RootOf(WithLimits(l => l with { MaxSteps = 100_000 }), budget);
        long start = budget.RemainingSteps;
        var a = Copy(root); var b = Copy(a); var c = root.WithVariable(new QName("", "v"), Seq.Empty);
        a.TickBudget(); Assert.Equal(start - 1, budget.RemainingSteps);
        b.TickBudget(); Assert.Equal(start - 2, budget.RemainingSteps);
        c.TickBudget(); Assert.Equal(start - 3, budget.RemainingSteps);
        for (long i = 3; i < start; i++) Copy(root).TickBudget();
        Assert.Equal(0, budget.RemainingSteps);
        Assert.Equal("XSEC0003", Assert.Throws<SecurityPolicyException>(() => Copy(root).TickBudget()).ErrorCode);
    }

    // ---- 4 and the document cache (host-set policy, no hook)
    [Fact]
    public void HostSetSecurity_IsCarriedByEveryCopy_AndSharesTheDocumentCache()
    {
        string file = Path.Combine(_tree.Dir("d"), "a.xml");
        File.WriteAllText(file, "<r/>");
        var ctx = new DynamicContext((IItem?)null) { Static = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(H.TempTree.Uri(Path.Combine(_tree.Root, "d", "q.xml"))).Build() };
        ctx.Security = SecurityPolicy.Legacy;
        var copy = Copy(ctx);
        Assert.Same(SecurityPolicy.Legacy, copy.Security);
        Assert.Same(ctx.SecurityState, copy.SecurityState);
        Assert.Same(ctx.SecurityState, Copy(copy).SecurityState);
        var expr = XPathExpression.Compile("doc('a.xml')", ctx.Static);
        var first = expr.Evaluate(ctx)[0];
        Assert.Same(first, expr.Evaluate(copy)[0]);
        Assert.Same(first, expr.Evaluate(Copy(copy))[0]);
    }

    // ---- 5
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SecurityAssignedOnACopyOfARun_WinsForThatCopyAndItsCopies_AndLeavesTheRunAlone(bool limited)
    {
        var policy = limited ? WithLimits(l => l with { MaxStringLength = 1000 }) : SecurityPolicy.Permissive;
        var root = RootOf(policy);
        var other = SecurityPolicy.Restricted;
        var copy = Copy(root);
        copy.Security = other;
        Assert.Same(other, copy.Security);
        Assert.Same(other, Copy(copy).Security);
        Assert.Same(copy.SecurityState, Copy(copy).SecurityState);
        Assert.NotSame(root.SecurityState, copy.SecurityState);
        Assert.Same(policy, root.Security);
        Assert.Same(policy, Copy(root).Security);   // R3=B: a sibling made from the run still sees the run's policy
    }

    // ---- 6
    [Fact]
    public void SecurityClearedOnACopyOfALimitedRun_ClearsOnlyThatCopy()
    {
        var policy = WithLimits(l => l with { MaxSequenceLength = 1000 });
        var root = RootOf(policy);
        var other = Copy(root);
        var cleared = Copy(root);
        cleared.Security = null;
        Assert.Null(cleared.Security);
        Assert.Null(Copy(cleared).Security);
        Assert.Same(policy, root.Security);
        Assert.Same(policy, other.Security);
        Assert.Same(policy, Copy(root).Security);
    }

    // ---- 7
    private sealed class OtherHook : ITransformHook
    {
        public ISequence Transform(XdmMap options, DynamicContext context) => Seq.Empty;
    }

    [Fact]
    public void ReplacedTransformHook_KeepsPolicyAndBudget()
    {
        var budget = ExecutionBudget.Create(100_000, null)!;
        var policy = WithLimits(l => l with { MaxSteps = 100_000 });
        var root = RootOf(policy, budget);
        long start = budget.RemainingSteps;
        var hook = new OtherHook();
        root.TransformHook = hook;
        Assert.Same(policy, root.Security);
        Assert.Same(hook, root.TransformHook);
        var copy = Copy(root);
        Assert.Same(policy, copy.Security);
        Assert.Same(hook, copy.TransformHook);
        copy.TickBudget();
        root.TickBudget();
        Assert.Equal(start - 2, budget.RemainingSteps);
    }

    // ---- 8 (public API, end to end)
    private const string InnerLoop = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"" + T.XslNs + "\"><xsl:template match=\"/\"><xsl:for-each select=\"1 to LOOP\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:template></xsl:stylesheet>";

    private static string OuterCalling(string loop)
    {
        string inner = H.AttrEscape(InnerLoop.Replace("LOOP", loop).Replace("'", "''"));
        return $"<xsl:template match=\"/\"><xsl:value-of select=\"count(transform(map{{'stylesheet-text': '{inner}', 'source-node': .}}))\"/></xsl:template>";
    }

    private static (long Remaining, string? Code) OuterRun(string loop, long maxSteps)
    {
        var budget = ExecutionBudget.Create(maxSteps, null)!;
        var policy = SecurityPolicy.Permissive with { Limits = SecurityPolicy.Permissive.Limits with { MaxSteps = maxSteps } };
        string? code = null;
        try
        {
            var t = T.Compile(T.Sheet(OuterCalling(loop), "").Replace("version=\"2.0\"", "version=\"3.0\"")).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Security = SecurityPolicyBuilder.From(policy);
            t.SharedBudget = budget;
            t.Transform();
        }
        catch (XPathErrorException e) { code = e.ErrorCode; }
        return (budget.RemainingSteps, code);
    }

    [Fact]
    public void NestedFnTransform_IsBoundByItsOwnLimits_AndSharesTheCallersBudget()
    {
        var small = OuterRun("1", 1_000_000);
        var big = OuterRun("2000", 1_000_000);
        Assert.Null(small.Code); Assert.Null(big.Code);
        Assert.True(small.Remaining - big.Remaining >= 2000, $"the inner loop must consume the caller's budget: {small.Remaining} against {big.Remaining}");
        Assert.Equal("XSEC0003", OuterRun("100000000", 20_000).Code);
    }

    // ---- 9 (the R3 pin of the brief)
    [Fact]
    public void LegacyRun_CannotLeaveItsRoots_ThroughDoc_DocAvailable_JsonDoc()
    {
        string site = _tree.Dir("site"), outside = _tree.Dir("outside");
        _tree.File("outside/o.xml", "<d/>");
        _tree.File("outside/o.json", "{}");
        string main = H.TempTree.Uri(Path.Combine(site, "main.xsl"));
        string o = H.TempTree.Uri(Path.Combine(outside, "o.xml")), j = H.TempTree.Uri(Path.Combine(outside, "o.json"));
        foreach (var policy in new[] { SecurityPolicy.Legacy, SecurityPolicy.Restricted })
        {
            Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:value-of select=\"doc('{o}')\"/>"), policy, baseUri: main));
            Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:value-of select=\"json-doc('{j}')\"/>"), policy, baseUri: main));
            Assert.Equal("false", H.Out(H.Sheet($"<xsl:value-of select=\"doc-available('{o}')\"/>"), policy, baseUri: main));
        }
    }

    // ---- 10
    [Fact]
    public void UsedPackage_HasItsOwnCarrier_AndTheSameBudget()
    {
        const string Xsl = T.XslNs;
        string lib = $"<xsl:package version=\"3.0\" xmlns:xsl=\"{Xsl}\" xmlns:f=\"urn:f\" name=\"urn:lib\" package-version=\"1.0\"><xsl:function name=\"f:loop\" visibility=\"public\"><xsl:param name=\"n\"/><xsl:sequence select=\"if ($n le 0) then 0 else f:loop($n - 1)\"/></xsl:function></xsl:package>";
        string main = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{Xsl}\" xmlns:f=\"urn:f\"><xsl:use-package name=\"urn:lib\"/><xsl:template match=\"/\"><xsl:value-of select=\"f:loop(1000000)\"/></xsl:template></xsl:stylesheet>";
        var options = new XsltCompilerOptions
        {
            ProcessorVersion = XsltProcessorVersion.Xslt30,
            PackageResolver = name => name == "urn:lib" ? [new XsltPackageSource(name, "1.0", new Uri("file:///test/lib.xsl"), () => new MemoryStream(Encoding.UTF8.GetBytes(lib)))] : [],
        };
        var policy = WithLimits(l => l with { MaxSteps = 5000 });
        Assert.Equal("XSEC0003", T.Code(main, setup: t => t.Security = SecurityPolicyBuilder.From(policy), options: options));
    }

    // ---- 11 (red on main: 240.8 against 208.0 bytes per copy; green after LIM4a)
    private static long BytesPerCopy(DynamicContext c)
    {
        for (int i = 0; i < 1000; i++) Copy(c);   // warm up
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++) Copy(c);
        return (GC.GetAllocatedBytesForCurrentThread() - before) / 10_000;
    }

    [Fact]
    public void CopyOfALimitedRun_AllocatesExactlyAsMuchAsACopyOfAnUnlimitedRun()
    {
        long plain = BytesPerCopy(RootOf(SecurityPolicy.Permissive));
        long limit = BytesPerCopy(RootOf(WithLimits(l => l with { MaxExpressionDepth = 500 })));
        var budget = ExecutionBudget.Create(1_000_000, null)!;
        long steps = BytesPerCopy(RootOf(WithLimits(l => l with { MaxSteps = 1_000_000 }), budget));
        Assert.True(plain == limit, $"plain {plain}, limit {limit}");
        Assert.True(plain == steps, $"plain {plain}, steps {steps}");
    }
}
