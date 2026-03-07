using System.Runtime.CompilerServices;

namespace Xslt.XPath.Xdm;

/// <summary>
/// Hash index over a large, homogeneous atomic sequence, used to answer general comparisons (<c>=</c>) in O(1) per probe
/// instead of O(n). Only two shapes are indexed, because for them value equality is exactly hash equality:
/// all items are xs:integer (or a type derived from it), or all items compare as strings (xs:string and its derived types,
/// xs:anyURI, xs:untypedAtomic - including nodes whose typed value is untypedAtomic) under the codepoint collation.
/// Anything else (doubles, decimals, floats, mixed types, big integers, dates, a non-default collation) is not indexed,
/// so the caller falls back to the pairwise comparison and keeps its exact type-error behaviour.
/// </summary>
internal sealed class AtomIndex
{
    private enum Kind { None, Integers, Strings }

    public const int MinLength = 32;
    /// <summary>Operands from anything but a variable reference are remembered in the cache only from this length on.</summary>
    public const int CacheMinLength = 1024;

    private readonly Kind _kind;
    private readonly HashSet<long>? _ints;
    private readonly HashSet<string>? _strs;

    private AtomIndex(Kind kind, HashSet<long>? ints, HashSet<string>? strs) { _kind = kind; _ints = ints; _strs = strs; }

    public bool IsIntegers => _kind == Kind.Integers;
    public bool IsStrings => _kind == Kind.Strings;
    public bool Usable => _kind != Kind.None;

    public bool Contains(long v) => _ints!.Contains(v);
    public bool Contains(string v) => _strs!.Contains(v);

    /// <summary>Which index shape an atomic value fits: 1 = integer, 2 = string-like, 0 = neither.</summary>
    public static int ShapeOf(IAtomicValue v) => v switch
    {
        XsInteger => 1,
        XsString or XsUntypedAtomic or XsAnyUri => 2,
        _ => 0,
    };

    /// <summary>Builds an index over <paramref name="items"/>; a non-usable index when the items do not fit one shape.</summary>
    public static AtomIndex Build(IItem[] items, int offset, int length)
    {
        int shape = 0;
        HashSet<long>? ints = null;
        HashSet<string>? strs = null;
        for (int i = 0; i < length; i++)
        {
            var a = Atomics.AtomizeItem(items[offset + i]);
            int s = ShapeOf(a);
            if (s == 0 || (shape != 0 && s != shape)) return new AtomIndex(Kind.None, null, null);
            if (shape == 0)
            {
                shape = s;
                if (s == 1) ints = new HashSet<long>(length); else strs = new HashSet<string>(length, StringComparer.Ordinal);
            }
            if (s == 1) ints!.Add(((XsInteger)a).Value); else strs!.Add(a.StringValue);
        }
        return shape == 0 ? new AtomIndex(Kind.None, null, null)
            : shape == 1 ? new AtomIndex(Kind.Integers, ints, null) : new AtomIndex(Kind.Strings, null, strs);
    }

    // ------------------------------------------------------------ per-array cache

    private sealed class Entry
    {
        public int Uses;
        public AtomIndex? Index;
    }

    private static readonly ConditionalWeakTable<IItem[], Entry> Cache = new();

    /// <summary>
    /// The cached index for a sequence whose backing array is stable, built on the second probe of the same array
    /// (a one-off comparison is cheaper as a plain scan that can stop early). Null when no index should be used.
    /// </summary>
    public static AtomIndex? For(ISequence s, bool stable, bool immediate = false)
    {
        IItem[]? arr = s switch { ArraySequence a => a.Items, XdmSequence x => x.FullArray, _ => null };
        if (arr == null || arr.Length < MinLength) return null;
        if (!stable && arr.Length < CacheMinLength)
        {
            // A fresh, short operand (an inline sequence evaluated per iteration): registering it in the cache would cost more than
            // the scan it saves, so it is indexed only when it is compared against another large sequence, and not remembered.
            if (!immediate) return null;
            var once = Build(arr, 0, arr.Length);
            return once.Usable ? once : null;
        }
        var e = Cache.GetValue(arr, static _ => new Entry());
        if (e.Index == null)
        {
            if (++e.Uses < 2 && !immediate) return null;
            e.Index = Build(arr, 0, arr.Length);
        }
        return e.Index.Usable ? e.Index : null;
    }
}
