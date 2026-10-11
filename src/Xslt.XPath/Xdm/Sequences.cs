using System.Collections;

namespace Xslt.XPath.Xdm;

internal static class Seq
{
    public static readonly ISequence Empty = new EmptySequence();

    /// <summary>Singleton: the item itself, zero allocation.</summary>
    public static ISequence Of(IItem item) => item;

    public static ISequence Of(IReadOnlyList<IItem> items) => items.Count switch
    {
        0 => Empty,
        1 => items[0],
        _ => new ArraySequence(items as IItem[] ?? items.ToArray())
    };

    /// <summary>Flattening concatenation (the XPath comma operator).</summary>
    public static ISequence Concat(ISequence a, ISequence b)
    {
        if (a.Count == 0) return b;
        if (b.Count == 0) return a;
        var arr = new IItem[a.Count + b.Count];
        int i = 0;
        foreach (var x in a) arr[i++] = x;
        foreach (var x in b) arr[i++] = x;
        return new ArraySequence(arr);
    }

    /// <summary>Builds a flat sequence without allocating for 0 or 1 items.</summary>
    public struct Builder
    {
        private List<IItem>? _list;
        private IItem? _single;

        public void Add(IItem item)
        {
            if (_list != null) _list.Add(item);
            else if (_single == null) _single = item;
            else { _list = new List<IItem>(4) { _single, item }; _single = null; }
        }

        public void AddRange(ISequence s) { foreach (var i in s) Add(i); }

        /// <summary>Number of items added so far.</summary>
        public readonly int Count => _list != null ? _list.Count : _single != null ? 1 : 0;

        public ISequence ToSequence() => _list != null ? new ArraySequence(_list.ToArray()) : _single ?? Empty;
    }
}

internal sealed class EmptySequence : ISequence
{
    void ISequence.Seal() { }
    public int Count => 0;
    public IItem this[int index] => throw new ArgumentOutOfRangeException(nameof(index));
    public IEnumerator<IItem> GetEnumerator() { yield break; }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal sealed class ArraySequence(IItem[] items) : ISequence
{
    void ISequence.Seal() { }
    internal IItem[] Items => items;
    public int Count => items.Length;
    public IItem this[int index] => items[index];
    public IEnumerator<IItem> GetEnumerator() => ((IEnumerable<IItem>)items).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => items.GetEnumerator();
}
