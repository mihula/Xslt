namespace Xslt.Transform.Tests.Compilation;

/// <summary>Stylesheet modules selected by a fragment identifier (<c>xsl:include href="file.xml#embedded"</c>), XSLT 2.0 section 3.10.1.</summary>
public class ModuleFragmentTests
{
    private static string MainSheet(string href) =>
        T.Sheet($"<xsl:include href=\"{href}\"/><xsl:template match=\"/\"><xsl:call-template name=\"t\"/></xsl:template>");

    [Fact]
    public void IncludeSelectsTheEmbeddedModuleByXmlId()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/module.xml"] =
                $"<root xmlns:xsl=\"{T.XslNs}\"><other/><xsl:stylesheet version=\"2.0\" xml:id=\"emb\"><xsl:template name=\"t\">found</xsl:template></xsl:stylesheet></root>",
        };
        Assert.Equal("found", T.Out(MainSheet("module.xml#emb"), options: T.Resolver(files)));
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
        Assert.Equal("found", T.Out(MainSheet("module.xml#emb"), options: T.Resolver(files)));
    }

    [Fact]
    public void FragmentThatMatchesNothing_IsXTSE0165()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/module.xml"] = $"<root xmlns:xsl=\"{T.XslNs}\"><xsl:stylesheet version=\"2.0\" xml:id=\"emb\"/></root>",
        };
        Assert.Equal("XTSE0165", T.Code(MainSheet("module.xml#missing"), options: T.Resolver(files)));
    }

    [Fact]
    public void ModuleThatCannotBeRetrieved_IsXTSE0165() =>
        Assert.Equal("XTSE0165", T.Code(MainSheet("nowhere.xsl"), options: T.Resolver([])));

    [Fact]
    public void PrincipalModuleCanBeEmbeddedInTheDocumentItIsLoadedFrom_ByTheIdAttributeOfXslStylesheet()
    {
        // The runner addresses a stylesheet embedded in a source document as "source.xml#id": the id attribute of xsl:stylesheet identifies it.
        string document = $"<doc xmlns:xsl=\"{T.XslNs}\"><xsl:stylesheet version=\"2.0\" id=\"s\"><xsl:template match=\"/\">embedded</xsl:template></xsl:stylesheet></doc>";
        var transformation = T.Compile(document, baseUri: "file:///test/source.xml#s").CreateTransformation();
        transformation.InitialContextItem = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse("<doc/>").Root;
        var result = transformation.Transform();
        Assert.Equal("embedded", result.Serialize(result.Serialization with { OmitXmlDeclaration = true }));
    }
}
