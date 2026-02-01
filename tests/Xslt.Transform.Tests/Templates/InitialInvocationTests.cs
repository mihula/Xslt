using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Templates;

public class InitialInvocationTests
{
    private static INode Doc(string xml) => XdmTreeBuilder.Parse(xml).Root;

    [Fact]
    public void InitialMatchSelection_AppliesTemplatesToTheSelectedItemsInTheInitialMode()
    {
        var xsl = T.Sheet("<xsl:template match='b' mode='m'>[<xsl:value-of select='.'/>]</xsl:template>");
        var root = Doc("<a><b>1</b><b>2</b><c>3</c></a>");
        var a = root.Children.First();
        var selection = new ArraySequence(a.Children.Where(c => c.Name.Local == "b").Cast<IItem>().ToArray());
        var result = T.Out(xsl, "<x/>", t =>
        {
            t.InitialMode = new QName("", "m");
            t.InitialMatchSelection = selection;
        });
        Assert.Equal("[1][2]", result);
    }

    [Fact]
    public void InitialMode_UnnamedSpellingsSelectTheDefaultMode()
    {
        var xsl = T.Sheet("<xsl:template match='/'>default</xsl:template>");
        Assert.Equal("default", T.Out(xsl, setup: t => t.InitialMode = new QName("", "#unnamed")));
        Assert.Equal("default", T.Out(xsl, setup: t => t.InitialMode = new QName("", "#default")));
    }

    [Fact]
    public void InitialMode_NotNamedByAnyTemplate_IsXTDE0045()
    {
        var xsl = T.Sheet("<xsl:template match='/' mode='#all'>x</xsl:template>");
        Assert.Equal("XTDE0045", T.Code(xsl, setup: t => t.InitialMode = new QName("", "m")));
    }

    [Fact]
    public void TemplateParameters_ReachTheInitialTemplate()
    {
        var xsl = T.Sheet("<xsl:template name='go'><xsl:param name='p'/>p=<xsl:value-of select='$p'/></xsl:template>");
        var result = T.Out(xsl, setup: t =>
        {
            t.InitialTemplate = new QName("", "go");
            t.TemplateParameters[new QName("", "p")] = XsString.Of("42");
        });
        Assert.Equal("p=42", result);
    }

    [Fact]
    public void TemplateParameters_ReachTheInitialModeTemplates()
    {
        var xsl = T.Sheet("<xsl:template match='/'><xsl:param name='p'/>p=<xsl:value-of select='$p'/></xsl:template>");
        var result = T.Out(xsl, setup: t => t.TemplateParameters[new QName("", "p")] = XsString.Of("7"));
        Assert.Equal("p=7", result);
    }

    [Fact]
    public void CollectionResolver_FeedsCollection()
    {
        var xsl = T.Body("<xsl:value-of select='count(collection(\"urn:c\"))'/>");
        var members = new ArraySequence([Doc("<a/>"), Doc("<b/>")]);
        string? asked = null;
        var result = T.Out(xsl, setup: t => t.CollectionResolver = uri => { asked = uri; return members; });
        Assert.Equal("2", result);
        Assert.Equal("urn:c", asked);
    }
}
