using Xslt.XPath;
using Xslt.Transform.Serialization;
using Xslt.XPath.Extensions;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Tests.Extensions;

/// <summary>Security and runtime services of host extension functions (xsl:evaluate visibility, services, cancellation, timeout, messages, trusted reads).</summary>
public class ExtensionRuntimeServicesTests
{
    private const string Ns = "urn:acme:rt";

    private sealed class Counter { public int Value; }

    private sealed class CountingProvider(Func<Type, object?> make) : IServiceProvider
    {
        public int Requests;
        public object? GetService(Type serviceType) { Requests++; return make(serviceType); }
    }

    private static string Sheet(string body, string decls = "") =>
        $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{T.XslNs}\" xmlns:a=\"{Ns}\" xmlns:err=\"http://www.w3.org/2005/xqt-errors\" xmlns:map=\"http://www.w3.org/2005/xpath-functions/map\" exclude-result-prefixes=\"a err map\">{decls}<xsl:template match=\"/\">{body}</xsl:template></xsl:stylesheet>";

    private static XsltCompilerOptions Opts(ExtensionFunctionSet set) => new() { Security = SecurityPolicyBuilder.Legacy, ExtensionFunctions = set, ProcessorVersion = XsltProcessorVersion.Xslt30 };

    private static string Out(ExtensionFunctionSet set, string body, string decls = "", Action<XsltTransformation>? setup = null) =>
        T.Out(Sheet(body, decls), setup: setup, options: Opts(set));

    private static string? Code(ExtensionFunctionSet set, string body, string decls = "", Action<XsltTransformation>? setup = null) =>
        T.Code(Sheet(body, decls), setup: setup, options: Opts(set));

    // ---------------------------------------------------------------- xsl:evaluate visibility

    private static ExtensionFunctionSet VisibilitySet() => new ExtensionFunctionSetBuilder()
        .Function(Ns, "hidden", (string s) => "h:" + s)
        .Function(Ns, "shown", (string s) => "s:" + s, o => o.VisibleInDynamicEvaluation())
        .Function(Ns, "clash", (string s) => "host:" + s)
        .Build();

    [Fact]
    public void Evaluate_HiddenFunctionIsNotVisible_VisibleOneIs()
    {
        var set = VisibilitySet();
        Assert.Equal("h:x", Out(set, "<xsl:value-of select=\"a:hidden('x')\"/>"));   // ordinary calls are unaffected
        Assert.Equal("s:x", Out(set, "<xsl:evaluate xpath=\"'Q{urn:acme:rt}shown(''x'')'\"/>"));
        Assert.Equal("XTDE3160", Code(set, "<xsl:evaluate xpath=\"'Q{urn:acme:rt}hidden(''x'')'\"/>"));
    }

    [Fact]
    public void Evaluate_HiddenFunctionIsNotReachableThroughFunctionLookupEither()
    {
        var set = VisibilitySet();
        // static code sees every registered function; only dynamically evaluated code is restricted
        Assert.Equal("true true", Out(set, "<xsl:value-of select=\"function-available('a:hidden'), function-available('a:shown')\"/>"));
        Assert.Equal("1 1", Out(set, "<xsl:value-of select=\"count(function-lookup(QName('urn:acme:rt', 'hidden'), 1)), count(function-lookup(QName('urn:acme:rt', 'shown'), 1))\"/>"));
        Assert.Equal("0 1", Out(set, "<xsl:evaluate xpath=\"'count(function-lookup(QName(''urn:acme:rt'', ''hidden''), 1)), count(function-lookup(QName(''urn:acme:rt'', ''shown''), 1))'\"/>"));
        var dyn = "<xsl:evaluate xpath=\"'function-available(''a:hidden'')'\" namespace-context=\"/*\" xmlns:a=\"urn:acme:rt\"/>";
        Assert.Equal("false", T.Out(Sheet(dyn), xml: "<doc xmlns:a=\"urn:acme:rt\"/>", options: Opts(set)));
        var dynShown = "<xsl:evaluate xpath=\"'function-available(''a:shown'')'\" namespace-context=\"/*\"/>";
        Assert.Equal("true", T.Out(Sheet(dynShown), xml: "<doc xmlns:a=\"urn:acme:rt\"/>", options: Opts(set)));
    }

    [Fact]
    public void Evaluate_PublicStylesheetFunctionDeferringToAHiddenHostFunctionDoesNotLeakIt()
    {
        var set = VisibilitySet();
        var decls = "<xsl:function name=\"a:clash\" visibility=\"public\" override-extension-function=\"no\"><xsl:param name=\"s\"/><xsl:sequence select=\"'sheet'\"/></xsl:function>";
        Assert.Equal("host:x", Out(set, "<xsl:value-of select=\"a:clash('x')\"/>", decls));
        Assert.Equal("XTDE3160", Code(set, "<xsl:evaluate xpath=\"'Q{urn:acme:rt}clash(''x'')'\"/>", decls));
    }

    [Fact]
    public void Evaluate_VisibleHostFunctionAndPublicStylesheetFunctionCoexist()
    {
        var set = VisibilitySet();
        var decls = "<xsl:function name=\"a:own\" visibility=\"public\"><xsl:param name=\"s\"/><xsl:sequence select=\"'own:' || $s\"/></xsl:function>";
        Assert.Equal("own:x s:y", Out(set, "<xsl:value-of select=\"(a:own('x'), a:shown('y'))\"/>", decls));
        Assert.Equal("own:x", Out(set, "<xsl:evaluate xpath=\"'Q{urn:acme:rt}own(''x'')'\"/>", decls));
    }

    // ---------------------------------------------------------------- services and lifetime cache

    [Fact]
    public void Services_AreReachableAndCachedPerTransformation()
    {
        var set = new ExtensionFunctionSetBuilder()
            .Function(Ns, "next", (ExtensionContext ec) => (long)++ec.GetRequiredService<Counter>().Value)
            .Build();
        var provider = new CountingProvider(t => t == typeof(Counter) ? new Counter() : null);
        string body = "<xsl:value-of select=\"a:next(), a:next(), a:next()\"/>";
        Assert.Equal("1 2 3", Out(set, body, setup: t => t.ServiceProvider = provider));
        Assert.Equal(1, provider.Requests);   // one resolution for the whole run
        // a new transformation resolves again (per-transformation lifetime): the counter restarts
        Assert.Equal("1 2 3", Out(set, body, setup: t => t.ServiceProvider = provider));
        Assert.Equal(2, provider.Requests);
    }

    [Fact]
    public void Services_ReachableFromStylesheetFunctionsTemplatesAndPackages()
    {
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "next", (ExtensionContext ec) => (long)++ec.GetRequiredService<Counter>().Value).Build();
        var provider = new CountingProvider(t => t == typeof(Counter) ? new Counter() : null);
        var decls = "<xsl:function name=\"a:wrapped\"><xsl:sequence select=\"a:next()\"/></xsl:function><xsl:template name=\"t\"><xsl:sequence select=\"a:next()\"/></xsl:template>";
        Assert.Equal("1 2 3", Out(set, "<xsl:value-of select=\"a:wrapped(), (for $i in 1 to 1 return a:next()), 3\"/>", decls, t => t.ServiceProvider = provider));
        Assert.Equal(1, provider.Requests);
    }

    [Fact]
    public void Services_TransformationProviderWinsOverTheSetProvider_AndTheSetProviderIsTheFallback()
    {
        var setProvider = new CountingProvider(t => t == typeof(string) ? "from-set" : null);
        var runProvider = new CountingProvider(t => t == typeof(Counter) ? new Counter { Value = 41 } : null);
        var set = new ExtensionFunctionSetBuilder().Services(setProvider)
            .Function(Ns, "svc", (ExtensionContext ec) => ec.GetService<Counter>()?.Value.ToString() ?? "none")
            .Function(Ns, "text", (ExtensionContext ec) => ec.GetService<string>() ?? "none")
            .Function(Ns, "which", (ExtensionContext ec) => ReferenceEquals(ec.Services, runProvider) ? "run" : ReferenceEquals(ec.Services, setProvider) ? "set" : "null")
            .Build();
        Assert.Equal("41 from-set run", Out(set, "<xsl:value-of select=\"a:svc(), a:text(), a:which()\"/>", setup: t => t.ServiceProvider = runProvider));
        Assert.Equal("none from-set set", Out(set, "<xsl:value-of select=\"a:svc(), a:text(), a:which()\"/>"));
    }

    [Fact]
    public void Services_MissingRequiredServiceIsAHostFailure_AndIsCatchable()
    {
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "need", (ExtensionContext ec) => ec.GetRequiredService<Counter>().Value.ToString()).Build();
        Assert.Equal("XEXT0001", Code(set, "<xsl:value-of select=\"a:need()\"/>"));
        Assert.Equal("caught XEXT0001", Out(set, "<xsl:try><xsl:value-of select=\"a:need()\"/><xsl:catch>caught <xsl:value-of select=\"local-name-from-QName($err:code)\"/></xsl:catch></xsl:try>"));
    }

    // ---------------------------------------------------------------- cancellation

    [Fact]
    public void Cancellation_TokenReachesTheHostCall()
    {
        using var cts = new CancellationTokenSource();
        CancellationToken seen = default;
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "probe", (ExtensionContext ec) => { seen = ec.CancellationToken; return "ok"; }).Build();
        Assert.Equal("ok", Out(set, "<xsl:value-of select=\"a:probe()\"/>", setup: t => t.CancellationToken = cts.Token));
        Assert.Equal(cts.Token, seen);
        // without a token the function sees a token that cannot be cancelled
        Assert.Equal("ok", Out(set, "<xsl:value-of select=\"a:probe()\"/>"));
        Assert.False(seen.CanBeCanceled);
    }

    [Fact]
    public void Cancellation_IsCheckedBeforeEveryCall_AndIsNotCatchable()
    {
        using var cts = new CancellationTokenSource();
        int calls = 0;
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "tick", (long n) => { calls++; if (n == 2) cts.Cancel(); return n; }).Build();
        string body = "<xsl:try><xsl:value-of select=\"for $i in 1 to 5 return a:tick($i)\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0004", Code(set, body, setup: t => t.CancellationToken = cts.Token));
        Assert.Equal(2, calls);   // the third call never happened
    }

    [Fact]
    public void Cancellation_HostThrowingOperationCanceledEndsTheRunWithXSEC0004_NotCatchable()
    {
        using var cts = new CancellationTokenSource();
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "wait", (ExtensionContext ec) =>
        {
            cts.Cancel();
            ec.CancellationToken.ThrowIfCancellationRequested();
            return "no";
        }).Build();
        string body = "<xsl:try><xsl:value-of select=\"a:wait()\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0004", Code(set, body, setup: t => t.CancellationToken = cts.Token));
    }

    // ---------------------------------------------------------------- call timeout

    [Fact]
    public void CallTimeout_ReachesTheHostAsACooperativeToken_AndFailsWithXSEC0003_NotCatchable()
    {
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "spin", (ExtensionContext ec) =>
        {
            var token = ec.CancellationToken;
            while (true) { token.ThrowIfCancellationRequested(); Thread.Sleep(5); }
#pragma warning disable CS0162
            return "never";
#pragma warning restore CS0162
        }, o => o.CallTimeout(TimeSpan.FromMilliseconds(100))).Build();
        string body = "<xsl:try><xsl:value-of select=\"a:spin()\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0003", Code(set, body));
    }

    [Fact]
    public void CallTimeout_DoesNotFireForAFastCall_AndTheRunTokenStillWins()
    {
        var set = new ExtensionFunctionSetBuilder()
            .Function(Ns, "fast", (ExtensionContext ec) => ec.CancellationToken.CanBeCanceled ? "linked" : "plain", o => o.CallTimeout(TimeSpan.FromSeconds(30)))
            .Function(Ns, "wait", (ExtensionContext ec) => { ec.CancellationToken.WaitHandle.WaitOne(5000); ec.CancellationToken.ThrowIfCancellationRequested(); return "no"; }, o => o.CallTimeout(TimeSpan.FromSeconds(30)))
            .Build();
        Assert.Equal("linked", Out(set, "<xsl:value-of select=\"a:fast()\"/>"));
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        Assert.Equal("XSEC0004", Code(set, "<xsl:value-of select=\"a:wait()\"/>", setup: t => t.CancellationToken = cts.Token));
    }

    [Fact]
    public void CallTimeout_MustBePositive() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => new ExtensionFunctionSetBuilder().Function(Ns, "f", () => "x", o => o.CallTimeout(TimeSpan.Zero)));

    // ---------------------------------------------------------------- messages

    [Fact]
    public void Message_IsRoutedToTheXslMessageSink()
    {
        var set = new ExtensionFunctionSetBuilder().Function(Ns, "say", (ExtensionContext ec, string s) => { ec.Message("host says " + s); return s; }).Build();
        var messages = new List<string>();
        Assert.Equal("a b", Out(set, "<xsl:message>sheet</xsl:message><xsl:value-of select=\"a:say('a'), a:say('b')\"/>", setup: t => t.MessageHandler = messages.Add));
        Assert.Equal(["sheet", "host says a", "host says b"], messages);
    }

    // ---------------------------------------------------------------- trusted reads

    private static (string Uri, string Dir) TempFile(string text)
    {
        string dir = Path.Combine(Path.GetTempPath(), "ex4-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, "data.txt");
        File.WriteAllText(file, text);
        return (new Uri(file).AbsoluteUri, dir);
    }

    private static ExtensionFunctionSet ReadSet() => new ExtensionFunctionSetBuilder()
        .Function(Ns, "trusted-read", (ExtensionContext ec, string uri) => { using var r = new StreamReader(ec.OpenRead(new Uri(uri))); return r.ReadToEnd(); }, o => o.Trusted())
        .Function(Ns, "untrusted-read", (ExtensionContext ec, string uri) => { using var r = new StreamReader(ec.OpenRead(new Uri(uri))); return r.ReadToEnd(); })
        .Function(Ns, "trusted-resolve", (ExtensionContext ec, string uri) => ec.ResolveReadAccess(new Uri(uri, UriKind.RelativeOrAbsolute)).AbsoluteUri, o => o.Trusted())
        .Function(Ns, "is-trusted", (ExtensionContext ec) => ec.IsTrusted)
        .Function(Ns, "is-trusted-yes", (ExtensionContext ec) => ec.IsTrusted, o => o.Trusted())
        .Build();

    [Fact]
    public void Read_TrustedFunctionReadsThroughThePolicy()
    {
        var (uri, dir) = TempFile("payload");
        try
        {
            var set = ReadSet();
            string call = $"<xsl:value-of select=\"a:trusted-read('{uri}')\"/>";
            Assert.Equal("payload", Out(set, call, setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
            // the policy decides: denied access is XSEC0001 and cannot be caught
            Assert.Equal("XSEC0001", Code(set, call, setup: t => t.Security.FileAccess = FileAccessMode.Deny));
            Assert.Equal("XSEC0001", Code(set, $"<xsl:try><xsl:value-of select=\"a:trusted-read('{uri}')\"/><xsl:catch>caught</xsl:catch></xsl:try>", setup: t => t.Security.FileAccess = FileAccessMode.Deny));
            // base-relative: only the directories of the stylesheet and the source (and the allowed ones) are readable
            Assert.Equal("XSEC0001", Code(set, call, setup: t => t.Security.FileAccess = FileAccessMode.BaseRelative));
            Assert.Equal("payload", Out(set, call, setup: t => { t.Security.FileAccess = FileAccessMode.BaseRelative; t.Security.AllowedDirectories.Add(dir); }));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Read_UntrustedFunctionIsDeniedWithXEXT0003_AndItIsCatchable()
    {
        var (uri, dir) = TempFile("payload");
        try
        {
            var set = ReadSet();
            string call = $"<xsl:value-of select=\"a:untrusted-read('{uri}')\"/>";
            Assert.Equal("XEXT0003", Code(set, call, setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
            Assert.Equal("caught", Out(set, $"<xsl:try>{call}<xsl:catch>caught</xsl:catch></xsl:try>", setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Read_RelativeUrisResolveAgainstTheStaticBaseUri_AndTrustFlagIsReported()
    {
        var set = ReadSet();
        Assert.Equal("file:///test/x.txt", Out(set, "<xsl:value-of select=\"a:trusted-resolve('x.txt')\"/>", setup: t => t.Security.FileAccess = FileAccessMode.Unrestricted));
        Assert.Equal("false true", Out(set, "<xsl:value-of select=\"a:is-trusted(), a:is-trusted-yes()\"/>"));
    }

    // ---------------------------------------------------------------- error classes

    [Fact]
    public void SecurityErrorsThroughHostCodeAreNotCatchable_ButHostFailuresAre()
    {
        var set = new ExtensionFunctionSetBuilder()
            .Function(Ns, "deny", new Func<string>(() => throw SecurityPolicyException.Denied("host says no")))
            .Function(Ns, "limit", new Func<string>(() => throw SecurityPolicyException.LimitExceeded("too much")))
            .Function(Ns, "boom", new Func<string>(() => throw new InvalidOperationException("x")))
            .Build();
        string Try(string f) => $"<xsl:try><xsl:value-of select=\"a:{f}()\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0001", Code(set, Try("deny")));
        Assert.Equal("XSEC0002", Code(set, Try("limit")));
        Assert.Equal("caught", Out(set, Try("boom")));
        Assert.Equal("XEXT0001", Code(set, "<xsl:value-of select=\"a:boom()\"/>"));
    }

    // ---------------------------------------------------------------- default path

    [Fact]
    public void DefaultPath_NothingIsBoundWithoutAnActiveSet()
    {
        var host = new QName("urn:xslt-transform:internal", "ext-host");
        const string sheet = "<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"http://www.w3.org/1999/XSL/Transform\"><xsl:template match=\"/\"><x/></xsl:template></xsl:stylesheet>";
        foreach (var options in new XsltCompilerOptions?[] { null, new XsltCompilerOptions { ExtensionFunctions = ExtensionFunctionSet.Empty } })
        {
            var t = T.Compile(sheet, options).CreateTransformation();
            t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
            t.ServiceProvider = new CountingProvider(_ => null);   // ignored without a set
            t.Transform();
            Assert.False(t.RunGlobalContext!.TryGetVariable(host, out _));
        }
        var active = T.Compile(sheet, Opts(VisibilitySet())).CreateTransformation();
        active.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        active.Transform();
        Assert.True(active.RunGlobalContext!.TryGetVariable(host, out _));
    }
}
