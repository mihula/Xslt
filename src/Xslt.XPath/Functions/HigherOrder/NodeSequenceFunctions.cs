using System.Text;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.HigherOrder;

/// <summary>
/// <c>fn:head</c>, <c>fn:tail</c>, <c>fn:has-children</c>, <c>fn:path</c>, <c>fn:innermost</c>, <c>fn:outermost</c>,
/// <c>fn:element-with-id</c> and the zero-argument form of <c>fn:node-name</c> (XPath and XQuery Functions and Operators 3.0 / 3.1).
/// </summary>
internal static class NodeSequenceFunctions
{
    private const string FnNs = FunctionLibrary.FnNamespace;

    public static void Register(FunctionRegistry r)
    {
        var v30 = XPathLanguageVersion.XPath30;
        r.RegisterFn("head", 1, 1, static (_, a) => a[0].Count == 0 ? Seq.Empty : a[0][0], v30);
        r.RegisterFn("tail", 1, 1, static (_, a) => Tail(a[0]), v30);
        r.RegisterFn("has-children", 0, 1, static (c, a) => HasChildren(c, a), v30);
        r.RegisterFn("path", 0, 1, static (c, a) => Path(c, a), v30);
        r.RegisterFn("innermost", 1, 1, static (_, a) => Extremal(a[0], innermost: true, "fn:innermost"), v30);
        r.RegisterFn("outermost", 1, 1, static (_, a) => Extremal(a[0], innermost: false, "fn:outermost"), v30);

        var lib = r.Library;
        var id = new QName(FnNs, "id");
        if (r.Version >= v30 && lib.TryGet(id, 1, out var idFn) && lib.TryGet(id, 2, out var idFn2))
        {
            lib.Register(new QName(FnNs, "element-with-id"), 1, 1, idFn);
            lib.Register(new QName(FnNs, "element-with-id"), 2, 2, idFn2);
        }

        // fn:node-name() with the context item (XPath 3.0); the one-argument implementation already falls back to the focus.
        var nodeName = new QName(FnNs, "node-name");
        if (r.Version >= v30 && !lib.TryGet(nodeName, 0, out _) && lib.TryGet(nodeName, 1, out var nn))
            lib.Register(nodeName, 0, 1, nn);
    }

    private static ISequence Tail(ISequence s)
    {
        int n = s.Count;
        if (n <= 1) return Seq.Empty;
        var items = new IItem[n - 1];
        for (int i = 1; i < n; i++) items[i - 1] = s[i];
        return Seq.Of(items);
    }

    private static ISequence HasChildren(DynamicContext c, ISequence[] a)
    {
        var n = Conv.NodeOrContext(c, a, "fn:has-children");
        return XsBoolean.Of(n != null && n.Children.Any());
    }

    // ---------------------------------------------------------------- innermost / outermost

    private static ISequence Extremal(ISequence arg, bool innermost, string fn)
    {
        int n = arg.Count;
        if (n == 0) return Seq.Empty;
        var nodes = new List<INode>(n);
        for (int i = 0; i < n; i++)
            nodes.Add(arg[i] as INode ?? throw Conv.TypeError(fn, "the argument must contain only nodes"));
        XPathEvaluator.SortDistinct(nodes);

        // The nodes are in document order without duplicates: a node precedes its descendants and the descendants follow it directly,
        // so a descendant of nodes[i] is found by walking the parent chain of the following nodes.
        var result = new List<INode>();
        if (innermost)
        {
            // keep a node unless the next kept candidate (in document order) lies inside it
            for (int i = 0; i < nodes.Count; i++)
            {
                bool hasDescendantInSet = i + 1 < nodes.Count && IsAncestor(nodes[i], nodes[i + 1]);
                if (!hasDescendantInSet) result.Add(nodes[i]);
            }
        }
        else
        {
            INode? lastKept = null;
            foreach (var node in nodes)
            {
                if (lastKept != null && IsAncestor(lastKept, node)) continue;
                result.Add(node);
                lastKept = node;
            }
        }
        return XPathEvaluator.NodesToSequence(result);
    }

    /// <summary>True when <paramref name="ancestor"/> is a proper ancestor of <paramref name="node"/> (attributes and namespace nodes belong to their parent element).</summary>
    private static bool IsAncestor(INode ancestor, INode node)
    {
        for (var p = node.Parent; p != null; p = p.Parent)
            if (p.IsSameNode(ancestor)) return true;
        return false;
    }

    // ---------------------------------------------------------------- path

    private static ISequence Path(DynamicContext c, ISequence[] a)
    {
        var node = Conv.NodeOrContext(c, a, "fn:path");
        if (node == null) return Seq.Empty;
        var steps = new List<string>();
        var cur = node;
        while (cur.Parent != null)
        {
            steps.Add(Step(cur));
            cur = cur.Parent;
        }
        var sb = new StringBuilder();
        if (cur.Kind != NodeKind.Document) sb.Append($"Q{{{FnNs}}}root()");
        else if (steps.Count == 0) return XsString.Of("/");
        for (int i = steps.Count - 1; i >= 0; i--) sb.Append('/').Append(steps[i]);
        return XsString.Of(sb.ToString());
    }

    private static string Step(INode n)
    {
        switch (n.Kind)
        {
            case NodeKind.Attribute:
                return n.Name.Namespace.Length == 0 ? "@" + n.Name.Local : $"@Q{{{n.Name.Namespace}}}{n.Name.Local}";
            case NodeKind.Namespace:
                return n.Name.Local.Length == 0 ? $"namespace::*[Q{{{FnNs}}}local-name()=\"\"]" : "namespace::" + n.Name.Local;
        }
        int pos = 1;
        foreach (var sib in n.Parent!.Children)
        {
            if (sib.IsSameNode(n)) break;
            if (SameStepKind(sib, n)) pos++;
        }
        return n.Kind switch
        {
            NodeKind.Element => $"Q{{{n.Name.Namespace}}}{n.Name.Local}[{pos}]",
            NodeKind.Text => $"text()[{pos}]",
            NodeKind.Comment => $"comment()[{pos}]",
            NodeKind.ProcessingInstruction => $"processing-instruction({n.Name.Local})[{pos}]",
            _ => throw new XPathException("XPTY0004", "fn:path: unexpected node kind"),
        };
    }

    private static bool SameStepKind(INode sib, INode n) =>
        sib.Kind == n.Kind && (n.Kind is NodeKind.Text or NodeKind.Comment || sib.Name == n.Name);
}
