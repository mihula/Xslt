using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.XPath.Tests.Streaming;

/// <summary>Package T2: bounded windows with ancestor skeleton, streaming copy to a sink, consume-once rules, StreamSelect.CanDrive.</summary>
public class StreamingWindowTests
{
    private const string Doc =
        "<?xml version='1.0'?><r xmlns='urn:d' xmlns:p='urn:p' a='1'><g k='v' p:z='q'><item id='a'>A<!--c--><?pi d?><b/>tail</item>" +
        "<item id='b' xmlns:q='urn:q'><![CDATA[<x>]]><s xmlns=''>in</s></item></g><other>skip</other><item id='c'/></r>";

    private static StreamingCursor Cur(string xml, bool ancestors = true) =>
        StreamingCursor.FromString(xml, new StreamingOptions { SubtreeBuffering = true, TrackAncestors = ancestors });

    /// <summary>Moves to the n-th (1-based) element called <paramref name="local"/>.</summary>
    private static void Goto(StreamingCursor c, string local, int nth = 1)
    {
        while (c.MoveNext())
            if (c.CurrentKind == NodeKind.Element && c.CurrentLocalName == local && --nth == 0) return;
        throw new InvalidOperationException("element not found: " + local);
    }

    private static XdmNode RefElement(XdmDocument d, string local, int nth = 1)
    {
        foreach (var n in NodeAxes.Select(d.Root, Axis.Descendant))
            if (n.Kind == NodeKind.Element && n.Name.Local == local && --nth == 0) return (XdmNode)n;
        throw new InvalidOperationException("element not found: " + local);
    }

    // ---- minimal canonical serializer (names, in-scope namespaces sorted, attributes, content)

    private static string OpenTag(XdmNode e)
    {
        var sb = new StringBuilder("<");
        Name(sb, e.Name);
        foreach (var (p, u) in e.InScopeNamespaces().Where(x => x.prefix != "xml").OrderBy(x => x.prefix, StringComparer.Ordinal))
            sb.Append(" xmlns").Append(p.Length > 0 ? ":" + p : "").Append("='").Append(u).Append('\'');
        foreach (var a in e.Attributes)
        {
            sb.Append(' ');
            Name(sb, a.Name);
            sb.Append("='").Append(a.StringValue).Append('\'');
        }
        return sb.Append('>').ToString();
    }

    private static void Name(StringBuilder sb, QName n) => sb.Append(n.Prefix.Length > 0 ? n.Prefix + ":" : "").Append(n.Local).Append('{').Append(n.Namespace).Append('}');

    private static string Ser(INode n)
    {
        var sb = new StringBuilder();
        Ser(n, sb);
        return sb.ToString();
    }

    private static void Ser(INode n, StringBuilder sb)
    {
        switch (n.Kind)
        {
            case NodeKind.Element:
                sb.Append(OpenTag((XdmNode)n));
                foreach (var c in n.Children) Ser(c, sb);
                sb.Append("</>");
                break;
            case NodeKind.Text: sb.Append("T[").Append(n.StringValue).Append(']'); break;
            case NodeKind.Comment: sb.Append("C[").Append(n.StringValue).Append(']'); break;
            case NodeKind.ProcessingInstruction: sb.Append("P[").Append(n.Name.Local).Append(' ').Append(n.StringValue).Append(']'); break;
        }
    }

    /// <summary>Open tags of the ancestor chain (root element first), without any sibling.</summary>
    private static string Chain(XdmNode e)
    {
        var l = new List<string>();
        for (var p = e.Parent; p is { Kind: NodeKind.Element }; p = p.Parent) l.Insert(0, OpenTag((XdmNode)p));
        return string.Concat(l);
    }

    private sealed class TreeSink : IStreamContentSink
    {
        public readonly XdmTreeBuilder B = new();
        public void StartElement(QName name) => B.StartElement(name);
        public void Attribute(QName name, string value) => B.Attribute(name, value);
        public void Namespace(string prefix, string uri) => B.Namespace(prefix, uri);
        public void EndElement() => B.EndElement();
        public void Text(string value) => B.Text(value);
        public void Comment(string value) => B.Comment(value);
        public void ProcessingInstruction(string target, string data) => B.ProcessingInstruction(target, data);
    }

    // ---- window correctness

    [Theory]
    [InlineData("r", 1)]
    [InlineData("g", 1)]
    [InlineData("item", 1)]
    [InlineData("item", 2)]
    [InlineData("b", 1)]
    [InlineData("s", 1)]
    [InlineData("other", 1)]
    [InlineData("item", 3)]
    public void Window_equals_subtree_of_materialised_document_and_carries_ancestor_chain(string local, int nth)
    {
        var reference = XdmTreeBuilder.Parse(Doc);
        var expected = RefElement(reference, local, nth);
        using var c = Cur(Doc);
        Goto(c, local, nth);
        var w = c.MaterializeWindow();
        Assert.Equal(Ser(expected), Ser(w.Element));
        Assert.Equal(Chain(expected), Chain(w.Element));
        Assert.False(c.HasCurrent);
    }

    [Fact]
    public void Window_has_no_siblings_of_the_window_or_of_its_ancestors()
    {
        using var c = Cur(Doc);
        Goto(c, "item", 2);
        var w = c.MaterializeWindow();
        var root = w.Document.Root.Children.Single();
        Assert.Equal("r", root.Name.Local);
        var g = root.Children.Single();
        Assert.Equal("g", g.Name.Local);
        Assert.Equal(new[] { "item" }, g.Children.Select(x => x.Name.Local));
        Assert.Equal("b", w.Element.Attributes.Single(a => a.Name.Local == "id").StringValue);
        Assert.Empty(NodeAxes.Select(w.Element, Axis.PrecedingSibling));
        Assert.Equal("v", g.Attributes.Single(a => a.Name.Local == "k").StringValue);
        Assert.Equal(2, w.Stats.AncestorCount);
    }

    [Fact]
    public void Cursor_continues_after_a_window_with_the_following_nodes()
    {
        using var c = Cur(Doc);
        Goto(c, "g");
        c.MaterializeWindow();
        Assert.True(c.MoveNext());
        Assert.Equal("other", c.CurrentLocalName);
        Assert.True(c.Current.Parent is { } p && p.Name.Local == "r");
    }

    [Fact]
    public void Window_without_ancestors_is_the_bare_subtree()
    {
        using var c = Cur(Doc, ancestors: false);
        Goto(c, "item", 2);
        var w = c.MaterializeWindow(new StreamWindowOptions { WithAncestors = false });
        Assert.Equal(0, w.Stats.AncestorCount);
        Assert.Null(w.Element.Parent is { Kind: NodeKind.Element } p ? p : null);
    }

    [Fact]
    public void Ancestors_without_TrackAncestors_are_refused_but_the_root_element_works()
    {
        using var c = Cur(Doc, ancestors: false);
        Goto(c, "item");
        var ex = Assert.Throws<XPathDynamicException>(() => c.MaterializeWindow());
        Assert.Equal("XTSE3430", ex.ErrorCode);
        using var c2 = Cur(Doc, ancestors: false);
        Goto(c2, "r");
        Assert.Equal(Ser(RefElement(XdmTreeBuilder.Parse(Doc), "r")), Ser(c2.MaterializeWindow().Element));
    }

    [Fact]
    public void Window_requires_SubtreeBuffering()
    {
        using var c = StreamingCursor.FromString(Doc);
        Goto(c, "r");
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => c.MaterializeWindow()).ErrorCode);
    }

    [Fact]
    public void Window_of_non_element_is_refused()
    {
        using var c = Cur("<a>t<!--x--></a>");
        Goto(c, "a");
        c.MoveNext();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => c.MaterializeWindow()).ErrorCode);
    }

    [Fact]
    public void Window_runs_the_evaluator_with_ancestor_navigation()
    {
        using var c = Cur(Doc);
        Goto(c, "item", 2);
        var w = c.MaterializeWindow();
        var r = Xslt.XPath.Evaluation.XPathExpression.Compile("string-join((ancestor::*/local-name(), ../@k, @id), ',')").Evaluate(w.Element);
        Assert.Equal("r,g,v,b", string.Join("", r.Select(i => i.StringValue)));
    }

    [Fact]
    public void Window_sequence_number_is_the_cursor_sequence_number()
    {
        using var c = Cur(Doc);
        Goto(c, "item");
        long seq = c.Current.SequenceNumber;
        Assert.Equal(seq, c.MaterializeWindow().SequenceNumber);
    }

    // ---- size accounting and limits

    [Fact]
    public void Stats_count_nodes_and_characters_including_the_skeleton()
    {
        const string xml = "<r a='12'><g k='v'><i x='abc'>hello<!--cc--><?p dd?><e/></i></g></r>";
        using var c = Cur(xml);
        Goto(c, "i");
        var s = c.MaterializeWindow().Stats;
        // r + @a, g + @k, i + @x, text, comment, pi, e = 10 nodes; characters 2 + 1 + 3 + 5 + 2 + 2 = 15
        Assert.Equal(10, s.Nodes);
        Assert.Equal(15, s.Characters);
        Assert.Equal(2, s.AncestorCount);
    }

    [Fact]
    public void Limits_equal_to_the_size_pass_and_one_less_fails()
    {
        const string xml = "<r a='12'><g k='v'><i x='abc'>hello<e/></i></g></r>";
        using (var c = Cur(xml))
        {
            Goto(c, "i");
            Assert.Equal(8, c.MaterializeWindow(new StreamWindowOptions { MaxNodes = 8, MaxCharacters = 11 }).Stats.Nodes);
        }
        using (var c = Cur(xml))
        {
            Goto(c, "i");
            var ex = Assert.Throws<StreamWindowLimitException>(() => c.MaterializeWindow(new StreamWindowOptions { MaxNodes = 7 }));
            Assert.Equal("STRM0001", ex.ErrorCode);
            Assert.True(c.IsFinished);
        }
        using (var c = Cur(xml))
        {
            Goto(c, "i");
            Assert.Throws<StreamWindowLimitException>(() => c.MaterializeWindow(new StreamWindowOptions { MaxCharacters = 10 }));
        }
    }

    [Fact]
    public void Limit_is_enforced_before_a_huge_subtree_is_fully_read()
    {
        var sb = new StringBuilder("<r><big>");
        for (int i = 0; i < 5000; i++) sb.Append("<e/>");
        sb.Append("</big></r>");
        using var c = Cur(sb.ToString());
        Goto(c, "big");
        Assert.Throws<StreamWindowLimitException>(() => c.MaterializeWindow(new StreamWindowOptions { MaxNodes = 100 }));
    }

    // ---- consume-once and handle lifetime

    [Fact]
    public void A_node_can_be_consumed_only_once()
    {
        using var c = Cur(Doc);
        Goto(c, "item");
        var h = c.Current;
        Assert.False(h.IsConsumed);
        h.MaterializeWindow();
        Assert.True(h.IsConsumed);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => h.MaterializeWindow()).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => h.ConsumeStringValue()).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => h.CopyTo(new TreeSink())).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => c.CopyCurrentTo(new TreeSink())).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => c.MaterializeWindow()).ErrorCode);
    }

    [Fact]
    public void Consuming_the_string_value_consumes_the_node()
    {
        using var c = Cur(Doc);
        Goto(c, "item");
        var h = c.Current;
        Assert.Equal("A" + "tail", h.ConsumeStringValue());
        Assert.True(h.IsConsumed);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => h.MaterializeWindow()).ErrorCode);
    }

    [Fact]
    public void Handle_that_the_cursor_moved_past_is_rejected_by_RequireCurrent()
    {
        using var c = Cur(Doc);
        Goto(c, "g");
        var g = c.Current;
        c.MoveNext();
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => g.RequireCurrent()).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => g.MaterializeWindow()).ErrorCode);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => c.RequireCurrent(g)).ErrorCode);
        c.Current.RequireCurrent();
    }

    [Fact]
    public void Leaf_handle_dies_when_the_cursor_moves()
    {
        using var c = Cur("<a>t<b/></a>");
        Goto(c, "a");
        c.MoveNext();
        var t = c.Current;
        t.RequireCurrent();
        c.MoveNext();
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => t.CopyTo(new TreeSink())).ErrorCode);
    }

    [Fact]
    public void Existing_Materialize_still_works_and_marks_consumed()
    {
        using var c = Cur(Doc);
        Goto(c, "item", 2);
        var h = c.Current;
        var d = h.Materialize();
        Assert.Equal(Ser(RefElement(XdmTreeBuilder.Parse(Doc), "item", 2)), Ser(d.Root.Children.Single()));
        Assert.True(h.IsConsumed);
    }

    // ---- streaming copy

    [Theory]
    [InlineData("r", 1)]
    [InlineData("g", 1)]
    [InlineData("item", 2)]
    [InlineData("s", 1)]
    [InlineData("item", 3)]
    public void CopyCurrentTo_matches_the_subtree_of_a_materialised_document(string local, int nth)
    {
        var expected = RefElement(XdmTreeBuilder.Parse(Doc), local, nth);
        using var c = Cur(Doc, ancestors: false);
        Goto(c, local, nth);
        var sink = new TreeSink();
        c.Current.CopyTo(sink);
        var copy = sink.B.Complete();
        Assert.Equal(Ser(expected), Ser(copy.Root.Children.Single()));
        Assert.False(c.HasCurrent);
    }

    [Fact]
    public void CopyCurrentTo_then_continues_with_the_next_node()
    {
        using var c = Cur(Doc, ancestors: false);
        Goto(c, "g");
        c.CopyCurrentTo(new TreeSink());
        Assert.True(c.MoveNext());
        Assert.Equal("other", c.CurrentLocalName);
    }

    [Fact]
    public void CopyCurrentTo_leaf_nodes_do_not_consume()
    {
        using var c = Cur("<a>txt<!--cm--><?pi dt?></a>");
        Goto(c, "a");
        c.MoveNext();
        var s = new TreeSink();
        s.B.StartElement(new QName("", "w"));
        c.CopyCurrentTo(s);
        Assert.True(c.HasCurrent);
        c.MoveNext(); c.CopyCurrentTo(s);
        c.MoveNext(); c.CopyCurrentTo(s);
        s.B.EndElement();
        Assert.Equal("<>T[txt]C[cm]P[pi dt]</>".Replace("<>", "<w{}>"), Ser(s.B.Complete().Root.Children.Single()));
    }

    [Fact]
    public void CopyCurrentTo_document_node_is_refused()
    {
        using var c = Cur(Doc);
        c.MoveNext();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => c.CopyCurrentTo(new TreeSink())).ErrorCode);
    }

    [Fact]
    public void ConsumeStringValueTo_sink_and_builder()
    {
        using var c = Cur(Doc, ancestors: false);
        Goto(c, "item");
        var s = new TreeSink();
        s.B.StartElement(new QName("", "w"));
        c.ConsumeStringValueTo(s);
        s.B.EndElement();
        Assert.Equal("Atail", s.B.Complete().Root.StringValue);
        Goto(c, "item");
        var sb = new StringBuilder();
        c.ConsumeStringValueTo(sb);
        Assert.Equal("<x>in", sb.ToString());
        Assert.False(c.HasCurrent);
    }

    // ---- StreamSelect.CanDrive

    private static Path P(string xpath) => (Path)XPathParser.Parse(xpath, new StaticNamespaces().Add("p", "urn:p"));

    [Theory]
    [InlineData("//item")]
    [InlineData("/r/g/item[@id='b']")]
    [InlineData("//item[@id and @k='1']/@id")]
    [InlineData("//item/text()")]
    [InlineData("/descendant-or-self::node()/self::item")]
    [InlineData("//p:*")]
    public void CanDrive_accepts(string xpath)
    {
        Assert.True(StreamSelect.CanDrive(P(xpath), out var why), why);
        Assert.Null(why);
        using var c = StreamingCursor.FromString("<r/>");
        StreamSelect.FromPath(c, P(xpath));   // agrees with FromPath
    }

    [Theory]
    [InlineData("//item[1]", "positional")]
    [InlineData("//item[last()]", "positional")]
    [InlineData("//item[b]", "streamable")]
    [InlineData("//item/..", "parent")]
    [InlineData("//item/following-sibling::x", "followingsibling")]
    [InlineData("//item/ancestor::r", "ancestor")]
    [InlineData("//item/preceding::x", "preceding")]
    [InlineData("//@id/..", "attribute")]
    [InlineData("//item[@id!='x']", "streamable")]
    public void CanDrive_refuses_and_agrees_with_FromPath(string xpath, string reasonPart)
    {
        Assert.False(StreamSelect.CanDrive(P(xpath), out var why));
        Assert.Contains(reasonPart, why, StringComparison.OrdinalIgnoreCase);
        using var c = StreamingCursor.FromString("<r/>");
        Assert.Throws<XPathDynamicException>(() => StreamSelect.FromPath(c, P(xpath)));
    }

    [Fact]
    public void CanDrive_limits_and_axis_facts()
    {
        var steps = Enumerable.Repeat(new StreamStep(Axis.Child, new NodeTest(NodeTestKind.Wildcard)), StreamSelect.MaxSteps + 1).ToArray();
        Assert.False(StreamSelect.CanDrive(steps, out var why));
        Assert.Contains("63", why);
        Assert.True(StreamSelect.CanDrive(steps.Take(StreamSelect.MaxSteps).ToArray(), out _));
        Assert.True(StreamSelect.IsDrivableAxis(Axis.Descendant));
        Assert.False(StreamSelect.IsDrivableAxis(Axis.Parent));
        Assert.False(StreamSelect.IsDrivableAxis(Axis.FollowingSibling));
    }
}
