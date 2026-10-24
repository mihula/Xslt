using System.Text;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>
/// SEC9: <c>Features.FnTransform</c> / <c>DynamicEvaluation</c>, nested runs (fn:transform, xsl:evaluate) share the budget, depth limit and policy of the caller and can only narrow it,
/// <c>RedactPaths</c>, message caps, the output limit of result documents, and the budget tick of the XPath evaluator.
/// </summary>
[Collection("S8 serial recursion")]
public sealed class Sec9Tests
{
    private static string Sheet(string body) =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:f=\"urn:f\" exclude-result-prefixes=\"f\"><xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    // The library default is Restricted since SEC10a (nested runs and xsl:evaluate off); these tests exercise the features themselves, so they compile under Legacy unless they say otherwise.
    private static XsltCompilerOptions Legacy => new() { Security = SecurityPolicyBuilder.Legacy };
    private static XsltExecutable Compile(string xsl, XsltCompilerOptions? options = null) => T.Compile(xsl, options ?? Legacy);
    private static XdmResult Run(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null) => T.Run(xsl, xml, setup, options ?? Legacy);
    private static string Out(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null) => T.Out(xsl, xml, setup, options ?? Legacy);
    private static string? Code(string xsl, string xml = "<doc/>", Action<XsltTransformation>? setup = null, XsltCompilerOptions? options = null) => T.Code(xsl, xml, setup, options ?? Legacy);

    private static string AttrEscape(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace("\"", "&quot;");

    /// <summary>An xsl:sequence that runs <paramref name="innerBody"/> (the body of the document template of a nested stylesheet) through fn:transform.</summary>
    private static string Transform(string innerBody)
    {
        string inner = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\">{innerBody}</xsl:template></xsl:stylesheet>";
        return "<xsl:sequence select=\"serialize(transform(map{'stylesheet-text': '" + AttrEscape(inner.Replace("'", "''")) + "', 'source-node': parse-xml('<a/>')})?output)\"/>".Replace("<a/>", "&lt;a/>");
    }

    private static Action<XsltTransformation> With(SecurityPolicy policy) => t => t.Security = SecurityPolicyBuilder.From(policy);

    private static Action<XsltTransformation> Limits(SecurityLimits limits) => t => t.Security = new SecurityPolicyBuilder { Limits = limits };

    private static Action<XsltTransformation> WithFeatures(SecurityFeatures features) => t => t.Security = new SecurityPolicyBuilder { Features = features };

    private const string InnerLoop = "<xsl:for-each select=\"1 to 100\"><x/></xsl:for-each>";

    // ---------------------------------------------------------------- (1) the switches

    [Fact]
    public void FnTransform_IsOnInLegacyAndPermissive()
    {
        Assert.Contains("ok", Out(Sheet(Transform("ok"))));
        Assert.Contains("ok", Out(Sheet(Transform("ok")), setup: With(SecurityPolicy.Permissive)));
    }

    [Fact]
    public void FnTransform_DisabledByTheFeature_IsXSEC0005() =>
        Assert.Equal("XSEC0005", Code(Sheet(Transform("ok")), setup: WithFeatures(SecurityFeatures.DynamicEvaluation)));

    [Fact]
    public void FnTransform_IsOffInRestricted() =>
        Assert.Equal("XSEC0005", Code(Sheet(Transform("ok")), setup: With(SecurityPolicy.Restricted)));

    [Fact]
    public void FnTransform_DisabledAtCompilerLevelToo()
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        o.Security.Features = SecurityFeatures.DynamicEvaluation;
        Assert.Equal("XSEC0005", Code(Sheet(Transform("ok")), options: o));
    }

    [Fact]
    public void FnTransform_Disabled_IsNotCatchableByXslTry() =>
        Assert.Equal("XSEC0005", Code(Sheet("<xsl:try>" + Transform("ok") + "<xsl:catch>caught</xsl:catch></xsl:try>"), setup: WithFeatures(SecurityFeatures.DynamicEvaluation)));

    private const string Evaluate = "<xsl:evaluate xpath=\"'1+1'\"/>";

    [Fact]
    public void Evaluate_IsOnInLegacyAndPermissive()
    {
        Assert.Equal("2", Out(Sheet(Evaluate)));
        Assert.Equal("2", Out(Sheet(Evaluate), setup: With(SecurityPolicy.Permissive)));
    }

    [Fact]
    public void Evaluate_DisabledByTheFeatureOfTheRunPolicy_KeepsXTDE3175()
    {
        // The compiler's policy allowed it; the policy of this run switches it off.
        Assert.Equal("XTDE3175", Code(Sheet(Evaluate), setup: WithFeatures(SecurityFeatures.FnTransform)));
        Assert.Equal("no", Out(Sheet("<xsl:value-of select=\"system-property('xsl:supports-dynamic-evaluation')\"/>"), setup: WithFeatures(SecurityFeatures.FnTransform)));
    }

    [Fact]
    public void Evaluate_IsOffInRestricted_AndWithAllowDynamicEvaluationFalse()
    {
        Assert.Equal("XTDE3175", Code(Sheet(Evaluate), setup: With(SecurityPolicy.Restricted)));
        Assert.Equal("XTDE3175", Code(Sheet(Evaluate), options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, AllowDynamicEvaluation = false }));
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        o.Security.Features = SecurityFeatures.FnTransform;
        Assert.Equal("XTDE3175", Code(Sheet(Evaluate), options: o));
    }

    [Fact]
    public void NestedTransform_CannotEvaluateWhenThePolicyOfTheCallerForbidsIt() =>
        Assert.Equal("XTDE3175", Code(Sheet(Transform(Evaluate)), setup: WithFeatures(SecurityFeatures.FnTransform)));

    [Fact]
    public void NestedTransform_CanEvaluateWhenTheCallerMay() =>
        Assert.Contains("2", Out(Sheet(Transform(Evaluate))));

    // ---------------------------------------------------------------- (2) the shared budget

    [Fact]
    public void NestedRuns_ConsumeTheSameFuel()
    {
        // 50 nested runs of about 100 steps each: no single run comes near 1000 steps, together they exceed them.
        string body = "<xsl:for-each select=\"1 to 50\">" + Transform(InnerLoop) + "</xsl:for-each>";
        Assert.Equal("XSEC0003", Code(Sheet(body), setup: Limits(new SecurityLimits { MaxSteps = 1000 })));
        Assert.Null(Code(Sheet(body), setup: Limits(new SecurityLimits { MaxSteps = 1_000_000 })));
        Assert.Null(Code(Sheet(body)));
    }

    [Fact]
    public void NestedRun_InfiniteLoop_HitsTheCallersDeadline()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string loop = "<xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each>";
        Assert.Equal("XSEC0003", Code(Sheet(Transform(loop)), setup: Limits(new SecurityLimits { WallClockTimeout = TimeSpan.FromMilliseconds(300) })));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), sw.Elapsed.ToString());
    }

    [Fact]
    public void NestedRun_StopsWhenTheCallersTokenIsCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(300);
        string loop = "<xsl:for-each select=\"1 to 100000\"><xsl:for-each select=\"1 to 100000\"><xsl:if test=\"false()\"><x/></xsl:if></xsl:for-each></xsl:for-each>";
        var t = Compile(Sheet(Transform(loop))).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        var e = Assert.Throws<XsltDynamicException>(() => t.Transform(cts.Token));
        Assert.Equal("XSEC0004", e.ErrorCode);
    }

    [Fact]
    public void XslEvaluate_ConsumesTheRunBudget()
    {
        string body = "<xsl:for-each select=\"1 to 50\"><xsl:evaluate xpath=\"'count(1 to 100)'\"/></xsl:for-each>";
        Assert.Equal("XSEC0003", Code(Sheet(body), setup: Limits(new SecurityLimits { MaxSteps = 60 })));
        Assert.Null(Code(Sheet(body), setup: Limits(new SecurityLimits { MaxSteps = 100_000 })));
    }

    // ---------------------------------------------------------------- the hostile cases: a stylesheet that transforms itself

    private static string SelfTransformFile()
    {
        string dir = Path.Combine(Path.GetTempPath(), "sec9-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "self.xsl");
        File.WriteAllText(path, $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:template match=\"/\"><xsl:sequence select=\"serialize(transform(map{{'stylesheet-location': static-base-uri(), 'source-node': .}})?output)\"/></xsl:template></xsl:stylesheet>");
        return path;
    }

    private static string? RunSelf(string path, SecurityLimits limits)
    {
        var options = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        options.Security.Limits = limits;
        try
        {
            using var s = File.OpenRead(path);
            var t = new XsltCompiler(options).Compile(new Uri(path), s).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.Transform();
            return null;
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void SelfTransformLoop_HitsTheSharedFuel() =>
        Assert.Equal("XSEC0003", RunSelf(SelfTransformFile(), new SecurityLimits { MaxSteps = 200 }));

    [Fact]
    public void SelfTransformLoop_HitsTheNestingLimit() =>
        Assert.Equal("XSEC0002", RunSelf(SelfTransformFile(), new SecurityLimits { MaxNestedTransforms = 3 }));

    // ---------------------------------------------------------------- depth

    private static string Deep(int n) => new string('(', n) + "1" + new string(')', n);

    [Fact]
    public void FnTransform_InheritsTheExpressionDepthOfTheCompilerOptions()
    {
        string inner = $"<xsl:value-of select=\"{Deep(100)}\"/>";
        Assert.Contains("1", Out(Sheet(Transform(inner))));   // the default limit (500) allows it
        Assert.Equal("XSEC0002", Code(Sheet(Transform(inner)), options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, MaxExpressionDepth = 50 }));
    }

    [Fact]
    public void ExpressionDepthOfThePolicy_AppliesToTheStylesheetAndToNestedOnes()
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy };
        o.Security.Limits = new SecurityLimits { MaxExpressionDepth = 50 };
        Assert.Equal("XSEC0002", Code(Sheet($"<xsl:value-of select=\"{Deep(100)}\"/>"), options: o));
        Assert.Equal("XSEC0002", Code(Sheet(Transform($"<xsl:value-of select=\"{Deep(100)}\"/>")), setup: Limits(new SecurityLimits { MaxExpressionDepth = 50 })));
    }

    [Fact]
    public void XslEvaluate_HonoursTheExpressionDepth()
    {
        string body = $"<xsl:evaluate xpath=\"'{Deep(100)}'\"/>";
        Assert.Equal("1", Out(Sheet(body)));
        Assert.Equal("XSEC0002", Code(Sheet(body), options: new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, MaxExpressionDepth = 50 }));
    }

    // ---------------------------------------------------------------- narrowing

    [Fact]
    public void NarrowedBy_NeverWidens()
    {
        var net = new SecurityPolicyBuilder { AllowNetwork = true, Limits = new SecurityLimits { MaxSteps = 100, MaxOutputCharacters = 1000 } };
        net.ReadRules = net.ReadRules with { Hosts = ["a.example.com", "*.example.org", "b.example.net"], Ports = [8080, 9090] };
        var a = net.Build();
        var bOpts = new SecurityPolicyBuilder { AllowNetwork = true, FileAccess = FileAccessMode.Unrestricted, Limits = new SecurityLimits { MaxSteps = 50, MaxStringLength = 10 }, Redaction = new SecurityRedaction { RedactPaths = true } };
        bOpts.ReadRules = bOpts.ReadRules with { Hosts = ["*.example.com", "x.example.org", "c.example.net"], Ports = [9090] };
        var b = bOpts.Build();

        foreach (var (x, y) in new[] { (a, b), (b, a), (SecurityPolicy.Restricted, SecurityPolicy.Permissive), (SecurityPolicy.Permissive, SecurityPolicy.Restricted), (SecurityPolicy.Legacy, SecurityPolicy.Restricted) })
        {
            var n = x.NarrowedBy(y);
            Assert.Equal(x.Features & y.Features, n.Features);
            Assert.True(n.Read.Files <= x.Read.Files && n.Read.Files <= y.Read.Files);
            Assert.True(n.Write.Files <= x.Write.Files && n.Write.Files <= y.Write.Files);
            Assert.True(n.Dtd <= x.Dtd && n.Dtd <= y.Dtd);
            Assert.Equal(x.Redaction.RedactPaths || y.Redaction.RedactPaths, n.Redaction.RedactPaths);
            AssertNoLarger(n.Limits.MaxSteps, x.Limits.MaxSteps, y.Limits.MaxSteps);
            AssertNoLarger(n.Limits.MaxOutputCharacters, x.Limits.MaxOutputCharacters, y.Limits.MaxOutputCharacters);
            AssertNoLarger(n.Limits.MaxStringLength, x.Limits.MaxStringLength, y.Limits.MaxStringLength);
            AssertNoLarger(n.Limits.MaxEntityCharacters, x.Limits.MaxEntityCharacters, y.Limits.MaxEntityCharacters);
            Assert.All(n.Read.Hosts, h => Assert.True(Admits(x.Read.Hosts, h) && Admits(y.Read.Hosts, h), h));
            Assert.All(n.Read.Ports, p => Assert.True(x.Read.Ports.Contains(p) && y.Read.Ports.Contains(p)));
            Assert.All(n.Read.Schemes, s => Assert.True(x.Read.Schemes.Contains(s) && y.Read.Schemes.Contains(s)));
        }
        Assert.Same(a, a.NarrowedBy(a));
        var narrowed = a.NarrowedBy(b);
        Assert.Equal(["a.example.com", "x.example.org"], narrowed.Read.Hosts.OrderBy(h => h, StringComparer.Ordinal));
        Assert.Equal([9090], narrowed.Read.Ports);
        Assert.Equal(50, narrowed.Limits.MaxSteps);
        Assert.Equal(1000, narrowed.Limits.MaxOutputCharacters);
        Assert.Equal(10, narrowed.Limits.MaxStringLength);
        Assert.Equal(FileAccessMode.BaseRelative, narrowed.Read.Files);
    }

    private static void AssertNoLarger(long? narrowed, long? a, long? b)
    {
        if (a == null && b == null) { Assert.Null(narrowed); return; }
        Assert.NotNull(narrowed);
        Assert.True(narrowed <= (a ?? long.MaxValue) && narrowed <= (b ?? long.MaxValue));
    }

    private static bool Admits(IReadOnlyList<string> list, string host) =>
        list.Any(p => string.Equals(p, host, StringComparison.OrdinalIgnoreCase)
            || (p.StartsWith("*.") && host.TrimStart('*').EndsWith(p[1..], StringComparison.OrdinalIgnoreCase)));

    [Fact]
    public void NarrowedBy_CombinesCustomRules()
    {
        var a = new SecurityPolicy { Read = new UriPolicy { Custom = u => !u.AbsoluteUri.Contains("no-a") } };
        var b = new SecurityPolicy { Read = new UriPolicy { Custom = u => !u.AbsoluteUri.Contains("no-b") } };
        var n = a.NarrowedBy(b);
        Assert.True(n.Read.Custom!(new Uri("file:///ok")));
        Assert.False(n.Read.Custom!(new Uri("file:///no-a")));
        Assert.False(n.Read.Custom!(new Uri("file:///no-b")));
    }

    // ---------------------------------------------------------------- (3) RedactPaths

    private static readonly string Private = Path.Combine(Path.GetTempPath(), "zz_private_sec9_dir", "secret.xml");
    private static readonly string PrivateUri = new Uri(Private).AbsoluteUri;

    private static SecurityPolicy Redacting(bool on) => new() { Redaction = new SecurityRedaction { RedactPaths = on } };

    [Fact]
    public void RedactPaths_HidesTheHostPathInErrors()
    {
        string sheet = Sheet($"<xsl:value-of select=\"doc('{PrivateUri}')\"/>");
        var plain = Assert.Throws<XsltDynamicException>(() => Run(sheet, setup: With(Redacting(false))));
        Assert.Equal("XSEC0001", plain.ErrorCode);
        Assert.Contains("zz_private_sec9_dir", plain.Message);
        var redacted = Assert.Throws<XsltDynamicException>(() => Run(sheet, setup: With(Redacting(true))));
        Assert.Equal("XSEC0001", redacted.ErrorCode);
        Assert.DoesNotContain("zz_private_sec9_dir", redacted.Message);
        Assert.Contains("secret.xml", redacted.Message);
        Assert.Contains("[redacted]", redacted.Message);
    }

    [Fact]
    public void RedactPaths_HidesThePathInStaticErrors()
    {
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, StylesheetResolver = _ => null };
        o.Security.Redaction = new SecurityRedaction { RedactPaths = true };
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\"><xsl:include href=\"{PrivateUri}\"/></xsl:stylesheet>";
        var e = Assert.ThrowsAny<XPathErrorException>(() => Compile(sheet, o));
        Assert.DoesNotContain("zz_private_sec9_dir", e.Message);
    }

    [Fact]
    public void RedactPaths_AppliesToMessageText()
    {
        string sheet = Sheet($"<xsl:message select=\"'reading {PrivateUri} now'\"/><xsl:message select=\"'drive C:\\zz_private_sec9_dir\\secret.xml.'\"/>");
        var plain = new List<string>();
        Run(sheet, setup: t => { With(Redacting(false))(t); t.MessageHandler = plain.Add; });
        Assert.Contains(plain, m => m.Contains("zz_private_sec9_dir"));
        var redacted = new List<string>();
        Run(sheet, setup: t => { With(Redacting(true))(t); t.MessageHandler = redacted.Add; });
        Assert.All(redacted, m => Assert.DoesNotContain("zz_private_sec9_dir", m));
        Assert.Equal("reading [redacted]/secret.xml now", redacted[0]);
        Assert.Equal("drive [redacted]/secret.xml.", redacted[1]);
    }

    [Fact]
    public void RedactPaths_LegacyAndPermissiveAreUnchanged()
    {
        string sheet = Sheet($"<xsl:message select=\"'{PrivateUri}'\"/>");
        foreach (var setup in new[] { (Action<XsltTransformation>)(_ => { }), With(SecurityPolicy.Permissive), With(SecurityPolicy.Legacy) })
        {
            var seen = new List<string>();
            Run(sheet, setup: t => { setup(t); t.MessageHandler = seen.Add; });
            Assert.Equal(PrivateUri, seen.Single());
        }
    }

    [Fact]
    public void RedactPaths_XPathOnlyDocumentErrors()
    {
        // XPath-only host: the policy on the context governs fn:doc and its error texts.
        var c = new Xslt.XPath.Evaluation.DynamicContext((IItem?)null) { Security = Redacting(true), Static = Xslt.XPath.Evaluation.StaticContext.CreateBuilder().LanguageVersion(Xslt.XPath.Evaluation.XPathLanguageVersion.XPath31).BaseUri("file:///test/q.xml").Build() };
        var e = Assert.ThrowsAny<XPathErrorException>(() => Xslt.XPath.Evaluation.XPathExpression.Compile($"doc('{PrivateUri}')", c.Static).Evaluate(c));
        Assert.DoesNotContain("zz_private_sec9_dir", e.Message);
    }

    // ---------------------------------------------------------------- (4) message caps

    private const string FiveMessages = "<xsl:for-each select=\"1 to 5\"><xsl:message select=\"'message text'\"/></xsl:for-each>";

    [Fact]
    public void MaxMessages_AbortsTheRun_NotCatchable()
    {
        var seen = new List<string>();
        void Setup(XsltTransformation t) { Limits(new SecurityLimits { MaxMessages = 3 })(t); t.MessageHandler = seen.Add; }
        Assert.Equal("XSEC0002", Code(Sheet(FiveMessages), setup: Setup));
        Assert.Equal(3, seen.Count);
        Assert.Equal("XSEC0002", Code(Sheet("<xsl:try>" + FiveMessages + "<xsl:catch>caught</xsl:catch></xsl:try>"), setup: Setup));
    }

    [Fact]
    public void MaxMessageCharacters_AbortsTheRun() =>
        Assert.Equal("XSEC0002", Code(Sheet(FiveMessages), setup: Limits(new SecurityLimits { MaxMessageCharacters = 30 })));

    [Fact]
    public void Messages_AreUnlimitedByDefault()
    {
        var seen = new List<string>();
        Run(Sheet("<xsl:for-each select=\"1 to 2000\"><xsl:message select=\"'m'\"/></xsl:for-each>"), setup: t => t.MessageHandler = seen.Add);
        Assert.Equal(2000, seen.Count);
        seen.Clear();
        Run(Sheet(FiveMessages), setup: t => { Limits(new SecurityLimits { MaxMessages = 5, MaxMessageCharacters = 5 * 12 })(t); t.MessageHandler = seen.Add; });
        Assert.Equal(5, seen.Count);
    }

    // ---------------------------------------------------------------- (5) result documents and the evaluator tick

    private const string BigResultDocument = "<xsl:result-document href=\"sec9-out.xml\"><r><xsl:value-of select=\"string-join(for $i in 1 to 500 return 'abc', '')\"/></r></xsl:result-document>";

    [Fact]
    public void ResultDocument_IsLimitedLikeThePrincipalResult()
    {
        var got = new List<string>();
        void Setup(XsltTransformation t, long? max)
        {
            t.Security = new SecurityPolicyBuilder { Limits = new SecurityLimits { MaxOutputCharacters = max } };
            t.ResultDocumentHandler = (uri, _) => got.Add(uri.AbsoluteUri);
        }
        Assert.Equal("XSEC0002", Code(Sheet(BigResultDocument), setup: t => Setup(t, 100)));
        Assert.Empty(got);
        Assert.Null(Code(Sheet(BigResultDocument), setup: t => Setup(t, 100_000)));
        Assert.Single(got);
        got.Clear();
        Assert.Null(Code(Sheet(BigResultDocument), setup: t => Setup(t, null)));
        Assert.Single(got);
    }

    [Fact]
    public void XPathEvaluator_TicksTheRunBudget()
    {
        // No template or instruction steps are involved: only function calls and a for expression inside one XPath expression.
        const string heavy = "<xsl:value-of select=\"count(for $i in 1 to 100000 return string-length('x'))\"/>";
        Assert.Equal("XSEC0003", Code(Sheet(heavy), setup: Limits(new SecurityLimits { MaxSteps = 1000 })));
        Assert.Equal("100000", Out(Sheet(heavy), setup: Limits(new SecurityLimits { MaxSteps = 10_000_000 })));
        Assert.Equal("100000", Out(Sheet(heavy)));
        // path steps
        string many = "<r>" + string.Concat(Enumerable.Repeat("<e><e/></e>", 50)) + "</r>";
        Assert.Equal("XSEC0003", Code(Sheet("<xsl:value-of select=\"count(for $i in 1 to 500 return /r/e/e)\"/>"), many, Limits(new SecurityLimits { MaxSteps = 500 })));
    }

    [Fact]
    public void XPathEvaluator_NoBudget_NoChange()
    {
        const string heavy = "<xsl:value-of select=\"count(for $i in 1 to 1000 return string-length('x'))\"/>";
        Assert.Equal("1000", Out(Sheet(heavy), setup: With(SecurityPolicy.Permissive)));
        Assert.Equal("1000", Out(Sheet(heavy), setup: Limits(new SecurityLimits { MaxStringLength = 100 })));
    }
}
