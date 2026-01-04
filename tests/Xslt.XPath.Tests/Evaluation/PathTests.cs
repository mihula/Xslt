using Xslt.XPath.Parsing;

namespace Xslt.XPath.Tests.Evaluation;

public class PathTests
{
    // Doc: <root><a id="1">x</a><a id="2">y</a><b><a id="3">z</a><c/></b>tail</root>

    [Theory]
    [InlineData("count(/root/a)", "2")]
    [InlineData("count(//a)", "3")]
    [InlineData("/root/a/@id", "1 2")]
    [InlineData("//a[2]", "y")]
    [InlineData("(//a)[2]", "y")]
    [InlineData("(//a)[last()]", "z")]
    [InlineData("//a[last()]", "y z")]
    [InlineData("/root/text()", "tail")]
    [InlineData("string(/root)", "xyztail")]
    [InlineData("count(/root/node())", "4")]
    [InlineData("count(//node())", "10")]
    [InlineData("count(//text())", "4")]
    [InlineData("count(//*)", "6")]
    [InlineData("count(/descendant-or-self::node())", "11")]
    [InlineData("count(//@id)", "3")]
    [InlineData("count(//a/@*)", "3")]
    [InlineData("/root/*/name()", "a a b")]
    [InlineData("/root/b/*/name()", "a c")]
    [InlineData("/*/name()", "root")]
    [InlineData("/root/a/string()", "x y")]
    [InlineData("count(/root/a/1)", "2")]
    [InlineData("/root/a/(1 + 1)", "2 2")]
    [InlineData("count(/)", "1")]
    [InlineData("count(//a/self::a)", "3")]
    [InlineData("count(/descendant::c)", "1")]
    [InlineData("count(//*[local-name() = 'c'])", "1")]
    [InlineData("count(/root/descendant::a)", "3")]
    [InlineData("/root/descendant-or-self::*[1]/name()", "root")]
    public void BasicPaths(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("/root/*[position() = 2]", "y")]
    [InlineData("/root/*[last()]/name()", "b")]
    [InlineData("/root/*[last() - 1]", "y")]
    [InlineData("count(/root/*[position() < 3])", "2")]
    [InlineData("/root/a[@id > 1]", "y")]
    [InlineData("/root/a[. = 'y']/@id", "2")]
    [InlineData("/root/*[self::a][2]", "y")]
    [InlineData("/root/a[position() = last()]", "y")]
    [InlineData("count(//a[not(@id = '1')])", "2")]
    [InlineData("/root/a[@id][2]", "y")]
    [InlineData("/root/a[@id = '1' or @id = '3']/@id", "1")]
    [InlineData("//a[@id = '3']/../c/name()", "c")]
    [InlineData("/root/a[1]/following-sibling::*/name()", "a b")]
    [InlineData("/root/a[1]/following-sibling::*[1]/@id", "2")]
    [InlineData("/root/b/preceding-sibling::*[1]/@id", "2")]
    [InlineData("/root/b/preceding-sibling::a/@id", "1 2")]
    [InlineData("//a[@id = '2']/preceding-sibling::a/@id", "1")]
    [InlineData("//a[@id = '1']/following::a/@id", "2 3")]
    [InlineData("//a[@id = '1']/following::*[1]/@id", "2")]
    public void PredicatesAndSiblingAxes(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("//a[@id = '3']/ancestor::*/name()", "root b")]
    [InlineData("//a[@id = '3']/ancestor::*[1]/name()", "b")]
    [InlineData("//a[@id = '3']/ancestor::*[last()]/name()", "root")]
    [InlineData("//a[@id = '3']/ancestor::*[2]/name()", "root")]
    [InlineData("//a[@id = '3']/ancestor-or-self::*/name()", "root b a")]
    [InlineData("//c/preceding::a", "x y z")]
    [InlineData("//c/preceding::a[1]", "z")]
    [InlineData("//c/preceding::a[last()]", "x")]
    [InlineData("//c/preceding::*[1]/@id", "3")]
    [InlineData("//c/preceding-sibling::*[1]/@id", "3")]
    [InlineData("//c/parent::b/name()", "b")]
    [InlineData("/root/b/c/../a", "z")]
    [InlineData("//a/@id/../string()", "x y z")]
    [InlineData("count(//a/@id/..)", "3")]
    [InlineData("count(/root/a/../a)", "2")]
    [InlineData("count(/root/a/parent::*)", "1")]
    [InlineData("count(//a/ancestor::*)", "2")]
    [InlineData("count(//a/ancestor-or-self::*)", "5")]
    [InlineData("count(/root/b/ancestor::*[1]/*)", "3")]
    public void ReverseAxes(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("(10,20,30)[2]", "20")]
    [InlineData("count((10,20,30)[0])", "0")]
    [InlineData("count((10,20,30)[4])", "0")]
    [InlineData("count((10,20,30)[1.5])", "0")]
    [InlineData("(10,20,30)[2.0]", "20")]
    [InlineData("(10,20,30)[2e0]", "20")]
    [InlineData("count((10,20,30)[()])", "0")]
    [InlineData("(10,20,30)[true()]", "10 20 30")]
    [InlineData("count((10,20,30)[false()])", "0")]
    [InlineData("(10,20,30)[last()]", "30")]
    [InlineData("(10,20,30)[position() > 1]", "20 30")]
    [InlineData("(10,20,30)[. > 15]", "20 30")]
    [InlineData("(1 to 10)[. mod 2 = 0]", "2 4 6 8 10")]
    [InlineData("(1 to 10)[position() = (2,4)]", "2 4")]
    [InlineData("(1 to 10)[. > 3][2]", "5")]
    [InlineData("(1 to 10)[. > 3][last()]", "10")]
    [InlineData("(1 to 10)[. > 3][position() = last()]", "10")]
    [InlineData("('a','b')[. = 'b']", "b")]
    [InlineData("(1,2,3)[-1]", "")]
    [InlineData("('x')[1][1][1]", "x")]
    [InlineData("count((1,2,3)[. > 1][. > 2][. > 3])", "0")]
    [InlineData("(1 to 5)[. = last()]", "5")]
    [InlineData("(/root/a)[2]/@id", "2")]
    [InlineData("(/root/a, /root/b)[last()]/name()", "b")]
    public void PositionalPredicates(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("(10,20,30)[(1,2)]", "FORG0006")]
    [InlineData("(10,20,30)['a','b']", "FORG0006")]
    public void PredicateErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    [Theory]
    [InlineData("count(/root/a | /root/b)", "3")]
    [InlineData("(/root/b | /root/a)/name()", "a a b")]
    [InlineData("count(/root/a | /root/a)", "2")]
    [InlineData("count(//a intersect /root/a)", "2")]
    [InlineData("count(//a except /root/a)", "1")]
    [InlineData("(//a except /root/a)/@id", "3")]
    [InlineData("(/root/b | /root/a[1])/name()", "a b")]
    [InlineData("count(() | /root)", "1")]
    [InlineData("count(/root/a intersect /root/b)", "0")]
    [InlineData("count(/root/* except /root/a[1])", "2")]
    [InlineData("(//c | //a[@id='3'] | /root/a[1])/name()", "a a c")]
    [InlineData("count(//a | //b | //c | /root)", "6")]
    public void SetOperations(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, X.Doc));

    [Theory]
    [InlineData("1 | 2", "XPTY0004")]
    [InlineData("/root intersect 1", "XPTY0004")]
    [InlineData("1/a", "XPTY0019")]
    [InlineData("/root/a/string()/b", "XPTY0019")]
    [InlineData("/root/a/(@id, 1)", "XPTY0018")]
    [InlineData("/root/a/(1, @id)", "XPTY0018")]
    public void PathTypeErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath, X.Doc));

    [Fact]
    public void RootedPathFromDeepContextNode()
    {
        Assert.Equal("root", X.At(X.Doc, "//c", "/*/name()"));
    }

    [Fact]
    public void DescendantShortcutKeepsPositionalSemantics()
    {
        // //a[1] is /descendant-or-self::node()/a[1]: first a child of every parent
        Assert.Equal("x z", X.S("//a[1]", X.Doc));
        Assert.Equal("x z", X.S("//a[position() = 1]", X.Doc));
        Assert.Equal("x y z", X.S("//a", X.Doc));
    }

    [Theory]
    [InlineData("count(/r/comment())", "1")]
    [InlineData("name(/r/processing-instruction())", "t")]
    [InlineData("string(/r/processing-instruction('t'))", "d")]
    [InlineData("string(/r/comment())", "c")]
    [InlineData("count(/r/node())", "3")]
    [InlineData("count(/r/processing-instruction('x'))", "0")]
    [InlineData("count(/r/processing-instruction(t))", "1")]
    [InlineData("count(/r//comment() | /r//text())", "1")]
    [InlineData("count(/r/element())", "1")]
    [InlineData("count(/r/element(a))", "1")]
    [InlineData("count(/r/element(b))", "0")]
    [InlineData("count(/r/a/@x)", "1")]
    [InlineData("count(/r/a/attribute(x))", "1")]
    [InlineData("count(/r/a/attribute(*))", "1")]
    public void KindTests(string xpath, string expected) =>
        Assert.Equal(expected, X.S(xpath, "<r><!--c--><?t d?><a x='1'/></r>"));

    private static StaticNamespaces Ns() => new StaticNamespaces().Add("p", "urn:p");
    private const string NsDoc = "<p:r xmlns:p=\"urn:p\"><p:a/><a/><q xmlns=\"urn:d\"/></p:r>";

    [Theory]
    [InlineData("count(/p:r/p:a)", "1")]
    [InlineData("count(/p:r/*)", "3")]
    [InlineData("count(/p:r/*:a)", "2")]
    [InlineData("count(/p:r/p:*)", "1")]
    [InlineData("count(/p:r/a)", "1")]
    [InlineData("count(/p:r/*[namespace-uri() = 'urn:p'])", "1")]
    [InlineData("name(/p:r)", "p:r")]
    [InlineData("local-name(/p:r)", "r")]
    [InlineData("namespace-uri(/p:r)", "urn:p")]
    [InlineData("namespace-uri(/p:r/a)", "")]
    [InlineData("count(/p:r/element(p:a))", "1")]
    [InlineData("count(/*:r/*:q)", "1")]
    [InlineData("count(/p:r/*:q/self::*)", "1")]
    public void NamespaceTests(string xpath, string expected) => Assert.Equal(expected, X.S(xpath, NsDoc, Ns()));

    [Fact]
    public void DefaultElementNamespaceAppliesToNameTests()
    {
        var ns = new StaticNamespaces { DefaultElementNamespace = "urn:d" };
        Assert.Equal("1", X.S("count(/*/q)", NsDoc, ns));
        Assert.Equal("0", X.S("count(/*/a)", NsDoc, ns));
    }

    [Fact]
    public void LargeDocumentPathsAreOrderedAndDistinct()
    {
        var sb = new System.Text.StringBuilder("<r>");
        for (int i = 0; i < 200; i++) sb.Append("<g><i>").Append(i).Append("</i><i>").Append(i).Append("</i></g>");
        sb.Append("</r>");
        var xml = sb.ToString();
        Assert.Equal("400", X.S("count(//i)", xml));
        Assert.Equal("200", X.S("count(//i/..)", xml));
        Assert.Equal("1", X.S("count(//i/ancestor::r)", xml));
        Assert.Equal("199", X.S("(//g)[last()]/i[1]", xml));
        Assert.Equal("0 0 1 1", X.S("(//i)[position() <= 4]", xml));
    }
}
