using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;

namespace Xslt.XPath.Tests.Streaming;

public class StreamingCursorTests
{
    internal const string Sample =
        "<?xml version='1.0'?><!--top--><r xmlns:p='urn:p' a='1' b='2'><x id='x1'>one<y>two</y>three</x><!--c--><?pi data?>" +
        "<z/><p:w p:k='v'>w1<![CDATA[<cd>]]>w2</p:w><q>  </q></r>";

    internal static StreamingCursor C(string xml, bool strip = false, bool buffering = false) =>
        StreamingCursor.FromString(xml, new StreamingOptions { StripWhitespace = strip, SubtreeBuffering = buffering });

    internal static string L(INode n) => n.Kind switch
    {
        NodeKind.Document => "/",
        NodeKind.Element => (n.Name.Namespace.Length > 0 ? "{" + n.Name.Namespace + "}" : "") + n.Name.Local,
        NodeKind.Attribute => "@" + n.Name.Local + "=" + n.StringValue,
        NodeKind.Text => "'" + n.StringValue + "'",
        NodeKind.Comment => "#" + n.StringValue,
        NodeKind.ProcessingInstruction => "?" + n.Name.Local + "=" + n.StringValue,
        _ => "ns",
    };

    // ---- basic pull loop

    [Fact]
    public void MoveNext_visits_all_node_kinds_in_document_order()
    {
        using var c = C(Sample);
        var seen = new List<string>();
        while (c.MoveNext())
        {
            var n = c.Current;
            seen.Add(n.Kind is NodeKind.Element or NodeKind.Document ? L(n) : L(n));
        }
        Assert.Equal(new[] { "/", "#top", "r", "x", "'one'", "y", "'two'", "'three'", "#c", "?pi=data", "z", "{urn:p}w", "'w1<cd>w2'", "q", "'  '" }, seen);
    }

    [Fact]
    public void Adjacent_text_and_cdata_are_merged()
    {
        using var c = C("<a>x<![CDATA[y]]>z</a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.Equal(NodeKind.Text, c.CurrentKind);
        Assert.Equal("xyz", c.Current.StringValue);
        Assert.Equal("xyz", c.CurrentText.ToString());
    }

    [Fact]
    public void Prolog_whitespace_is_not_a_node_and_cursor_finishes()
    {
        using var c = C("  <a/>  ");
        int n = 0;
        while (c.MoveNext()) n++;
        Assert.Equal(2, n);   // document + a
        Assert.True(c.IsFinished);
        Assert.False(c.MoveNext());
    }

    [Fact]
    public void StripWhitespace_drops_whitespace_only_text()
    {
        using var c = C("<a> <b/> </a>", strip: true);
        var kinds = new List<NodeKind>();
        while (c.MoveNext()) kinds.Add(c.CurrentKind);
        Assert.Equal(new[] { NodeKind.Document, NodeKind.Element, NodeKind.Element }, kinds);
    }

    [Fact]
    public void Whitespace_is_kept_by_default()
    {
        using var c = C("<a> <b/> </a>");
        int texts = 0;
        while (c.MoveNext()) if (c.CurrentKind == NodeKind.Text) texts++;
        Assert.Equal(2, texts);
    }

    [Fact]
    public void Depth_and_positions()
    {
        using var c = C("<a><b/>t<c><d/></c></a>");
        var log = new List<string>();
        while (c.MoveNext())
            log.Add($"{c.CurrentKind}:{c.Depth}:{c.Position}:{c.ElementPosition}");
        Assert.Equal(new[] { "Document:0:1:0", "Element:1:1:1", "Element:2:1:1", "Text:2:2:0", "Element:2:3:2", "Element:3:1:1" }, log);
    }

    [Fact]
    public void ChildrenSeen_counts_preceding_siblings()
    {
        using var c = C("<a><b/><b/><b/></a>");
        c.MoveNext(); c.MoveNext();
        c.MoveNext(); Assert.Equal(1, c.ChildrenSeenInParent);
        c.MoveNext(); c.MoveNext(); Assert.Equal(3, c.ChildrenSeenInParent);
        Assert.Equal(3, c.Position);
    }

    [Fact]
    public void Current_throws_when_no_current_node()
    {
        using var c = C("<a/>");
        var ex = Assert.Throws<XPathDynamicException>(() => c.Current);
        Assert.Equal("XTDE3365", ex.ErrorCode);
    }

    [Fact]
    public void Dtd_is_prohibited()
    {
        using var c = C("<!DOCTYPE a [<!ENTITY e 'x'>]><a>&e;</a>");
        Assert.ThrowsAny<System.Xml.XmlException>(() => { while (c.MoveNext()) { } });
    }

    [Fact]
    public void Malformed_xml_surfaces_xml_exception()
    {
        using var c = C("<a><b></a>");
        Assert.ThrowsAny<System.Xml.XmlException>(() => { while (c.MoveNext()) { } });
    }

    // ---- skip

    [Fact]
    public void Skip_skips_the_subtree_and_continues_with_the_next_sibling()
    {
        using var c = C("<a><b><c/><c/></b><d/></a>");
        var seen = new List<string>();
        while (c.MoveNext())
        {
            if (c.CurrentKind != NodeKind.Element) continue;
            seen.Add(c.CurrentLocalName);
            if (c.CurrentLocalName == "b") c.Skip();
        }
        Assert.Equal(new[] { "a", "b", "d" }, seen);
    }

    [Fact]
    public void Skip_on_empty_element_and_leaf_is_safe()
    {
        using var c = C("<a><e/>t<f/></a>");
        var seen = new List<string>();
        while (c.MoveNext())
        {
            seen.Add(c.CurrentKind == NodeKind.Element ? c.CurrentLocalName : c.CurrentKind.ToString());
            c.Skip();
        }
        Assert.Equal(new[] { "Document", "a" }, seen);   // skipping 'a' skips everything below it
    }

    [Fact]
    public void Skip_makes_element_handle_stale()
    {
        using var c = C("<a><b><c/></b><d/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var b = c.Current;
        c.Skip();
        Assert.False(b.IsAlive);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => b.Name).ErrorCode);
        Assert.True(c.MoveNext());
        Assert.Equal("d", c.CurrentLocalName);
    }

    [Fact]
    public void Skip_at_root_element_finishes_cleanly()
    {
        using var c = C("<a><b/></a>");
        c.MoveNext(); c.MoveNext();
        c.Skip();
        Assert.False(c.MoveNext());
        Assert.True(c.IsFinished);
    }

    // ---- stale handles

    [Fact]
    public void Text_handle_goes_stale_after_advancing()
    {
        using var c = C("<a>t<b/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var t = c.Current;
        Assert.Equal("t", t.StringValue);
        c.MoveNext();
        var ex = Assert.Throws<XPathDynamicException>(() => t.StringValue);
        Assert.Equal("XTDE3365", ex.ErrorCode);
        Assert.Contains("no longer available", ex.Message);
        Assert.Throws<XPathDynamicException>(() => t.Parent);
    }

    [Fact]
    public void Element_handle_stays_valid_while_open_and_dies_when_closed()
    {
        using var c = C("<a><b><c/></b><d/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var b = c.Current;
        c.MoveNext();   // c, inside b
        Assert.True(b.IsAlive);
        Assert.Equal("b", b.Name.Local);
        c.MoveNext();   // d
        Assert.False(b.IsAlive);
        Assert.Throws<XPathDynamicException>(() => b.Name);
    }

    [Fact]
    public void Identity_operations_work_on_stale_handles()
    {
        using var c = C("<a><b/><d/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var b = c.Current;
        c.MoveNext();
        var d = c.Current;
        Assert.True(b.CompareDocumentOrder(d) < 0);
        Assert.True(d.CompareDocumentOrder(b) > 0);
        Assert.False(b.IsSameNode(d));
        Assert.True(b.IsSameNode(b));
    }

    [Fact]
    public void Handle_is_cached_per_position()
    {
        using var c = C("<a/>");
        c.MoveNext(); c.MoveNext();
        Assert.Same(c.Current, c.Current);
    }

    [Fact]
    public void Disposed_cursor_invalidates_handles()
    {
        var c = C("<a/>");
        c.MoveNext(); c.MoveNext();
        var a = c.Current;
        c.Dispose();
        Assert.Throws<XPathDynamicException>(() => a.Name);
    }

    // ---- unsupported axes / buffering

    [Theory]
    [InlineData(Axis.Preceding)]
    [InlineData(Axis.PrecedingSibling)]
    [InlineData(Axis.Following)]
    public void Unsupported_axes_throw_XTSE3430(object axisArg)
    {
        var axis = (Axis)axisArg;
        using var c = C("<a><b/><c/></a>");
        c.MoveNext(); c.MoveNext();
        var ex = Assert.Throws<XPathDynamicException>(() => c.Current.Select(axis));
        Assert.Equal("XTSE3430", ex.ErrorCode);
        Assert.Contains("streaming", ex.Message);
    }

    [Theory]
    [InlineData(Axis.Preceding)]
    [InlineData(Axis.PrecedingSibling)]
    [InlineData(Axis.Following)]
    public void Unsupported_axes_in_StreamSelect_throw(object axisArg)
    {
        var axis = (Axis)axisArg;
        using var c = C("<a/>");
        var ex = Assert.Throws<XPathDynamicException>(() => new StreamSelect(c, [new StreamStep(axis, new NodeTest(NodeTestKind.AnyNode))]));
        Assert.Equal("XTSE3430", ex.ErrorCode);
    }

    [Fact]
    public void Element_string_value_throws_and_does_not_consume()
    {
        using var c = C("<a><b>x</b><c/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var b = c.Current;
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => b.StringValue).ErrorCode);
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => b.TypedValue).ErrorCode);
        Assert.True(c.MoveNext());
        Assert.Equal(NodeKind.Text, c.CurrentKind);   // nothing was consumed
    }

    [Fact]
    public void ConsumeStringValue_returns_string_value_and_continues_after_element()
    {
        using var c = C("<a><b>x<i>y</i><!--no-->z</b><c/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var b = c.Current;
        Assert.Equal("xyz", c.ConsumeStringValue());
        Assert.False(c.HasCurrent);
        Assert.True(b.IsAlive);   // end tag not processed yet
        Assert.True(c.MoveNext());
        Assert.Equal("c", c.CurrentLocalName);
        Assert.False(b.IsAlive);
    }

    [Fact]
    public void ConsumeText_of_empty_element_is_empty_and_keeps_position()
    {
        using var c = C("<a><e/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.True(c.ConsumeText().IsEmpty);
        Assert.True(c.HasCurrent);
    }

    [Fact]
    public void Materialize_requires_opt_in()
    {
        using var c = C("<a><b/></a>");
        c.MoveNext(); c.MoveNext();
        var ex = Assert.Throws<XPathDynamicException>(() => c.Current.Materialize());
        Assert.Equal("XTSE3430", ex.ErrorCode);
    }

    [Fact]
    public void Materialize_builds_in_memory_fragment_for_only_that_subtree()
    {
        using var c = C("<r xmlns:p='urn:p'><x k='1'>a<p:y/>b</x><z/></r>", buffering: true);
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var doc = c.Current.Materialize();
        var x = doc.Root.Children.Single();
        Assert.Equal("x", x.Name.Local);
        Assert.Equal("1", x.Attributes.Single().StringValue);
        Assert.Equal("ab", x.StringValue);
        Assert.Equal("urn:p", ((XdmNode)x).Children.OfType<XdmNode>().Single(n => n.Kind == NodeKind.Element).Name.Namespace);
        // preceding axis works inside the buffered fragment
        var y = ((XdmNode)x).Children.OfType<XdmNode>().Single(n => n.Kind == NodeKind.Element);
        Assert.Single(y.PrecedingSiblings());
        // the stream continues with z; r handle is still alive
        Assert.True(c.MoveNext());
        Assert.Equal("z", c.CurrentLocalName);
    }

    [Fact]
    public void Materialize_of_text_comment_and_pi()
    {
        using var c = C("<a>t<!--c--><?p d?></a>", buffering: true);
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.Equal("t", c.Current.Materialize().Root.StringValue);
        c.MoveNext();
        Assert.Equal(NodeKind.Comment, c.Current.Materialize().Root.Children.Single().Kind);
        c.MoveNext();
        Assert.Equal("p", c.Current.Materialize().Root.Children.Single().Name.Local);
    }

    [Fact]
    public void Materialize_document_node_is_rejected()
    {
        using var c = C("<a/>", buffering: true);
        c.MoveNext();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => c.Current.Materialize()).ErrorCode);
    }

    // ---- names, namespaces, attributes

    [Fact]
    public void Namespaced_element_and_attribute_names()
    {
        using var c = C(Sample);
        while (c.MoveNext() && c.CurrentLocalName != "w") { }
        Assert.Equal("urn:p", c.CurrentNamespace);
        Assert.Equal("p", c.CurrentPrefix);
        var attr = c.Current.Attributes.Cast<StreamNode>().Single();
        Assert.Equal(new QName("urn:p", "k"), attr.Name);
        Assert.Equal("v", attr.StringValue);
    }

    [Fact]
    public void Attributes_exclude_namespace_declarations_and_follow_document_order()
    {
        using var c = C(Sample);
        while (c.MoveNext() && c.CurrentLocalName != "r") { }
        var attrs = c.Current.Attributes.Cast<StreamNode>().ToList();
        Assert.Equal(new[] { "a", "b" }, attrs.Select(a => a.Name.Local));
        Assert.True(attrs[0].CompareDocumentOrder(attrs[1]) < 0);
        Assert.True(c.Current.CompareDocumentOrder(attrs[0]) < 0);
        Assert.True(c.Current.Attributes.Any());
        // the element is still current afterwards
        Assert.True(c.Current.IsCurrentNode);
        Assert.Equal("r", c.CurrentLocalName);
    }

    [Fact]
    public void Attribute_parent_is_its_element_and_attribute_handles_live_while_owner_open()
    {
        using var c = C("<a k='v'><b/></a>");
        c.MoveNext(); c.MoveNext();
        var attr = c.Current.Attributes.Cast<StreamNode>().Single();
        c.MoveNext();   // inside a
        Assert.True(attr.IsAlive);
        Assert.Equal("a", attr.Parent!.Name.Local);
        Assert.Equal("v", attr.StringValue);
        Assert.Empty(StreamAxes.FollowingSibling(attr));
        c.MoveNext();   // leave a
        Assert.False(attr.IsAlive);
    }

    [Fact]
    public void Attributes_require_the_element_to_be_current()
    {
        using var c = C("<a k='v'><b/></a>");
        c.MoveNext(); c.MoveNext();
        var a = c.Current;
        c.MoveNext();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => a.Attributes.ToList()).ErrorCode);
    }

    [Fact]
    public void GetAttribute_and_AttributeEquals()
    {
        using var c = C("<a k='v' xmlns:p='urn:p' p:z='1'/>");
        c.MoveNext(); c.MoveNext();
        Assert.Equal("v", c.GetAttribute("k"));
        Assert.Equal("1", c.GetAttribute("z", "urn:p"));
        Assert.Null(c.GetAttribute("nope"));
        Assert.True(c.AttributeEquals("k", "", "v"));
        Assert.False(c.AttributeEquals("k", "", "vv"));
        Assert.False(c.AttributeEquals("k", "", ""));
        Assert.False(c.AttributeEquals("missing", "", "v"));
        Assert.True(c.Current.IsCurrentNode);
    }

    [Fact]
    public void InScopeNamespaces_for_current_element()
    {
        using var c = C("<a xmlns='urn:d' xmlns:p='urn:p'><b/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var ns = c.GetInScopeNamespaces();
        Assert.Equal("urn:p", ns["p"]);
        Assert.Equal("urn:d", ns[""]);
    }

    [Fact]
    public void MatchesName_matches_by_span()
    {
        using var c = C("<a xmlns='urn:d'><b/></a>");
        c.MoveNext(); c.MoveNext();
        Assert.True(c.MatchesName("urn:d", "a"));
        Assert.False(c.MatchesName("", "a"));
        Assert.False(c.MatchesName("urn:d", "b"));
        c.MoveNext();
        Assert.True(c.MatchesName("urn:d".AsSpan(), "b".AsSpan()));
    }

    [Fact]
    public void NameMatcher_covers_all_test_kinds()
    {
        using var c = C("<a xmlns:p='urn:p'><p:b/>t<!--c--><?pi x?></a>");
        var t = c.NameTable;
        var any = NameMatcher.Create(new NodeTest(NodeTestKind.Wildcard), t);
        var byName = NameMatcher.Create(new NodeTest(NodeTestKind.Name, new QName("urn:p", "b")), t);
        var nsw = NameMatcher.Create(new NodeTest(NodeTestKind.NsWildcard, Local: "b"), t);
        var pw = NameMatcher.Create(new NodeTest(NodeTestKind.PrefixWildcard, Namespace: "urn:p"), t);
        var txt = NameMatcher.Create(new NodeTest(NodeTestKind.Text), t);
        var cm = NameMatcher.Create(new NodeTest(NodeTestKind.Comment), t);
        var pi = NameMatcher.Create(new NodeTest(NodeTestKind.PI, Local: "pi"), t);
        var pi2 = NameMatcher.Create(new NodeTest(NodeTestKind.PI, Local: "other"), t);
        var node = NameMatcher.Create(new NodeTest(NodeTestKind.AnyNode), t);
        var res = new List<string>();
        while (c.MoveNext())
        {
            var k = c.CurrentKind;
            string s = k.ToString() + ":";
            if (c.Matches(any)) s += "W";
            if (c.Matches(byName)) s += "N";
            if (c.Matches(nsw)) s += "L";
            if (c.Matches(pw)) s += "P";
            if (c.Matches(txt)) s += "T";
            if (c.Matches(cm)) s += "C";
            if (c.Matches(pi)) s += "I";
            if (c.Matches(pi2)) s += "X";
            if (c.Matches(node)) s += "A";
            res.Add(s);
        }
        Assert.Equal(new[] { "Document:A", "Element:WA", "Element:WNLPA", "Text:TA", "Comment:CA", "ProcessingInstruction:IA" }, res);
    }

    [Fact]
    public void NameMatcher_falls_back_to_string_compare_without_name_table()
    {
        using var c = C("<a><b/></a>");
        var m = NameMatcher.Create(new NodeTest(NodeTestKind.Name, new QName("", new string("b".ToCharArray()))), null);
        c.MoveNext(); c.MoveNext(); Assert.False(c.Matches(m));
        c.MoveNext(); Assert.True(c.Matches(m));
        Assert.True(m.MatchesSpan(NodeKind.Element, "", "b"));
        Assert.False(m.MatchesSpan(NodeKind.Attribute, "", "b"));
    }

    // ---- comments, PIs, mixed content

    [Fact]
    public void Comment_and_pi_values()
    {
        using var c = C("<a><!--hello--><?tgt some data?></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.Equal("hello", c.Current.StringValue);
        Assert.Equal("hello", c.Current.TypedValue.StringValue);
        Assert.IsType<XsString>(c.Current.TypedValue);
        c.MoveNext();
        Assert.Equal("tgt", c.Current.Name.Local);
        Assert.Equal("some data", c.Current.StringValue);
        Assert.True(c.Current.HasName);
    }

    [Fact]
    public void Mixed_content_text_nodes_in_order()
    {
        using var c = C("<p>Hello <b>big</b> world<i/>!</p>");
        var s = new List<string>();
        while (c.MoveNext())
            if (c.CurrentKind == NodeKind.Text) s.Add(c.Current.StringValue);
            else if (c.CurrentKind == NodeKind.Element) s.Add("<" + c.CurrentLocalName + ">");
        Assert.Equal(new[] { "<p>", "Hello ", "<b>", "big", " world", "<i>", "!" }, s);
    }

    [Fact]
    public void Large_text_node_exceeding_initial_buffer()
    {
        var big = new string('x', 100_000) + "&amp;" + new string('y', 5000);
        using var c = C("<a>" + big + "</a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.Equal(new string('x', 100_000) + "&" + new string('y', 5000), c.Current.StringValue);
    }

    [Fact]
    public void Typed_value_is_untyped_atomic_for_text_and_attributes()
    {
        using var c = C("<a k='7'>t</a>");
        c.MoveNext(); c.MoveNext();
        var attr = c.Current.Attributes.Cast<StreamNode>().Single();
        Assert.IsType<XsUntypedAtomic>(attr.TypedValue);
        c.MoveNext();
        Assert.IsType<XsUntypedAtomic>(c.Current.TypedValue);
    }

    [Fact]
    public void Document_order_sequence_numbers_are_strictly_increasing()
    {
        using var c = C(Sample);
        long last = -1;
        while (c.MoveNext())
        {
            var n = c.Current;
            Assert.True(n.SequenceNumber > last);
            last = n.SequenceNumber;
            if (n.Kind == NodeKind.Element)
                foreach (StreamNode a in n.Attributes) { Assert.True(a.SequenceNumber > last); last = a.SequenceNumber; }
        }
    }

    [Fact]
    public void Nodes_of_different_cursors_order_by_cursor_and_foreign_nodes_throw()
    {
        using var c1 = C("<a/>"); using var c2 = C("<a/>");
        c1.MoveNext(); c2.MoveNext();
        Assert.NotEqual(0, c1.Current.CompareDocumentOrder(c2.Current));
        var tree = XdmTreeBuilder.Parse("<a/>");
        Assert.Throws<NotSupportedException>(() => c1.Current.CompareDocumentOrder(tree.Root));
        Assert.False(c1.Current.IsSameNode(tree.Root));
    }

    [Fact]
    public void Pooled_stack_handles_deep_nesting()
    {
        const int depth = 500;
        var xml = string.Concat(Enumerable.Range(0, depth).Select(i => "<e" + (i % 3) + ">")) + "t" +
                  string.Concat(Enumerable.Range(0, depth).Reverse().Select(i => "</e" + (i % 3) + ">"));
        using var c = C(xml);
        int max = 0;
        while (c.MoveNext()) max = Math.Max(max, c.Depth);
        Assert.Equal(depth + 1, max);
    }

    [Fact]
    public void Source_can_be_created_from_stream_and_reader()
    {
        using var ms = new MemoryStream("<a><b/></a>"u8.ToArray());
        using var c = StreamingCursor.Create(ms);
        int n = 0; while (c.MoveNext()) n++;
        Assert.Equal(3, n);
        using var r = System.Xml.XmlReader.Create(new StringReader("<a/>"));
        using var c2 = StreamingCursor.Create(r);
        Assert.True(c2.MoveNext());
    }
}
