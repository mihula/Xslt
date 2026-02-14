using Xslt.Transform.Output;
using Xslt.Transform.Serialization;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.Transform.Tests.Output;

public class SinkTests
{
    private static string Ser(Action<IResultSink> build, SerializationParameters? p = null)
    {
        var w = new StringWriter();
        var sink = new SerializerSink(w, p ?? new SerializationParameters { OmitXmlDeclaration = true });
        build(sink);
        sink.Finish();
        return w.ToString();
    }

    private static readonly QName A = new("", "a");

    // ---------------------------------------------------------------- serializer sink

    [Fact]
    public void Serializer_EmptyElementIsSelfClosed() => Assert.Equal("<a/>", Ser(s => { s.StartElement(A); s.EndElement(); }));

    [Fact]
    public void Serializer_EscapesTextAndAttributes() =>
        Assert.Equal("<a x=\"&lt;&quot;&amp;&gt;&#xA;&#x9;\">&lt;&amp;&gt;</a>", Ser(s =>
        {
            s.StartElement(A); s.Attribute(new QName("", "x"), "<\"&>\n\t"); s.Text("<&>"); s.EndElement();
        }));

    [Fact]
    public void Serializer_CommentAndProcessingInstruction() =>
        Assert.Equal("<a><!--c--><?t d?></a>", Ser(s => { s.StartElement(A); s.Comment("c"); s.ProcessingInstruction("t", "d"); s.EndElement(); }));

    [Fact]
    public void Serializer_XmlDeclarationVariants()
    {
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?><a/>", Ser(s => { s.StartElement(A); s.EndElement(); }, SerializationParameters.Default));
        Assert.Equal("<?xml version=\"1.1\" encoding=\"UTF-8\" standalone=\"no\"?><a/>",
            Ser(s => { s.StartElement(A); s.EndElement(); }, new SerializationParameters { Version = "1.1", Standalone = "no" }));
    }

    [Fact]
    public void Serializer_EmptyResultStillGetsTheDeclaration() =>
        Assert.Equal("<?xml version=\"1.0\" encoding=\"UTF-8\"?>", Ser(_ => { }, SerializationParameters.Default));

    [Fact]
    public void Serializer_TextMethodWritesOnlyText() =>
        Assert.Equal("ab", Ser(s => { s.StartElement(A); s.Attribute(A, "no"); s.Text("a"); s.Comment("no"); s.Text("b"); s.EndElement(); }, new SerializationParameters { Method = "text" }));

    [Fact]
    public void Serializer_WritesOrderedNamespaceDeclarationsAndAttributes() =>
        Assert.Equal("<p:a xmlns:p=\"urn:p\" xmlns=\"urn:d\" k=\"v\"><b/></p:a>", Ser(s =>
        {
            s.StartElement(new QName("urn:p", "a", "p"));
            s.Namespace("p", "urn:p"); s.Namespace("", "urn:d");
            s.Attribute(new QName("", "k"), "v");
            s.StartElement(new QName("urn:d", "b")); s.EndElement();
            s.EndElement();
        }));

    // ---------------------------------------------------------------- fixup and sequence rules (through the tree sink)

    private static XdmDocument Tree(Action<IResultSink> build)
    {
        var sink = new TreeSink();
        build(sink);
        return sink.Complete();
    }

    [Fact]
    public void Fixup_ElementNamespaceIsDeclaredWhenMissing()
    {
        var doc = Tree(s => { s.StartElement(new QName("urn:x", "e", "x")); s.EndElement(); });
        var e = (XdmNode)doc.Root.Children.Single();
        Assert.Contains(e.InScopeNamespaces(), n => n == ("x", "urn:x"));
    }

    [Fact]
    public void Fixup_ConflictingPrefixIsRebound()
    {
        var doc = Tree(s =>
        {
            s.StartElement(new QName("urn:one", "a", "p")); s.Namespace("p", "urn:one");
            s.StartElement(new QName("urn:two", "b", "p")); s.EndElement();
            s.EndElement();
        });
        var b = (XdmNode)((XdmNode)doc.Root.Children.Single()).Children.Single();
        Assert.Equal("urn:two", b.Name.Namespace);
        Assert.Contains(b.InScopeNamespaces(), n => n == ("p", "urn:two"));
    }

    [Fact]
    public void Fixup_UnprefixedElementInheritedDefaultNamespaceIsUndeclared()
    {
        string s = Ser(sink =>
        {
            sink.StartElement(new QName("urn:d", "a")); sink.Namespace("", "urn:d");
            sink.StartElement(new QName("", "b")); sink.EndElement();
            sink.EndElement();
        });
        Assert.Equal("<a xmlns=\"urn:d\"><b xmlns=\"\"/></a>", s);
    }

    [Fact]
    public void Fixup_RedundantNamespaceDeclarationsAreDropped() =>
        Assert.Equal("<a xmlns:p=\"urn:p\"><b/></a>", Ser(s =>
        {
            s.StartElement(A); s.Namespace("p", "urn:p");
            s.StartElement(new QName("", "b")); s.Namespace("p", "urn:p"); s.EndElement();
            s.EndElement();
        }));

    [Fact]
    public void Fixup_AttributeInNamespaceGetsAGeneratedPrefix() =>
        Assert.Equal("<a xmlns:ns0=\"urn:n\" ns0:k=\"v\"/>", Ser(s => { s.StartElement(A); s.Attribute(new QName("urn:n", "k"), "v"); s.EndElement(); }));

    [Fact]
    public void Fixup_ConflictingNamespaceNodes_IsXTDE0430()
    {
        var e = Assert.Throws<XsltDynamicException>(() => Tree(s => { s.StartElement(A); s.Namespace("p", "urn:1"); s.Namespace("p", "urn:2"); }));
        Assert.Equal("XTDE0430", e.ErrorCode);
    }

    [Fact]
    public void Items_AdjacentAtomicValuesGetASpaceButTextNodesDoNot()
    {
        var doc = Tree(s =>
        {
            s.Item(XsInteger.Of(1)); s.Item(XsInteger.Of(2)); s.Text("t"); s.Item(XsInteger.Of(3)); s.Item(XsString.Of("")); s.Item(XsInteger.Of(4));
        });
        Assert.Equal("1 2t3  4", doc.Root.StringValue);
    }

    [Fact]
    public void Items_NodesAreCopiedIntoTreeSinks()
    {
        var src = XdmTreeBuilder.Parse("<s><i a='1'>t</i></s>");
        var doc = Tree(s => s.Item(src.Root.Children.First()));
        Assert.NotSame(src, doc);
        Assert.Equal("t", doc.Root.StringValue);
    }

    [Fact]
    public void SequenceSink_KeepsItemsAndBuildsNodes()
    {
        var src = XdmTreeBuilder.Parse("<s><i/></s>");
        var existing = src.Root.Children.First();
        var sink = new SequenceSink();
        sink.Item(XsInteger.Of(1));
        sink.Item(existing);
        sink.StartElement(A); sink.Text("x"); sink.EndElement();
        sink.Text("t1"); sink.Text("t2");
        sink.Comment("c");
        sink.Attribute(new QName("", "k"), "v");
        var result = sink.Result();
        Assert.Equal(7, result.Count);
        Assert.IsAssignableFrom<IAtomicValue>(result[0]);
        Assert.Same(existing, result[1]);
        Assert.Equal(NodeKind.Element, ((INode)result[2]).Kind);
        Assert.Equal("t1", result[3].StringValue);
        Assert.Equal("t2", result[4].StringValue); // text instructions yield separate text nodes in a sequence
        Assert.Equal(NodeKind.Comment, ((INode)result[5]).Kind);
        Assert.Equal(NodeKind.Attribute, ((INode)result[6]).Kind);
    }

    [Fact]
    public void StringSink_JoinsItemsWithSeparatorAndMergesAdjacentText()
    {
        var sink = new StringSink("-");
        sink.Text("a"); sink.Text("b"); sink.Item(XsInteger.Of(1)); sink.Item(XsInteger.Of(2)); sink.Text(""); sink.Text("c");
        Assert.Equal("ab-1-2-c", sink.Result());
    }

    [Fact]
    public void StringSink_ElementContentContributesItsStringValue()
    {
        var sink = new StringSink(" ");
        sink.StartElement(A); sink.Text("x"); sink.StartElement(A); sink.Text("y"); sink.EndElement(); sink.EndElement();
        sink.Item(XsInteger.Of(1));
        Assert.Equal("xy 1", sink.Result());
    }

    [Fact]
    public void Serialization_RoundTripsASourceDocumentThroughTheNodeCopier()
    {
        const string xml = "<r xmlns:n=\"urn:n\" a=\"1\"><n:c n:k=\"v\">t<!--x--><?p q?></n:c><e/></r>";
        var doc = XdmTreeBuilder.Parse(xml);
        var w = new StringWriter();
        SerializerSink.Serialize(doc.Root, new SerializationParameters { OmitXmlDeclaration = true }, w);
        Assert.Equal(xml, w.ToString());
    }
}
