namespace Xslt.Transform.Tests.Compilation;

/// <summary>Stylesheet modules selected by a fragment identifier (<c>xsl:include href="file.xml#embedded"</c>), XSLT 2.0 section 3.10.1.</summary>
public class ModuleFragmentTests
{
    private static string Main(string href) =>
        T.Sheet($"<xsl:include href=\"{href}\"/><xsl:template match=\"/\"><xsl:call-template name=\"t\"/></xsl:template>");

    [Fact]
    public void IncludeSelectsTheEmbeddedModuleByXmlId()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/module.xml"] =
                $"<root xmlns:xsl=\"{T.XslNs}\"><other/><xsl:stylesheet version=\"2.0\" xml:id=\"emb\"><xsl:template name=\"t\">found</xsl:template></xsl:stylesheet></root>",
        };
        Assert.Equal("found", T.Out(Main("module.xml#emb"), options: T.Resolver(files)));
    }

    [Fact]
    public void IncludeSelectsTheEmbeddedModuleByAnIdDeclaredInTheInternalSubset()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/module.xml"] =
                "<!DOCTYPE root [<!ATTLIST xsl:stylesheet id ID #REQUIRED>]>" +
                $"<root xmlns:xsl=\"{T.XslNs}\"><xsl:stylesheet version=\"2.0\" id=\"emb\"><xsl:template name=\"t\">found</xsl:template></xsl:stylesheet></root>",
        };
        Assert.Equal("found", T.Out(Main("module.xml#emb"), options: T.Resolver(files)));
    }

    [Fact]
    public void FragmentThatMatchesNothing_IsXTSE0165()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/module.xml"] = $"<root xmlns:xsl=\"{T.XslNs}\"><xsl:stylesheet version=\"2.0\" xml:id=\"emb\"/></root>",
        };
        Assert.Equal("XTSE0165", T.Code(Main("module.xml#missing"), options: T.Resolver(files)));
    }

    [Fact]
    public void ModuleThatCannotBeRetrieved_IsXTSE0165() =>
        Assert.Equal("XTSE0165", T.Code(Main("nowhere.xsl"), options: T.Resolver([])));
}
