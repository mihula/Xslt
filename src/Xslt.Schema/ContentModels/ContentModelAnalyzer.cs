using Xslt.Schema.Components;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.ContentModels;

/// <summary>Schema-component constraints that need the whole compiled content model: Element Declarations Consistent and Unique Particle Attribution (cos-nonambig).</summary>
internal static class ContentModelAnalyzer
{
    /// <summary>Upper bound of the states explored by the Unique Particle Attribution search; larger models are accepted unchecked (conservative).</summary>
    internal const int UpaStateBudget = 20_000;

    /// <summary>Element Declarations Consistent (3.8.6): elements of one name in a content model (substitution members included) must have the same type.</summary>
    public static void CheckElementConsistent(CompiledContentModel model, List<ContentModelDiagnostic> diags)
    {
        if (model.Root is null) return;
        var seen = new Dictionary<QName, XsdElementDecl>();
        var reported = new HashSet<QName>();
        void Visit(CNode n)
        {
            if (n is GroupNode g) { foreach (var c in g.Children) Visit(c); return; }
            var leaf = (LeafNode)n;
            if (leaf.Decl is null) return;
            Add(leaf.Decl);
            foreach (var m in leaf.Members) Add(m);
        }
        void Add(XsdElementDecl d)
        {
            if (!seen.TryAdd(d.Name, d) && !ReferenceEquals(seen[d.Name], d) && !TypeDerivation.SameType(seen[d.Name].Type, d.Type) && reported.Add(d.Name))
                diags.Add(new(ContentModelCodes.ElementConsistent, $"Element '{d.Name}' is declared with different types in the content model of {model.Type}", d));
        }
        Visit(model.Root);
    }

    /// <summary>
    /// Unique Particle Attribution: explores the reachable states of the counter automaton; the model is ambiguous when a state has two different successor
    /// states whose particles can match the same element name (declarations, substitution members, overlapping wildcards).
    /// </summary>
    public static void CheckUniqueParticleAttribution(CompiledContentModel model, ContentModelFactory factory, List<ContentModelDiagnostic> diags)
    {
        if (model.Root is null) return;
        var matcher = factory.CreateMatcher();
        var visited = new HashSet<string> { "" };
        var queue = new Queue<Frame[]>();
        queue.Enqueue([]);
        while (queue.Count > 0)
        {
            if (visited.Count > UpaStateBudget) return;
            matcher.LoadFrames(model, queue.Dequeue());
            var transitions = matcher.GetTransitions();
            var keys = new string[transitions.Count];
            for (int i = 0; i < transitions.Count; i++) keys[i] = ContentModelMatcher.StateKey(transitions[i].Frames);
            for (int i = 0; i < transitions.Count; i++)
                for (int j = i + 1; j < transitions.Count; j++)
                    if (keys[i] != keys[j] && Overlap(transitions[i].Leaf, transitions[j].Leaf))
                    {
                        diags.Add(new(ContentModelCodes.NonAmbiguous, $"The content model of {model.Type} violates the Unique Particle Attribution rule ({Describe(transitions[i].Leaf)} / {Describe(transitions[j].Leaf)})", model.Type));
                        return;
                    }
            for (int i = 0; i < transitions.Count; i++)
                if (visited.Add(keys[i])) queue.Enqueue(transitions[i].Frames);
        }
    }

    private static string Describe(LeafNode l) => l.Wildcard is not null ? "wildcard" : "'" + l.Decl!.Name + "'";

    private static bool Overlap(LeafNode a, LeafNode b)
    {
        if (a.Wildcard is { } wa)
        {
            if (b.Wildcard is { } wb) return WildcardOperations.Overlaps(wa, wb);
            return Names(b).Any(n => wa.Allows(n.Namespace));
        }
        if (b.Wildcard is { } w2) return Names(a).Any(n => w2.Allows(n.Namespace));
        var na = Names(a).ToHashSet();
        return Names(b).Any(na.Contains);
    }

    private static IEnumerable<QName> Names(LeafNode l)
    {
        if (!l.Decl!.Abstract) yield return l.Decl.Name;
        foreach (var m in l.Members) yield return m.Name;
    }
}
