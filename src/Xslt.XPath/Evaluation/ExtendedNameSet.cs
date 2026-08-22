using System.Collections;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>A read-only set of names that is another set plus one name, without copying it (the static variable check extends the set per binding; a copy per binding is quadratic in a long chain).</summary>
internal sealed class ExtendedNameSet(IReadOnlySet<QName> parent, QName name) : IReadOnlySet<QName>
{
    private HashSet<QName>? _all;
    private HashSet<QName> All => _all ??= new HashSet<QName>(parent) { name };

    public int Count => All.Count;
    public bool Contains(QName item) => item.Equals(name) || parent.Contains(item);
    public IEnumerator<QName> GetEnumerator() => All.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    public bool IsProperSubsetOf(IEnumerable<QName> other) => All.IsProperSubsetOf(other);
    public bool IsProperSupersetOf(IEnumerable<QName> other) => All.IsProperSupersetOf(other);
    public bool IsSubsetOf(IEnumerable<QName> other) => All.IsSubsetOf(other);
    public bool IsSupersetOf(IEnumerable<QName> other) => All.IsSupersetOf(other);
    public bool Overlaps(IEnumerable<QName> other) => All.Overlaps(other);
    public bool SetEquals(IEnumerable<QName> other) => All.SetEquals(other);
}
