using Xslt.XPath;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Grouping;

/// <summary>
/// A map from composite keys (sequences of atomic values) to <typeparamref name="T"/> for xsl:for-each-group composite="yes": a trie with one
/// <see cref="AtomicMap{T}"/> level per key component, so two keys are the same when they have the same length and pairwise equal components.
/// </summary>
internal sealed class CompositeMap<T>(XPathCollation collation) where T : class
{
    private readonly AtomicMap<Node> _root = new(collation, nanEqualsNan: true);
    private Node? _empty;   // the entry of the zero-length key

    private sealed class Node
    {
        public AtomicMap<Node>? Next;
        public T? Value;
    }

    public T GetOrAdd(IReadOnlyList<IAtomicValue> key, Func<T> create, out bool added)
    {
        Node node;
        if (key.Count == 0) node = _empty ??= new Node();
        else
        {
            node = _root.GetOrAdd(key[0], static () => new Node(), out _);
            for (int i = 1; i < key.Count; i++)
            {
                node.Next ??= new AtomicMap<Node>(collation, nanEqualsNan: true);
                node = node.Next.GetOrAdd(key[i], static () => new Node(), out _);
            }
        }
        added = node.Value == null;
        return node.Value ??= create();
    }

    /// <summary>True when the two composite keys are equal (same length, pairwise the same key).</summary>
    public bool SameKey(IReadOnlyList<IAtomicValue> a, IReadOnlyList<IAtomicValue> b)
    {
        if (a.Count != b.Count) return false;
        var probe = _root;
        for (int i = 0; i < a.Count; i++)
            if (!probe.SameKey(a[i], b[i])) return false;
        return true;
    }
}
