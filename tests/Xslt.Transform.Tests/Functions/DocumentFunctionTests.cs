using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Functions;

public class DocumentFunctionTests
{
    private static Dictionary<string, string> Docs => new()
    {
        ["file:///test/a.xml"] = "<a><b id='x1'>one</b><b id='x2'>two</b></a>",
        ["file:///test/sub/c.xml"] = "<c>see</c>",
        ["file:///other/d.xml"] = "<d/>",
    };

    private static Action<XsltTransformation> Resolver(Dictionary<string, string> docs, List<string>? requested = null) => t =>
        t.DocumentResolver = uri =>
        {
            requested?.Add(uri);
            return docs.TryGetValue(uri, out var xml) ? XdmTreeBuilder.Load(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(xml)), uri).Root : null;
        };

    private static string Run(string body, List<string>? requested = null, string attrs = "") =>
        T.Out(T.Body(body, attrs), "<doc/>", Resolver(Docs, requested));

    [Fact]
    public void RelativeUriResolvesAgainstTheStylesheetBase() =>
        Assert.Equal("<out><a><b id=\"x1\">one</b><b id=\"x2\">two</b></a></out>", Run("<out><xsl:copy-of select=\"document('a.xml')/a\"/></out>"));

    [Fact]
    public void AbsoluteUriIsUsedAsItIs() =>
        Assert.Equal("<out><d/></out>", Run("<out><xsl:copy-of select=\"document('file:///other/d.xml')/d\"/></out>"));

    [Fact]
    public void SameUriGivesTheSameNode() =>
        Assert.Equal("true", Run("<xsl:value-of select=\"document('a.xml') is document('a.xml')\"/>"));

    [Fact]
    public void FragmentIdentifierIsStrippedBeforeFetching()
    {
        var requested = new List<string>();
        Run("<xsl:value-of select=\"count(document('a.xml#x1'))\"/>", requested);
        Assert.Equal(["file:///test/a.xml"], requested);
    }

    [Fact]
    public void FragmentIdentifierSelectsTheElementWithThatId() =>
        Assert.Equal("one", Run("<xsl:value-of select=\"document('a.xml#x1')\"/>"));

    [Fact]
    public void UnknownFragmentContributesNothing() =>
        Assert.Equal("0", Run("<xsl:value-of select=\"count(document('a.xml#nope'))\"/>"));

    [Fact]
    public void UnresolvableUriIsRecoveredFromWithAnEmptyResult() =>
        Assert.Equal("0", Run("<xsl:value-of select=\"count(document('missing.xml'))\"/>"));

    [Fact]
    public void SequenceOfUrisGivesDocumentsWithoutDuplicates() =>
        Assert.Equal("2", Run("<xsl:value-of select=\"count(document(('a.xml', 'a.xml#', 'sub/c.xml')))\"/>"));

    [Fact]
    public void NodeArgumentIsAtomizedAndResolvedAgainstItsOwnBase()
    {
        string xsl = T.Body("<xsl:value-of select=\"document(/doc/link)/c\"/>");
        string result = T.Out(xsl, "<doc xml:base='file:///test/sub/'><link>c.xml</link></doc>", Resolver(Docs));
        Assert.Equal("see", result);
    }

    [Fact]
    public void SecondArgumentSuppliesTheBase() =>
        Assert.Equal("see", T.Out(T.Body("<xsl:value-of select=\"document('c.xml', /doc/sub)\"/>"),
            "<doc><sub xml:base='file:///test/sub/'/></doc>", Resolver(Docs)));

    [Fact]
    public void EmptySecondArgumentIsATypeError() =>
        Assert.Equal("XPTY0004", T.Code(T.Body("<xsl:value-of select=\"document('a.xml', ())\"/>"), "<doc/>", Resolver(Docs)));

    [Fact]
    public void NumericUriIsATypeError() =>
        Assert.Equal("XPTY0004", T.Code(T.Body("<xsl:value-of select=\"document(12)\"/>"), "<doc/>", Resolver(Docs)));

    [Fact]
    public void XmlBaseOnTheStylesheetElementChangesTheBase() =>
        Assert.Equal("<d/>", T.Out(T.Body("<xsl:copy-of select=\"document('d.xml')\"/>", "xml:base=\"file:///other/\""), "<doc/>", Resolver(Docs)));

    [Fact]
    public void IncludedModuleResolvesAgainstItsOwnLocation()
    {
        var files = new Dictionary<string, string>
        {
            ["file:///test/inc/inc.xsl"] = T.Sheet("<xsl:template name=\"t\"><xsl:copy-of select=\"document('x.xml')\"/></xsl:template>"),
            ["file:///test/inc/x.xml"] = "<x/>",
        };
        string main = T.Sheet("<xsl:include href=\"inc/inc.xsl\"/><xsl:template match=\"/\"><out><xsl:call-template name=\"t\"/></out></xsl:template>");
        var docs = new Dictionary<string, string> { ["file:///test/inc/x.xml"] = "<x/>" };
        Assert.Equal("<out><x/></out>", T.Out(main, "<doc/>", Resolver(docs), T.Resolver(files)));
    }

    [Fact]
    public void EmptyStringIsTheStylesheetModule()
    {
        string xsl = T.Body("<xsl:value-of select=\"document('')/*/local-name()\"/>");
        var docs = new Dictionary<string, string> { ["file:///test/main.xsl"] = xsl };
        Assert.Equal("stylesheet", T.Out(xsl, "<doc/>", Resolver(docs)));
    }
}
