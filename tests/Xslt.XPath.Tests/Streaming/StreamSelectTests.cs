using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Streaming;
using static Xslt.XPath.Tests.Streaming.StreamingCursorTests;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.XPath.Tests.Streaming;

public class StreamSelectTests
{
    private const string Doc =
        "<r xmlns:p='urn:p' id='root'><item id='a' k='1'>A</item><g><item id='b' k='2'>B<item id='c'>C</item></item><x/></g>" +
        "<p:w p:id='pw'>W</p:w><!--cm--><?pi d?><item>noid</item></r>";

    private static StaticNamespaces Ns() => new StaticNamespaces().Add("p", "urn:p");

    private static List<string> Q(string xml, string xpath, bool stripWs = false)
    {
        using var c = C(xml, stripWs);
        var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse(xpath, Ns()));
        var res = new List<string>();
        while (sel.MoveNext()) res.Add(sel.Current.Kind == NodeKind.Element ? L(sel.Current) + "#" + (sel.Current.Name.Local == "item" ? c.GetAttribute("id") : "") : L(sel.Current));
        return res;
    }

    [Fact] public void Descendant_name() => Assert.Equal(new[] { "item#a", "item#b", "item#c", "item#" }, Q(Doc, "//item"));
    [Fact] public void Attribute_equality() => Assert.Equal(new[] { "item#b" }, Q(Doc, "//item[@id='b']"));
    [Fact] public void Attribute_equality_reversed_operands() => Assert.Equal(new[] { "item#c" }, Q(Doc, "//item['c'=@id]"));
    [Fact] public void Attribute_existence() => Assert.Equal(new[] { "item#a", "item#b", "item#c" }, Q(Doc, "//item[@id]"));
    [Fact] public void Attribute_and() => Assert.Equal(new[] { "item#b" }, Q(Doc, "//item[@id='b' and @k='2']"));
    [Fact] public void Attribute_and_no_match() => Assert.Empty(Q(Doc, "//item[@id='b' and @k='1']"));
    [Fact] public void Multiple_predicates() => Assert.Equal(new[] { "item#b" }, Q(Doc, "//item[@k][@id='b']"));
    [Fact] public void Child_chain() => Assert.Equal(new[] { "x#" }, Q(Doc, "/r/g/x"));
    [Fact] public void Child_chain_item() => Assert.Equal(new[] { "item#b" }, Q(Doc, "/r/g/item"));
    [Fact] public void Wildcard_children() => Assert.Equal(new[] { "item#a", "g#", "{urn:p}w#", "item#" }, Q(Doc, "/r/*"));
    [Fact] public void Descendant_axis_explicit() => Assert.Equal(new[] { "x#" }, Q(Doc, "/descendant::x"));
    [Fact] public void Mixed_descendant_and_child() => Assert.Equal(new[] { "item#c" }, Q(Doc, "//g//item/item"));
    [Fact] public void Text_nodes() => Assert.Equal(new[] { "'A'", "'B'", "'C'", "'W'", "'noid'" }, Q(Doc, "//text()"));
    [Fact] public void Text_of_specific_element() => Assert.Equal(new[] { "'B'" }, Q(Doc, "//item[@id='b']/text()"));
    [Fact] public void Comments_and_pis() => Assert.Equal(new[] { "#cm" }, Q(Doc, "//comment()"));
    [Fact] public void Pi_by_target() => Assert.Equal(new[] { "?pi=d" }, Q(Doc, "//processing-instruction(pi)"));
    [Fact] public void Pi_other_target() => Assert.Empty(Q(Doc, "//processing-instruction(zz)"));
    [Fact] public void Namespace_name_test() => Assert.Equal(new[] { "{urn:p}w#" }, Q(Doc, "//p:w"));
    [Fact] public void Namespace_prefix_wildcard() => Assert.Equal(new[] { "{urn:p}w#" }, Q(Doc, "//p:*"));
    [Fact] public void Namespace_local_wildcard() => Assert.Equal(new[] { "{urn:p}w#" }, Q(Doc, "//*:w"));
    [Fact] public void Attributes_in_document_order() => Assert.Equal(new[] { "@id=root", "@id=a", "@id=b", "@id=c" }, Q(Doc, "//@id"));
    [Fact] public void Attribute_with_namespace() => Assert.Equal(new[] { "@id=pw" }, Q(Doc, "//@p:id"));
    [Fact] public void Attribute_of_specific_element() => Assert.Equal(new[] { "@k=2" }, Q(Doc, "//item[@id='b']/@k"));
    [Fact] public void Attribute_wildcard_excludes_xmlns() => Assert.Equal(new[] { "@id=root" }, Q(Doc, "/r/@*"));
    [Fact] public void All_elements_count() => Assert.Equal(8, Q(Doc, "//*").Count);
    [Fact] public void Nested_same_name_has_no_duplicates() => Assert.Equal(2, Q("<a><a><a/></a></a>", "//a//a").Count);
    [Fact] public void Nested_same_name_double_descendant() => Assert.Equal(3, Q("<a><a><a/></a></a>", "//a").Count);
    [Fact] public void Descendant_after_descendant_dedupes() => Assert.Equal(2, Q("<r><a><a><b><c/></b></a><b><c/></b></a></r>", "//a//b/c").Count);
    [Fact] public void No_match_is_empty() => Assert.Empty(Q(Doc, "//nothing"));
    [Fact] public void Root_element_test() => Assert.Equal(new[] { "r#" }, Q(Doc, "/r"));
    [Fact] public void Wrong_root_is_empty() => Assert.Empty(Q(Doc, "/zz"));
    [Fact] public void Self_step() => Assert.Equal(new[] { "g#" }, Q(Doc, "/r/g/self::g"));
    [Fact] public void Descendant_or_self_step_at_end() => Assert.Equal(new[] { "g#", "item#b", "item#c", "x#" }, Q(Doc, "/r/g/descendant-or-self::*"));
    [Fact] public void Node_test_on_children() => Assert.Equal(6, Q(Doc, "/r/node()").Count);

    [Fact]
    public void Matches_inmemory_tree_on_elements_named_item()
    {
        var tree = Xslt.XPath.Xdm.Nodes.XdmTreeBuilder.Parse(Doc);
        var expected = tree.Root.Descendants().Where(n => n.Kind == NodeKind.Element && n.Name.Local == "item")
            .Select(n => n.Attributes.FirstOrDefault(a => a.Name.Local == "id")?.StringValue ?? "").ToList();
        var actual = Q(Doc, "//item").Select(s => s.Substring("item#".Length)).ToList();
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Results_are_lazy_and_enumerable()
    {
        using var c = C(Doc);
        var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse("//item", Ns()));
        var first = sel.AsEnumerable().Take(1).Select(n => n.Name.Local).Single();
        Assert.Equal("item", first);
        Assert.False(c.IsFinished);   // rest of the document not read
    }

    [Theory]
    [InlineData("//item[1]")]
    [InlineData("//item[position()=1]")]
    [InlineData("//item[@id=1]")]
    [InlineData("//item[@id!='a']")]
    [InlineData("//item[b]")]
    [InlineData("//item/..")]
    [InlineData("//item/parent::g")]
    [InlineData("//item/ancestor::r")]
    [InlineData("//item/following-sibling::item")]
    [InlineData("//item/preceding-sibling::item")]
    [InlineData("//item/following::x")]
    [InlineData("//item/preceding::x")]
    [InlineData("//@id/..")]
    [InlineData("//item/@id[. = 'a']")]
    public void Non_streamable_paths_are_rejected(string xpath)
    {
        using var c = C(Doc);
        var ex = Assert.Throws<XPathDynamicException>(() => StreamSelect.FromPath(c, (Path)XPathParser.Parse(xpath, Ns())));
        Assert.Equal("XTSE3430", ex.ErrorCode);
    }

    [Fact]
    public void Irrelevant_subtrees_are_skipped_without_reading_them()
    {
        var sb = new System.Text.StringBuilder("<r><a/><b>");
        for (int i = 0; i < 2000; i++) sb.Append("<c><d>text</d></c>");
        sb.Append("</b><a/></r>");
        var src = new CountingSource(XmlReaderTokenSource.Create(new StringReader(sb.ToString())));
        using var c = new StreamingCursor(src);
        var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse("/r/a", Ns()));
        int n = 0; while (sel.MoveNext()) n++;
        Assert.Equal(2, n);
        Assert.True(src.Reads < 20, $"reads: {src.Reads}");
    }

    [Fact]
    public void Descendant_path_still_reads_everything()
    {
        var src = new CountingSource(XmlReaderTokenSource.Create(new StringReader("<r><a><b/></a><b/></r>")));
        using var c = new StreamingCursor(src);
        var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse("//b", Ns()));
        int n = 0; while (sel.MoveNext()) n++;
        Assert.Equal(2, n);
    }

    [Fact]
    public void Programmatic_steps_without_parser()
    {
        using var c = C("<r><a k='1'/><a k='2'/></r>");
        var sel = new StreamSelect(c,
        [
            new StreamStep(Axis.Child, new NodeTest(NodeTestKind.Name, new QName("", "r"))),
            new StreamStep(Axis.Child, new NodeTest(NodeTestKind.Name, new QName("", "a")), [new AttributeFilter("", "k", "2")]),
        ]);
        Assert.True(sel.MoveNext());
        Assert.Equal("2", c.GetAttribute("k"));
        Assert.False(sel.MoveNext());
    }

    [Fact]
    public void Too_many_steps_rejected()
    {
        using var c = C("<r/>");
        var steps = Enumerable.Repeat(new StreamStep(Axis.Child, new NodeTest(NodeTestKind.Wildcard)), 64).ToList();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => new StreamSelect(c, steps)).ErrorCode);
    }

    [Fact]
    public void Attribute_results_are_handles_with_parent()
    {
        using var c = C("<r><a k='1'/></r>");
        var sel = StreamSelect.FromPath(c, (Path)XPathParser.Parse("//a/@k", Ns()));
        Assert.True(sel.MoveNext());
        var attr = sel.Current;
        Assert.Equal(NodeKind.Attribute, attr.Kind);
        Assert.Equal("a", attr.Parent!.Name.Local);
        Assert.Equal("1", attr.StringValue);
        Assert.False(sel.MoveNext());
    }

    private sealed class CountingSource(IStreamTokenSource inner) : IStreamTokenSource
    {
        public int Reads;
        public bool Read() { Reads++; return inner.Read(); }
        public StreamTokenKind Kind => inner.Kind;
        public bool IsEmptyElement => inner.IsEmptyElement;
        public string NamespaceUri => inner.NamespaceUri;
        public string LocalName => inner.LocalName;
        public string Prefix => inner.Prefix;
        public string Value => inner.Value;
        public System.Xml.XmlNameTable? NameTable => inner.NameTable;
        public int AttributeCount => inner.AttributeCount;
        public bool MoveToFirstAttribute() => inner.MoveToFirstAttribute();
        public bool MoveToNextAttribute() => inner.MoveToNextAttribute();
        public bool MoveToElement() => inner.MoveToElement();
        public bool IsNamespaceDeclaration => inner.IsNamespaceDeclaration;
        public string? GetAttribute(string ns, string local) => inner.GetAttribute(ns, local);
        public bool AttributeValueEquals(string ns, string local, string value, char[] scratch) => inner.AttributeValueEquals(ns, local, value, scratch);
        public bool CanReadValueChunk => inner.CanReadValueChunk;
        public int ReadValueChunk(char[] buffer, int offset, int count) => inner.ReadValueChunk(buffer, offset, count);
        public void SkipSubtree() => inner.SkipSubtree();
        public IDictionary<string, string> GetNamespacesInScope() => inner.GetNamespacesInScope();
        public void Dispose() => inner.Dispose();
    }
}
