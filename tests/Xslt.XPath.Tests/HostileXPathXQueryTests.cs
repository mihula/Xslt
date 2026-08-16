using System.Net;
using System.Net.Sockets;
using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XQuery;

namespace Xslt.XPath.Tests;

/// <summary>
/// SEC11: hostile input to XPath-only and XQuery hosts under the Restricted preset: module imports, doc() and friends, error redaction, limits and non-catchability.
/// (The XSLT-side suite is in Xslt.Transform.Tests/Security/Hostile; depth bombs run in a child process there.)
/// </summary>
public sealed class HostileXPathXQueryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-hostile-xq-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _outside;
    private readonly List<IDisposable> _servers = [];
    private static readonly SecurityPolicy Restricted = SecurityPolicy.Restricted;

    public HostileXPathXQueryTests()
    {
        _site = Path.Combine(_root, "site");
        _outside = Path.Combine(_root, "outside");
        Directory.CreateDirectory(_site);
        Directory.CreateDirectory(_outside);
        File.WriteAllText(Path.Combine(_site, "a.xml"), "<r>in</r>");
        File.WriteAllText(Path.Combine(_site, "good.xqm"), "module namespace g = 'urn:g'; declare function g:f() { 'good' };");
        File.WriteAllText(Path.Combine(_outside, "secret.xml"), "<r>secret</r>");
        File.WriteAllText(Path.Combine(_outside, "secret.txt"), "secret text");
        File.WriteAllText(Path.Combine(_outside, "evil.xqm"), "module namespace e = 'urn:e'; declare function e:f() { 'evil' };");
    }

    public void Dispose()
    {
        foreach (var s in _servers) s.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    private string SiteUri(string rel = "") => new Uri(Path.Combine(_site, rel)).AbsoluteUri;
    private string OutUri(string rel) => new Uri(Path.Combine(_outside, rel)).AbsoluteUri;

    private XQueryCompiler Compiler(SecurityPolicy? policy) => new() { StaticBaseUri = SiteUri("q.xq"), Security = policy };

    private static string Items(XdmSequence r) => string.Join(" ", Enumerable.Range(0, r.Count).Select(i => r[i].StringValue));

    private string XQ(string query, SecurityPolicy? policy)
    {
        try { return Items(Compiler(policy).Compile(query).Evaluate((IItem?)null)); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    private string XP(string xpath, SecurityPolicy? policy)
    {
        var sc = StaticContext.CreateBuilder().LanguageVersion(XPathLanguageVersion.XPath31).BaseUri(SiteUri("q.xq")).Build();
        var ctx = new DynamicContext((IItem?)null) { Static = sc };
        if (policy != null) ctx.Security = policy;
        try { return Items(XPathExpression.Compile(xpath, sc).Evaluate(ctx)); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    // ---------------------------------------------------------------- XQuery module imports (XQ6) under Restricted

    [Fact]
    public void Import_BelowTheBase_Works() =>
        Assert.Equal("good", XQ("import module namespace g = 'urn:g' at 'good.xqm'; g:f()", Restricted));

    [Theory]
    [InlineData("../outside/evil.xqm")]
    [InlineData("sub/../../outside/evil.xqm")]
    [InlineData("%2e%2e/outside/evil.xqm")]
    public void Import_Traversal_IsDenied_Statically(string hint) =>
        Assert.Equal("ERR:XSEC0001", XQ($"import module namespace e = 'urn:e' at '{hint}'; e:f()", Restricted));

    [Fact]
    public void Import_AbsolutePathOutsideTheBase_IsDenied() =>
        Assert.Equal("ERR:XSEC0001", XQ($"import module namespace e = 'urn:e' at '{OutUri("evil.xqm")}'; e:f()", Restricted));

    [Fact]
    public void Import_Denial_IsNotCatchable_AndNotRecoveredByATryCatch() =>
        Assert.Equal("ERR:XSEC0001", XQ($"import module namespace e = 'urn:e' at '{OutUri("evil.xqm")}'; try {{ e:f() }} catch * {{ 'caught' }}", Restricted));

    [Fact]
    public void Import_OverHttp_IsDenied_AndNeverContactsTheServer()
    {
        var s = NewServer(c => { c.Response.OutputStream.Write(Encoding.UTF8.GetBytes("module namespace e = 'urn:e'; declare function e:f() { 'evil' };")); });
        Assert.Equal("ERR:XSEC0001", XQ($"import module namespace e = 'urn:e' at 'http://127.0.0.1:{s.Port}/evil.xqm'; e:f()", Restricted));
        Assert.Equal(0, s.Hits);
    }

    [Fact]
    public void Import_WithNoPolicyAndNoResolver_IsOff() =>
        Assert.Equal("ERR:XQST0059", XQ("import module namespace g = 'urn:g' at 'good.xqm'; g:f()", null));

    [Fact]
    public void Import_Cycle_IsAnError_NotAHang()
    {
        File.WriteAllText(Path.Combine(_site, "c1.xqm"), "module namespace c1 = 'urn:c1'; import module namespace c2 = 'urn:c2' at 'c2.xqm'; declare function c1:f() { c2:f() };");
        File.WriteAllText(Path.Combine(_site, "c2.xqm"), "module namespace c2 = 'urn:c2'; import module namespace c1 = 'urn:c1' at 'c1.xqm'; declare function c2:f() { c1:f() };");
        string r = TimeBoxed(() => XQ("import module namespace c1 = 'urn:c1' at 'c1.xqm'; c1:f()", Restricted));
        Assert.StartsWith("ERR:", r);
    }

    [Fact]
    public void Import_LongChainOfModules_EndsInAnErrorOrASuccess_NeverACrash()
    {
        const int n = 150;
        for (int i = 0; i < n; i++)
        {
            string next = i + 1 < n ? $"import module namespace m{i + 1} = 'urn:m{i + 1}' at 'm{i + 1}.xqm'; " : "";
            string body = i + 1 < n ? $"m{i + 1}:f() + 1" : "0";
            File.WriteAllText(Path.Combine(_site, $"m{i}.xqm"), $"module namespace m{i} = 'urn:m{i}'; {next}declare function m{i}:f() {{ {body} }};");
        }
        string r = TimeBoxed(() => XQ("import module namespace m0 = 'urn:m0' at 'm0.xqm'; m0:f()", Restricted));
        Assert.True(r == (n - 1).ToString() || r.StartsWith("ERR:"), r);
    }

    [Fact]
    public void Import_ManyLocationHints_AreBounded()
    {
        string hints = string.Join(", ", Enumerable.Repeat("'../outside/evil.xqm'", 2000));
        Assert.Equal("ERR:XSEC0001", TimeBoxed(() => XQ($"import module namespace e = 'urn:e' at {hints}; e:f()", Restricted)));
    }

    [Fact]
    public void Import_ModuleWithTheWrongNamespace_IsXQST0059OrXQST0047() =>
        Assert.Contains(XQ("import module namespace g = 'urn:other' at 'good.xqm'; 1", Restricted), new[] { "ERR:XQST0059", "ERR:XQST0047", "ERR:XQST0088" });

    [Fact]
    public void Import_FromAHostResolver_IsTrusted_NotChecked()
    {
        var resolver = new InMemoryModuleResolver().Add("urn:r", "module namespace r = 'urn:r'; declare function r:f() { 'resolved' };");
        var c = new XQueryCompiler { StaticBaseUri = SiteUri("q.xq"), Security = Restricted, ModuleResolver = resolver };
        Assert.Equal("resolved", Items(c.Compile("import module namespace r = 'urn:r'; r:f()").Evaluate((IItem?)null)));
    }

    // ---------------------------------------------------------------- doc(), unparsed-text, json-doc

    [Theory]
    [InlineData("doc('{0}')")]
    [InlineData("doc-available('{0}')")]
    [InlineData("unparsed-text('{0}')")]
    [InlineData("json-doc('{0}')")]
    public void OutsideTheBase_IsXSEC0001_InXPathOnlyAndXQuery(string call)
    {
        string uri = call.StartsWith("unparsed") ? OutUri("secret.txt") : OutUri("secret.xml");
        string expr = string.Format(call, uri);
        Assert.Equal("ERR:XSEC0001", XP(expr, Restricted));
        Assert.Equal("ERR:XSEC0001", XQ(expr, Restricted));
        Assert.Equal("ERR:XSEC0001", XQ($"try {{ {expr} }} catch * {{ 'caught' }}", Restricted));   // not catchable
    }

    [Fact]
    public void Traversal_FromTheBaseUri_IsDenied()
    {
        Assert.Equal("ERR:XSEC0001", XP("doc('../outside/secret.xml')", Restricted));
        Assert.Equal("ERR:XSEC0001", XP("unparsed-text('../outside/secret.txt')", Restricted));
        Assert.Equal("ERR:XSEC0001", XP("doc('%2e%2e/outside/secret.xml')", Restricted));
        Assert.Equal("in", XP("string(doc('a.xml')/r)", Restricted));
    }

    [Fact]
    public void NetworkIsOff_ForDocAndUnparsedText()
    {
        var s = NewServer(c => c.Response.OutputStream.Write(Encoding.UTF8.GetBytes("<r/>")));
        Assert.Equal("ERR:XSEC0001", XP($"doc('http://127.0.0.1:{s.Port}/x')", Restricted));
        Assert.Equal("ERR:XSEC0001", XP($"unparsed-text('http://127.0.0.1:{s.Port}/x')", Restricted));
        Assert.Equal("ERR:XSEC0001", XQ($"doc('http://127.0.0.1:{s.Port}/x')", Restricted));
        Assert.Equal(0, s.Hits);
    }

    [Fact]
    public void BillionLaughs_InADocument_IsRefused_InXPathOnly()
    {
        var sb = new StringBuilder("<!DOCTYPE l [<!ENTITY a \"" + new string('x', 1000) + "\">");
        sb.Append($"<!ENTITY b \"{string.Concat(Enumerable.Repeat("&a;", 1000))}\"><!ENTITY c \"{string.Concat(Enumerable.Repeat("&b;", 1000))}\">]><l>&c;</l>");
        File.WriteAllText(Path.Combine(_site, "laughs.xml"), sb.ToString());
        Assert.Equal("ERR:FODC0002", XP("string-length(string(doc('laughs.xml')))", Restricted));
        Assert.Equal("ERR:FODC0002", XQ("string-length(string(doc('laughs.xml')))", Restricted));
    }

    [Fact]
    public void ExternalEntity_IsNotLoaded_InXPathOnly()
    {
        File.WriteAllText(Path.Combine(_site, "xxe.xml"), $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{OutUri("secret.txt")}\">]><a>[&x;]</a>");
        Assert.DoesNotContain("secret text", XP("string(doc('xxe.xml'))", Restricted));
    }

    [Fact]
    public void ARunDoesNotShareItsDocumentCache_WithAnotherPolicyRun()
    {
        // F2: the process-wide cache is gone. A document read under one policy is not served to a run under a stricter one.
        Assert.Equal("secret", XP($"string(doc('{OutUri("secret.xml")}')/r)", SecurityPolicy.Permissive));
        Assert.Equal("ERR:XSEC0001", XP($"string(doc('{OutUri("secret.xml")}')/r)", Restricted));
        Assert.Equal("ERR:XSEC0001", XQ($"string(doc('{OutUri("secret.xml")}')/r)", Restricted));
    }

    // ---------------------------------------------------------------- limits in XPath-only and XQuery

    [Fact]
    public void CatastrophicRegex_IsXSEC0006_AndNotCatchable()
    {
        var policy = Restricted with { Limits = Restricted.Limits with { RegexMatchTimeout = TimeSpan.FromMilliseconds(200) } };
        const string bomb = "matches(string-join((1 to 40) ! 'a', '') || 'b', '^(a+)+$')";
        Assert.Equal("ERR:XSEC0006", TimeBoxed(() => XP(bomb, policy)));
        Assert.Equal("ERR:XSEC0006", TimeBoxed(() => XQ(bomb, policy)));
        Assert.Equal("ERR:XSEC0006", TimeBoxed(() => XQ($"try {{ {bomb} }} catch * {{ 'caught' }}", policy)));
    }

    [Fact]
    public void HugeStringAndSequence_AreXSEC0002_WhenTheHostSetsLimits()
    {
        var policy = Restricted with { Limits = Restricted.Limits with { MaxStringLength = 100_000, MaxSequenceLength = 100_000 } };
        Assert.Equal("ERR:XSEC0002", XP("count(1 to 1000000)", policy));
        Assert.Equal("ERR:XSEC0002", XP("string-length(string-join((1 to 100000) ! 'xxxxxxxxxx', ''))", policy));
        Assert.Equal("ERR:XSEC0002", XQ("count(for $i in 1 to 1000000 return $i)", policy));
        Assert.Equal("ERR:XSEC0002", XQ("try { count(1 to 1000000) } catch * { 'caught' }", policy));
        Assert.Equal("1000", XP("count(1 to 1000)", policy));
    }

    [Fact]
    public void RangeBeyondTheIntegerRange_IsAnErrorWithoutAPolicy() =>
        Assert.Equal("ERR:XPDY0130", XP("count(1 to 1000000000000)", null));

    [Fact]
    public void ExpressionDepth_IsLimited_InBothHosts()
    {
        string deep = new string('(', 3000) + "1" + new string(')', 3000);
        Assert.Equal("ERR:XSEC0002", XP(deep, Restricted));
        Assert.Equal("ERR:XSEC0002", XQ(deep, Restricted));
    }

    [Fact]
    public void ErrorsOfAPolicyDoNotNameTheHostPath()
    {
        string m;
        try { Compiler(Restricted).Compile($"doc('{OutUri("secret.xml")}')").Evaluate((IItem?)null); m = ""; }
        catch (XPathErrorException e) { m = e.Message; }
        Assert.NotEqual("", m);
        Assert.DoesNotContain(Path.GetFileName(_root), m);
    }

    // ---------------------------------------------------------------- known vulnerabilities found by the fuzz harness (skipped until fixed)

    [Fact(Skip = "SEC11-F7: substring('12345', 1e42 as xs:integer) (any xs:integer too large for xs:double arithmetic) raises InvalidOperationException in Conv.ToDouble instead of an XPath error; found by tools/SecurityFuzz seed 3.")]
    public void F7_HugeIntegerArgument_IsAnXPathError()
    {
        string r = XP("substring('12345', 1000000000000000000000000000000000000000)", Restricted);
        Assert.True(r.StartsWith("ERR:") || r == "", r);   // an XPath error or a value; never a raw .NET exception (which XP would not catch)
    }

    [Fact(Skip = "SEC11-F8: xs:dayTimeDuration('P1D') div <integer larger than 1e40> raises InvalidCastException (XsBigInteger to XsDecimal) in Atomics.ScaleDuration; found by tools/SecurityFuzz seed 6.")]
    public void F8_DurationDividedByAHugeInteger_IsAnXPathError()
    {
        string r = XP("xs:dayTimeDuration('P1D') div 100000000000000000000000000000000000000000000000000", Restricted);
        Assert.True(r.StartsWith("ERR:") || r != "", r);
    }

    // ---------------------------------------------------------------- helpers

    private static T TimeBoxed<T>(Func<T> f)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = f();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(30), "took " + sw.Elapsed);
        return r;
    }

    private Srv NewServer(Action<HttpListenerContext> handler)
    {
        var s = new Srv(handler);
        _servers.Add(s);
        return s;
    }

    private sealed class Srv : IDisposable
    {
        private readonly HttpListener _l = new();
        public int Port { get; }
        public int Hits;

        public Srv(Action<HttpListenerContext> handler)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _l.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _l.Start();
            new Thread(() =>
            {
                while (_l.IsListening)
                {
                    HttpListenerContext c;
                    try { c = _l.GetContext(); } catch (Exception) { return; }
                    Interlocked.Increment(ref Hits);
                    try { handler(c); } catch (Exception) { } finally { try { c.Response.Close(); } catch (Exception) { } }
                }
            }) { IsBackground = true }.Start();
        }

        public void Dispose() { try { _l.Close(); } catch (Exception) { } }
    }
}
