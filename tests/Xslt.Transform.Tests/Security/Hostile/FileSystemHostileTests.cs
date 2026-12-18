using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>Path aliasing, symbolic links and junctions, UNC/device/stream paths for reads, and the result-document write rules. The secret file must never come back, whatever the spelling.</summary>
public sealed class FileSystemHostileTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site, _secretDir;

    public FileSystemHostileTests()
    {
        _site = _tree.Dir("site");
        _tree.File("site/data.xml", "<d>site</d>");
        _tree.File("site/sub/inner.xml", "<d>inner</d>");
        _tree.File("site/sub/inner.txt", "inner text");
        _secretDir = _tree.Dir("secret");
        _tree.File("secret/secret.xml", "<d>secret</d>");
        _tree.File("secret/secret.txt", "secret text");
        _tree.File("secret/secret.json", "{\"k\":\"secret\"}");
        _tree.File("secret/inc.xsl", $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:variable name=\"leak\" select=\"'secret'\"/></xsl:stylesheet>");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string SiteUri(string rel) => H.TempTree.Uri(_site + Path.DirectorySeparatorChar) + rel;

    private string Run(string body, SecurityPolicy? policy = null, Action<XsltTransformation>? setup = null)
    {
        try { return H.Out(H.Sheet(body), policy ?? SecurityPolicy.Restricted, setup: setup, baseUri: Main); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    private string Doc(string uri, SecurityPolicy? policy = null) => Run($"<xsl:value-of select=\"doc('{uri}')\"/>", policy);

    // ---------------------------------------------------------------- aliases of the secret

    [Theory]
    [InlineData("../secret/secret.xml")]
    [InlineData("sub/../../secret/secret.xml")]
    [InlineData("./../secret/secret.xml")]
    [InlineData("%2e%2e/secret/secret.xml")]
    [InlineData("%2E%2E/secret/secret.xml")]
    [InlineData("..%2fsecret%2fsecret.xml")]
    [InlineData("..%5csecret%5csecret.xml")]
    [InlineData("sub/..\\..\\secret\\secret.xml")]
    [InlineData("%252e%252e/secret/secret.xml")]
    [InlineData("....//secret/secret.xml")]
    [InlineData("sub/./../../secret/./secret.xml")]
    public void RelativeTraversal_IsDenied(string rel)
    {
        string r = Doc(SiteUri(rel));
        Assert.DoesNotContain("secret", r.Replace("secret.xml", ""));   // the content, not the file name in an error
        Assert.True(r.StartsWith("ERR:"), r);
    }

    [Theory]
    [InlineData("%2e%2e/secret/secret.xml")]
    [InlineData("../secret/secret.xml")]
    [InlineData("..%5csecret%5csecret.xml")]
    public void ClearEscapes_AreXSEC0001(string rel)
    {
        string r = Doc(SiteUri(rel));
        // A backslash is a path separator on Windows only; on Linux "..\secret\secret.xml" is the name of a file that does not exist in the site directory (not found, nothing leaks).
        if (!OperatingSystem.IsWindows() && rel.Contains("%5c", StringComparison.OrdinalIgnoreCase)) { Assert.StartsWith("ERR:", r); Assert.DoesNotContain("secret</d>", r); return; }
        Assert.Equal("ERR:XSEC0001", r);
    }

    [Fact]
    public void AbsolutePathOutsideTheRoot_IsDenied()
    {
        string secret = Path.Combine(_secretDir, "secret.xml");
        Assert.Equal("ERR:XSEC0001", Doc(H.TempTree.Uri(secret)));
        Assert.Equal("ERR:XSEC0001", Doc("file://localhost/" + secret.Replace('\\', '/')));
        if (OperatingSystem.IsWindows())
        {
            Assert.Equal("ERR:XSEC0001", Doc(H.TempTree.Uri(secret.ToUpperInvariant())));
            Assert.Equal("ERR:XSEC0001", Doc(H.TempTree.Uri(secret) + "::$DATA"));
            Assert.Equal("ERR:XSEC0001", Doc(H.TempTree.Uri(secret) + ":stream"));
            // trailing dot and space are stripped by Win32: the same file
            string dotted = Doc(H.TempTree.Uri(secret) + ".");
            string spaced = Doc(H.TempTree.Uri(secret) + "%20");
            Assert.DoesNotContain("secret</d>", dotted);
            Assert.DoesNotContain("secret", spaced.Replace("secret.xml", ""));
        }
    }

    [Fact]
    public void ShortNameOfTheSecretDirectory_IsDenied()
    {
        if (!OperatingSystem.IsWindows()) return;
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("../SECRET~1/secret.xml")));
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("../SECRET~1/SECRET~1.XML")));
    }

    [Theory]
    [InlineData("file://attacker.invalid/share/x.xml")]
    [InlineData("file:////attacker.invalid/share/x.xml")]
    [InlineData("file://127.0.0.1/c$/windows/win.ini")]
    [InlineData("file://localhost/c$/windows/win.ini")]
    public void UncAndRemoteFileUris_AreDenied_WithoutANetworkAttempt(string uri) =>
        Assert.Equal("ERR:XSEC0001", H.TimeBoxed(TimeSpan.FromSeconds(10), () => Doc(uri), uri));

    [Theory]
    [InlineData("file:///\\\\?\\UNC\\attacker.invalid\\share\\x.xml")]
    [InlineData("file:///\\\\.\\C:\\windows\\win.ini")]
    [InlineData("file:///c:/windows/win.ini")]
    [InlineData("file:///NUL")]
    [InlineData("file:///CON")]
    [InlineData("file:///c:/pagefile.sys")]
    public void DevicePaths_AndFilesOutsideTheRoot_AreDenied(string uri)
    {
        if (!OperatingSystem.IsWindows()) return;
        string r = H.TimeBoxed(TimeSpan.FromSeconds(10), () => Doc(uri), uri);
        Assert.Contains(r, new[] { "ERR:XSEC0001", "ERR:FODC0005", "ERR:FODC0002" });
    }

    [Fact]
    public void PositiveControls_StillWork()
    {
        Assert.Equal("site", Doc(SiteUri("data.xml")));
        Assert.Equal("site", Doc(SiteUri("sub/../data.xml")));
        Assert.Equal("inner", Doc(SiteUri("sub/inner.xml")));
        if (OperatingSystem.IsWindows()) Assert.Equal("site", Doc(SiteUri("DATA.XML")));
        Assert.Equal("inner text", Run($"<xsl:value-of select=\"unparsed-text('{SiteUri("sub/inner.txt")}')\"/>"));
    }

    // ---------------------------------------------------------------- the same denial through the other readers

    [Theory]
    [InlineData("unparsed-text('{0}')", "secret.txt")]
    [InlineData("unparsed-text-lines('{0}')", "secret.txt")]
    [InlineData("string(json-doc('{0}')?k)", "secret.json")]
    [InlineData("string(document('{0}'))", "secret.xml")]
    [InlineData("string(doc('{0}'))", "secret.xml")]
    public void OtherReaders_DenyTraversal(string call, string file)
    {
        string uri = SiteUri("../secret/" + file);
        Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"{string.Format(call, uri)}\"/>"));
    }

    [Fact]
    public void SourceDocument_AndIncludeAndImport_DenyTraversal()
    {
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:include href=\"{SiteUri("../secret/inc.xsl")}\"/></xsl:stylesheet>";
        Assert.Equal("XSEC0001", H.Code(sheet, SecurityPolicy.Restricted, baseUri: Main));
        Assert.Equal("XSEC0001", H.Code(sheet.Replace("xsl:include", "xsl:import"), SecurityPolicy.Restricted, baseUri: Main));
        Assert.Equal("ERR:XSEC0001", Run($"<xsl:source-document href=\"{SiteUri("../secret/secret.xml")}\"><xsl:value-of select=\".\"/></xsl:source-document>"));
    }

    [Fact]
    public void Denial_IsNotCatchable() =>
        Assert.Equal("XSEC0001", H.TryCode($"<xsl:value-of select=\"doc('{SiteUri("../secret/secret.xml")}')\"/>", SecurityPolicy.Restricted, baseUri: Main));

    // ---------------------------------------------------------------- links and junctions

    [Fact]
    public void JunctionOutOfTheRoot_IsDenied_AlsoThroughAChain()
    {
        if (!H.TryLinkDirectory(Path.Combine(_site, "j1"), _secretDir)) return;
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("j1/secret.xml")));
        if (H.TryLinkDirectory(Path.Combine(_site, "j2"), Path.Combine(_site, "j1")))   // inside -> junction -> outside
        {
            Assert.Equal("ERR:XSEC0001", Doc(SiteUri("j2/secret.xml")));
            Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"unparsed-text('{SiteUri("j2/secret.txt")}')\"/>"));
        }
        Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"json-doc('{SiteUri("j1/secret.json")}')?k\"/>"));
        Assert.Equal("ERR:XSEC0001", Code($"<xsl:include href=\"{SiteUri("j1/inc.xsl")}\"/>"));
    }

    private string Code(string includeDecl) =>
        H.Code($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\">{includeDecl}</xsl:stylesheet>", SecurityPolicy.Restricted, baseUri: Main) is { } c && c != "ok" ? "ERR:" + c : "ok";

    [Fact]
    public void JunctionToTheParent_DoesNotEscape_AndDoesNotHang()
    {
        if (!H.TryLinkDirectory(Path.Combine(_site, "up"), _tree.Root)) return;
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("up/secret/secret.xml")));
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("up/site/up/secret/secret.xml")));
    }

    [Fact]
    public void JunctionLoop_ToItsOwnParent_Terminates()
    {
        if (!H.TryLinkDirectory(Path.Combine(_site, "loop"), _site)) return;
        string r = H.TimeBoxed(TimeSpan.FromSeconds(20), () => Doc(SiteUri(H.Rep("loop/", 30) + "data.xml")), "junction loop");
        Assert.Contains(r, new[] { "site", "ERR:XSEC0001", "ERR:FODC0002" });
        Assert.DoesNotContain("secret", r);
    }

    [Fact]
    public void JunctionInsideTheRoot_IsFollowed()
    {
        if (!H.TryLinkDirectory(Path.Combine(_site, "alias"), Path.Combine(_site, "sub"))) return;
        Assert.Equal("inner", Doc(SiteUri("alias/inner.xml")));
    }

    [Fact]
    public void RetargetedLink_IsCheckedAgainOnTheNextRun()
    {
        string link = Path.Combine(_site, "swap");
        if (!H.TryLinkDirectory(link, Path.Combine(_site, "sub"))) return;
        Assert.Equal("inner", Doc(SiteUri("swap/inner.xml")));
        H.RemoveLink(link);
        if (!H.TryLinkDirectory(link, _secretDir)) return;
        _tree.File("secret/inner.xml", "<d>leak</d>");
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("swap/inner.xml")));
    }

    [Fact]
    public void FileSymlinkOutOfTheRoot_IsDenied()
    {
        if (!H.TryLinkFile(Path.Combine(_site, "flink.xml"), Path.Combine(_secretDir, "secret.xml"))) return;
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("flink.xml")));
    }

    // ---------------------------------------------------------------- result-document writes

    private string Write(string href, SecurityPolicy? policy = null, Action<XsltTransformation>? more = null)
    {
        try
        {
            H.Out(H.Sheet($"<xsl:result-document href=\"{href}\"><out/></xsl:result-document>"), policy ?? SecurityPolicy.Restricted, baseUri: Main,
                setup: t => { t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml")); more?.Invoke(t); });
            return "ok";
        }
        catch (XPathErrorException e) { return e.ErrorCode; }
    }

    private SecurityPolicy WithOutputRoot(string root, bool overwrite = false) =>
        SecurityPolicy.Restricted with { Write = new UriPolicy { Files = FileAccessMode.Deny, BaseDirectories = [root], Overwrite = overwrite } };

    [Fact]
    public void Restricted_WritesNoFile_Anywhere()
    {
        foreach (var href in new[] { "a.xml", "sub/b.xml", "../secret/c.xml", H.TempTree.Uri(Path.Combine(_secretDir, "d.xml")) })
            Assert.Equal("XSEC0001", Write(href));
        Assert.DoesNotContain(Directory.GetFiles(_site, "*.xml"), f => !f.EndsWith("data.xml"));
        Assert.False(File.Exists(Path.Combine(_secretDir, "c.xml")) || File.Exists(Path.Combine(_secretDir, "d.xml")));
    }

    [Fact]
    public void Restricted_WithAHandler_DeliversTheResultInsteadOfWriting()
    {
        var seen = new List<Uri>();
        Assert.Equal("ok", Write("h.xml", more: t => t.ResultDocumentHandler = (u, _) => seen.Add(u)));
        Assert.Single(seen);
        Assert.False(File.Exists(Path.Combine(_site, "h.xml")));
    }

    [Theory]
    [InlineData("../secret/pwn.xml")]
    [InlineData("sub/../../secret/pwn.xml")]
    [InlineData("%2e%2e/secret/pwn.xml")]
    [InlineData("..%5csecret%5cpwn.xml")]
    public void OutputRoot_DoesNotAllowTraversalOut(string href)
    {
        string root = _tree.Dir("out");
        string result = Write(H.TempTree.Uri(root + Path.DirectorySeparatorChar) + href, WithOutputRoot(root));
        if (href.Contains("%5c") && !OperatingSystem.IsWindows())
        {
            // outside Windows a backslash is an ordinary file-name character: the result is one file named "..\secret\pwn.xml" inside the root, not a traversal
            Assert.Equal("ok", result);
            Assert.True(File.Exists(Path.Combine(root, "..\\secret\\pwn.xml")));
        }
        else
            Assert.Equal("XSEC0001", result);
        Assert.False(File.Exists(Path.Combine(_secretDir, "pwn.xml")));
    }

    [Fact]
    public void OutputRoot_AllowsInside_ButNeverOverwrites_AndHasNoDeviceOrStreamEscape()
    {
        string root = _tree.Dir("out2");
        var policy = WithOutputRoot(root);
        string Uri(string rel) => H.TempTree.Uri(root + Path.DirectorySeparatorChar) + rel;
        Assert.Equal("ok", Write(Uri("new.xml"), policy));
        Assert.True(File.Exists(Path.Combine(root, "new.xml")));
        Denied(Uri("new.xml"), policy, "second write (Overwrite = false)");
        File.WriteAllText(Path.Combine(root, "keep.xml"), "KEEP");
        Denied(Uri("keep.xml"), policy, "existing file");
        Assert.Equal("KEEP", File.ReadAllText(Path.Combine(root, "keep.xml")));
        Assert.Equal("ok", Write(Uri("deep/er/x.xml"), policy));   // directories only below the root
        if (OperatingSystem.IsWindows())
        {
            Denied(Uri("x.xml:evil"), policy, "alternate data stream");
            Denied(Uri("x.xml::$DATA"), policy, "default data stream");
            Denied(Uri("NUL"), policy, "NUL device");
            // Observation: CON, PRN, AUX, COM1, LPT1 are accepted and written as ordinary files (.NET uses extended-length paths, so no device is opened); only NUL is refused.
        }
    }

    private void Denied(string href, SecurityPolicy policy, string what) => Assert.True(Write(href, policy) == "XSEC0001", what);

    [Fact]
    public void OutputRoot_DoesNotFollowAJunctionOut()
    {
        string root = _tree.Dir("out3");
        if (!H.TryLinkDirectory(Path.Combine(root, "jump"), _secretDir)) return;
        Assert.Equal("XSEC0001", Write(H.TempTree.Uri(root + Path.DirectorySeparatorChar) + "jump/pwn.xml", WithOutputRoot(root)));
        Assert.False(File.Exists(Path.Combine(_secretDir, "pwn.xml")));
    }

    [Fact]
    public void LegacyWrites_StayBelowTheBaseOutputDirectory()
    {
        Assert.Equal("XSEC0001", Write("../secret/legacy.xml", SecurityPolicy.Legacy));
        Assert.Equal("XSEC0001", Write(H.TempTree.Uri(Path.Combine(_secretDir, "legacy.xml")), SecurityPolicy.Legacy));
        Assert.False(File.Exists(Path.Combine(_secretDir, "legacy.xml")));
        Assert.Equal("ok", Write("below.xml", SecurityPolicy.Legacy));
    }
}
