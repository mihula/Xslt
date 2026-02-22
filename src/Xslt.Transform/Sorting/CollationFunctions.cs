using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Sorting;

/// <summary>
/// Collation-aware versions of the F&amp;O functions that take an optional collation argument. The XPath library only knows the
/// codepoint collation (it raises FOCH0002 for anything else), so for a stylesheet the library entries are wrapped: with a
/// codepoint collation (or none) the original implementation runs, with any other collation known to
/// <see cref="Collations"/> the work is done here. Operators and functions called without a collation argument still use the
/// codepoint collation: the XPath static context has no default-collation setting (see the WP-B3 report).
/// </summary>
internal static class CollationFunctions
{
    /// <summary>Wraps the collation-argument forms of the library entries (explicit collation URI).</summary>
    public static void Register(FunctionLibrary l) => Specs((name, arity, impl) => Wrap(l, name, arity, impl));

    /// <summary>Makes the forms without a collation argument use <paramref name="defaultCollation"/> (the stylesheet default-collation in force).</summary>
    public static void ApplyDefault(FunctionLibrary l, XsltCollation defaultCollation) =>
        Specs((name, arity, impl) => l.RegisterFn(name, arity - 1, arity - 1, (c, args) => impl(c, args, defaultCollation)));

    private static void Specs(Action<string, int, Impl> Wrap)
    {
        Wrap("compare", 3, Compare);
        Wrap("contains", 3, (c, a, k) => XsBoolean.Of(k.IndexOf(Str(a[0]), Str(a[1]), out _) >= 0));
        Wrap("starts-with", 3, (c, a, k) => XsBoolean.Of(k.StartsWith(Str(a[0]), Str(a[1]))));
        Wrap("ends-with", 3, (c, a, k) => XsBoolean.Of(k.EndsWith(Str(a[0]), Str(a[1]))));
        Wrap("substring-before", 3, (c, a, k) =>
        {
            string s = Str(a[0]), t = Str(a[1]);
            if (t.Length == 0) return XsString.Of("");
            int i = k.IndexOf(s, t, out _);
            return XsString.Of(i < 0 ? "" : s[..i]);
        });
        Wrap("substring-after", 3, (c, a, k) =>
        {
            string s = Str(a[0]), t = Str(a[1]);
            if (t.Length == 0) return XsString.Of(s);
            int i = k.IndexOf(s, t, out int len);
            return XsString.Of(i < 0 ? "" : s[(i + len)..]);
        });
        Wrap("index-of", 3, IndexOf);
        Wrap("distinct-values", 2, DistinctValues);
        Wrap("deep-equal", 3, (c, a, k) => XsBoolean.Of(DeepEqual(a[0], a[1], k)));
        Wrap("min", 2, (c, a, k) => MinMax(c, a[0], k, max: false));
        Wrap("max", 2, (c, a, k) => MinMax(c, a[0], k, max: true));
    }

    private delegate ISequence Impl(DynamicContext c, ISequence[] args, XsltCollation collation);

    private static void Wrap(FunctionLibrary l, string name, int arity, Impl impl)
    {
        if (!l.TryGet(new QName(FunctionLibrary.FnNamespace, name), arity, out var original)) return;
        l.RegisterFn(name, arity, arity, (c, args) =>
        {
            if (args[arity - 1].Count == 1)
            {
                string uri = Atomics.AtomizeItem(args[arity - 1][0]).StringValue;
                var k = Collations.TryResolve(uri, c.Static.BaseUri);
                if (k != null && k is not CodepointCollation) return impl(c, args, k);
            }
            return original(c, args);   // codepoint, or the original reports FOCH0002 / the type error
        });
    }

    private static string Str(ISequence s) => s.Count == 0 ? "" : Atomics.AtomizeItem(s[0]).StringValue;

    private static ISequence Compare(DynamicContext c, ISequence[] a, XsltCollation k) =>
        a[0].Count == 0 || a[1].Count == 0 ? Seq.Empty : XsInteger.Of(k.Compare(Str(a[0]), Str(a[1])));

    private static ISequence IndexOf(DynamicContext c, ISequence[] a, XsltCollation k)
    {
        var map = new AtomicMap<object>(k, nanEqualsNan: false);
        if (a[1].Count != 1) throw new XPathException("XPTY0004", "fn:index-of: the search value must be a single atomic value");
        var search = Atomics.AtomizeItem(a[1][0]);
        var seq = Atomics.Atomize(a[0]);
        var b = new Seq.Builder();
        for (int i = 0; i < seq.Length; i++)
            if (map.SameKey(seq[i], search)) b.Add(XsInteger.Of(i + 1));
        return b.ToSequence();
    }


    private static ISequence DistinctValues(DynamicContext c, ISequence[] a, XsltCollation k)
    {
        var map = new AtomicMap<object>(k, nanEqualsNan: true);
        var b = new Seq.Builder();
        foreach (var v in Atomics.Atomize(a[0]))
        {
            map.GetOrAdd(v, static () => new object(), out bool added);
            if (added) b.Add(v);
        }
        return b.ToSequence();
    }

    private static ISequence MinMax(DynamicContext c, ISequence seq, XsltCollation k, bool max)
    {
        var atoms = Atomics.Atomize(seq);
        if (atoms.Length == 0) return Seq.Empty;
        // Strings (and untyped values, treated as strings only when everything is a string) use the collation.
        bool allStrings = atoms.All(v => v.Type is XsType.String or XsType.AnyUri || Atomics.IsStringFamily(v.Type));
        if (!allStrings)
        {
            // The collation is irrelevant for other types: run the codepoint implementation with the original arguments.
            return OriginalMinMax(c, seq, max);
        }
        var best = atoms[0];
        for (int i = 1; i < atoms.Length; i++)
        {
            int cmp = k.Compare(atoms[i].StringValue, best.StringValue);
            if (max ? cmp > 0 : cmp < 0) best = atoms[i];
        }
        return best;
    }

    private static ISequence OriginalMinMax(DynamicContext c, ISequence seq, bool max)
    {
        c.Functions.TryGet(new QName(FunctionLibrary.FnNamespace, max ? "max" : "min"), 1, out var f);
        return f(c, [seq]);
    }

    // ---- deep-equal under a collation

    private static bool DeepEqual(ISequence a, ISequence b, XsltCollation k)
    {
        if (a.Count != b.Count) return false;
        var map = new AtomicMap<object>(k, nanEqualsNan: true);
        for (int i = 0; i < a.Count; i++)
            if (!ItemEqual(a[i], b[i], k, map)) return false;
        return true;
    }

    private static bool ItemEqual(IItem x, IItem y, XsltCollation k, AtomicMap<object> map)
    {
        if (x is IAtomicValue ax) return y is IAtomicValue ay && map.SameKey(ax, ay);
        if (y is IAtomicValue) return false;
        return NodeEqual((INode)x, (INode)y, k, map);
    }

    private static bool NodeEqual(INode x, INode y, XsltCollation k, AtomicMap<object> map)
    {
        if (x.Kind != y.Kind) return false;
        switch (x.Kind)
        {
            case NodeKind.Document:
                return ChildrenEqual(x, y, k, map);
            case NodeKind.Element:
                if (x.Name != y.Name) return false;
                var xa = x.Attributes.ToList();
                var ya = y.Attributes.ToList();
                if (xa.Count != ya.Count) return false;
                foreach (var attr in xa)
                {
                    var match = ya.FirstOrDefault(o => o.Name == attr.Name);
                    if (match == null || !k.Equal(attr.StringValue, match.StringValue)) return false;
                }
                return ChildrenEqual(x, y, k, map);
            case NodeKind.Attribute:
                return x.Name == y.Name && k.Equal(x.StringValue, y.StringValue);
            case NodeKind.Text:
                return k.Equal(x.StringValue, y.StringValue);
            case NodeKind.Comment:
                return x.StringValue == y.StringValue;
            case NodeKind.ProcessingInstruction:
                return x.Name.Local == y.Name.Local && x.StringValue == y.StringValue;
            default:
                return x.Name.Local == y.Name.Local && x.StringValue == y.StringValue;
        }
    }

    private static bool ChildrenEqual(INode x, INode y, XsltCollation k, AtomicMap<object> map)
    {
        var xc = x.Children.Where(n => n.Kind is NodeKind.Element or NodeKind.Text).ToList();
        var yc = y.Children.Where(n => n.Kind is NodeKind.Element or NodeKind.Text).ToList();
        if (xc.Count != yc.Count) return false;
        for (int i = 0; i < xc.Count; i++)
            if (!NodeEqual(xc[i], yc[i], k, map)) return false;
        return true;
    }
}
