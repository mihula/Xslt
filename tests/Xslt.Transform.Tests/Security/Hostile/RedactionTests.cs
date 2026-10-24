using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>Error redaction: the texts that leave the engine must not carry absolute host paths under Restricted (RedactPaths); without it they do (documented).</summary>
public sealed class RedactionTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site;

    public RedactionTests()
    {
        _site = _tree.Dir("site");
        _tree.File("secret/secret.xml", "<d/>");
    }

    public void Dispose() => _tree.Dispose();

    private string MainUri => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));

    private string Message(string xsl, SecurityPolicy policy, string baseUri)
    {
        try { H.Out(xsl, policy, baseUri: baseUri); return "NO ERROR"; }
        catch (XPathErrorException e) { return e.ErrorCode + ": " + e.Message; }
    }

    private void AssertNoHostPath(string text)
    {
        string marker = Path.GetFileName(_tree.Root);   // the unique directory name
        Assert.DoesNotContain(marker, text);
        Assert.DoesNotContain(Path.GetTempPath().TrimEnd('\\', '/'), text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(Environment.UserName, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AccessDenied_NamesNoHostPath()
    {
        string secret = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.xml"));
        string m = Message(H.Sheet($"<xsl:value-of select=\"doc('{secret}')\"/>"), SecurityPolicy.Restricted, MainUri);
        Assert.StartsWith("XSEC0001", m);
        AssertNoHostPath(m);
    }

    [Fact]
    public void MissingDocument_NamesNoHostPath()
    {
        string missing = H.TempTree.Uri(Path.Combine(_site, "missing.xml"));
        string m = Message(H.Sheet($"<xsl:value-of select=\"doc('{missing}')\"/>"), SecurityPolicy.Restricted, MainUri);
        Assert.StartsWith("FODC0002", m);
        AssertNoHostPath(m);
    }

    [Fact]
    public void UnparsedText_Errors_NameNoHostPath()
    {
        string missing = H.TempTree.Uri(Path.Combine(_site, "missing.txt"));
        string m = Message(H.Sheet($"<xsl:value-of select=\"unparsed-text('{missing}')\"/>"), SecurityPolicy.Restricted, MainUri);
        AssertNoHostPath(m);
        string outside = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.xml"));
        AssertNoHostPath(Message(H.Sheet($"<xsl:value-of select=\"json-doc('{outside}')\"/>"), SecurityPolicy.Restricted, MainUri));
    }

    [Fact]
    public void StaticErrors_NameNoHostPath()
    {
        string missing = H.TempTree.Uri(Path.Combine(_site, "nothing.xsl"));
        string sheet = $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:include href=\"{missing}\"/></xsl:stylesheet>";
        string m = Message(sheet, SecurityPolicy.Restricted, MainUri);
        Assert.StartsWith("XTSE", m);
        AssertNoHostPath(m);
        string outside = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "inc.xsl"));
        AssertNoHostPath(Message($"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:import href=\"{outside}\"/></xsl:stylesheet>", SecurityPolicy.Restricted, MainUri));
    }

    [Fact]
    public void XslMessage_WithAPath_IsRedactedBeforeTheHandler()
    {
        var seen = new List<string>();
        string body = $"<xsl:message select=\"'reading {H.TempTree.Uri(Path.Combine(_site, "x.xml"))} and {_site.Replace("\\", "/")}/y.xml now'\"/>";
        H.Out(H.Sheet(body), SecurityPolicy.Restricted, baseUri: MainUri, setup: t => t.MessageHandler = seen.Add);
        Assert.Single(seen);
        AssertNoHostPath(seen[0]);
        Assert.Contains("[redacted]", seen[0]);
    }

    [Fact]
    public void WithoutRedaction_TheTextsKeepThePath()
    {
        // documents the switch: Legacy and Permissive do not redact
        string missing = H.TempTree.Uri(Path.Combine(_site, "missing.xml"));
        string m = Message(H.Sheet($"<xsl:value-of select=\"doc('{missing}')\"/>"), SecurityPolicy.Legacy, MainUri);
        Assert.Contains("missing.xml", m);
        var seen = new List<string>();
        H.Out(H.Sheet($"<xsl:message select=\"'{missing}'\"/>"), SecurityPolicy.Permissive, baseUri: MainUri, setup: t => t.MessageHandler = seen.Add);
        Assert.Contains(Path.GetFileName(_tree.Root), seen[0]);
    }

    [Fact]
    public void RedactionKeepsTheErrorCode()
    {
        Assert.StartsWith("FODC0002", Message(H.Sheet($"<xsl:value-of select=\"doc('{H.TempTree.Uri(Path.Combine(_site, "none.xml"))}')\"/>"), SecurityPolicy.Restricted, MainUri));
    }

    [Fact]
    public void ErrorsDoNotRevealThePolicyInternals()
    {
        string secret = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.xml"));
        string m = Message(H.Sheet($"<xsl:value-of select=\"doc('{secret}')\"/>"), SecurityPolicy.Restricted, MainUri);
        // the allowed roots are the base directories: their names must not be listed in the text
        Assert.DoesNotContain("allowed", m.Replace("Access denied", ""), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_site, m, StringComparison.OrdinalIgnoreCase);
    }
}
