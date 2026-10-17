using System.Numerics;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// A map from atomic values to <typeparamref name="T"/> where two values are the same key when they are equal under the XPath
/// <c>eq</c> operator, with xs:string, xs:anyURI and xs:untypedAtomic compared as strings under a collation. Lookup is by hash
/// (collation key for strings, the double value for numbers) followed by an <c>eq</c> check where the hash is not exact, so
/// grouping and key indexes are O(1) per value. Values of incomparable types are simply different keys (never an error).
/// </summary>
internal sealed class AtomicMap<T>(XPathCollation collation, bool nanEqualsNan)
{
    private readonly Dictionary<object, T> _exact = [];
    private readonly Dictionary<object, List<(IAtomicValue Value, T Item)>> _inexact = [];

    // An xs:float equals a decimal, integer or double when the other value converted to float (or the float converted to double) is equal,
    // so no hash of the double value can find all its equals (the comparison is not transitive: erratum E25). xs:float keys are
    // therefore kept in a list that is scanned, and a float is looked up by scanning the other numeric keys. Floats are rare as keys.
    private readonly List<(IAtomicValue Value, T Item)> _floats = [];

    private sealed record Tag(string Name);

    public int Count => _exact.Count + _inexact.Values.Sum(l => l.Count) + _floats.Count;

    public bool TryGetValue(IAtomicValue v, out T item)
    {
        if (v is XsFloat) return TryFindFloat(v, out item);
        var key = HashKey(v, out bool exact);
        if (exact) return _exact.TryGetValue(key, out item!);
        if (_inexact.TryGetValue(key, out var list))
        {
            foreach (var e in list)
                if (Equal(e.Value, v)) { item = e.Item; return true; }
        }
        if (_floats.Count > 0 && IsNumeric(v, out _))
            foreach (var e in _floats)
                if (Equal(e.Value, v)) { item = e.Item; return true; }
        item = default!;
        return false;
    }

    private bool TryFindFloat(IAtomicValue v, out T item)
    {
        foreach (var e in _floats)
            if (Equal(e.Value, v)) { item = e.Item; return true; }
        foreach (var list in _inexact.Values)
            foreach (var e in list)
                if (IsNumeric(e.Value, out _) && Equal(e.Value, v)) { item = e.Item; return true; }
        item = default!;
        return false;
    }

    /// <summary>Returns the item for the key, creating it with <paramref name="create"/> when absent; <paramref name="added"/> tells which.</summary>
    public T GetOrAdd(IAtomicValue v, Func<T> create, out bool added)
    {
        if (v is XsFloat || (_floats.Count > 0 && IsNumeric(v, out _)))
        {
            if (TryGetValue(v, out var existing)) { added = false; return existing; }
            var created = create();
            if (v is XsFloat) _floats.Add((v, created));
            else AddInexact(v, created);
            added = true;
            return created;
        }
        var key = HashKey(v, out bool exact);
        if (exact)
        {
            if (_exact.TryGetValue(key, out var found)) { added = false; return found; }
            var made = create();
            _exact[key] = made;
            added = true;
            return made;
        }
        if (!_inexact.TryGetValue(key, out var list)) _inexact[key] = list = [];
        foreach (var e in list)
            if (Equal(e.Value, v)) { added = false; return e.Item; }
        var item = create();
        list.Add((v, item));
        added = true;
        return item;
    }

    private void AddInexact(IAtomicValue v, T item)
    {
        var key = HashKey(v, out _);
        if (!_inexact.TryGetValue(key, out var list)) _inexact[key] = list = [];
        list.Add((v, item));
    }

    /// <summary>True when the two values are the same key (what <see cref="TryGetValue"/> would find).</summary>
    public bool SameKey(IAtomicValue a, IAtomicValue b)
    {
        bool sa = IsStringLike(a), sb = IsStringLike(b);
        if (sa || sb) return sa && sb && collation.Equal(a.StringValue, b.StringValue);
        return Equal(a, b);
    }

    private static bool IsStringLike(IAtomicValue v) => v.Type is XsType.UntypedAtomic or XsType.AnyUri || Atomics.IsStringFamily(v.Type);

    private object HashKey(IAtomicValue v, out bool exact)
    {
        var t = v.Type;
        if (t == XsType.UntypedAtomic || t == XsType.AnyUri || Atomics.IsStringFamily(t))
        {
            exact = true;
            return collation.Key(v.StringValue);
        }
        if (t == XsType.Boolean)
        {
            exact = true;
            return ((XsBoolean)v).Value;
        }
        if (IsNumeric(v, out double d))
        {
            exact = false;
            return double.IsNaN(d) ? double.NaN : d == 0 ? 0.0 : d;   // NaN and -0/+0 collapse to one bucket
        }
        exact = false;
        return new Tag(t.ToString());
    }

    private static bool IsNumeric(IAtomicValue v, out double d)
    {
        switch (v)
        {
            case XsInteger i: d = i.Value; return true;
            case XsBigInteger b: d = (double)b.Value; return true;
            case XsDecimal m: d = m.ToDouble(); return true;
            case XsDouble x: d = x.Value; return true;
            case XsFloat f: d = f.Value; return true;
            default: d = 0; return false;
        }
    }

    private bool Equal(IAtomicValue a, IAtomicValue b)
    {
        if (nanEqualsNan && IsNumeric(a, out var x) && IsNumeric(b, out var y) && double.IsNaN(x) && double.IsNaN(y)) return true;
        try { return Atomics.ValueCompare(BinaryOp.ValEq, a, b); }
        catch (XPathDynamicException) { return false; }
    }
}
