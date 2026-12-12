using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// The <c>*-available</c> functions answer false only for a refused access (<c>XSEC0001</c>); every other XSEC error aborts inside them and no <c>xsl:try</c> catches it.
/// Reserved DOS device names are refused by name for reading and writing on Windows, whatever the extension, trailing dots or spaces, directory, or policy preset.
/// </summary>
public sealed class AvailableFunctionsAndDeviceNameTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site;

    public AvailableFunctionsAndDeviceNameTests()
    {
        _site = _tree.Dir("site");
        _tree.File("site/data.xml", "<d>site</d>");
        _tree.File("site/data.txt", "site text");
        _tree.File("secret/secret.xml", "<d>secret</d>");
        _tree.File("secret/secret.txt", "secret text");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));
    private string Site(string rel) => H.TempTree.Uri(_site + Path.DirectorySeparatorChar) + rel;
    private string Secret(string rel) => H.TempTree.Uri(Path.Combine(_tree.Root, "secret", rel));

    private string Run(string body, SecurityPolicy? policy = null)
    {
        try { return H.TimeBoxed(TimeSpan.FromSeconds(15), () => H.Out(H.Sheet(body), policy ?? SecurityPolicy.Restricted, baseUri: Main), body); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    private string Try(string body, SecurityPolicy? policy = null)
    {
        try { return H.TimeBoxed(TimeSpan.FromSeconds(15), () => H.Out(H.Sheet($"<xsl:try>{body}<xsl:catch>caught</xsl:catch></xsl:try>"), policy ?? SecurityPolicy.Restricted, baseUri: Main), body); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    // ---------------------------------------------------------------- *-available

    [Fact]
    public void Denial_AnswersFalse_InEveryFunction()
    {
        foreach (var fn in new[] { "doc-available", "unparsed-text-available", "stream-available" })
        {
            string target = fn == "unparsed-text-available" ? "secret.txt" : "secret.xml";
            Assert.Equal("false", Run($"<xsl:value-of select=\"{fn}('{Secret(target)}')\"/>"));
            Assert.Equal("false", Run($"<xsl:value-of select=\"{fn}('../secret/{target}')\"/>"));
            Assert.Equal("false", Run($"<xsl:value-of select=\"{fn}('{Site("missing.xml")}')\"/>"));   // the same answer as for a missing resource: no oracle
            Assert.Equal("none", Run($"<xsl:value-of select=\"if ({fn}('{Secret(target)}')) then 'read' else 'none'\"/>"));
            Assert.Equal("false", Try($"<xsl:value-of select=\"{fn}('{Secret(target)}')\"/>"));
        }
    }

    [Fact]
    public void Allowed_AnswersTrue()
    {
        Assert.Equal("true true true", Run($"<xsl:value-of select=\"doc-available('{Site("data.xml")}'), unparsed-text-available('{Site("data.txt")}'), stream-available('{Site("data.xml")}')\"/>"));
    }

    [Theory]
    [InlineData("doc-available('{0}')", "data.xml")]
    [InlineData("unparsed-text-available('{0}')", "data.txt")]
    [InlineData("stream-available('{0}')", "data.xml")]
    public void ALimit_AbortsInsideTheFunction_AndNoTryCatchesIt(string call, string file)
    {
        var policy = H.Limited(l => l with { MaxDocumentBytes = 3 });
        string expr = string.Format(call, Site(file));
        Assert.Equal("ERR:XSEC0002", Run($"<xsl:value-of select=\"{expr}\"/>", policy));
        Assert.Equal("ERR:XSEC0002", Try($"<xsl:value-of select=\"{expr}\"/>", policy));
    }

    [Theory]
    [InlineData("doc-available('{0}')")]
    [InlineData("unparsed-text-available('{0}')")]
    [InlineData("stream-available('{0}')")]
    public void Cancellation_AbortsInsideTheFunction(string call)
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        string xsl = H.Sheet($"<xsl:try><xsl:value-of select=\"{string.Format(call, Site(call.StartsWith("unparsed") ? "data.txt" : "data.xml"))}\"/><xsl:catch>caught</xsl:catch></xsl:try>");
        Assert.Equal("XSEC0004", H.Code(xsl, SecurityPolicy.Restricted, baseUri: Main, token: cts.Token));
    }

    // ---------------------------------------------------------------- reserved device names (Windows)

    private static readonly string[] Names =
    [
        "CON", "PRN", "AUX", "NUL", "COM0", "COM1", "COM9", "LPT0", "LPT1", "LPT9", "CONIN$", "CONOUT$",
        "con", "Nul", "cOm3", "LpT5", "NUL.txt", "con.xml", "AUX.tar.gz", "COM1.txt", "NUL.", "NUL..", "NUL ", "NUL .txt", "NUL. ", "CON .", "CONIN$.txt", "COM¹", "LPT².txt",
    ];

    private static IEnumerable<string> NamesInSite(string dirPrefix) => Names.Select(n => dirPrefix + Uri.EscapeDataString(n));

    [WindowsFact]
    public void ReservedNames_AreRefusedForReading_InEveryReader_UnderEveryPreset()
    {
        foreach (var policy in new[] { SecurityPolicy.Restricted, SecurityPolicy.Legacy, SecurityPolicy.Permissive })
            foreach (var uri in NamesInSite(Site("")).Concat(NamesInSite(Site("sub/"))).Concat(Names.Select(n => Site("sub/../" + Uri.EscapeDataString(n)))))
            {
                Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"doc('{uri}')\"/>", policy));
                Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"unparsed-text('{uri}')\"/>", policy));
                Assert.Equal("false false false", Run($"<xsl:value-of select=\"doc-available('{uri}'), unparsed-text-available('{uri}'), stream-available('{uri}')\"/>", policy));
            }
    }

    [WindowsFact]
    public void ReservedNames_InADirectorySegment_AreRefused()
    {
        foreach (var policy in new[] { SecurityPolicy.Restricted, SecurityPolicy.Permissive })
            foreach (var dir in new[] { "NUL", "con", "AUX.d", "COM1" })
                Assert.Equal("ERR:XSEC0001", Run($"<xsl:value-of select=\"doc('{Site(dir + "/x.xml")}')\"/>", policy));
    }

    [WindowsFact]
    public void ReservedNames_AreRefusedForWriting_UnderEveryPreset()
    {
        foreach (var policy in new[] { SecurityPolicy.Restricted with { Write = new UriPolicy { Files = FileAccessMode.Deny, BaseDirectories = [_site] } }, SecurityPolicy.Legacy, SecurityPolicy.Permissive })
            foreach (var name in new[] { "NUL", "nul.txt", "CON", "aux.xml", "COM1", "LPT9.log", "CONOUT$", "NUL.", "NUL ", "sub/PRN.xml", "sub/NUL.txt" })
            {
                string code;
                try
                {
                    H.Out(H.Sheet($"<xsl:result-document href=\"{name}\"><out/></xsl:result-document>"), policy, baseUri: Main, setup: t => t.BaseOutputUri = new Uri(Path.Combine(_site, "out.xml")));
                    code = "ok";
                }
                catch (XPathErrorException e) { code = e.ErrorCode; }
                Assert.Equal("XSEC0001", code);
            }
        Assert.False(File.Exists(Path.Combine(_site, "sub", "NUL.txt")));
    }

    [WindowsFact]
    public void NamesThatOnlyContainADeviceName_AreNotRefused()
    {
        _tree.File("site/console.xml", "<d>c</d>");
        _tree.File("site/nul1.xml", "<d>n</d>");
        _tree.File("site/COM10.xml", "<d>c10</d>");
        _tree.File("site/.nul", "<d>dot</d>");
        foreach (var name in new[] { "console.xml", "nul1.xml", "COM10.xml", ".nul" })
            Assert.Equal(name == "console.xml" ? "c" : name == "nul1.xml" ? "n" : name == "COM10.xml" ? "c10" : "dot", Run($"<xsl:value-of select=\"doc('{Site(name)}')\"/>"));
    }
}
