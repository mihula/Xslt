using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Grouping;

internal sealed partial class ForEachGroupInstruction
{
    /// <summary>Compares two composite keys (XSLT 3.0): same length and pairwise the same key under the collation.</summary>
    private static bool SameComposite(AtomicMap<Group> map, ISequence a, IAtomicValue[] b)
    {
        if (a.Count != b.Length) return false;
        for (int i = 0; i < b.Length; i++)
            if (!map.SameKey((IAtomicValue)a[i], b[i])) return false;
        return true;
    }

    /// <summary>Hash lookup of composite grouping keys: a trie with one <see cref="AtomicMap{T}"/> level per key component.</summary>
    private sealed class CompositeKeyTrie(XPathCollation collation)
    {
        private sealed class Node
        {
            public AtomicMap<Node>? Children;
            public Group? Group;
        }

        private readonly Node _root = new();

        public Group GetOrAdd(IAtomicValue[] key, Func<Group> create, out bool added)
        {
            var node = _root;
            foreach (var part in key)
            {
                node.Children ??= new AtomicMap<Node>(collation, nanEqualsNan: true);
                node = node.Children.GetOrAdd(part, () => new Node(), out _);
            }
            if (node.Group != null) { added = false; return node.Group; }
            added = true;
            return node.Group = create();
        }
    }
}
