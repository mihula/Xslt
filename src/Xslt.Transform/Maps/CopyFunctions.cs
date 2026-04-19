using Xslt.Transform.Output;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// Work package S4: <c>fn:copy-of</c> and <c>fn:snapshot</c> (XSLT 3.0 section 22.8): <c>copy-of</c> returns a copy of each node (as
/// <c>xsl:copy-of</c> does) and every other item unchanged; <c>snapshot</c> does the same but the copy keeps shallow copies of the ancestors
/// of the node, with their attributes and namespaces (no siblings). Both are registered for XSLT 3.0 processors only.
/// </summary>
internal static class CopyFunctions
{
    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("copy-of", 0, 1, static (c, a) => Apply(c, a, CopyOf));
        l.RegisterFn("snapshot", 0, 1, static (c, a) => Apply(c, a, Snapshot));
    }

    private static ISequence Apply(DynamicContext c, ISequence[] a, Func<INode, INode> copy)
    {
        ISequence input;
        if (a.Length == 1) input = a[0];
        else input = c.ContextItem ?? throw new XPathException("XPDY0002", "The context item is absent");
        if (input.Count == 0) return Seq.Empty;
        var b = new Seq.Builder();
        foreach (var item in input) b.Add(item is INode n ? copy(n) : item);
        return b.ToSequence();
    }

    /// <summary>A deep copy of the node as a new tree; a copied document node stays a document node.</summary>
    internal static INode CopyOf(INode node)
    {
        if (node.Kind == NodeKind.Document)
        {
            var tree = new TreeSink();
            NodeCopier.Copy(tree, node, true);
            var copy = tree.Complete();
            Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(copy, node);
            return copy.Root;
        }
        var seq = new SequenceSink();
        seq.LastCompleted = null;
        NodeCopier.Copy(seq, node, true);
        var result = (INode)seq.Result()[0];
        if (seq.LastCompleted != null && node.Kind == NodeKind.Element) Functions.Defined.XsltFunctionSet.CopyBaseUri(seq.LastCompleted, node, deep: true);
        return result;
    }

    internal static INode Snapshot(INode node)
    {
        if (node.Kind == NodeKind.Document) return CopyOf(node);
        var chain = new List<INode>();   // the ancestors, topmost first
        for (var p = node.Parent; p != null; p = p.Parent) chain.Insert(0, p);
        bool topIsDocument = chain.Count > 0 && chain[0].Kind == NodeKind.Document;
        var elements = chain.Where(x => x.Kind == NodeKind.Element).ToList();
        if (elements.Count == 0 && !topIsDocument) return CopyOf(node);

        var sink = new TreeSink(null, standaloneRoot: !topIsDocument);
        foreach (var e in elements)
        {
            NodeCopier.StartElementCopy(sink, e, true);
            foreach (var attr in e.Attributes) sink.Attribute(attr.Name, attr.StringValue);
        }
        if (node.Kind == NodeKind.Attribute && elements.Count > 0) { /* the attribute is part of the copied parent */ }
        else NodeCopier.Copy(sink, node, true);
        foreach (var _ in elements) sink.EndElement();
        var tree = sink.Complete();

        INode cur = tree.Root;
        int start = topIsDocument ? 0 : 1;   // a standalone root already is the copy of the first element
        for (int i = start; i < elements.Count; i++) cur = cur.Children.First(x => x.Kind == NodeKind.Element);
        if (elements.Count == 0) return cur.Children.FirstOrDefault() ?? cur;
        if (node.Kind == NodeKind.Attribute) return cur.Attributes.First(x => x.Name.Equals(node.Name));
        return cur.Children.First();
    }
}
