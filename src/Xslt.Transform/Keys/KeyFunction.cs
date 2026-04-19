using Xslt.Transform.Grouping;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Keys;

/// <summary>The XSLT <c>key()</c> function (2 and 3 arguments).</summary>
internal static class KeyFunction
{
    public static void Register(FunctionLibrary l) => l.RegisterFn("key", 2, 3, static (c, args) => Key(c, args));

    private static ISequence Key(DynamicContext c, ISequence[] args)
    {
        var state = DynamicState.From(c);
        var set = ResolveKey(c, state, args[0]);

        INode? top = null;
        INode context;
        if (args.Length == 3)
        {
            if (args[2].Count != 1 || args[2][0] is not INode t)
                throw new XsltDynamicException("XTDE1270", "The third argument of key() must be a single node");
            top = t;
            context = t;
        }
        else
        {
            if (c.ContextItem == null) throw new XsltDynamicException("XTDE1270", "key() with two arguments requires a context item");
            context = c.ContextItem as INode ?? throw new XsltDynamicException("XTDE1270", "The context item for key() must be a node");
        }
        var root = KeyIndexes.RootOf(context);
        if (root.Kind != NodeKind.Document)
            throw new XsltDynamicException("XTDE1270", "key() requires the node to be in a tree whose root is a document node");
        bool wholeTree = top == null || top.IsSameNode(root);

        var index = state.Keys.Get(state.Run, set, root);
        var values = Atomics.Atomize(args[1]);
        if (set.Composite)
        {
            var hit = index.Composite!.Find(values);
            if (hit == null) return Seq.Empty;
            return wholeTree ? hit.Sequence : Filter(hit.Nodes, top!);
        }
        if (c.Static.XPath10Compatibility)
        {
            // Backwards-compatible behaviour: a numeric lookup value is also looked up as a string (1.0 finds the key value "1").
            values = values.SelectMany(static v => (Atomics.IsIntegerFamily(v.Type) || v.Type is XsType.Decimal or XsType.Float or XsType.Double) ? new[] { v, XsString.Of(v.StringValue) } : new[] { v }).ToArray();
        }

        List<INode>? merged = null;
        KeyBucket? single = null;
        foreach (var v in values)
        {
            if (!index.Map.TryGetValue(v, out var bucket)) continue;
            if (single == null && merged == null) { single = bucket; continue; }
            if (merged == null) { merged = [.. single!.Nodes]; single = null; }
            merged.AddRange(bucket.Nodes);
        }
        if (single == null && merged == null) return Seq.Empty;
        if (merged == null) return wholeTree ? single!.Sequence : Filter(single!.Nodes, top!);

        // Several values: union of the buckets in document order, without duplicates.
        merged.Sort(static (a, b) => a.CompareDocumentOrder(b));
        var result = new List<INode>(merged.Count);
        foreach (var n in merged)
            if (result.Count == 0 || !result[^1].IsSameNode(n)) result.Add(n);
        return wholeTree ? Seq.Of(result) : Filter(result, top!);
    }

    /// <summary>The nodes that are <paramref name="top"/> or its descendants.</summary>
    private static ISequence Filter(List<INode> nodes, INode top)
    {
        var result = new List<IItem>();
        foreach (var n in nodes)
        {
            for (INode? a = n; a != null; a = a.Parent)
                if (a.IsSameNode(top)) { result.Add(n); break; }
        }
        return Seq.Of(result);
    }

    private static KeySet ResolveKey(DynamicContext c, DynamicState state, ISequence arg)
    {
        if (arg.Count != 1) throw new XsltDynamicException("XTDE1260", "The first argument of key() must be a single string");
        string lexical = Atomics.AtomizeItem(arg[0]).StringValue.Trim();
        int colon = lexical.IndexOf(':');
        QName name;
        if (colon < 0) name = new QName("", lexical);
        else
        {
            string prefix = lexical[..colon];
            if (c.Namespaces == null || !c.Namespaces.TryResolve(prefix, out var uri))
                throw new XsltDynamicException("XTDE1260", $"The prefix of the key name '{lexical}' is not declared");
            name = new QName(uri, lexical[(colon + 1)..], prefix);
        }
        return state.Run.Model.Keys.TryGetValue(name, out var set)
            ? set
            : throw new XsltDynamicException("XTDE1260", $"No key named '{lexical}' is declared");
    }
}
