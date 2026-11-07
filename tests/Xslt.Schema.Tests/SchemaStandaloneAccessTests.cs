using Xslt.XPath.Security;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Xslt.Schema.Loading;

namespace Xslt.Schema.Tests;

/// <summary>
/// RS-02 (docs/security-redteam.md): the standalone loaders of <c>Xslt.Schema</c> read through the same <c>AccessScope</c> as <c>xsl:import-schema</c>:
/// links resolved, network only through the guarded fetcher with a host allow-list, root documents checked, errors redacted.
/// </summary>
public sealed class SchemaStandaloneAccessTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "xsd-rs02-" + Guid.NewGuid().ToString("N"));

    public SchemaStandaloneAccessTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        foreach (var d in Directory.EnumerateDirectories(_dir, "*", SearchOption.AllDirectories).ToList())
        {
            var info = new DirectoryInfo(d);
            if (info.Exists && (info.LinkTarget != null || info.Attributes.HasFlag(FileAttributes.ReparsePoint))) { try { info.Delete(); } catch (Exception) { } }
        }
        try { Directory.Delete(_dir, true); } catch (Exception) { }
    }

    private string Write(string relative, string body, string attrs = "")
    {
        string path = Path.Combine(_dir, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, SchemaLoaderTests.Schema(body, attrs), new UTF8Encoding(false));
        return path;
    }

    private static bool TryLinkDirectory(string link, string target)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                var p = Process.Start(new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true });
                p!.StandardOutput.ReadToEnd();
                p.WaitForExit(10_000);
                return Directory.Exists(link);
            }
            Directory.CreateSymbolicLink(link, target);
            return true;
        }
        catch (Exception) { return false; }
    }

    private static TcpListener Listen() { var l = new TcpListener(IPAddress.Loopback, 0); l.Start(); return l; }
    private static string Url(TcpListener l, string path) => $"http://127.0.0.1:{((IPEndPoint)l.LocalEndpoint).Port}/{path}";

    [Fact]
    public void RootOverTheNetwork_DefaultNeverConnects()
    {
        var l = Listen();
        try
        {
            var c = new XsdSchemaCompiler();
            c.Load(new Uri(Url(l, "root.xsd")));
            var r = c.Compile();
            Assert.False(l.Pending(), "the default loader must not contact the network for a root document");
            Assert.Contains(r.Errors, e => e.Code == "XSEC0001");
        }
        finally { l.Stop(); }
    }

    [Fact]
    public void AllowNetworkWithoutAHost_ReadsNothing()
    {
        var l = Listen();
        try
        {
            string main = Write("main.xsd", $"<xs:include schemaLocation='{Url(l, "inc.xsd")}'/>", "targetNamespace='urn:t'");
            var c = new XsdSchemaCompiler { Security = new SchemaSecurityOptions { AllowNetwork = true } };
            c.Load(new Uri(main));
            var r = c.Compile();
            Assert.False(l.Pending(), "AllowNetwork alone must not open the network to every host");
            Assert.Contains(r.Errors, e => e.Code == "XSEC0001");
        }
        finally { l.Stop(); }
    }

    [Fact]
    public void AllowedHostThatIsLoopback_IsRefusedAtConnect()
    {
        var l = Listen();
        try
        {
            string main = Write("main.xsd", $"<xs:include schemaLocation='{Url(l, "inc.xsd")}'/>", "targetNamespace='urn:t'");
            var security = new SchemaSecurityOptions { AllowNetwork = true };
            security.AllowedHosts.Add("127.0.0.1");
            var c = new XsdSchemaCompiler { Security = security };
            c.Load(new Uri(main));
            var r = c.Compile();
            Assert.False(l.Pending(), "a loopback address is blocked by the guarded fetcher");
            Assert.True(r.HasErrors);
        }
        finally { l.Stop(); }
    }

    [Fact]
    public void IncludeThroughAJunctionOutsideTheBase_IsDenied()
    {
        string outside = Path.Combine(_dir, "outside");
        string baseDir = Path.Combine(_dir, "base");
        Directory.CreateDirectory(baseDir);
        Write(Path.Combine("outside", "secret.xsd"), "<xs:element name='stolen'/>", "targetNamespace='urn:t'");
        if (!TryLinkDirectory(Path.Combine(baseDir, "link"), outside)) return;   // no link privilege: nothing to test
        string main = Write(Path.Combine("base", "main.xsd"), "<xs:include schemaLocation='link/secret.xsd'/>", "targetNamespace='urn:t'");
        var c = new XsdSchemaCompiler();
        c.Load(new Uri(main));
        var r = c.Compile();
        Assert.Contains(r.Errors, e => e.Code == "XSEC0001");
        Assert.False(r.Schemas.TryGetElement(new Xslt.XPath.Xdm.QName("urn:t", "stolen"), out _));
    }

    [Fact]
    public void DeniedIncludeError_IsRedactedByDefault()
    {
        Write(Path.Combine("secretdir-xyz", "inc.xsd"), "<xs:element name='e'/>", "targetNamespace='urn:t'");
        string main = Write(Path.Combine("base", "main.xsd"), "<xs:include schemaLocation='../secretdir-xyz/inc.xsd'/>", "targetNamespace='urn:t'");
        var c = new XsdSchemaCompiler();
        c.Load(new Uri(main));
        var r = c.Compile();
        var e = Assert.Single(r.Errors, x => x.Code == "XSEC0001");
        Assert.DoesNotContain("secretdir-xyz", e.Message);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\', '/'), e.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("[redacted]", e.Message);

        var open = new XsdSchemaCompiler { Security = new SchemaSecurityOptions { RedactPaths = false } };
        open.Load(new Uri(main));
        Assert.Contains("secretdir-xyz", open.Compile().Errors.Single(x => x.Code == "XSEC0001").Message);
    }

    [Fact]
    public void Permissive_OptsOut_AndReadsOutsideTheBase()
    {
        Write(Path.Combine("outside", "inc.xsd"), "<xs:element name='e'/>", "targetNamespace='urn:t'");
        string main = Write(Path.Combine("base", "main.xsd"), "<xs:include schemaLocation='../outside/inc.xsd'/>", "targetNamespace='urn:t'");
        var c = new XsdSchemaCompiler { Security = SchemaSecurityOptions.Permissive };
        c.Load(new Uri(main));
        var r = c.Compile();
        Assert.False(r.HasErrors, string.Join("\n", r.Diagnostics));
    }

    [Fact]
    public void DenyFileAccess_AlsoDeniesTheRootDocument()
    {
        string main = Write("main.xsd", "<xs:element name='e'/>");
        var c = new XsdSchemaCompiler { Security = new SchemaSecurityOptions { FileAccess = FileAccessMode.Deny } };
        c.Load(new Uri(main));
        Assert.Contains(c.Compile().Errors, e => e.Code == "XSEC0001");
    }
}
