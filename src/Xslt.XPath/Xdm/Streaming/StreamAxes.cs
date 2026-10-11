using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm.Streaming;

/// <summary>
/// Axes over <see cref="StreamNode"/>. Supported: child, descendant, descendant-or-self, self, attribute, parent,
/// ancestor, ancestor-or-self, following-sibling. The downward axes and following-sibling consume the cursor and are
/// only valid while the context node is the current node. preceding, preceding-sibling and following throw XTSE3430
/// (use <see cref="StreamNode.Materialize"/> for bounded subtrees). Results are in axis order (reverse axes: nearest first).
/// </summary>
internal static class StreamAxes
{
    internal static bool IsSupported(Axis axis) => axis is Axis.Child or Axis.Descendant or Axis.DescendantOrSelf or Axis.Self
        or Axis.Attribute or Axis.Parent or Axis.Ancestor or Axis.AncestorOrSelf or Axis.FollowingSibling;

    internal static IEnumerable<INode> Select(StreamNode node, Axis axis) => axis switch
    {
        Axis.Child => Child(node),
        Axis.Descendant => Descendant(node, false),
        Axis.DescendantOrSelf => Descendant(node, true),
        Axis.Self => Self(node),
        Axis.Attribute => Attribute(node),
        Axis.Parent => Parent(node),
        Axis.Ancestor => Ancestor(node, false),
        Axis.AncestorOrSelf => Ancestor(node, true),
        Axis.FollowingSibling => FollowingSibling(node),
        Axis.Preceding or Axis.PrecedingSibling or Axis.Following => throw Errors.Streamability(
            $"the {axis.ToString().ToLowerInvariant()} axis needs nodes that are already consumed or not yet read " +
            "(not streamable). Enable StreamingOptions.SubtreeBuffering and call StreamNode.Materialize() on a bounded subtree instead."),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    public static IEnumerable<INode> Self(StreamNode node)
    {
        node.EnsureAlive();
        return SelfIter(node);
    }

    private static IEnumerable<INode> SelfIter(StreamNode node) { yield return node; }

    public static IEnumerable<INode> Parent(StreamNode node)
    {
        var p = node.ParentHandle();
        return p == null ? [] : [p];
    }

    public static IEnumerable<INode> Ancestor(StreamNode node, bool orSelf)
    {
        node.EnsureAlive();
        return AncestorIter(node, orSelf);
    }

    private static IEnumerable<INode> AncestorIter(StreamNode node, bool orSelf)
    {
        if (orSelf) yield return node;
        var c = node.Cursor;
        var start = node.Kind is NodeKind.Document or NodeKind.Element ? node.Frame.Depth - 1 : node.Frame.Depth;
        for (int d = start; d >= 0; d--)
        {
            node.EnsureAlive();
            yield return c.HandleFor(c.FrameAt(d));
        }
    }

    public static IEnumerable<INode> Attribute(StreamNode node)
    {
        node.EnsureAlive();
        if (node.Kind != NodeKind.Element) return [];
        return AttributeIter(node);
    }

    private static IEnumerable<INode> AttributeIter(StreamNode node)
    {
        var c = node.Cursor;
        RequireCurrent(node, "attribute axis");
        var src = c.Source;
        int gen = c.Generation;
        if (!src.MoveToFirstAttribute()) yield break;
        int k = 0;
        try
        {
            do
            {
                if (src.IsNamespaceDeclaration) { k++; continue; }
                var h = c.MakeAttribute(node.Frame, new QName(src.NamespaceUri, src.LocalName, src.Prefix), src.Value, node.Frame.Seq + 1 + k);
                k++;
                yield return h;
                if (c.Generation != gen) throw Errors.Stale();
            } while (src.MoveToNextAttribute());
        }
        finally { src.MoveToElement(); }
    }

    public static IEnumerable<INode> Child(StreamNode node)
    {
        node.EnsureAlive();
        if (node.Kind is not (NodeKind.Document or NodeKind.Element)) return [];
        return ChildIter(node);
    }

    private static IEnumerable<INode> ChildIter(StreamNode node)
    {
        var c = node.Cursor;
        var f = node.Frame;
        if (f.Empty) yield break;
        RequireCurrent(node, "child axis");
        int childDepth = f.Depth + 1;
        bool needSkip = false;
        int lastGen = -1;
        for (; ; )
        {
            if (f.Serial != node.FrameSerial) throw Errors.Stale();
            if (needSkip && c.HasCurrent && c.Generation == lastGen && c.CurrentKind == NodeKind.Element) c.Skip();
            needSkip = false;
            if (!c.MoveNextWithin(f)) yield break;
            if (c.Depth != childDepth) continue;   // the consumer descended into a child on its own; keep scanning
            lastGen = c.Generation;
            needSkip = true;
            yield return c.Current;
        }
    }

    public static IEnumerable<INode> Descendant(StreamNode node, bool orSelf)
    {
        node.EnsureAlive();
        return DescendantIter(node, orSelf);
    }

    private static IEnumerable<INode> DescendantIter(StreamNode node, bool orSelf)
    {
        var c = node.Cursor;
        var f = node.Frame;
        bool container = node.Kind is NodeKind.Document or NodeKind.Element;
        if (container && !f.Empty || !container && orSelf) RequireCurrent(node, orSelf ? "descendant-or-self axis" : "descendant axis");
        if (orSelf) yield return node;
        if (!container || f.Empty) yield break;
        while (true)
        {
            if (f.Serial != node.FrameSerial) throw Errors.Stale();
            if (!c.MoveNextWithin(f)) yield break;
            yield return c.Current;
        }
    }

    public static IEnumerable<INode> FollowingSibling(StreamNode node)
    {
        node.EnsureAlive();
        if (node.Kind is NodeKind.Document or NodeKind.Attribute) return [];
        return FollowingSiblingIter(node);
    }

    private static IEnumerable<INode> FollowingSiblingIter(StreamNode node)
    {
        var c = node.Cursor;
        RequireCurrent(node, "following-sibling axis");
        var parent = node.ParentFrame;
        int serial = parent.Serial;
        int childDepth = parent.Depth + 1;
        if (node.Kind == NodeKind.Element) c.Skip();   // the node's own subtree is not needed any more
        bool needSkip = false;
        int lastGen = -1;
        for (; ; )
        {
            if (parent.Serial != serial) throw Errors.Stale();
            if (needSkip && c.HasCurrent && c.Generation == lastGen && c.CurrentKind == NodeKind.Element) c.Skip();
            needSkip = false;
            if (!c.MoveNextWithin(parent)) yield break;
            if (c.Depth != childDepth) continue;
            lastGen = c.Generation;
            needSkip = true;
            yield return c.Current;
        }
    }

    private static void RequireCurrent(StreamNode node, string axis)
    {
        node.EnsureAlive();
        if (!node.Cursor.IsCurrent(node))
            throw Errors.Streamability($"the {axis} can only be evaluated while the context node is the current node of the cursor (it was already left or descended into)");
    }
}
