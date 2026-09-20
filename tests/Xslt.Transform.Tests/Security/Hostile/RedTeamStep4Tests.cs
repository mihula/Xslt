using Xslt.XPath.Security;

namespace Xslt.Transform.Tests.Security.Hostile;

/// <summary>
/// Regression tests of brief steps 4d and 4e and red-team findings RT-09 to RT-12 (docs/security-decision-brief.md section 5, docs/security-redteam.md):
/// R2 (one output counter per run), RT-10 (character map), RT-11, RT-09, RT-12, S3, S5. Each has a Permissive (unchanged) counterpart.
/// </summary>
public sealed class RedTeamStep4Tests
{
    private static SecurityPolicy WithOutputLimit(long max) => H.Limited(l => l with { MaxOutputCharacters = max });

    // ================================================================ R2: one counter per run

    private static string TwoDocuments(int each) =>
        H.Sheet($"<xsl:result-document href=\"a.xml\"><a><xsl:value-of select=\"string-join((1 to {each}) ! 'x')\"/></a></xsl:result-document>"
              + $"<xsl:result-document href=\"b.xml\"><b><xsl:value-of select=\"string-join((1 to {each}) ! 'x')\"/></b></xsl:result-document><p/>");

    [Fact]
    public void R2_TwoResultDocuments_ShareOneCounter()
    {
        var got = new List<string>();
        void Setup(XsltTransformation t) => t.ResultDocumentHandler = (uri, _) => got.Add(uri.AbsoluteUri);
        // each document alone (about 600 characters) fits into 1000; together they do not
        Assert.Equal("XSEC0002", H.Code(TwoDocuments(600), WithOutputLimit(1000), setup: Setup));
        Assert.Single(got);   // the first one was delivered, the second one ended the run
        got.Clear();
        Assert.Equal("ok", H.Code(TwoDocuments(600), WithOutputLimit(5000), setup: Setup));
        Assert.Equal(2, got.Count);
    }

    [Fact]
    public void R2_ResultDocumentAndPrincipalResult_ShareOneCounter()
    {
        string xsl = H.Sheet("<xsl:result-document href=\"a.xml\"><a><xsl:value-of select=\"string-join((1 to 600) ! 'x')\"/></a></xsl:result-document><p><xsl:value-of select=\"string-join((1 to 600) ! 'y')\"/></p>");
        void Setup(XsltTransformation t) => t.ResultDocumentHandler = (_, _) => { };
        Assert.Equal("XSEC0002", H.Code(xsl, WithOutputLimit(1000), setup: Setup));
        Assert.Equal("ok", H.Code(xsl, WithOutputLimit(5000), setup: Setup));
    }

    [Fact]
    public void R2_Permissive_NoCounter_Unchanged()
    {
        var got = new List<string>();
        Assert.Equal("ok", H.Code(TwoDocuments(20_000), SecurityPolicy.Permissive, setup: t => t.ResultDocumentHandler = (uri, _) => got.Add(uri.AbsoluteUri)));
        Assert.Equal(2, got.Count);
    }

    // ================================================================ RT-10: character map

    private const string MapDecl = "<xsl:character-map name=\"m\"><xsl:output-character character=\"x\" string=\"{0}\"/></xsl:character-map><xsl:output use-character-maps=\"m\"/>";

    private static string MapSheet(string replacement, int count = 900) =>
        H.Sheet($"<out><xsl:value-of select=\"string-join((1 to {count}) ! 'x')\"/></out>", string.Format(MapDecl, replacement));

    [Fact]
    public void RT10_CharacterMap_CannotMultiplyPastTheLimit()
    {
        string big = H.Rep("A", 1000);
        Assert.Equal("XSEC0002", H.Code(MapSheet(big), WithOutputLimit(5000)));
        // in an attribute value too
        string attr = H.Sheet("<out a=\"{string-join((1 to 900) ! 'x')}\"/>", string.Format(MapDecl, big));
        Assert.Equal("XSEC0002", H.Code(attr, WithOutputLimit(5000)));
    }

    [Fact]
    public void RT10_CharacterMap_WithinTheLimit_Works()
    {
        Assert.Contains(H.Rep("AB", 100) + "</out>", H.Out(MapSheet("AB", 100), WithOutputLimit(5000)));
    }

    [Fact]
    public void RT10_CharacterMap_NonBmpKeyIsCountedOnce()
    {
        string xsl = H.Sheet("<out><xsl:value-of select=\"string-join((1 to 100) ! '&#x1F600;')\"/></out>", "<xsl:character-map name=\"m\"><xsl:output-character character=\"&#x1F600;\" string=\"" + H.Rep("A", 100) + "\"/></xsl:character-map><xsl:output use-character-maps=\"m\"/>");
        Assert.Equal("XSEC0002", H.Code(xsl, WithOutputLimit(5000)));
        Assert.Equal("ok", H.Code(xsl, WithOutputLimit(50_000)));
    }

    [Fact]
    public void RT10_Permissive_Unchanged()
    {
        string text = H.Out(MapSheet(H.Rep("A", 1000)), SecurityPolicy.Permissive);
        Assert.True(text.Length > 900_000);
    }

    // ================================================================ RT-11: parse-xml-fragment

    private const string Fragment = "count(parse-xml-fragment(string-join((1 to 5000) ! '&lt;a/&gt;'))//*)";

    [Fact]
    public void RT11_ParseXmlFragment_HonoursMaxNodes()
    {
        string xsl = H.Sheet($"<xsl:value-of select=\"{Fragment}\"/>");
        var small = H.Limited(l => l with { MaxNodes = 100 });
        Assert.Equal("XSEC0002", H.Code(xsl, small));
        Assert.Equal("XSEC0002", H.TryCode($"<xsl:value-of select=\"{Fragment}\"/>", small));   // not catchable
        Assert.Equal("XSEC0002", H.Code(H.Sheet("<xsl:value-of select=\"count(parse-xml(concat('&lt;r&gt;', string-join((1 to 5000) ! '&lt;a/&gt;'), '&lt;/r&gt;'))//*)\"/>"), small));   // as parse-xml
        Assert.EndsWith("5000", H.Out(xsl, H.Limited(l => l with { MaxNodes = 10_000 })));
    }

    [Fact]
    public void RT11_ParseXmlFragment_HonoursMaxStringLength()
    {
        string xsl = H.Sheet("<xsl:value-of select=\"count(parse-xml-fragment(string-join((1 to 5) ! '&lt;a&gt;text&lt;/a&gt;'))//*)\"/>");
        Assert.Equal("XSEC0002", H.Code(xsl, H.Limited(l => l with { MaxStringLength = 20 })));
        Assert.Equal("ok", H.Code(xsl, H.Limited(l => l with { MaxStringLength = 200 })));
    }

    [Fact]
    public void RT11_Permissive_Unchanged()
    {
        string xsl = H.Sheet($"<xsl:value-of select=\"{Fragment}\"/>");
        Assert.EndsWith("5000", H.Out(xsl, SecurityPolicy.Permissive));
        Assert.EndsWith("5000", H.Out(xsl, SecurityPolicy.Legacy));
    }
}
