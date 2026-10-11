using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm.Nodes;

/// <summary>
/// The 12 XPath axes implemented generically over <see cref="INode"/>. Results are in axis order
/// (reverse axes: reverse document order). XdmNode inputs take allocation-light fast paths.
/// </summary>
internal static class NodeAxes
{
    internal static IEnumerable<INode> Select(INode node, Axis axis) => axis switch
    {
        Axis.Child => node.Children,
        Axis.Descendant => Descendant(node),
        Axis.Attribute => node.Attributes,
        Axis.Self => Self(node),
        Axis.DescendantOrSelf => DescendantOrSelf(node),
        Axis.FollowingSibling => FollowingSibling(node),
        Axis.Following => Following(node),
        Axis.Parent => Parent(node),
        Axis.Ancestor => Ancestor(node),
        Axis.PrecedingSibling => PrecedingSibling(node),
        Axis.Preceding => Preceding(node),
        Axis.AncestorOrSelf => AncestorOrSelf(node),
        Axis.Namespace => Namespaces(node),
        _ => throw new ArgumentOutOfRangeException(nameof(axis)),
    };

    /// <summary>True for reverse axes (positions count backwards in document order).</summary>
    internal static bool IsReverse(Axis axis) =>
        axis is Axis.Parent or Axis.Ancestor or Axis.AncestorOrSelf or Axis.Preceding or Axis.PrecedingSibling;

    /// <summary>The namespace axis: empty unless the context node is an element of the built-in tree model.</summary>
    public static IEnumerable<INode> Namespaces(INode node) => node is XdmNode { Kind: NodeKind.Element } e ? NamespaceNode.Of(e) : [];

    /// <summary>Does the node satisfy a kind test (<c>element(N, T)</c>, <c>document-node(element(N))</c>, <c>text()</c>, ...)? Name tests are not kind tests.</summary>
    internal static bool MatchesKindTest(INode node, in NodeTest test) => Evaluation.AtomicTypes.MatchesKind(node, test);

    /// <summary>As <see cref="MatchesKindTest(INode, in NodeTest)"/> with the in-scope schema components (<c>element(*, T)</c> of a user type, <c>schema-element(N)</c>, <c>schema-attribute(N)</c>); null or the built-in context behaves as without a schema.</summary>
    internal static bool MatchesKindTest(INode node, in NodeTest test, Schema.ISchemaContext? schema) => Evaluation.AtomicTypes.MatchesKind(node, test, schema);

    public static IEnumerable<INode> Self(INode node) { yield return node; }

    public static IEnumerable<INode> Parent(INode node)
    {
        var p = node.Parent;
        if (p != null) yield return p;
    }

    public static IEnumerable<INode> Descendant(INode node)
    {
        if (node is XdmNode x) return x.Descendants();
        return DescendantGeneric(node);
    }

    public static IEnumerable<INode> DescendantOrSelf(INode node)
    {
        if (node is XdmNode x) return x.DescendantsOrSelf();
        return DescendantOrSelfGeneric(node);
    }

    private static IEnumerable<INode> DescendantOrSelfGeneric(INode node)
    {
        yield return node;
        foreach (var d in DescendantGeneric(node)) yield return d;
    }

    private static IEnumerable<INode> DescendantGeneric(INode node)
    {
        if (!HasChildren(node)) yield break;
        var stack = new Stack<IEnumerator<INode>>();
        stack.Push(node.Children.GetEnumerator());
        while (stack.Count > 0)
        {
            var e = stack.Peek();
            if (!e.MoveNext()) { stack.Pop(); e.Dispose(); continue; }
            var c = e.Current;
            yield return c;
            if (HasChildren(c)) stack.Push(c.Children.GetEnumerator());
        }
    }

    private static bool HasChildren(INode n) => n.Kind is NodeKind.Element or NodeKind.Document;

    public static IEnumerable<INode> Ancestor(INode node)
    {
        if (node is XdmNode x) return x.Ancestors();
        return AncestorGeneric(node);
    }

    private static IEnumerable<INode> AncestorGeneric(INode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent) yield return p;
    }

    public static IEnumerable<INode> AncestorOrSelf(INode node)
    {
        if (node is XdmNode x) return x.AncestorsOrSelf();
        return AncestorOrSelfGeneric(node);
    }

    private static IEnumerable<INode> AncestorOrSelfGeneric(INode node)
    {
        for (INode? p = node; p != null; p = p.Parent) yield return p;
    }

    public static IEnumerable<INode> FollowingSibling(INode node)
    {
        if (node is XdmNode x) return x.FollowingSiblings();
        return FollowingSiblingGeneric(node);
    }

    private static IEnumerable<INode> FollowingSiblingGeneric(INode node)
    {
        if (node.Kind is NodeKind.Attribute or NodeKind.Namespace) yield break;
        var p = node.Parent;
        if (p == null) yield break;
        bool found = false;
        foreach (var c in p.Children)
        {
            if (found) yield return c;
            else if (c.IsSameNode(node)) found = true;
        }
    }

    public static IEnumerable<INode> PrecedingSibling(INode node)
    {
        if (node is XdmNode x) return x.PrecedingSiblings();
        return PrecedingSiblingGeneric(node);
    }

    private static IEnumerable<INode> PrecedingSiblingGeneric(INode node)
    {
        if (node.Kind is NodeKind.Attribute or NodeKind.Namespace) yield break;
        var p = node.Parent;
        if (p == null) yield break;
        var before = new List<INode>();
        foreach (var c in p.Children)
        {
            if (c.IsSameNode(node)) break;
            before.Add(c);
        }
        for (int i = before.Count - 1; i >= 0; i--) yield return before[i];
    }

    public static IEnumerable<INode> Following(INode node)
    {
        if (node is XdmNode x) return x.Following();
        return FollowingGeneric(node);
    }

    private static IEnumerable<INode> FollowingGeneric(INode node)
    {
        INode? cur = node;
        if (cur.Kind is NodeKind.Attribute or NodeKind.Namespace)
        {
            var p = cur.Parent;
            if (p == null) yield break;
            foreach (var d in DescendantGeneric(p)) yield return d;
            cur = p;
        }
        for (; cur != null; cur = cur.Parent)
        {
            foreach (var s in FollowingSiblingGeneric(cur))
            {
                yield return s;
                foreach (var d in DescendantGeneric(s)) yield return d;
            }
        }
    }

    public static IEnumerable<INode> Preceding(INode node)
    {
        if (node is XdmNode x) return x.Preceding();
        return PrecedingGeneric(node);
    }

    private static IEnumerable<INode> PrecedingGeneric(INode node)
    {
        for (INode? cur = node; cur != null; cur = cur.Parent)
        {
            foreach (var s in PrecedingSiblingGeneric(cur))
                foreach (var x in ReverseSubtree(s))
                    yield return x;
        }
    }

    private static IEnumerable<INode> ReverseSubtree(INode n)
    {
        if (HasChildren(n))
        {
            var ch = n.Children.ToList();
            for (int i = ch.Count - 1; i >= 0; i--)
                foreach (var x in ReverseSubtree(ch[i])) yield return x;
        }
        yield return n;
    }
}
