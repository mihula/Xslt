using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.HigherOrder;

/// <summary>
/// <c>fn:sort($input, $collation, $key)</c> (F&amp;O 3.1 section 14.3.5): a stable sort of the input by the atomized sort key of each item
/// (the item itself by default). Key values are compared as <c>fn:deep-equal</c> orders them: numbers numerically with NaN first,
/// strings, <c>xs:anyURI</c> and <c>xs:untypedAtomic</c> with the collation; incomparable values are XPTY0004.
/// A key is compared item by item; a key that is a prefix of another sorts first.
/// </summary>
internal static class SortFunction
{
    private static readonly SequenceType KeyFn = SignatureParser.Type("function(item()) as xs:anyAtomicType*");

    public static void Register(FunctionRegistry r) =>
        r.RegisterFn("sort", 1, 3, static (c, a) => Sort(c, a), XPathLanguageVersion.XPath31);

    /// <summary>The collation of an optional <c>$collation</c> argument (empty sequence or absent = the default collation); null means code point order.</summary>
    internal static XPathCollation? Collation(DynamicContext c, ISequence? arg, string fn)
    {
        if (arg == null || arg.Count == 0) return c.Static.NonCodepointDefaultCollation;
        if (arg.Count != 1 || Atomics.AtomizeItem(arg[0]) is not (XsString or XsUntypedAtomic or XsAnyUri))
            throw new XPathDynamicException("XPTY0004", $"{fn}: the collation must be a single xs:string");
        string uri = Atomics.AtomizeItem(arg[0]).StringValue;
        var k = c.Static.Collations.TryResolve(uri, c.Static.BaseUri)
            ?? throw new XPathDynamicException("FOCH0002", $"{fn}: unsupported collation \"{uri}\"");
        return k is CodepointCollation ? null : k;
    }

    private static ISequence Sort(DynamicContext c, ISequence[] a)
    {
        var input = a[0];
        var collation = Collation(c, a.Length > 1 ? a[1] : null, "fn:sort");
        XdmFunctionItem? keyFn = a.Length > 2 ? HigherOrderFunctions.Function(a[2], KeyFn, c, "fn:sort") : null;
        int n = input.Count;
        if (n == 0) return Seq.Empty;

        var keys = new IAtomicValue[n][];
        var args = new ISequence[1];
        for (int i = 0; i < n; i++)
        {
            if (keyFn != null) { args[0] = input[i]; keys[i] = Atomics.Atomize(keyFn.Call(args, c)); }
            else keys[i] = Atomics.Atomize(input[i]);
        }

        // Stable merge sort on an index permutation; Atomics.Compare may throw, so no Array.Sort (it wraps exceptions).
        var idx = new int[n];
        for (int i = 0; i < n; i++) idx[i] = i;
        var tmp = new int[n];
        MergeSort(idx, tmp, 0, n, keys, collation);

        var items = new IItem[n];
        for (int i = 0; i < n; i++) items[i] = input[idx[i]];
        return Seq.Of(items);
    }

    private static void MergeSort(int[] idx, int[] tmp, int lo, int hi, IAtomicValue[][] keys, XPathCollation? k)
    {
        if (hi - lo < 2) return;
        int mid = (lo + hi) / 2;
        MergeSort(idx, tmp, lo, mid, keys, k);
        MergeSort(idx, tmp, mid, hi, keys, k);
        int l = lo, r = mid, o = lo;
        while (l < mid && r < hi)
            tmp[o++] = CompareKeys(keys[idx[r]], keys[idx[l]], k) < 0 ? idx[r++] : idx[l++];
        while (l < mid) tmp[o++] = idx[l++];
        while (r < hi) tmp[o++] = idx[r++];
        Array.Copy(tmp, lo, idx, lo, hi - lo);
    }

    private static int CompareKeys(IAtomicValue[] x, IAtomicValue[] y, XPathCollation? k)
    {
        int n = Math.Min(x.Length, y.Length);
        for (int i = 0; i < n; i++)
        {
            int c = Atomics.Compare(x[i], y[i], k);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }
}
