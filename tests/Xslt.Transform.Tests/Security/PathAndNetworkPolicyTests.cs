using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security;

/// <summary>Path canonicalisation, symbolic link and junction resolution, write rules, and the network policy (allow-list, redirects, private addresses).</summary>
public sealed class PathAndNetworkPolicyTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xslt-sec7-" + Guid.NewGuid().ToString("N"));
    private readonly string _site, _secret;
    private readonly List<IDisposable> _servers = [];

    public PathAndNetworkPolicyTests()
    {
        _site = Path.Combine(_root, "site");
        _secret = Path.Combine(_root, "secret");
        Directory.CreateDirectory(Path.Combine(_site, "sub"));
        Directory.CreateDirectory(_secret);
        File.WriteAllText(Path.Combine(_site, "data.xml"), "<d>site</d>");
        File.WriteAllText(Path.Combine(_site, "sub", "inner.xml"), "<d>inner</d>");
        File.WriteAllText(Path.Combine(_secret, "secret.xml"), "<d>secret</d>");
    }

    public void Dispose()
    {
        foreach (var s in _servers) s.Dispose();
        try { Directory.Delete(_root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private string Main => new Uri(Path.Combine(_site, "main.xsl")).AbsoluteUri;

    private string Out(string body, Action<XsltTransformation>? setup = null)
    {
        var t = T.Compile(T.Body(body), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }, Main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        setup?.Invoke(t);
        var r = t.Transform();
        return r.Serialize(r.Output with { OmitXmlDeclaration = true });
    }

    private string? Code(string body, Action<XsltTransformation>? setup = null)
    {
        try { Out(body, setup); return null; }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private string DocText(string uri, Action<XsltTransformation>? setup = null) => Out($"<xsl:value-of select=\"doc('{uri}')\"/>", setup);
    private string? DocCode(string uri, Action<XsltTransformation>? setup = null) => Code($"<xsl:value-of select=\"doc('{uri}')\"/>", setup);
    private string SiteUri(string rel) => new Uri(Path.Combine(_site, rel)).AbsoluteUri;

    // ---------------------------------------------------------------- path canonicalisation

    [Fact]
    public void TraversalAliasesAreDenied()
    {
        Assert.Equal("site", DocText(SiteUri("data.xml")));
        Assert.Equal("site", DocText(SiteUri("sub/../data.xml")));   // stays inside after normalisation
        Assert.Equal("XSEC0001", DocCode(SiteUri("../secret/secret.xml")));
        Assert.Equal("XSEC0001", DocCode(SiteUri("sub/%2e%2e/%2e%2e/secret/secret.xml")));
        // A backslash separates path segments on Windows only; on Linux it is part of a file name and nothing outside the site is reached.
        if (OperatingSystem.IsWindows()) Assert.Equal("XSEC0001", DocCode(SiteUri("sub/..\\..\\secret\\secret.xml")));
    }

    [Fact]
    public void UncDeviceAndStreamPathsAreDenied()
    {
        Assert.Equal("XSEC0001", DocCode("file://server/share/x.xml"));
        Assert.Equal("XSEC0001", DocCode("file:////server/share/x.xml"));
        if (!OperatingSystem.IsWindows()) return;
        Assert.Contains(DocCode(@"file:///\\?\" + Path.Combine(_site, "data.xml")), new[] { "XSEC0001", "FODC0005" });
        Assert.Contains(DocCode(@"file:///\\.\" + Path.Combine(_site, "data.xml")), new[] { "XSEC0001", "FODC0005" });
        Assert.Equal("XSEC0001", DocCode(SiteUri("data.xml") + ":hidden"));
        Assert.Equal("XSEC0001", DocCode(SiteUri("data.xml::$DATA")));
        Assert.Equal("XSEC0001", DocCode(SiteUri("NUL")));
    }

    [Fact]
    public void ShortNamesDoNotEscapeTheRoot()
    {
        if (!OperatingSystem.IsWindows()) return;
        // A path that spells the allowed directory by its 8.3 name is still the allowed directory, and a short name of the outside is still outside.
        Assert.Equal("XSEC0001", DocCode(SiteUri("../SECRET~1/secret.xml")));
    }

    // ---------------------------------------------------------------- links

    private static bool TryLinkDirectory(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                p!.WaitForExit(10_000);
                return Directory.Exists(link);
            }
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception) { return false; }
    }

    private static bool TryLinkFile(string link, string target)
    {
        try { File.CreateSymbolicLink(link, target); return true; }
        catch (Exception) { return false; }   // Windows needs a privilege or developer mode
    }

    [Fact]
    public void ADirectoryLinkOutOfTheRootIsDenied()
    {
        if (!TryLinkDirectory(Path.Combine(_site, "jump"), _secret)) return;   // cannot create links here: nothing to test
        Assert.Equal("XSEC0001", DocCode(SiteUri("jump/secret.xml")));
        Assert.Equal("secret", DocText(SiteUri("jump/secret.xml"), t => t.Security.AllowedDirectories.Add(_secret)));   // allowed once the target is a root
        Assert.Equal("secret", DocText(SiteUri("jump/secret.xml"), t => t.Security.FileAccess = FileAccessMode.Unrestricted));
    }

    [Fact]
    public void ADirectoryLinkInsideTheRootIsFollowed()
    {
        if (!TryLinkDirectory(Path.Combine(_site, "alias"), Path.Combine(_site, "sub"))) return;
        Assert.Equal("inner", DocText(SiteUri("alias/inner.xml")));
    }

    [Fact]
    public void AFileLinkOutOfTheRootIsDenied()
    {
        if (!TryLinkFile(Path.Combine(_site, "flink.xml"), Path.Combine(_secret, "secret.xml"))) return;
        Assert.Equal("XSEC0001", DocCode(SiteUri("flink.xml")));
    }

    [Fact]
    public void ALinkedRootIsResolvedToo()
    {
        // The stylesheet directory itself reached through a link: its contents stay readable.
        string alias = Path.Combine(_root, "siteAlias");
        if (!TryLinkDirectory(alias, _site)) return;
        string main = new Uri(Path.Combine(alias, "main.xsl")).AbsoluteUri;
        var t = T.Compile(T.Body($"<xsl:value-of select=\"doc('{new Uri(Path.Combine(alias, "data.xml")).AbsoluteUri}')\"/>"), new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy }, main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        Assert.Contains("site", t.Transform().Serialize());
    }

    [Fact]
    public void WritingThroughALinkOutOfTheRootIsDenied()
    {
        if (!TryLinkDirectory(Path.Combine(_site, "wjump"), _secret)) return;
        Assert.Equal("XSEC0001", ResultDocument("wjump/pwn.xml"));
        Assert.False(File.Exists(Path.Combine(_secret, "pwn.xml")));
    }

    // ---------------------------------------------------------------- writing

    private string? ResultDocument(string href, Action<XsltTransformation>? setup = null)
    {
        try
        {
            Out($"<xsl:result-document href=\"{href}\"><out/></xsl:result-document>", t =>
            {
                t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml"));
                setup?.Invoke(t);
            });
            return null;
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    [Fact]
    public void WritingCreatesDirectoriesBelowTheRootAndOverwritesByDefault()
    {
        Assert.Null(ResultDocument("a/b/c.xml"));
        Assert.True(File.Exists(Path.Combine(_site, "a", "b", "c.xml")));
        File.WriteAllText(Path.Combine(_site, "a", "old.xml"), "old");
        Assert.Null(ResultDocument("a/old.xml"));   // an existing file is overwritten
        Assert.Contains("<out", File.ReadAllText(Path.Combine(_site, "a", "old.xml")));
    }

    [Fact]
    public void NoOverwriteKeepsAnExistingFile()
    {
        File.WriteAllText(Path.Combine(_site, "keep.xml"), "keep");
        void NoOverwrite(XsltTransformation t) => t.Security.WriteRules = new UriPolicy { Overwrite = false };
        Assert.Equal("XSEC0001", ResultDocument("keep.xml", NoOverwrite));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(_site, "keep.xml")));
        Assert.Null(ResultDocument("fresh.xml", NoOverwrite));
        Assert.Equal("XSEC0001", ResultDocument("fresh.xml", t => { NoOverwrite(t); t.BaseOutputUri = new Uri(Path.Combine(_site, "o2.xml")); }));
    }

    [Fact]
    public void NoOverwriteAlsoAppliesWhenUnrestricted()
    {
        File.WriteAllText(Path.Combine(_secret, "keep.xml"), "keep");
        string target = new Uri(Path.Combine(_secret, "keep.xml")).AbsoluteUri;
        Assert.Equal("XSEC0001", ResultDocument(target, t => { t.Security.ResultDocumentAccess = FileAccessMode.Unrestricted; t.Security.WriteRules = new UriPolicy { Overwrite = false }; }));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(_secret, "keep.xml")));
    }

    [Fact]
    public void RestrictedWritesNeedAnOutputRootOrAHandler()
    {
        // Write.Files = Deny: no file without an explicit output directory.
        Assert.Equal("XSEC0001", ResultDocument("r.xml", t => t.Security.ResultDocumentAccess = FileAccessMode.Deny));
        void Rooted(XsltTransformation t) { t.Security.ResultDocumentAccess = FileAccessMode.Deny; t.Security.AllowedOutputDirectories.Add(_secret); }
        string inRoot = new Uri(Path.Combine(_secret, "ok.xml")).AbsoluteUri;
        Assert.Null(ResultDocument(inRoot, Rooted));
        Assert.True(File.Exists(Path.Combine(_secret, "ok.xml")));
        Assert.Equal("XSEC0001", ResultDocument("elsewhere.xml", Rooted));   // the base output directory is not a root in this mode
        Uri? seen = null;
        Assert.Null(ResultDocument("h.xml", t => { t.Security.ResultDocumentAccess = FileAccessMode.Deny; t.ResultDocumentHandler = (u, _) => seen = u; }));
        Assert.NotNull(seen);
    }

    [Fact]
    public void RestrictedPresetNeverOverwritesAndDeniesFiles()
    {
        Assert.False(SecurityPolicy.Restricted.Write.Overwrite);
        Assert.True(SecurityPolicy.Legacy.Write.Overwrite);
        Assert.True(SecurityPolicy.Permissive.Write.Overwrite);
        Assert.Equal("XSEC0001", ResultDocument("r.xml", t => t.Security = SecurityPolicyBuilder.From(SecurityPolicy.Restricted)));
    }

    [Fact]
    public void StreamedResultDocumentsFollowTheSameRules()
    {
        string sheet = T.Sheet("<xsl:template match=\"/\"><xsl:result-document href=\"s.xml\"><out/></xsl:result-document></xsl:template>").Replace("version=\"2.0\"", "version=\"3.0\"");
        File.WriteAllText(Path.Combine(_site, "s.xml"), "keep");
        var o = new XsltCompilerOptions { Security = SecurityPolicyBuilder.Legacy, ProcessorVersion = XsltProcessorVersion.Xslt30, EnableStreaming = true };
        var t = T.Compile(sheet, o, Main).CreateTransformation();
        t.InitialContextItem = XdmTreeBuilder.Parse("<doc/>").Root;
        t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml"));
        t.Security.WriteRules = new UriPolicy { Overwrite = false };
        var e = Assert.ThrowsAny<XPathErrorException>(() => t.Transform());
        Assert.Equal("XSEC0001", e.ErrorCode);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(_site, "s.xml")));
    }

    [Fact]
    public void ADeniedWriteIsNotCatchable()
    {
        const string body = "<xsl:try><xsl:result-document href=\"../secret/x.xml\"><o/></xsl:result-document><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0001", Code(body, t => t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml"))));
    }

    // ---------------------------------------------------------------- network

    private sealed class Server : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Thread _thread;
        public int Port { get; }
        public int Hits;

        public Server(Action<HttpListenerContext> handler)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _listener.Prefixes.Add($"http://127.0.0.1:{Port}/");
            _listener.Prefixes.Add($"http://localhost:{Port}/");   // the /other redirect goes to localhost; the managed listener on Linux matches the Host header against the prefixes
            _listener.Start();
            _thread = new Thread(() =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext c;
                    try { c = _listener.GetContext(); } catch (Exception) { return; }
                    Interlocked.Increment(ref Hits);
                    try { handler(c); } catch (Exception) { }
                    finally { try { c.Response.Close(); } catch (Exception) { } }
                }
            }) { IsBackground = true };
            _thread.Start();
        }

        public string Url(string path, string host = "127.0.0.1") => $"http://{host}:{Port}{path}";
        public void Dispose() { try { _listener.Close(); } catch (Exception) { } }
    }

    private Server Serve(Action<HttpListenerContext>? extra = null)
    {
        var s = new Server(c =>
        {
            var path = c.Request.Url!.AbsolutePath;
            if (path == "/doc") { Send(c, "<d>net</d>"); return; }
            if (path == "/r1") { Redirect(c, "/doc"); return; }
            if (path == "/r2") { Redirect(c, "/r1"); return; }
            if (path == "/r3") { Redirect(c, "/r2"); return; }
            if (path == "/r4") { Redirect(c, "/r3"); return; }
            if (path == "/other") { Redirect(c, $"http://localhost:{c.Request.Url.Port}/doc"); return; }
            if (path == "/unlisted") { Redirect(c, $"http://127.0.0.2:{c.Request.Url.Port}/doc"); return; }
            if (path == "/tofile") { Redirect(c, new Uri(Path.Combine(_site, "data.xml")).AbsoluteUri); return; }
            if (path == "/big") { Send(c, "<d>" + new string('x', 5000) + "</d>"); return; }
            if (path == "/slow") { Thread.Sleep(3000); Send(c, "<d>slow</d>"); return; }
            extra?.Invoke(c);
        });
        _servers.Add(s);
        return s;
    }

    private static void Send(HttpListenerContext c, string text)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(text);
        c.Response.ContentType = "application/xml";
        c.Response.OutputStream.Write(bytes, 0, bytes.Length);
    }

    private static void Redirect(HttpListenerContext c, string location)
    {
        c.Response.StatusCode = 302;
        c.Response.Headers["Location"] = location;
    }

    /// <summary>Network on for 127.0.0.1 (and localhost), loopback allowed (the test server lives there), everything else at its defaults.</summary>
    private static Action<XsltTransformation> Net(Server s, Func<UriPolicy, UriPolicy>? rules = null) => t =>
    {
        t.Security.AllowNetwork = true;
        var p = new UriPolicy { Hosts = ["127.0.0.1", "localhost"], Ports = [s.Port], DenyPrivateAddresses = false };
        t.Security.ReadRules = rules?.Invoke(p) ?? p;
    };

    [Fact]
    public void NetworkIsOffByDefaultAndNeedsAHostList()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc")));
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc"), t => t.Security.AllowNetwork = true));   // on, but no host is allowed
        Assert.Equal(0, s.Hits);
        Assert.Equal("net", DocText(s.Url("/doc"), Net(s)));
    }

    [Fact]
    public void HostAndPortAllowListIsEnforced()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc"), Net(s, p => p with { Hosts = ["example.com"] })));
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc"), Net(s, p => p with { Ports = [s.Port + 1] })));
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc"), Net(s, p => p with { Ports = [] })));   // empty = scheme default only
        Assert.Equal(0, s.Hits);
        Assert.Equal("net", DocText(s.Url("/doc"), Net(s, p => p with { Hosts = ["127.0.0.1"] })));
    }

    [Fact]
    public void WildcardHostMatchesSubdomainsOnly()
    {
        var s = Serve();
        Func<UriPolicy, UriPolicy> only = p => p with { Hosts = ["*.example.com"] };
        Assert.Equal("XSEC0001", DocCode("http://example.com/x", Net(s, only)));
        Assert.Equal("XSEC0001", DocCode("http://evilexample.com/x", Net(s, only)));
        Assert.Equal("XSEC0001", DocCode("http://example.com.evil.org/x", Net(s, only)));
        Assert.Equal("XSEC0001", DocCode("http://user@sub.example.com/x", Net(s, only)));   // credentials in the URI
        Assert.Equal("FODC0002", DocCode("http://sub.example.invalid/x", Net(s, p => p with { Hosts = ["*.example.invalid"], Ports = [], Timeout = TimeSpan.FromSeconds(10) })));   // allowed, but cannot be resolved
    }

    [Fact]
    public void PrivateAddressesAreBlockedAfterResolution()
    {
        var s = Serve();
        void Blocked(XsltTransformation t) { t.Security.AllowNetwork = true; t.Security.ReadRules = new UriPolicy { Hosts = ["127.0.0.1", "localhost"], Ports = [s.Port] }; }   // DenyPrivateAddresses defaults to true
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc"), Blocked));
        Assert.Equal("XSEC0001", DocCode(s.Url("/doc", "localhost"), Blocked));   // a name that resolves to loopback
        Assert.Equal(0, s.Hits);
        Assert.Equal("XSEC0001", DocCode("http://169.254.169.254/latest/meta-data/", t => { t.Security.AllowNetwork = true; t.Security.ReadRules = new UriPolicy { Hosts = ["169.254.169.254"] }; }));
    }

    [Fact]
    public void RedirectsAreFollowedWithinTheLimit()
    {
        var s = Serve();
        Assert.Equal("net", DocText(s.Url("/r1"), Net(s)));
        Assert.Equal("net", DocText(s.Url("/r3"), Net(s)));   // three hops
        Assert.Equal("XSEC0001", DocCode(s.Url("/r4"), Net(s)));   // four hops
        Assert.Equal("net", DocText(s.Url("/r4"), Net(s, p => p with { MaxRedirects = 4 })));
        Assert.Equal("XSEC0001", DocCode(s.Url("/r1"), Net(s, p => p with { MaxRedirects = 0 })));
    }

    [Fact]
    public void RedirectsToAnotherHostAreDeniedUnlessAllowed()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", DocCode(s.Url("/other"), Net(s)));   // localhost is in the allow-list, but the hop leaves the host
        Assert.Equal("net", DocText(s.Url("/other"), Net(s, p => p with { FollowCrossHostRedirects = true })));
    }

    [Fact]
    public void EveryRedirectHopIsCheckedAgainstTheAllowList()
    {
        var s = Serve();
        Assert.Equal("XSEC0001", DocCode(s.Url("/unlisted"), Net(s, p => p with { FollowCrossHostRedirects = true })));   // 127.0.0.2 is not listed
        Assert.Equal("XSEC0001", DocCode(s.Url("/tofile"), Net(s, p => p with { FollowCrossHostRedirects = true })));   // never to a file
    }

    [Fact]
    public void ResponseSizeAndTimeoutComeFromThePolicy()
    {
        var s = Serve();
        Assert.Equal("FODC0002", DocCode(s.Url("/big"), Net(s, p => p with { MaxBytes = 1000 })));
        Assert.Equal(5000, DocText(s.Url("/big"), Net(s)).Length);
        var clock = Stopwatch.StartNew();
        Assert.Equal("FODC0002", DocCode(s.Url("/slow"), Net(s, p => p with { Timeout = TimeSpan.FromMilliseconds(300) })));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2.5));
    }

    [Fact]
    public void DeniedNetworkAccessIsNotCatchable()
    {
        var s = Serve();
        string body = $"<xsl:try><xsl:value-of select=\"doc('{s.Url("/doc")}')\"/><xsl:catch>caught</xsl:catch></xsl:try>";
        Assert.Equal("XSEC0001", Code(body));
    }

    // ---------------------------------------------------------------- nothing changes without a policy

    [Fact]
    public void PermissiveAndLegacyBehaviourIsUnchanged()
    {
        string secret = new Uri(Path.Combine(_secret, "secret.xml")).AbsoluteUri;
        Assert.Equal("secret", DocText(secret, t => t.Security = SecurityPolicyBuilder.Permissive));
        Assert.Equal("XSEC0001", DocCode(secret));   // legacy default: below the base directory only
        Assert.Equal("site", DocText(SiteUri("data.xml")));
        Assert.Null(ResultDocument("../secret/w.xml", t => t.Security = SecurityPolicyBuilder.Permissive));
        Assert.Null(ResultDocument("w2.xml"));
        Assert.Null(ResultDocument("w2.xml"));   // overwrite still allowed
    }
}
