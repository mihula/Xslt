using Xslt.Transform.Output;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;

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
        l.RegisterFn("copy-of", 0, 1, (c, a) => Apply(c, a, n => CopyOf(n, Grouping.DynamicState.From(c).Run)));
        l.RegisterFn("snapshot", 0, 1, static (c, a) => Apply(c, a, n => Snapshot(n, Grouping.DynamicState.From(c).Run)));
    }

    private static ISequence Apply(DynamicContext c, ISequence[] a, Func<INode, INode> copy)
    {
        ISequence input;
        if (a.Length == 1) input = a[0];
        else input = c.ContextItem ?? throw new XPathDynamicException("XPDY0002", "The context item is absent");
        if (input.Count == 0) return Seq.Empty;
        var b = new Seq.Builder();
        foreach (var item in input) b.Add(item is INode n ? copy(n) : item);
        return b.ToSequence();
    }

    /// <summary>A deep copy of the node as a new tree; a copied document node stays a document node.</summary>
    internal static INode CopyOf(INode node, Runtime.RunState? run = null)
    {
        if (node.Kind == NodeKind.Document)
        {
            bool preserve = run != null && run.Model.SchemaAware;   // SC11b: fn:copy-of keeps the type annotations and the nilled property of a schema-aware stylesheet
            var tree = preserve ? AnnotationFactory.NewTree(null, false) : run != null ? run.NewTree() : new TreeSink();
            NodeCopier.Copy(tree, node, true, preserve);
            var copy = tree.Complete();
            Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(copy, node);
            if (run != null) Accumulators.AccumulatorState.For(run).NoteCopy(copy, node);   // S8b: fn:copy-of keeps the accumulator values (copy-accumulators="yes")
            return copy.Root;
        }
        bool keep = run != null && run.Model.SchemaAware;
        var seq = run != null ? run.NewSequenceSink(null, false, false, keep) : new SequenceSink { Annotated = keep };
        seq.LastCompleted = null;
        NodeCopier.Copy(seq, node, true, keep);
        var result = (INode)seq.Result()[0];
        if (seq.LastCompleted != null && node.Kind == NodeKind.Element) Functions.Defined.XsltFunctionSet.CopyBaseUri(seq.LastCompleted, node, deep: true);
        if (run != null && seq.LastCompleted != null && node.Kind == NodeKind.Element) Accumulators.AccumulatorState.For(run).NoteCopy(seq.LastCompleted, node);
        return result;
    }

    internal static INode Snapshot(INode node, Runtime.RunState? run = null)
    {
        if (node.Kind == NodeKind.Document) return CopyOf(node, run);
        var chain = new List<INode>();   // the ancestors, topmost first
        for (var p = node.Parent; p != null; p = p.Parent) chain.Insert(0, p);
        bool topIsDocument = chain.Count > 0 && chain[0].Kind == NodeKind.Document;
        var elements = chain.Where(x => x.Kind == NodeKind.Element).ToList();
        if (elements.Count == 0 && !topIsDocument) return CopyOf(node, run);

        var sink = new TreeSink(null, standaloneRoot: !topIsDocument);
        foreach (var e in elements)
        {
            NodeCopier.StartElementCopy(sink, e, true);
            foreach (var attr in e.Attributes) sink.Attribute(attr.Name, attr.StringValue);
        }
        if (node.Kind is NodeKind.Attribute or NodeKind.Namespace && elements.Count > 0) { /* the attribute or namespace node is part of the copied parent */ }
        else NodeCopier.Copy(sink, node, true);
        foreach (var _ in elements) sink.EndElement();
        var tree = sink.Complete();
        if (topIsDocument) Functions.Defined.XsltFunctionSet.InheritUnparsedEntities(tree, chain[0]);   // P6.0b: the snapshot keeps the unparsed entities of the document

        INode cur = tree.Root;
        var shallow = new List<(XdmNode Copy, XdmNode Source)>();
        if (cur is XdmNode rootCopy && chain[0] is XdmNode rootSource) shallow.Add((rootCopy, rootSource));
        int start = topIsDocument ? 0 : 1;   // a standalone root already is the copy of the first element
        for (int i = start; i < elements.Count; i++)
        {
            cur = cur.Children.First(x => x.Kind == NodeKind.Element);
            if (cur is XdmNode ce && elements[i] is XdmNode oe) shallow.Add((ce, oe));
        }
        INode result;
        XdmNode? deepCopy = null;
        if (elements.Count == 0) result = cur.Children.FirstOrDefault() ?? cur;
        else if (node.Kind == NodeKind.Attribute) result = cur.Attributes.First(x => x.Name.Equals(node.Name));
        else if (node.Kind == NodeKind.Namespace) result = NodeAxes.Namespaces(cur).First(x => x.Name.Local == node.Name.Local);   // S8b: the namespace node of the copied parent
        else result = cur.Children.First();
        if (run != null && node.Kind is not (NodeKind.Attribute or NodeKind.Namespace) && result is XdmNode rc && !ReferenceEquals(result, cur)) deepCopy = rc;
        if (run != null) Accumulators.AccumulatorState.For(run).NoteSnapshot(tree, shallow, deepCopy, deepCopy != null ? node as XdmNode : null);
        return result;
    }
}
