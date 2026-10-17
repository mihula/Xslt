using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>
/// Collation-aware implementations of the F&amp;O functions that take an optional collation argument (compare, contains, starts-with,
/// ends-with, substring-before, substring-after, index-of, distinct-values, deep-equal, min, max). <see cref="Register"/> wraps the
/// library entries: the collation is the explicit argument (resolved in the static context's <see cref="CollationRegistry"/>,
/// FOCH0002 when unknown) or, for the forms without one, the static default collation. With the codepoint collation the original
/// implementation runs unchanged; any other collation is handled here.
/// </summary>
internal static class CollationAwareFunctions
{
    private delegate ISequence Impl(DynamicContext c, ISequence[] args, XPathCollation collation, XPathFunction raw);

    public static void Register(FunctionLibrary l)
    {
        void Wrap(string name, int explicitArity, Impl impl)
        {
            var q = new QName(FunctionLibrary.FnNamespace, name);
            if (!l.TryGet(q, explicitArity, out var rawExplicit) || !l.TryGet(q, explicitArity - 1, out var rawDefault)) return;
            l.Register(q, explicitArity, (c, a) =>
            {
                var k = Explicit(c, a[explicitArity - 1], name);
                return k == null ? rawExplicit(c, a) : impl(c, a, k, rawExplicit);
            });
            l.Register(q, explicitArity - 1, (c, a) =>
            {
                var k = c.Static.NonCodepointDefaultCollation;
                return k == null ? rawDefault(c, a) : impl(c, a, k, rawDefault);
            });
        }

        Wrap("compare", 3, (c, a, k, raw0) => Compare(c, a, k));
        Wrap("contains", 3, (c, a, k, raw0) => XsBoolean.Of(k.IndexOf(Str(a[0]), Str(a[1]), out _) >= 0));
        Wrap("starts-with", 3, (c, a, k, raw0) => XsBoolean.Of(k.StartsWith(Str(a[0]), Str(a[1]))));
        Wrap("ends-with", 3, (c, a, k, raw0) => XsBoolean.Of(k.EndsWith(Str(a[0]), Str(a[1]))));
        Wrap("substring-before", 3, (c, a, k, raw0) =>
        {
            string s = Str(a[0]), t = Str(a[1]);
            if (t.Length == 0) return XsString.Of("");
            int i = k.IndexOf(s, t, out _);
            return XsString.Of(i < 0 ? "" : s[..i]);
        });
        Wrap("substring-after", 3, (c, a, k, raw0) =>
        {
            string s = Str(a[0]), t = Str(a[1]);
            if (t.Length == 0) return XsString.Of(s);
            int i = k.IndexOf(s, t, out int len);
            return XsString.Of(i < 0 ? "" : s[(i + len)..]);
        });
        Wrap("index-of", 3, (c, a, k, raw0) => IndexOf(c, a, k));
        Wrap("distinct-values", 2, (c, a, k, raw0) => DistinctValues(c, a, k));
        Wrap("deep-equal", 3, (c, a, k, raw0) => XsBoolean.Of(DeepEqual(a[0], a[1], k)));
        Wrap("min", 2, (c, a, k, raw) => MinMax(c, a[0], k, raw, max: false));
        Wrap("max", 2, (c, a, k, raw) => MinMax(c, a[0], k, raw, max: true));
    }

    /// <summary>The collation named by an explicit argument: null for the codepoint collation, FOCH0002 for an unknown one.</summary>
    private static XPathCollation? Explicit(DynamicContext c, ISequence arg, string local)
    {
        if (arg.Count != 1) throw Conv.TypeError("fn:" + local, "the collation argument must be a single xs:string");
        var v = Atomics.AtomizeItem(arg[0]);
        if (v is not (XsString or XsUntypedAtomic or XsAnyUri)) return null;   // the raw implementation reports the type error, if any
        var k = c.Static.Collations.TryResolve(v.StringValue, c.Static.BaseUri)
            ?? throw new XPathDynamicException("FOCH0002", $"fn:{local}: unsupported collation \"{v.StringValue}\"");
        return k is CodepointCollation ? null : k;
    }

    private static string Str(ISequence s) => s.Count == 0 ? "" : Atomics.AtomizeItem(s[0]).StringValue;

    private static ISequence Compare(DynamicContext c, ISequence[] a, XPathCollation k) =>
        a[0].Count == 0 || a[1].Count == 0 ? Seq.Empty : XsInteger.Of(k.Compare(Str(a[0]), Str(a[1])));

    private static ISequence IndexOf(DynamicContext c, ISequence[] a, XPathCollation k)
    {
        var map = new AtomicMap<object>(k, nanEqualsNan: false);
        if (a[1].Count != 1) throw new XPathDynamicException("XPTY0004", "fn:index-of: the search value must be a single atomic value");
        var search = Atomics.AtomizeItem(a[1][0]);
        var seq = Atomics.Atomize(a[0]);
        var b = new Seq.Builder();
        for (int i = 0; i < seq.Length; i++)
            if (map.SameKey(seq[i], search)) b.Add(XsInteger.Of(i + 1));
        return b.ToSequence();
    }


    private static ISequence DistinctValues(DynamicContext c, ISequence[] a, XPathCollation k)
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

    private static ISequence MinMax(DynamicContext c, ISequence seq, XPathCollation k, XPathFunction raw, bool max)
    {
        var atoms = Atomics.Atomize(seq);
        if (atoms.Length == 0) return Seq.Empty;
        // Strings (and untyped values, treated as strings only when everything is a string) use the collation.
        bool allStrings = atoms.All(v => v.Type is XsType.String or XsType.AnyUri || Atomics.IsStringFamily(v.Type));
        if (!allStrings)
        {
            // The collation is irrelevant for other types: run the codepoint implementation with the original arguments.
            return raw(c, [seq]);
        }
        var best = atoms[0];
        for (int i = 1; i < atoms.Length; i++)
        {
            int cmp = k.Compare(atoms[i].StringValue, best.StringValue);
            if (max ? cmp > 0 : cmp < 0) best = atoms[i];
        }
        return best;
    }

    // ---- deep-equal under a collation

    private static bool DeepEqual(ISequence a, ISequence b, XPathCollation k)
    {
        if (a.Count != b.Count) return false;
        var map = new AtomicMap<object>(k, nanEqualsNan: true);
        for (int i = 0; i < a.Count; i++)
            if (!ItemEqual(a[i], b[i], k, map)) return false;
        return true;
    }

    private static bool ItemEqual(IItem x, IItem y, XPathCollation k, AtomicMap<object> map)
    {
        if (x is XdmMap or XdmArray) StackGuard.Check();
        if (x is IAtomicValue ax) return y is IAtomicValue ay && map.SameKey(Xslt.XPath.Schema.XsAnnotated.Unwrap(ax), Xslt.XPath.Schema.XsAnnotated.Unwrap(ay));   // a schema type label does not take part in the comparison
        if (y is IAtomicValue) return false;
        if (x is XdmMap mx) return y is XdmMap my && CoreFunctions.MapsEqual(mx, my, (p, q) => DeepEqual(p, q, k));
        if (x is XdmArray xa) return y is XdmArray ya && CoreFunctions.ArraysEqual(xa, ya, (p, q) => DeepEqual(p, q, k));
        if (y is XdmMap or XdmArray) return false;
        if (x is XdmFunctionItem || y is XdmFunctionItem) throw new XPathDynamicException("FOTY0015", "A function item has no typed value and cannot be compared with fn:deep-equal");
        return NodeEqual((INode)x, (INode)y, k, map);
    }

    private static bool NodeEqual(INode x, INode y, XPathCollation k, AtomicMap<object> map)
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

    private static bool ChildrenEqual(INode x, INode y, XPathCollation k, AtomicMap<object> map)
    {
        var xc = x.Children.Where(n => n.Kind is NodeKind.Element or NodeKind.Text).ToList();
        var yc = y.Children.Where(n => n.Kind is NodeKind.Element or NodeKind.Text).ToList();
        if (xc.Count != yc.Count) return false;
        for (int i = 0; i < xc.Count; i++)
            if (!NodeEqual(xc[i], yc[i], k, map)) return false;
        return true;
    }
}
