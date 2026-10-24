using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Xdm;

public class StandaloneRootTests
{
    private static readonly XdmTreeBuilderOptions Standalone = new() { StandaloneRoot = true };

    private static INode Element(string xml)
    {
        var doc = XdmTreeBuilder.Parse(xml);
        var b = new XdmTreeBuilder(null, Standalone);
        Copy(b, doc.Root.Children.First());
        return b.Complete().Root;
    }

    private static void Copy(XdmTreeBuilder b, INode n)
    {
        switch (n.Kind)
        {
            case NodeKind.Element:
                b.StartElement(n.Name);
                foreach (var a in n.Attributes) b.Attribute(a.Name, a.StringValue);
                foreach (var c in n.Children) Copy(b, c);
                b.EndElement();
                break;
            case NodeKind.Text: b.Text(n.StringValue); break;
        }
    }

    private static string Capture(Action a)
    {
        try { a(); } catch (XPathDynamicException ex) { return ex.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void ElementRoot_HasNoParent_AndIsItsOwnRoot()
    {
        var e = Element("<bbb><c x='1'>t</c></bbb>");
        Assert.Equal(NodeKind.Element, e.Kind);
        Assert.Null(e.Parent);
        Assert.True(((XdmNode)e).Root.IsSameNode(e));
        Assert.Equal("t", e.StringValue);
    }

    [Fact]
    public void RootFunction_ReturnsTheElement()
    {
        var e = Element("<bbb><c/></bbb>");
        Assert.True(((INode)XPathEvaluator.Evaluate("root()", e)[0]).IsSameNode(e));
        Assert.True(((INode)XPathEvaluator.Evaluate("root(c)", e)[0]).IsSameNode(e));
    }

    [Fact]
    public void RootedPath_RaisesXPDY0050()
    {
        var e = Element("<bbb><c/></bbb>");
        Assert.Equal("XPDY0050", Capture(() => XPathEvaluator.Evaluate("/", e)));
        Assert.Equal("XPDY0050", Capture(() => XPathEvaluator.Evaluate("/bbb", e)));
        Assert.Equal("XPDY0050", Capture(() => XPathEvaluator.Evaluate("c/(/)", e)));
    }

    [Fact]
    public void Axes_RespectParentlessRoot()
    {
        var e = Element("<bbb><c/></bbb>");
        Assert.Equal(0, XPathEvaluator.Evaluate("ancestor::node()", e).Count);
        Assert.Equal(0, XPathEvaluator.Evaluate("parent::node()", e).Count);
        Assert.Equal(1, XPathEvaluator.Evaluate("ancestor-or-self::node()", e).Count);
        Assert.Equal(0, XPathEvaluator.Evaluate("following-sibling::node()", e).Count);
        Assert.Equal(0, XPathEvaluator.Evaluate("preceding::node()", e).Count);
        Assert.Equal(1, XPathEvaluator.Evaluate("descendant::c", e).Count);
        Assert.Equal(1, XPathEvaluator.Evaluate("c/ancestor::node()", e).Count);
        Assert.Equal(1, XPathEvaluator.Evaluate("c/ancestor::bbb", e).Count);
    }

    [Fact]
    public void TextRoot_IsParentlessText()
    {
        var b = new XdmTreeBuilder(null, Standalone);
        b.Text("hello");
        var t = b.Complete().Root;
        Assert.Equal(NodeKind.Text, t.Kind);
        Assert.Null(t.Parent);
        Assert.Equal("hello", t.StringValue);
    }

    [Fact]
    public void AttributeRoot_IsParentlessAttribute()
    {
        var b = new XdmTreeBuilder(null, Standalone);
        b.Attribute(new QName("", "a"), "v");
        var a = b.Complete().Root;
        Assert.Equal(NodeKind.Attribute, a.Kind);
        Assert.Null(a.Parent);
        Assert.Equal("v", a.StringValue);
        Assert.Equal(0, XPathEvaluator.Evaluate("ancestor::node()", a).Count);
    }

    [Fact]
    public void CommentAndPiRoots()
    {
        var b = new XdmTreeBuilder(null, Standalone);
        b.Comment("c");
        Assert.Equal(NodeKind.Comment, b.Complete().Root.Kind);
        b = new XdmTreeBuilder(null, Standalone);
        b.ProcessingInstruction("t", "d");
        Assert.Equal(NodeKind.ProcessingInstruction, b.Complete().Root.Kind);
    }

    [Fact]
    public void NamespacesOfStandaloneElement_AreKept()
    {
        var b = new XdmTreeBuilder(null, Standalone);
        b.StartElement(new QName("urn:x", "e", "p"));
        b.Namespace("p", "urn:x");
        b.EndElement();
        var e = b.Complete().Root;
        Assert.Contains(e.InScopeNamespaces(), n => n.prefix == "p" && n.uri == "urn:x");
    }

    [Fact]
    public void NeedsExactlyOneTopLevelNode()
    {
        var b = new XdmTreeBuilder(null, Standalone);
        b.StartElement(new QName("", "a")); b.EndElement();
        b.StartElement(new QName("", "b")); b.EndElement();
        Assert.Throws<InvalidOperationException>(() => b.Complete());
        Assert.Throws<InvalidOperationException>(() => new XdmTreeBuilder(null, Standalone).Complete());
    }

    [Fact]
    public void DefaultBuilder_StillDocumentRooted()
    {
        var b = new XdmTreeBuilder();
        b.StartElement(new QName("", "a")); b.EndElement();
        Assert.Equal(NodeKind.Document, b.Complete().Root.Kind);
    }

    // A copied element keeps the base URI of its original (XDM element copy, QT3 fn/base-uri 024/046): the transformation only
    // learns it while copying, so the builder accepts it late.
    [Fact]
    public void BuilderBaseUri_CanBeSetWhileBuilding_AndReachesTheRoot()
    {
        var b = new XdmTreeBuilder("http://static/", Standalone);
        b.StartElement(new QName("", "e"));
        b.BaseUri = "http://www.example.com/xml/";
        b.EndElement();
        var root = (XdmNode)b.Complete().Root;
        Assert.Equal("http://www.example.com/xml/", root.BaseUri);
    }
}
