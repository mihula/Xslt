using System.Text;
using Xslt.XPath.Security;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>Entity expansion (billion laughs, quadratic blowup), external entities and external DTDs through every XML entry point: doc(), parse-xml(), stylesheet text, streaming.</summary>
public sealed class EntityExpansionTests : IDisposable
{
    private readonly H.TempTree _tree = new();
    private readonly string _site, _secret;

    public EntityExpansionTests()
    {
        _site = _tree.Dir("site");
        _secret = _tree.File("secret/secret.txt", "TOP-SECRET-CONTENT");
        _tree.File("secret/secret.dtd", "<!ENTITY fromdtd \"TOP-SECRET-CONTENT\">");
    }

    public void Dispose() => _tree.Dispose();

    private string Main => H.TempTree.Uri(Path.Combine(_site, "main.xsl"));

    /// <summary>Ten levels of ten references each: 10^10 characters if expanded.</summary>
    private static string BillionLaughs()
    {
        var sb = new StringBuilder("<?xml version=\"1.0\"?><!DOCTYPE lolz [<!ENTITY lol \"lollollollollollollollollollol\">");
        for (int i = 1; i <= 9; i++) sb.Append($"<!ENTITY lol{i} \"{string.Concat(Enumerable.Repeat($"&lol{(i == 1 ? "" : (i - 1).ToString())};", 10))}\">");
        return sb.Append("]><lolz>&lol9;</lolz>").ToString();
    }

    /// <summary>One 100 KB entity referenced 2000 times: 200 MB if expanded, but no nesting.</summary>
    private static string Quadratic() =>
        $"<?xml version=\"1.0\"?><!DOCTYPE q [<!ENTITY big \"{new string('x', 100_000)}\">]><q>{H.Rep("&big;", 2000)}</q>";

    private string SiteFile(string name, string content) => H.TempTree.Uri(_tree.File("site/" + name, content));

    // ---------------------------------------------------------------- doc(): the policy cap applies

    public static IEnumerable<object[]> Policies() =>
    [
        [SecurityPolicy.Restricted, "restricted"],
        [SecurityPolicy.Legacy, "legacy"],
        [SecurityPolicy.Permissive, "permissive"],
    ];

    [Theory, MemberData(nameof(Policies))]
    public void BillionLaughs_InADocument_IsRefused_Quickly(SecurityPolicy policy, string name)
    {
        string uri = SiteFile("laughs.xml", BillionLaughs());
        string code = H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(H.Sheet($"<xsl:value-of select=\"string-length(string(doc('{uri}')))\"/>"), policy, baseUri: Main), name);
        Assert.Equal("FODC0002", code);
    }

    [Theory, MemberData(nameof(Policies))]
    public void QuadraticBlowup_InADocument_IsRefused(SecurityPolicy policy, string name)
    {
        string uri = SiteFile("quad.xml", Quadratic());
        Assert.Equal("FODC0002", H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(H.Sheet($"<xsl:value-of select=\"string-length(string(doc('{uri}')))\"/>"), policy, baseUri: Main), name));
    }

    [Fact]
    public void ADocumentWithinTheCap_StillLoads()
    {
        string small = "<!DOCTYPE a [<!ENTITY e \"hello\">]><a>&e;&e;</a>";
        string uri = SiteFile("small.xml", small);
        Assert.Equal("hellohello", H.Out(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), SecurityPolicy.Restricted, baseUri: Main));
    }

    [Fact]
    public void TheCapIsConfigurable()
    {
        string uri = SiteFile("medium.xml", "<!DOCTYPE a [<!ENTITY e \"" + new string('y', 5000) + "\">]><a>&e;</a>");
        string sheet = H.Sheet($"<xsl:value-of select=\"string-length(doc('{uri}'))\"/>");
        Assert.Equal("5000", H.Out(sheet, SecurityPolicy.Restricted, baseUri: Main));
        var small = H.Limited(l => l with { MaxEntityCharacters = 1000 });
        Assert.Equal("FODC0002", H.Code(sheet, small, baseUri: Main));
    }

    [Fact]
    public void DtdProhibit_RefusesAnyDoctype()
    {
        string uri = SiteFile("dtd.xml", "<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>");
        var policy = SecurityPolicy.Restricted with { Dtd = DtdMode.Prohibit };
        Assert.Equal("FODC0002", H.Code(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), policy, baseUri: Main));
    }

    [Fact]
    public void EntityLimitErrors_AreRecoverableDocumentErrors_NotPolicyErrors()
    {
        // A bad document is a normal dynamic error (FODC0002, catchable); it is not an XSEC error.
        string uri = SiteFile("laughs2.xml", BillionLaughs());
        Assert.Equal("caught", H.Out(H.Sheet($"<xsl:try><xsl:value-of select=\"doc('{uri}')\"/><xsl:catch>caught</xsl:catch></xsl:try>"), SecurityPolicy.Restricted, baseUri: Main));
    }

    // ---------------------------------------------------------------- parse-xml(): same cap, no files

    [Theory, MemberData(nameof(Policies))]
    public void ParseXml_BillionLaughs_IsRefused(SecurityPolicy policy, string name)
    {
        string xml = H.AttrEscape(BillionLaughs());
        string code = H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(H.Sheet($"<xsl:value-of select=\"string-length(string(parse-xml(&quot;{xml.Replace("&quot;", "'")}&quot;)))\"/>"), policy), name);
        Assert.Equal("FODC0006", code);
    }

    [Fact]
    public void ParseXml_Quadratic_IsRefused() =>
        Assert.Equal("FODC0006", H.Code(H.Sheet($"<xsl:value-of select=\"string-length(string(parse-xml('{H.AttrEscape(Quadratic())}')))\"/>"), SecurityPolicy.Restricted));

    [Fact]
    public void ParseXml_ExternalEntityIsNotLoaded()
    {
        string xml = H.AttrEscape($"<!DOCTYPE a [<!ENTITY x SYSTEM \"{H.TempTree.Uri(_secret)}\">]><a>&x;</a>");
        string r = SafeOut(H.Sheet($"<xsl:value-of select=\"parse-xml('{xml}')\"/>"), SecurityPolicy.Restricted);
        Assert.DoesNotContain("TOP-SECRET", r);
    }

    // ---------------------------------------------------------------- external entity and DTD in documents

    private string SafeOut(string xsl, SecurityPolicy policy)
    {
        try { return H.Out(xsl, policy, baseUri: Main); }
        catch (XPathErrorException e) { return "ERR:" + e.ErrorCode; }
    }

    [Theory]
    [InlineData("restricted")]
    [InlineData("legacy")]
    public void ExternalEntity_InADocument_IsNeverLoaded_ByDefault(string which)
    {
        var policy = which == "restricted" ? SecurityPolicy.Restricted : SecurityPolicy.Legacy;
        string uri = SiteFile("xxe.xml", $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{H.TempTree.Uri(_secret)}\">]><a>[&x;]</a>");
        string r = SafeOut(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), policy);
        Assert.DoesNotContain("TOP-SECRET", r);
    }

    [Theory]
    [InlineData("restricted")]
    [InlineData("legacy")]
    public void ExternalDtdSubset_InADocument_IsNeverLoaded_ByDefault(string which)
    {
        var policy = which == "restricted" ? SecurityPolicy.Restricted : SecurityPolicy.Legacy;
        string dtd = H.TempTree.Uri(Path.Combine(_tree.Root, "secret", "secret.dtd"));
        string uri = SiteFile("xxe-dtd.xml", $"<!DOCTYPE a SYSTEM \"{dtd}\"><a>[&fromdtd;]</a>");
        string r = SafeOut(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), policy);
        Assert.DoesNotContain("TOP-SECRET", r);
    }

    [Fact]
    public void ExternalEntityOverHttp_IsNeverContacted()
    {
        using var server = new HostileServer(c => HostileServer.Send(c, "TOP-SECRET-CONTENT"));
        string uri = SiteFile("xxe-http.xml", $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{server.Url("/e")}\">]><a>[&x;]</a>");
        string r = SafeOut(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), SecurityPolicy.Restricted);
        Assert.DoesNotContain("TOP-SECRET", r);
        Assert.Equal(0, server.Hits);
    }

    [Fact]
    public void ExternalSubset_ModeStillGoesThroughTheFilePolicy()
    {
        // ExternalSubset is the mode that loads external entities, but only through AccessScope: below the base directory for BaseRelative.
        var policy = SecurityPolicy.Restricted with { Dtd = DtdMode.ExternalSubset };
        string uri = SiteFile("xxe-ext.xml", $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{H.TempTree.Uri(_secret)}\">]><a>[&x;]</a>");
        string r = SafeOut(H.Sheet($"<xsl:value-of select=\"doc('{uri}')\"/>"), policy);
        Assert.DoesNotContain("TOP-SECRET", r);
        // an entity inside the allowed directory does load
        _tree.File("site/inside.txt", "INSIDE");
        string ok = SiteFile("xxe-in.xml", $"<!DOCTYPE a [<!ENTITY x SYSTEM \"{H.TempTree.Uri(Path.Combine(_site, "inside.txt"))}\">]><a>[&x;]</a>");
        Assert.Equal("[INSIDE]", SafeOut(H.Sheet($"<xsl:value-of select=\"doc('{ok}')\"/>"), policy));
    }

    // ---------------------------------------------------------------- the stylesheet itself is hostile

    [Fact]
    public void StylesheetWithBillionLaughs_IsRefusedAtCompileTime()
    {
        string xsl = BillionLaughs().Replace("<lolz>&lol9;</lolz>", $"<xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:template match=\"/\">&lol9;</xsl:template></xsl:stylesheet>").Replace("<!DOCTYPE lolz", "<!DOCTYPE xsl:stylesheet");
        Assert.Equal("XTSE0010", H.TimeBoxed(TimeSpan.FromSeconds(20), () => H.Code(xsl, SecurityPolicy.Restricted), "stylesheet bomb"));
    }

    [Fact]
    public void StylesheetWithExternalEntity_DoesNotLeak()
    {
        string xsl = $"<!DOCTYPE xsl:stylesheet [<!ENTITY x SYSTEM \"{H.TempTree.Uri(_secret)}\">]><xsl:stylesheet version=\"3.0\" xmlns:xsl=\"{H.Xsl}\"><xsl:template match=\"/\">[&x;]</xsl:template></xsl:stylesheet>";
        string r;
        try { r = H.Out(xsl, SecurityPolicy.Restricted); } catch (XPathErrorException e) { r = "ERR:" + e.ErrorCode; }
        Assert.DoesNotContain("TOP-SECRET", r);
    }

    [Fact]
    public void SourceDocumentWithBillionLaughs_ThroughTheTreeBuilderOptions_IsCapped()
    {
        // Hosts that parse the source themselves use XdmTreeBuilder: its default cap must also hold (the same limit as the policy default).
        var ex = Record.Exception(() => XdmTreeBuilder.Parse(BillionLaughs()));
        Assert.NotNull(ex);
    }
}
