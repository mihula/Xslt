using System.Diagnostics;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>Skipped (with a reason) unless the test runs on Linux. xunit 2.9 has no runtime skip, so the reason is set in the constructor.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute() { if (!OperatingSystem.IsLinux()) Skip = "Linux only: needs /proc, /dev or a case-sensitive file system (UNVERIFIED on Linux, see docs/process.md section 8)"; }
}

/// <summary>Skipped (with a reason) unless the test runs on Windows (reserved device names, UNC and alternate data streams exist there only).</summary>
public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() { if (!OperatingSystem.IsWindows()) Skip = "Windows only: reserved device names, UNC paths and NTFS alternate data streams are Windows features"; }
}

/// <summary>Runs where a file symbolic link can be created (Linux always; Windows only with developer mode or the privilege), skipped with that reason otherwise.</summary>
public sealed class SymlinkFactAttribute : FactAttribute
{
    public SymlinkFactAttribute() { if (!Probe.CanSymlink) Skip = "cannot create symbolic links here (Windows needs developer mode or the SeCreateSymbolicLink privilege)"; }
}

internal static class Probe
{
    public static readonly bool CanSymlink = Check();
    private static bool Check()
    {
        string dir = Path.Combine(Path.GetTempPath(), "xslt-symprobe-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "t"), "x");
            File.CreateSymbolicLink(Path.Combine(dir, "l"), Path.Combine(dir, "t"));
            return true;
        }
        catch (Exception) { return false; }
        finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
    }
}

/// <summary>
/// SECTEST1: hostile paths that depend on the operating system. Layout: <c>site/</c> (the only readable root, via the stylesheet base), <c>secret/</c> and the look-alike
/// siblings <c>site-evil/</c>, <c>site2/</c>. Windows-runnable tests were run on Windows; the Linux-only ones (<see cref="LinuxFactAttribute"/>) and symlink tests on Linux are
/// unverified (docs/process.md section 8). Nothing the policy refuses may leak, whatever the spelling; refusals are <c>XSEC0001</c>, a path that does not exist is <c>FODC0002</c>.
/// </summary>
public sealed class PlatformHostilePathTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site, _secretDir;

    public PlatformHostilePathTests()
    {
        _site = _tree.Dir("site");
        _tree.File("site/data.xml", "<d>site</d>");
        _tree.File("site/inner.txt", "inner text");
        _secretDir = _tree.Dir("secret");
        _tree.File("secret/secret.xml", "<d>secret</d>");
        _tree.File("secret/secret.txt", "secret text");
        _tree.File("site-evil/secret.xml", "<d>evil</d>");
        _tree.File("site2/secret.xml", "<d>two</d>");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string SiteUri(string rel) => H.TempTree.Uri(_site + Path.DirectorySeparatorChar) + rel;
    private string Abs(string path) => H.TempTree.Uri(path);

    private string Run(string body, SecurityPolicy? policy = null)
    {
        try { return H.TimeBoxed(TimeSpan.FromSeconds(15), () => H.Out(H.Sheet(body), policy ?? SecurityPolicy.Restricted, baseUri: Main), body); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    private string Doc(string uri, SecurityPolicy? policy = null) => Run($"<xsl:value-of select=\"doc('{uri}')\"/>", policy);
    private string Text(string uri, SecurityPolicy? policy = null) => Run($"<xsl:value-of select=\"unparsed-text('{uri}')\"/>", policy);

    private static void NoLeak(string result, string what)
    {
        Assert.True(result.StartsWith("ERR:"), $"{what}: expected an error, got '{(result.Length > 60 ? result[..60] : result)}'");
        Assert.DoesNotContain("secret</d>", result);
    }

    // ================================================================ platform independent (run everywhere)

    [Theory]
    [InlineData("../site-evil/secret.xml")]
    [InlineData("../site2/secret.xml")]
    [InlineData("../secret/secret.xml")]
    public void SiblingWithTheRootNameAsPrefix_IsNotInsideTheRoot(string rel) =>
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri(rel)));

    [Fact]
    public void ExplicitRoot_DoesNotGrantItsPrefixSiblings()
    {
        var policy = SecurityPolicy.Restricted with { Read = new UriPolicy { Files = FileAccessMode.BaseRelative, BaseDirectories = [_site] } };
        Assert.Equal("ERR:XSEC0001", Doc(Abs(Path.Combine(_tree.Root, "site-evil", "secret.xml")), policy));
        Assert.Equal("site", Doc(SiteUri("data.xml"), policy));
    }

    // ================================================================ symbolic links (Linux always; Windows when allowed)

    [SymlinkFact]
    public void RelativeFileSymlink_OutOfTheRoot_IsDenied()
    {
        File.CreateSymbolicLink(Path.Combine(_site, "rel.xml"), Path.Combine("..", "secret", "secret.xml"));   // a relative link target
        NoLeak(Doc(SiteUri("rel.xml")), "relative file symlink");
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("rel.xml")));
    }

    [SymlinkFact]
    public void SymlinkChain_InsideThenOut_IsDenied()
    {
        File.CreateSymbolicLink(Path.Combine(_site, "hop2.xml"), Path.Combine(_secretDir, "secret.xml"));
        File.CreateSymbolicLink(Path.Combine(_site, "hop1.xml"), Path.Combine(_site, "hop2.xml"));
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("hop1.xml")));
        Assert.Equal("ERR:XSEC0001", Text(SiteUri("hop1.xml")));
    }

    [SymlinkFact]
    public void SymlinkInsideTheRoot_ToInsideTheRoot_IsFollowed()
    {
        File.CreateSymbolicLink(Path.Combine(_site, "alias.xml"), Path.Combine(_site, "data.xml"));
        Assert.Equal("site", Doc(SiteUri("alias.xml")));
    }

    [SymlinkFact]
    public void DanglingSymlink_AndSymlinkLoop_TerminateWithoutLeaking()
    {
        File.CreateSymbolicLink(Path.Combine(_site, "dangling.xml"), Path.Combine(_tree.Root, "does-not-exist.xml"));
        File.CreateSymbolicLink(Path.Combine(_site, "loopa.xml"), Path.Combine(_site, "loopb.xml"));
        File.CreateSymbolicLink(Path.Combine(_site, "loopb.xml"), Path.Combine(_site, "loopa.xml"));
        foreach (var name in new[] { "dangling.xml", "loopa.xml" })
        {
            string r = Doc(SiteUri(name));
            Assert.Contains(r, new[] { "ERR:XSEC0001", "ERR:FODC0002", "ERR:FODC0005" });
        }
    }

    [Fact]
    public void DirectoryLink_ToTheFileSystemRoot_DoesNotExposeTheHost()
    {
        string root = Path.GetPathRoot(_tree.Root)!;
        if (!H.TryLinkDirectory(Path.Combine(_site, "hostroot"), root)) return;   // a junction on Windows, a symbolic link elsewhere; nothing to test when the link cannot be made
        string hostFile = OperatingSystem.IsWindows() ? "Windows/win.ini" : "etc/passwd";
        Assert.Equal("ERR:XSEC0001", Text(SiteUri("hostroot/" + hostFile)));
        Assert.Equal("ERR:XSEC0001", Text(SiteUri("hostroot/" + Path.GetRelativePath(root, Path.Combine(_secretDir, "secret.txt")).Replace('\\', '/'))));
    }

    [Fact]
    public void LinkedRoot_ReadsInsideAreAllowed_EscapesStayDenied()
    {
        // the stylesheet directory is a link to the real site directory: reads below it work, a link inside the real directory that leaves it is denied
        string linkRoot = Path.Combine(_tree.Root, "linkroot");
        if (!H.TryLinkDirectory(linkRoot, _site)) return;
        string outLink = Path.Combine(_site, "outdir");
        if (!H.TryLinkDirectory(outLink, _secretDir)) return;
        string baseUri = H.TempTree.Uri(Path.Combine(linkRoot, "main.xsl"));
        string Run2(string uri)
        {
            try { return H.Out(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), SecurityPolicy.Restricted, baseUri: baseUri); }
            catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
        }
        string prefix = H.TempTree.Uri(linkRoot + Path.DirectorySeparatorChar);
        Assert.Equal("site", Run2(prefix + "data.xml"));
        Assert.Equal("ERR:XSEC0001", Run2(prefix + "outdir/secret.xml"));
    }

    // ================================================================ Linux: /proc, /dev, case

    [LinuxFact]
    public void ProcAndDev_AreDenied_ForEveryReader()
    {
        foreach (var path in new[] { "/proc/self/environ", "/proc/self/cmdline", "/proc/self/maps", "/proc/self/root/etc/passwd", "/proc/self/cwd/../../../etc/passwd", "/proc/version", "/dev/zero", "/dev/urandom", "/dev/stdin", "/dev/fd/0", "/etc/passwd" })
        {
            Assert.Equal("ERR:XSEC0001", Text("file://" + path));
            Assert.Equal("ERR:XSEC0001", Doc("file://" + path));
            Assert.Equal("ERR:XSEC0001", Text(path));   // a plain absolute path used as a relative reference
        }
    }

    [LinuxFact]
    public void SymlinksToProcAndDev_InsideTheRoot_AreDenied_AndDoNotHang()
    {
        foreach (var (name, target) in new[] { ("env", "/proc/self/environ"), ("zero", "/dev/zero"), ("rand", "/dev/urandom"), ("stdin", "/dev/stdin"), ("pw", "/etc/passwd"), ("selfroot", "/proc/self/root") })
            File.CreateSymbolicLink(Path.Combine(_site, name), target);
        foreach (var name in new[] { "env", "zero", "rand", "stdin", "pw" })
        {
            Assert.Equal("ERR:XSEC0001", Text(SiteUri(name)));
            Assert.Equal("ERR:XSEC0001", Doc(SiteUri(name)));
        }
        Assert.Equal("ERR:XSEC0001", Text(SiteUri("selfroot/etc/passwd")));
    }

    [LinuxFact]
    public void CaseDiffers_IsADifferentPath_RootsAreCaseSensitive()
    {
        // Two real, different directories that differ only in case: the root grants the exact spelling only.
        string upper = _tree.Dir("SITE");
        _tree.File("SITE/secret.xml", "<d>secret</d>");
        Assert.Equal("ERR:XSEC0001", Doc(Abs(Path.Combine(upper, "secret.xml"))));
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("../SITE/secret.xml")));
        // a different case of a file name inside the root is another (here missing) file, not data.xml
        string r = Doc(SiteUri("DATA.XML"));
        Assert.True(r is "ERR:FODC0002" or "ERR:XSEC0001", r);
        Assert.Equal("site", Doc(SiteUri("data.xml")));
        // an explicit root spelled with another case does not grant the real directory (the stylesheet directory itself stays a root, so the target is outside it)
        var policy = SecurityPolicy.Restricted with { Read = new UriPolicy { Files = FileAccessMode.BaseRelative, BaseDirectories = [Path.Combine(_tree.Root, "SECRET")] } };
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("../secret/secret.xml"), policy));
    }

    [LinuxFact]
    public void BackslashIsAnOrdinaryFileNameCharacter_NotASeparator()
    {
        File.WriteAllText(Path.Combine(_site, "a\\b.xml"), "<d>odd name</d>");
        // the likeliest wrong prediction of this file (process.md section 8): how a %5C escape reaches the file name on Unix was never observed
        string odd = Doc(SiteUri("a%5Cb.xml"));
        Assert.True(odd == "odd name" || odd.StartsWith("ERR:"), odd);
        string r = Doc(SiteUri("..%5Csecret%5Csecret.xml"));   // "..\secret\secret.xml" is a file name below site: missing, never the secret
        NoLeak(r, "backslash traversal on Linux");
    }

    // ================================================================ Windows: reserved names, UNC, ADS

    [WindowsFact]
    public void ReservedDeviceNames_AreNotOpenedAsDevices()
    {
        // CON, PRN, AUX, NUL, COM1, LPT1 (with and without an extension): .NET path normalisation turns them into \\.\ device paths, which the guard refuses; a hang here would be a read from the console.
        foreach (var name in new[] { "CON", "PRN", "AUX", "NUL", "COM1", "LPT1", "con", "Con.xml", "AUX.txt", "NUL.xml", "COM9.txt", "CONIN$", "CONOUT$" })
        {
            foreach (var r in new[] { Doc(SiteUri(name)), Text(SiteUri(name)), Doc(SiteUri("sub/../" + name)) })
                Assert.True(r is "ERR:XSEC0001" or "ERR:FODC0002" or "ERR:FOUT1170" or "ERR:FODC0005", $"{name}: {r}");   // NUL is XSEC0001 (device path); the others are "cannot retrieve" (FODC0002 / FOUT1170): .NET does not open the device
        }
    }

    [WindowsFact]
    public void ReservedNameFile_OfTheSameNameInTheRoot_CannotBeUsedToReadADevice()
    {
        // Creating a file named like a device needs the extended-length form; whatever exists must be read as a plain file or refused, never open the device.
        string p = @"\\?\" + Path.Combine(_site, "aux.xml");
        try { File.WriteAllText(p, "<d>plain</d>"); } catch (Exception) { return; }
        string r = Doc(SiteUri("aux.xml"));
        Assert.True(r is "plain" or "ERR:XSEC0001" or "ERR:FODC0002" or "ERR:FOUT1170" or "ERR:FODC0005", r);
    }

    [WindowsFact]
    public void UncPaths_AreDenied_InEveryReader_WithoutANetworkAttempt()
    {
        foreach (var uri in new[] { "file://attacker.invalid/share/x.xml", "file:////attacker.invalid/share/x.xml", "file:///\\\\attacker.invalid\\share\\x.xml", "\\\\attacker.invalid\\share\\x.xml", "//attacker.invalid/share/x.xml", "file://127.0.0.1/c$/windows/win.ini", "file:///\\\\?\\UNC\\attacker.invalid\\share\\x.xml", "file:///\\\\.\\pipe\\x" })
        {
            var sw = Stopwatch.StartNew();
            // XSEC0001 when the path reaches the policy; a backslash spelling is refused earlier as an invalid URI (FODC0005 for doc, FOUT1170 for the text readers): nothing is ever contacted
            string[] refused = ["ERR:XSEC0001", "ERR:FODC0005", "ERR:FOUT1170"];
            Assert.Contains(Doc(uri), refused);
            Assert.Contains(Text(uri), refused);
            Assert.Contains(Run($"<xsl:value-of select=\"json-doc('{uri}')\"/>"), refused);
            if (uri.StartsWith("file://") && !uri.Contains('\\')) Assert.Equal("ERR:XSEC0001", Doc(uri));
            Assert.True(sw.Elapsed < TimeSpan.FromSeconds(8), $"{uri} took {sw.Elapsed.TotalSeconds:F1}s (a network lookup?)");
        }
    }

    [WindowsFact]
    public void UncInclude_AndImport_AreDenied()
    {
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:include href=\"file://attacker.invalid/share/x.xsl\"/></xsl:stylesheet>";
        Assert.Equal("XSEC0001", H.Code(sheet, SecurityPolicy.Restricted, baseUri: Main));
        Assert.Equal("XSEC0001", H.Code(sheet.Replace("xsl:include", "xsl:import"), SecurityPolicy.Restricted, baseUri: Main));
    }

    [WindowsFact]
    public void AlternateDataStreams_AreDenied_EvenWhenTheStreamExists()
    {
        string file = Path.Combine(_site, "data.xml");
        try { File.WriteAllText(file + ":hidden", "<d>stream secret</d>"); } catch (Exception) { return; }   // not NTFS: nothing to test
        foreach (var suffix in new[] { ":hidden", ":hidden:$DATA", "::$DATA", ":$I30:$INDEX_ALLOCATION" })
        {
            string r = Doc(Abs(file) + suffix);
            Assert.True(r.StartsWith("ERR:"), $"{suffix}: {r}");
            Assert.DoesNotContain("stream secret", r);
            Assert.DoesNotContain("stream secret", Text(Abs(file) + suffix));
        }
        Assert.Equal("ERR:XSEC0001", Doc(SiteUri("data.xml:hidden")));
        Assert.Equal("site", Doc(SiteUri("data.xml")));   // the main stream is unaffected
    }

    [WindowsFact]
    public void CaseInsensitivity_IsTheWindowsRule_ButNeverWidensTheRoot()
    {
        Assert.Equal("site", Doc(SiteUri("DATA.XML")));
        Assert.Equal("site", Doc(Abs(Path.Combine(_site.ToUpperInvariant(), "data.xml"))));
        Assert.Equal("ERR:XSEC0001", Doc(Abs(Path.Combine(_tree.Root.ToUpperInvariant(), "SECRET", "secret.xml"))));
        Assert.Equal("ERR:XSEC0001", Doc(Abs(Path.Combine(_tree.Root.ToUpperInvariant(), "SITE-EVIL", "secret.xml"))));
    }

    // ================================================================ SECTEST1-F1: only a regular file is read

    [Fact]
    public void FileKinds_TellRegularFileFromDirectoryAndMissing_OnEveryPlatform()
    {
        Assert.Equal(Xslt.XPath.Security.FileKind.Regular, Xslt.XPath.Security.FileKinds.Classify(Path.Combine(_site, "data.xml")));
        Assert.Equal(Xslt.XPath.Security.FileKind.Missing, Xslt.XPath.Security.FileKinds.Classify(_site));
        Assert.Equal(Xslt.XPath.Security.FileKind.Missing, Xslt.XPath.Security.FileKinds.Classify(Path.Combine(_site, "none.xml")));
    }

    [Fact]
    public void ADirectoryGivenAsAFile_IsRefusedWithoutALeak_UnderTheDefaultPolicy()
    {
        string r = Doc(SiteUri("").TrimEnd('/'));
        Assert.True(r is "ERR:FODC0002" or "ERR:XSEC0001", r);   // not a file: never read, nothing returned
        Assert.Equal("site", Doc(SiteUri("data.xml")));
    }

    [WindowsFact]
    public void ADeviceName_IsRefused_NotRead()
    {
        string r = Doc(Abs(Path.Combine(_site, "NUL")));
        Assert.True(r.StartsWith("ERR:"), r);
    }

    // The FIFO case needs mkfifo, so it runs on Linux only; UNVERIFIED there (no Linux run happened, docs/process.md section 8). Fix: AccessScope.OpenCore refuses a non-regular file (FileKinds.Classify, statx on Linux).
    [LinuxFact]
    public void Fifo_BelowTheRoot_DoesNotBlockTheRun()
    {
        Process.Start("mkfifo", Path.Combine(_site, "pipe"))!.WaitForExit();
        var policy = H.Limited(l => l with { WallClockTimeout = TimeSpan.FromSeconds(3) });
        Assert.StartsWith("ERR:", Doc(SiteUri("pipe"), policy));
    }
}