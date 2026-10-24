using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;
using static Xslt.XPath.Tests.Streaming.StreamingCursorTests;

namespace Xslt.XPath.Tests.Streaming;

/// <summary>Streaming axes compared against the in-memory tree (NodeAxes) on the same document.</summary>
public class StreamingAxesTests
{
    private static readonly Axis[] Supported =
    [
        Axis.Child, Axis.Descendant, Axis.DescendantOrSelf, Axis.Self, Axis.Attribute,
        Axis.Parent, Axis.Ancestor, Axis.AncestorOrSelf, Axis.FollowingSibling,
    ];

    public static IEnumerable<object[]> SupportedAxes() => Supported.Select(a => new object[] { a });

    private const string Doc2 =
        "<root xmlns:n='urn:n' id='r'><a k='1'>x<b>y<c/>z</b><!--cm--><?pi d?>w</a><n:a n:k='2'><b/></n:a>tail<d/><e>1<f>2</f>3</e></root>";

    [Theory]
    [MemberData(nameof(SupportedAxes))]
    public void Axis_matches_tree_for_every_node_of_sample(object axisArg)
    {
        var axis = (Axis)axisArg;
        CompareAll(Sample, axis);
    }

    [Theory]
    [MemberData(nameof(SupportedAxes))]
    public void Axis_matches_tree_for_every_node_of_second_document(object axisArg)
    {
        var axis = (Axis)axisArg;
        CompareAll(Doc2, axis);
    }

    private static void CompareAll(string xml, Axis axis)
    {
        var tree = XdmTreeBuilder.Parse(xml);
        var nodes = tree.Root.DescendantsOrSelf().ToList();
        for (int i = 0; i < nodes.Count; i++)
        {
            var expected = string.Join(" ", NodeAxes.Select(nodes[i], axis).Select(L));
            using var c = C(xml);
            for (int k = 0; k <= i; k++) Assert.True(c.MoveNext());
            var actual = string.Join(" ", c.Current.Select(axis).Select(L));
            Assert.True(expected == actual, $"axis {axis} node #{i} ({L(nodes[i])}): expected [{expected}] actual [{actual}]");
        }
    }

    [Fact]
    public void Full_traversal_via_Children_and_Attributes_equals_tree_dump()
    {
        var tree = XdmTreeBuilder.Parse(Doc2);
        using var c = C(Doc2);
        c.MoveNext();
        Assert.Equal(Dump(tree.Root), Dump(c.Current));
        Assert.False(c.MoveNext());
    }

    private static string Dump(INode n)
    {
        var sb = new StringBuilder(L(n));
        if (n.Kind == NodeKind.Element)
            foreach (var a in n.Attributes) sb.Append(' ').Append(L(a));
        if (n.Kind is NodeKind.Element or NodeKind.Document)
        {
            sb.Append('(');
            foreach (var ch in n.Children) sb.Append(Dump(ch)).Append(',');
            sb.Append(')');
        }
        return sb.ToString();
    }

    [Fact]
    public void Children_then_cursor_continues_after_element()
    {
        using var c = C("<r><a><x/></a><b/></r><!--after-->".Replace("<!--after-->", ""));
        c.MoveNext(); c.MoveNext();
        var names = c.Current.Children.Select(n => n.Name.Local).ToList();
        Assert.Equal(new[] { "a", "b" }, names);
        Assert.False(c.MoveNext());
    }

    [Fact]
    public void Children_of_empty_element_is_empty_and_leaves_cursor()
    {
        using var c = C("<r><e/><f/></r>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        Assert.Empty(c.Current.Children);
        Assert.True(c.MoveNext());
        Assert.Equal("f", c.CurrentLocalName);
    }

    [Fact]
    public void Children_allows_consumer_to_descend_on_its_own()
    {
        using var c = C("<r><a><x/><x/></a><b/></r>");
        c.MoveNext(); c.MoveNext();
        var seen = new List<string>();
        foreach (var ch in c.Current.Children)
        {
            seen.Add(ch.Name.Local);
            if (ch.Name.Local == "a") foreach (var g in ch.Children) seen.Add("  " + g.Name.Local);
        }
        Assert.Equal(new[] { "a", "  x", "  x", "b" }, seen);
    }

    [Fact]
    public void Descendant_axis_requires_current_node()
    {
        using var c = C("<r><a><x/></a></r>");
        c.MoveNext(); c.MoveNext();
        var r = c.Current;
        c.MoveNext();
        var ex = Assert.Throws<XPathDynamicException>(() => r.Select(Axis.Descendant).ToList());
        Assert.Equal("XTSE3430", ex.ErrorCode);
    }

    [Fact]
    public void Descendant_walk_invalidates_earlier_nodes()
    {
        using var c = C("<r><a/><b/></r>");
        c.MoveNext(); c.MoveNext();
        var list = c.Current.Select(Axis.Descendant).Cast<StreamNode>().ToList();
        Assert.Equal(2, list.Count);
        Assert.Equal("XTDE3365", Assert.Throws<XPathDynamicException>(() => list[0].Name).ErrorCode);
    }

    [Fact]
    public void Parent_and_ancestors_come_from_the_stack()
    {
        using var c = C("<a><b><c>t</c></b></a>");
        while (c.MoveNext() && c.CurrentKind != NodeKind.Text) { }
        var t = c.Current;
        Assert.Equal("c", t.Parent!.Name.Local);
        Assert.Equal(new[] { "c", "b", "a" }, t.Select(Axis.Ancestor).Where(n => n.Kind == NodeKind.Element).Select(n => n.Name.Local));
        Assert.Equal(NodeKind.Document, t.Select(Axis.Ancestor).Last().Kind);
        Assert.Null(t.Select(Axis.Ancestor).Last().Parent);
    }

    [Fact]
    public void Parent_handle_properties_work_while_descendants_are_current()
    {
        using var c = C("<a id='1'><b/></a>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var a = (StreamNode)c.Current.Parent!;
        Assert.Equal("a", a.Name.Local);
        Assert.Equal(1, a.Position);
        Assert.Equal(1, a.Depth);
        // attributes of a no longer readable (cursor left a's start tag)
        Assert.Throws<XPathDynamicException>(() => a.Attributes.ToList());
    }

    [Fact]
    public void FollowingSibling_requires_current_and_skips_own_subtree()
    {
        using var c = C("<r><a><deep/></a>t<b/><!--c--></r>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var sibs = c.Current.Select(Axis.FollowingSibling).Select(L).ToList();
        Assert.Equal(new[] { "'t'", "b", "#c" }, sibs);
    }

    [Fact]
    public void FollowingSibling_after_descending_throws()
    {
        using var c = C("<r><a><deep/></a><b/></r>");
        c.MoveNext(); c.MoveNext(); c.MoveNext();
        var a = c.Current;
        c.MoveNext();
        Assert.Equal("XTSE3430", Assert.Throws<XPathDynamicException>(() => a.Select(Axis.FollowingSibling).ToList()).ErrorCode);
    }

    [Fact]
    public void Self_axis_and_IsSupported()
    {
        using var c = C("<a/>");
        c.MoveNext(); c.MoveNext();
        Assert.Same(c.Current, c.Current.Select(Axis.Self).Single());
        foreach (var a in Supported) Assert.True(StreamAxes.IsSupported(a));
        Assert.False(StreamAxes.IsSupported(Axis.Preceding));
        Assert.False(StreamAxes.IsSupported(Axis.Following));
        Assert.False(StreamAxes.IsSupported(Axis.PrecedingSibling));
    }

    [Fact]
    public void Position_of_preceding_siblings_works_without_a_tree()
    {
        using var c = C("<r><i/><i/><j/><i/></r>");
        var positions = new List<int>();
        while (c.MoveNext())
            if (c.CurrentKind == NodeKind.Element && c.CurrentLocalName == "i") positions.Add(c.Position);
        Assert.Equal(new[] { 1, 2, 4 }, positions);
    }
}
