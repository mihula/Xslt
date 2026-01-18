using System.Collections;
using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Xdm;

public class NodeTreeTests
{
    // Index: 0 doc, 1 r, 2 @a, 3 @b, 4 x, 5 @id, 6 'one', 7 y, 8 'two', 9 'three', 10 comment, 11 pi, 12 z, 13 w, 14 'w1'
    private const string Sample = "<r a='1' b='2'><x id='x1'>one<y>two</y>three</x><!--c--><?pi data?><z/><w>w1</w></r>";

    private static XdmDocument Doc() => XdmTreeBuilder.Parse(Sample);
    private static XdmNode N(XdmDocument d, int i) => d.GetNode(i);

    private static string L(INode n) => n.Kind switch
    {
        NodeKind.Document => "/",
        NodeKind.Element => n.Name.Local,
        NodeKind.Attribute => "@" + n.Name.Local,
        NodeKind.Text => "'" + n.StringValue + "'",
        NodeKind.Comment => "#" + n.StringValue,
        NodeKind.ProcessingInstruction => "?" + n.Name.Local,
        _ => "ns",
    };

    private static string J(IEnumerable<INode> nodes) => string.Join(" ", nodes.Select(L));

    // ---------------- construction

    [Fact]
    public void BuildsExpectedShape()
    {
        var d = Doc();
        Assert.Equal(15, d.NodeCount);
        Assert.Equal(NodeKind.Document, N(d, 0).Kind);
        Assert.Equal("r", N(d, 1).Name.Local);
        Assert.Equal(NodeKind.Attribute, N(d, 2).Kind);
        Assert.Equal(NodeKind.ProcessingInstruction, N(d, 11).Kind);
        Assert.Equal("pi", N(d, 11).Name.Local);
        Assert.Equal("data", N(d, 11).StringValue);
    }

    [Fact]
    public void ChildrenAndAttributesAreSeparate()
    {
        var d = Doc();
        var r = N(d, 1);
        Assert.Equal("@a @b", J(r.Attributes));
        Assert.Equal("x #c ?pi z w", J(r.Children));
        Assert.Empty(N(d, 6).Children);
        Assert.Empty(N(d, 2).Attributes);
        Assert.Empty(N(d, 2).Children);
        Assert.Single(d.Root.Children);
    }

    [Fact]
    public void ParentLinks()
    {
        var d = Doc();
        Assert.Null(d.Root.Parent);
        Assert.Equal("/", L(N(d, 1).Parent!));
        Assert.Equal("r", L(N(d, 2).Parent!));   // attribute's parent is its element
        Assert.Equal("y", L(N(d, 8).Parent!));
    }

    [Fact]
    public void StringValues()
    {
        var d = Doc();
        Assert.Equal("onetwothreew1", d.Root.StringValue);
        Assert.Equal("onetwothreew1", N(d, 1).StringValue);
        Assert.Equal("onetwothree", N(d, 4).StringValue);
        Assert.Equal("", N(d, 12).StringValue);
        Assert.Equal("1", N(d, 2).StringValue);
        Assert.Equal("c", N(d, 10).StringValue);       // comment text is not part of ancestors' string value
        Assert.Equal("two", N(d, 7).StringValue);
    }

    [Fact]
    public void TypedValues()
    {
        var d = Doc();
        Assert.IsType<XsUntypedAtomic>(d.Root.TypedValue);
        Assert.IsType<XsUntypedAtomic>(N(d, 1).TypedValue);
        Assert.IsType<XsUntypedAtomic>(N(d, 2).TypedValue);
        Assert.IsType<XsUntypedAtomic>(N(d, 6).TypedValue);
        Assert.IsType<XsString>(N(d, 10).TypedValue);
        Assert.IsType<XsString>(N(d, 11).TypedValue);
        Assert.Equal("data", N(d, 11).TypedValue.StringValue);
    }

    [Fact]
    public void AdjacentTextIsMerged()
    {
        var d = XdmTreeBuilder.Parse("<a>x<![CDATA[y]]>z&amp;w</a>");
        var a = d.Root.Children.Single();
        var t = a.Children.Single();
        Assert.Equal(NodeKind.Text, t.Kind);
        Assert.Equal("xyz&w", t.StringValue);
    }

    [Fact]
    public void CommentSplitsText()
    {
        var d = XdmTreeBuilder.Parse("<a>x<!--c-->y</a>");
        var a = d.Root.Children.Single();
        Assert.Equal("'x' #c 'y'", J(a.Children));
        Assert.Equal("xy", a.StringValue);
    }

    [Fact]
    public void TextAfterClosedElementIsNotMergedIntoItsChildText()
    {
        var d = XdmTreeBuilder.Parse("<a><b>in</b>out</a>");
        var a = d.Root.Children.Single();
        Assert.Equal("b 'out'", J(a.Children));
        Assert.Equal("in", a.Children.First().StringValue);
    }

    [Fact]
    public void MixedContent()
    {
        var d = XdmTreeBuilder.Parse("<p>Hello <b>big</b> world<i/>!</p>");
        var p = d.Root.Children.Single();
        Assert.Equal("'Hello ' b ' world' i '!'", J(p.Children));
        Assert.Equal("Hello big world!", p.StringValue);
    }

    [Fact]
    public void WhitespaceKeptByDefaultAndStrippableByOption()
    {
        const string xml = "<a>\n  <b/>\n</a>";
        var keep = XdmTreeBuilder.Parse(xml);
        Assert.Equal(3, keep.Root.Children.Single().Children.Count());
        var strip = XdmTreeBuilder.Parse(xml, new XdmTreeBuilderOptions { StripWhitespace = true });
        Assert.Equal("b", J(strip.Root.Children.Single().Children));
    }

    [Fact]
    public void DtdProhibitedByDefault()
    {
        const string xml = "<!DOCTYPE a [<!ENTITY e 'x'>]><a>&e;</a>";
        Assert.ThrowsAny<System.Xml.XmlException>(() => XdmTreeBuilder.Parse(xml));
        var d = XdmTreeBuilder.Parse(xml, new XdmTreeBuilderOptions { AllowDtd = true });
        Assert.Equal("x", d.Root.StringValue);
    }

    [Fact]
    public void LoadFromStream()
    {
        using var ms = new MemoryStream(Encoding.UTF8.GetBytes("<?xml version='1.0'?><a>é</a>"));
        var d = XdmTreeBuilder.Load(ms, "file:///t.xml");
        Assert.Equal("é", d.Root.StringValue);
        Assert.Equal("file:///t.xml", d.BaseUri);
    }

    [Fact]
    public void LoadFromXmlReader()
    {
        using var r = System.Xml.XmlReader.Create(new StringReader("<a><b/></a>"));
        var d = XdmTreeBuilder.Load(r);
        Assert.Equal("b", J(d.Root.Children.Single().Children));
    }

    [Fact]
    public void ProgrammaticBuilder()
    {
        var b = new XdmTreeBuilder();
        b.StartElement(new QName("", "e"));
        b.Attribute(new QName("", "k"), "v");
        b.Text("t1"); b.Text("t2");
        b.StartElement(new QName("urn:x", "c", "p"));
        b.EndElement();
        b.Comment("cm");
        b.EndElement();
        var d = b.Complete();
        var e = d.Root.Children.Single();
        Assert.Equal("@k 't1t2' c #cm", J(e.Attributes.Concat(e.Children)));
        Assert.Equal("urn:x", e.Children.ElementAt(1).Name.Namespace);
        Assert.Equal("t1t2", e.StringValue);
    }

    [Fact]
    public void BuilderRejectsLateAttribute()
    {
        var b = new XdmTreeBuilder();
        b.StartElement(new QName("", "e"));
        b.Text("x");
        Assert.Throws<InvalidOperationException>(() => b.Attribute(new QName("", "k"), "v"));
    }

    // ---------------- names and namespaces

    [Fact]
    public void ElementAndAttributeNames()
    {
        var d = XdmTreeBuilder.Parse("<p:a xmlns:p='urn:p' xmlns='urn:d' q='1' p:r='2'><b/></p:a>");
        var a = d.Root.Children.Single();
        Assert.Equal(new QName("urn:p", "a"), a.Name);
        Assert.Equal("p:a", a.Name.ToString());
        var attrs = a.Attributes.ToList();
        Assert.Equal(2, attrs.Count);                       // xmlns declarations are not attributes
        Assert.Equal(new QName("", "q"), attrs[0].Name);
        Assert.Equal(new QName("urn:p", "r"), attrs[1].Name);
        Assert.Equal(new QName("urn:d", "b"), a.Children.Single().Name);
        Assert.True(a.HasName);
        Assert.False(d.Root.HasName);
    }

    [Fact]
    public void XmlPrefixAttribute()
    {
        var d = XdmTreeBuilder.Parse("<a xml:lang='en' xml:space='preserve'/>");
        var attr = d.Root.Children.Single().Attributes.First();
        Assert.Equal("http://www.w3.org/XML/1998/namespace", attr.Name.Namespace);
        Assert.Equal("lang", attr.Name.Local);
        Assert.Equal("en", attr.StringValue);
    }

    [Fact]
    public void InScopeNamespaces()
    {
        var d = XdmTreeBuilder.Parse("<a xmlns='urn:d' xmlns:p='urn:p'><b xmlns:p='urn:p2' xmlns:q='urn:q'><c xmlns=''/></b></a>");
        var a = d.Root.Children.Single();
        var b = (XdmNode)a.Children.Single();
        var c = (XdmNode)b.Children.Single();
        var ma = ((XdmNode)a).InScopeNamespaces().ToDictionary(t => t.prefix, t => t.uri);
        Assert.Equal("urn:d", ma[""]); Assert.Equal("urn:p", ma["p"]); Assert.Equal("http://www.w3.org/XML/1998/namespace", ma["xml"]);
        var mb = b.InScopeNamespaces().ToDictionary(t => t.prefix, t => t.uri);
        Assert.Equal("urn:p2", mb["p"]); Assert.Equal("urn:q", mb["q"]); Assert.Equal("urn:d", mb[""]);
        var mc = c.InScopeNamespaces().ToDictionary(t => t.prefix, t => t.uri);
        Assert.False(mc.ContainsKey(""));                   // undeclared default namespace
        Assert.Equal("urn:q", mc["q"]);
    }

    // ---------------- identity and order

    [Fact]
    public void EqualityIsByDocumentAndIndex()
    {
        var d = Doc();
        Assert.Equal(N(d, 4), N(d, 4));
        Assert.NotEqual(N(d, 4), N(d, 5));
        Assert.True(N(d, 4).IsSameNode(N(d, 4)));
        Assert.Equal(N(d, 4).GetHashCode(), N(d, 4).GetHashCode());
        Assert.NotEqual(N(d, 4), N(Doc(), 4));
        Assert.True(N(d, 7).Parent!.Equals(N(d, 4)));
    }

    [Fact]
    public void DocumentOrderWithinTree()
    {
        var d = Doc();
        Assert.True(N(d, 1).CompareDocumentOrder(N(d, 2)) < 0);   // element before its attributes
        Assert.True(N(d, 3).CompareDocumentOrder(N(d, 4)) < 0);   // attributes before children
        Assert.True(N(d, 14).CompareDocumentOrder(N(d, 7)) > 0);
        Assert.Equal(0, N(d, 7).CompareDocumentOrder(N(d, 7)));
        var sorted = new[] { 13, 2, 7, 0, 10 }.Select(i => N(d, i)).OrderBy(n => n, Comparer<XdmNode>.Create((a, b) => a.CompareDocumentOrder(b))).Select(n => n.Index);
        Assert.Equal(new[] { 0, 2, 7, 10, 13 }, sorted);
    }

    [Fact]
    public void DocumentOrderAcrossTreesIsStable()
    {
        var d1 = Doc(); var d2 = Doc();
        Assert.True(d1.Id < d2.Id);
        Assert.True(N(d1, 14).CompareDocumentOrder(N(d2, 0)) < 0);
        Assert.True(N(d2, 0).CompareDocumentOrder(N(d1, 14)) > 0);
        Assert.Equal(N(d1, 3).CompareDocumentOrder(N(d2, 3)), N(d1, 3).CompareDocumentOrder(N(d2, 3)));
    }

    // ---------------- axes on the sample document (from y = 7, w = 13 etc.)

    [Fact]
    public void FastAxesFromY()
    {
        var y = N(Doc(), 7);
        Assert.Equal("x r /", J(y.Ancestors()));
        Assert.Equal("y x r /", J(y.AncestorsOrSelf()));
        Assert.Equal("'two'", J(y.Descendants()));
        Assert.Equal("y 'two'", J(y.DescendantsOrSelf()));
        Assert.Equal("'three'", J(y.FollowingSiblings()));
        Assert.Equal("'one'", J(y.PrecedingSiblings()));
        Assert.Equal("'three' #c ?pi z w 'w1'", J(y.Following()));
        Assert.Equal("'one'", J(y.Preceding()));
    }

    [Fact]
    public void DescendantAndSiblingAxesFromR()
    {
        var d = Doc();
        var r = N(d, 1);
        Assert.Equal("x 'one' y 'two' 'three' #c ?pi z w 'w1'", J(r.Descendants()));
        Assert.Equal("", J(r.FollowingSiblings()));
        Assert.Equal("", J(r.Following()));
        Assert.Equal("x #c ?pi z w", J(r.Children));
        Assert.Equal("#c ?pi z w", J(N(d, 4).FollowingSiblings()));
        Assert.Equal("z ?pi #c x", J(N(d, 13).PrecedingSiblings()));
    }

    [Fact]
    public void PrecedingIsReverseDocumentOrderWithoutAncestors()
    {
        var d = Doc();
        Assert.Equal("z ?pi #c 'three' 'two' y 'one' x", J(N(d, 13).Preceding()));
        Assert.Equal("", J(N(d, 6).Preceding()));
        Assert.Equal("", J(N(d, 5).Preceding()));
        Assert.Equal("", J(d.Root.Preceding()));
    }

    [Fact]
    public void AttributeNodesHaveNoSiblingsAndFollowIntoChildren()
    {
        var d = Doc();
        var a = N(d, 2);
        Assert.Equal("", J(a.FollowingSiblings()));
        Assert.Equal("", J(a.PrecedingSiblings()));
        Assert.Equal("x 'one' y 'two' 'three' #c ?pi z w 'w1'", J(a.Following()));
        Assert.Equal("r /", J(a.Ancestors()));
        Assert.Equal("", J(a.Descendants()));
    }

    [Fact]
    public void RootAxes()
    {
        var d = Doc();
        Assert.Equal("", J(d.Root.Ancestors()));
        Assert.Equal("", J(d.Root.FollowingSiblings()));
        Assert.Equal("r x 'one' y 'two' 'three' #c ?pi z w 'w1'", J(d.Root.Descendants()));
    }

    // ---------------- NodeAxes: all 12 axes, generic vs fast, on every node

    private sealed class Wrap(INode inner) : ItemBase, INode
    {
        public INode Inner => inner;
        public override string StringValue => inner.StringValue;
        public NodeKind Kind => inner.Kind;
        public QName Name => inner.Name;
        public bool HasName => inner.HasName;
        public INode? Parent => inner.Parent is { } p ? new Wrap(p) : null;
        public IEnumerable<INode> Children => inner.Children.Select(c => (INode)new Wrap(c));
        public IEnumerable<INode> Attributes => inner.Attributes.Select(c => (INode)new Wrap(c));
        public int CompareDocumentOrder(INode other) => inner.CompareDocumentOrder(((Wrap)other).Inner);
        public bool IsSameNode(INode other) => other is Wrap w && inner.IsSameNode(w.Inner);
        public IAtomicValue TypedValue => inner.TypedValue;
    }

    [Fact]
    public void GenericAxesMatchFastAxesEverywhere()
    {
        var d = Doc();
        foreach (Axis axis in Enum.GetValues<Axis>().Where(a => a != Axis.Namespace)) // namespace nodes exist only for the built-in tree
        {
            for (int i = 0; i < d.NodeCount; i++)
            {
                var fast = J(NodeAxes.Select(N(d, i), axis));
                var generic = J(NodeAxes.Select(new Wrap(N(d, i)), axis).Select(n => ((Wrap)n).Inner));
                Assert.True(fast == generic, $"{axis} from node {i}: fast=[{fast}] generic=[{generic}]");
            }
        }
    }

    [Fact]
    public void AllTwelveAxesFromX()
    {
        var x = N(Doc(), 4);
        Assert.Equal("'one' y 'three'", J(NodeAxes.Select(x, Axis.Child)));
        Assert.Equal("'one' y 'two' 'three'", J(NodeAxes.Select(x, Axis.Descendant)));
        Assert.Equal("@id", J(NodeAxes.Select(x, Axis.Attribute)));
        Assert.Equal("x", J(NodeAxes.Select(x, Axis.Self)));
        Assert.Equal("x 'one' y 'two' 'three'", J(NodeAxes.Select(x, Axis.DescendantOrSelf)));
        Assert.Equal("#c ?pi z w", J(NodeAxes.Select(x, Axis.FollowingSibling)));
        Assert.Equal("#c ?pi z w 'w1'", J(NodeAxes.Select(x, Axis.Following)));
        Assert.Equal("r", J(NodeAxes.Select(x, Axis.Parent)));
        Assert.Equal("r /", J(NodeAxes.Select(x, Axis.Ancestor)));
        Assert.Equal("", J(NodeAxes.Select(x, Axis.PrecedingSibling)));
        Assert.Equal("", J(NodeAxes.Select(x, Axis.Preceding)));
        Assert.Equal("x r /", J(NodeAxes.Select(x, Axis.AncestorOrSelf)));
        Assert.True(NodeAxes.IsReverse(Axis.Preceding));
        Assert.False(NodeAxes.IsReverse(Axis.Following));
    }

    [Fact]
    public void ParentOfRootIsEmpty()
    {
        Assert.Empty(NodeAxes.Select(Doc().Root, Axis.Parent));
    }

    [Fact]
    public void AxesOnDeepTree()
    {
        var sb = new StringBuilder();
        for (int i = 0; i < 500; i++) sb.Append("<e>");
        for (int i = 0; i < 500; i++) sb.Append("</e>");
        var d = XdmTreeBuilder.Parse(sb.ToString());
        Assert.Equal(501, d.NodeCount);
        Assert.Equal(500, d.Root.Descendants().Count());
        var deepest = N(d, 500);
        Assert.Equal(500, deepest.Ancestors().Count());
        Assert.Equal(500, NodeAxes.Select(new Wrap(deepest), Axis.Ancestor).Count());
        Assert.Equal(500, NodeAxes.Select(new Wrap(d.Root), Axis.Descendant).Count());
    }
}
