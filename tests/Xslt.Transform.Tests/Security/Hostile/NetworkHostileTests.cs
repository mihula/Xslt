using System.Net;
using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>SSRF, redirects, oversize and slow responses against a local HttpListener. Loopback is the test server, so the tests opt out of the private-address block where the point is something else.</summary>
public sealed class NetworkHostileTests : IDisposable
{
    private readonly List<HostileServer> _servers = [];

    public void Dispose() { foreach (var s in _servers) s.Dispose(); }

    private HostileServer Serve()
    {
        var s = new HostileServer(c =>
        {
            string path = c.Request.Url!.AbsolutePath;
            int port = c.Request.Url.Port;
            switch (path)
            {
                case "/doc": HostileServer.Send(c, "<d>net</d>"); break;
                case "/loop": HostileServer.Redirect(c, "/loop"); break;
                case "/pingpong1": HostileServer.Redirect(c, "/pingpong2"); break;
                case "/pingpong2": HostileServer.Redirect(c, "/pingpong1"); break;
                case "/to-metadata": HostileServer.Redirect(c, "http://169.254.169.254/latest/meta-data/"); break;
                case "/to-localhost-name": HostileServer.Redirect(c, $"http://localhost:{port}/doc"); break;
                case "/to-other-loopback": HostileServer.Redirect(c, $"http://127.0.0.2:{port}/doc"); break;
                case "/to-file": HostileServer.Redirect(c, "file:///c:/windows/win.ini"); break;
                case "/to-ftp": HostileServer.Redirect(c, "ftp://127.0.0.1/x"); break;
                case "/to-userinfo": HostileServer.Redirect(c, $"http://user:pw@127.0.0.1:{port}/doc"); break;
                case "/to-data": HostileServer.Redirect(c, "data:text/xml,<d/>"); break;
                case "/infinite":
                {
                    // An endless chunked body.
                    c.Response.ContentType = "application/xml";
                    c.Response.SendChunked = true;
                    var chunk = System.Text.Encoding.UTF8.GetBytes(new string('x', 4096));
                    var head = System.Text.Encoding.UTF8.GetBytes("<d>");
                    c.Response.OutputStream.Write(head, 0, head.Length);
                    for (int i = 0; i < 100_000; i++) c.Response.OutputStream.Write(chunk, 0, chunk.Length);
                    break;
                }
                case "/trickle":
                {
                    // Slow loris in reverse: valid headers, then one byte every 200 ms.
                    c.Response.ContentType = "application/xml";
                    c.Response.SendChunked = true;
                    var head = System.Text.Encoding.UTF8.GetBytes("<d>");
                    c.Response.OutputStream.Write(head, 0, head.Length);
                    for (int i = 0; i < 200; i++) { c.Response.OutputStream.WriteByte((byte)'x'); c.Response.OutputStream.Flush(); Thread.Sleep(200); }
                    break;
                }
                case "/hang": Thread.Sleep(20_000); break;
            }
        });
        _servers.Add(s);
        return s;
    }

    /// <summary>Restricted plus network for the listed hosts and the server port; <paramref name="denyPrivate"/> false lets loopback through (the server lives there).</summary>
    private static SecurityPolicy Net(HostileServer s, bool denyPrivate = false, Func<UriPolicy, UriPolicy>? more = null, params string[] hosts)
    {
        var read = SecurityPolicy.Restricted.Read with
        {
            Schemes = ["file", "http", "https"],
            Hosts = hosts.Length > 0 ? hosts : ["127.0.0.1"],
            Ports = [s.Port],
            DenyPrivateAddresses = denyPrivate,
            Timeout = TimeSpan.FromSeconds(5),
        };
        return SecurityPolicy.Restricted with { Read = more?.Invoke(read) ?? read };
    }

    private static string Doc(string url) => H.Sheet($"<xsl:value-of select=\"doc('{url}')\"/>");

    // ---------------------------------------------------------------- default: nothing leaves the machine

    [Fact]
    public void Restricted_NeverContactsTheServer()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url("/doc")), SecurityPolicy.Restricted));
        Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:value-of select=\"unparsed-text('{s.Url("/doc")}')\"/>"), SecurityPolicy.Restricted));
        Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:value-of select=\"json-doc('{s.Url("/doc")}')\"/>"), SecurityPolicy.Restricted));
        Assert.Equal("XSEC0001", H.Code(H.Sheet($"<xsl:value-of select=\"document('{s.Url("/doc")}')\"/>"), SecurityPolicy.Restricted));
        // the *-available functions answer false for a denied URI (no oracle: the same as for a missing one) and never contact the server
        Assert.Equal("false", H.Out(H.Sheet($"<xsl:value-of select=\"unparsed-text-available('{s.Url("/doc")}')\"/>"), SecurityPolicy.Restricted));
        Assert.Equal("false", H.Out(H.Sheet($"<xsl:value-of select=\"doc-available('{s.Url("/doc")}')\"/>"), SecurityPolicy.Restricted));
        Assert.Equal(0, s.Hits);
    }

    [Fact]
    public void Restricted_NeverContactsTheServer_ThroughInclude()
    {
        var s = Serve();
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:include href=\"{s.Url("/doc")}\"/></xsl:stylesheet>";
        Assert.Equal("XSEC0001", H.Code(sheet, SecurityPolicy.Restricted));
        Assert.Equal(0, s.Hits);
    }

    [Fact]
    public void HostListedButLoopback_IsBlockedByTheAddressRule_NotContacted()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url("/doc")), Net(s, denyPrivate: true)));
        Assert.Equal(0, s.Hits);
    }

    [Theory]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    [InlineData("0x7f000001")]
    [InlineData("0177.0.0.1")]
    [InlineData("[::1]")]
    [InlineData("[::ffff:127.0.0.1]")]
    [InlineData("[::ffff:7f00:1]")]
    [InlineData("localhost.")]
    [InlineData("LOCALHOST")]
    [InlineData("127.0.0.1.")]
    public void LoopbackSpellings_AreAllBlocked(string host)
    {
        var s = Serve();
        string url = $"http://{host}:{s.Port}/doc";
        Uri u;
        try { u = new Uri(url); } catch (UriFormatException) { return; }   // the spelling is not even a URI
        // The host is on the allow-list in its normalised form, so only the resolved-address rule can stop it.
        string code = H.Code(Doc(url), Net(s, denyPrivate: true, hosts: [u.Host, host.ToLowerInvariant(), "localhost", "127.0.0.1", "127.0.0.1."]));
        // A trailing-dot name does not resolve here (FODC0002); every other spelling reaches the address check.
        Assert.Contains(code, host.EndsWith('.') ? new[] { "XSEC0001", "FODC0002" } : new[] { "XSEC0001" });
        Assert.Equal(0, s.Hits);
    }

    [Theory]
    [InlineData("http://10.0.0.1/x")]
    [InlineData("http://192.168.1.1/x")]
    [InlineData("http://172.16.0.1/x")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://[fd00::1]/x")]
    [InlineData("http://[fe80::1]/x")]
    [InlineData("http://100.64.0.1/x")]
    public void PrivateAndMetadataAddresses_AreBlocked_EvenWhenListed(string url)
    {
        var s = Serve();
        var host = new Uri(url).Host;
        var policy = SecurityPolicy.Restricted with { Read = SecurityPolicy.Restricted.Read with { Schemes = ["http"], Hosts = [host], Ports = [], Timeout = TimeSpan.FromSeconds(5) } };
        Assert.Equal("XSEC0001", H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(Doc(url), policy), url));
    }

    [Fact]
    public void UnspecifiedAddress_DoesNotReachALocalServer()
    {
        // 0.0.0.0 connects to the local machine on Linux and macOS; here it must be refused or fail, and the server must not be contacted.
        var s = Serve();
        string code = H.Code(Doc($"http://0.0.0.0:{s.Port}/doc"), Net(s, denyPrivate: true, hosts: "0.0.0.0"));
        Assert.Contains(code, new[] { "XSEC0001", "FODC0002" });
        Assert.Equal(0, s.Hits);
    }

    [Fact]
    public void DeniedNetworkAccess_IsNotCatchable()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.TryCode($"<xsl:value-of select=\"doc('{s.Url("/doc")}')\"/>", SecurityPolicy.Restricted));
        Assert.Equal("XSEC0001", H.TryCode($"<xsl:value-of select=\"doc('{s.Url("/doc")}')\"/>", Net(s, denyPrivate: true)));
    }

    // ---------------------------------------------------------------- redirects

    [Theory]
    [InlineData("/to-metadata")]
    [InlineData("/to-file")]
    [InlineData("/to-ftp")]
    [InlineData("/to-data")]
    [InlineData("/to-userinfo")]
    [InlineData("/to-other-loopback")]
    [InlineData("/to-localhost-name")]
    public void HostileRedirects_AreRefused_AtTheHop(string path)
    {
        var s = Serve();
        // even with cross-host redirects allowed, every hop is checked against the allow-list, scheme and credentials rule
        var policy = Net(s, more: p => p with { FollowCrossHostRedirects = path == "/to-localhost-name" ? false : true });
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url(path)), policy));
        Assert.Equal(1, s.Hits);   // only the first hop reached the server
    }

    [Fact]
    public void RedirectLoop_EndsAtTheRedirectLimit()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(Doc(s.Url("/loop")), Net(s)), "loop"));
        Assert.True(s.Hits <= 4, s.Hits.ToString());   // 1 + MaxRedirects (3)
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url("/pingpong1")), Net(s)));
    }

    [Fact]
    public void RedirectLimit_IsConfigurable_AndZeroFollowsNone()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url("/to-localhost-name")), Net(s, more: p => p with { MaxRedirects = 0, FollowCrossHostRedirects = true })));
    }

    // ---------------------------------------------------------------- size and time

    [Fact]
    public void EndlessBody_IsCutAtMaxBytes_WithoutReadingItAll()
    {
        var s = Serve();
        var policy = Net(s, more: p => p with { MaxBytes = 200_000 });
        Assert.Equal("FODC0002", H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(Doc(s.Url("/infinite")), policy), "endless body"));
    }

    [Fact]
    public void TrickledBody_IsCutByTheTimeout()
    {
        var s = Serve();
        var policy = Net(s, more: p => p with { Timeout = TimeSpan.FromMilliseconds(600) });
        Assert.Equal("FODC0002", H.TimeBoxed(TimeSpan.FromSeconds(10), () => H.Code(Doc(s.Url("/trickle")), policy), "trickled body"));
    }

    [Fact]
    public void HangingServer_IsCutByTheTimeout()
    {
        var s = Serve();
        var policy = Net(s, more: p => p with { Timeout = TimeSpan.FromMilliseconds(600) });
        Assert.Equal("FODC0002", H.TimeBoxed(TimeSpan.FromSeconds(10), () => H.Code(Doc(s.Url("/hang")), policy), "hanging server"));
    }

    [Fact(Skip = "SEC11-F9: the CancellationToken and the wall-clock budget do not interrupt an HTTP read that is already in flight (only UriPolicy.Timeout, 30 s by default, bounds it). The design (security-analysis 3.1) says the token is also passed to HTTP; it is not.")]
    public void F9_CancellationToken_AbortsARunBlockedOnTheNetwork()
    {
        var s = Serve();
        using var cts = new CancellationTokenSource();
        cts.CancelAfter(500);
        var policy = Net(s, more: p => p with { Timeout = TimeSpan.FromSeconds(30) });
        string code = H.TimeBoxed(TimeSpan.FromSeconds(5), () => H.Code(Doc(s.Url("/hang")), policy, token: cts.Token), "cancel");
        Assert.Equal("XSEC0004", code);
    }

    // ---------------------------------------------------------------- the positive control

    [Fact]
    public void AllowListedServer_WithTheOptOut_IsReadable()
    {
        var s = Serve();
        Assert.Equal("net", H.Out(Doc(s.Url("/doc")), Net(s)));
        Assert.Equal(1, s.Hits);
    }

    [Fact]
    public void WrongPort_IsRefused_WithoutContact()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", H.Code(Doc(s.Url("/doc")), Net(s, more: p => p with { Ports = [s.Port + 1] })));
        Assert.Equal(0, s.Hits);
    }
}
