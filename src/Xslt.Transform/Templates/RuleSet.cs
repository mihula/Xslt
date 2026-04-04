using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>
/// The template rules of one mode, best first, indexed by the kind and name of the nodes they can match: <see cref="Candidates"/>
/// returns only the rules that can possibly match a node (its own name or no name restriction), in rank order, so most nodes are
/// tested against a handful of patterns instead of every rule.
/// </summary>
internal sealed class RuleSet
{
    private readonly RuleEntry[] _all;
    private readonly RuleEntry[][] _byKind = new RuleEntry[8][];
    private readonly Dictionary<(NodeKind, QName), RuleEntry[]> _byName = [];

    public RuleSet(RuleEntry[] sortedBestFirst)
    {
        _all = sortedBestFirst;
        for (int k = 0; k < _byKind.Length; k++)
            _byKind[k] = sortedBestFirst.Where(e => Applies(e, (NodeKind)k) && e.Pattern.IndexName == null).ToArray();
        var names = new HashSet<(NodeKind, QName)>();
        foreach (var e in sortedBestFirst)
        {
            if (e.Pattern.IndexName is not { } name) continue;
            for (int k = 0; k < _byKind.Length; k++)
                if (Applies(e, (NodeKind)k)) names.Add(((NodeKind)k, name));
        }
        foreach (var (kind, name) in names)
            _byName[(kind, name)] = sortedBestFirst.Where(e => Applies(e, kind) && (e.Pattern.IndexName == null || e.Pattern.IndexName == name)).ToArray();
    }

    private static bool Applies(RuleEntry e, NodeKind k) => (e.Pattern.IndexKinds & (1 << (int)k)) != 0;

    public RuleEntry[] All => _all;

    /// <summary>The rules that can match <paramref name="node"/>, best first.</summary>
    public RuleEntry[] Candidates(IItem item) => item is INode n ? Candidates(n) : _byKind[7];

    /// <summary>The rules that can match <paramref name="node"/>, best first.</summary>
    public RuleEntry[] Candidates(INode node)
    {
        if (node.HasName && _byName.Count > 0 && _byName.TryGetValue((node.Kind, node.Name), out var named)) return named;
        return _byKind[(int)node.Kind];
    }
}
