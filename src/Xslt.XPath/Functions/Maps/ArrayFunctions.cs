using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using static Xslt.XPath.Functions.Maps.MapArrayHelpers;

namespace Xslt.XPath.Functions.Maps;

/// <summary>The array:* functions of F&amp;O 3.1 section 17.</summary>
internal static class ArrayFunctions
{
    private static XPathDynamicException OutOfBounds(string fn, string msg) => new("FOAY0001", $"{fn}: {msg}");

    /// <summary>RT-07: an array that grows past <c>MaxSequenceLength</c> members is <c>XSEC0002</c>; one flag test and a null test when no limit is set.</summary>
    private static void CheckSize(DynamicContext c, long size)
    {
        if (c.Limits?.MaxSequenceLength is { } max) Xslt.XPath.Security.LimitChecks.Sequence(size, max);
    }

    public static void Register(FunctionRegistry r)
    {
        QName N(string local) => new(ArrayNamespace, local);

        r.Register(N("size"), 1, 1, static (_, a) => XsInteger.Of(ArrArg(a[0], "array:size").Size), Since);
        r.Register(N("get"), 2, 2, static (_, a) => ArrArg(a[0], "array:get").Get(Conv.IntegerReq(a[1], "array:get")), Since);
        r.Register(N("put"), 3, 3, static (_, a) =>
        {
            var arr = ArrArg(a[0], "array:put");
            long pos = Conv.IntegerReq(a[1], "array:put");
            arr.Get(pos);   // bounds check
            var m = arr.Members.ToArray();
            m[pos - 1] = a[2];
            return XdmArray.Of(m);
        }, Since);
        r.Register(N("append"), 2, 2, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:append");
            CheckSize(c, arr.Size + 1L);
            return XdmArray.Of(arr.Members.Append(a[1]));
        }, Since);
        r.Register(N("subarray"), 2, 3, static (_, a) =>
        {
            var arr = ArrArg(a[0], "array:subarray");
            long start = Conv.IntegerReq(a[1], "array:subarray");
            long len = a.Length > 2 ? Conv.IntegerReq(a[2], "array:subarray") : arr.Size - start + 1;
            if (a.Length > 2 && len < 0) throw new XPathDynamicException("FOAY0002", "array:subarray: negative length");
            if (start < 1 || start > arr.Size + 1) throw OutOfBounds("array:subarray", "start out of bounds");
            if (len >= 0 && start + len > arr.Size + 1) throw OutOfBounds("array:subarray", "start + length out of bounds");
            return XdmArray.Of(arr.Members.Skip((int)start - 1).Take((int)len));
        }, Since);
        r.Register(N("head"), 1, 1, static (_, a) =>
        {
            var arr = ArrArg(a[0], "array:head");
            if (arr.Size == 0) throw OutOfBounds("array:head", "the array is empty");
            return arr.Members[0];
        }, Since);
        r.Register(N("tail"), 1, 1, static (_, a) =>
        {
            var arr = ArrArg(a[0], "array:tail");
            if (arr.Size == 0) throw OutOfBounds("array:tail", "the array is empty");
            return XdmArray.Of(arr.Members.Skip(1));
        }, Since);
        r.Register(N("reverse"), 1, 1, static (_, a) => XdmArray.Of(ArrArg(a[0], "array:reverse").Members.Reverse()), Since);
        r.Register(N("join"), 1, 1, static (c, a) =>
        {
            var all = new List<ISequence>();
            foreach (var item in a[0])
            {
                all.AddRange((item as XdmArray ?? throw TypeErr("array:join", "the argument must be a sequence of arrays")).Members);
                CheckSize(c, all.Count);   // RT-07: the result is checked while it grows, not after
            }
            return XdmArray.Of(all);
        }, Since);
        r.Register(N("insert-before"), 3, 3, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:insert-before");
            CheckSize(c, arr.Size + 1L);
            long pos = Conv.IntegerReq(a[1], "array:insert-before");
            if (pos < 1 || pos > arr.Size + 1) throw OutOfBounds("array:insert-before", "position out of bounds");
            var m = arr.Members.ToList();
            m.Insert((int)pos - 1, a[2]);
            return XdmArray.Of(m);
        }, Since);
        r.Register(N("remove"), 2, 2, static (_, a) =>
        {
            var arr = ArrArg(a[0], "array:remove");
            var drop = new HashSet<long>();
            foreach (var item in a[1])
            {
                var v = Atomics.AtomizeItem(item);
                long p = v is XsInteger i ? i.Value : throw TypeErr("array:remove", "positions must be xs:integer");
                if (p < 1 || p > arr.Size) throw OutOfBounds("array:remove", $"position {p} out of bounds");
                drop.Add(p);
            }
            var keep = new List<ISequence>();
            for (int i = 0; i < arr.Size; i++) if (!drop.Contains(i + 1)) keep.Add(arr.Members[i]);
            return XdmArray.Of(keep);
        }, Since);
        r.Register(N("flatten"), 1, 1, static (_, a) =>
        {
            var b = new Seq.Builder();
            Flatten(a[0], ref b);
            return b.ToSequence();
        }, Since);
        r.Register(N("for-each"), 2, 2, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:for-each");
            var f = FuncArg(a[1], "array:for-each");
            var res = new List<ISequence>(arr.Size);
            foreach (var m in arr.Members) res.Add(f.Call([m], c));
            return XdmArray.Of(res);
        }, Since);
        r.Register(N("filter"), 2, 2, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:filter");
            var f = FuncArg(a[1], "array:filter");
            var res = new List<ISequence>();
            foreach (var m in arr.Members)
                if (BoolArg(f.Call([m], c), "array:filter")) res.Add(m);
            return XdmArray.Of(res);
        }, Since);
        r.Register(N("fold-left"), 3, 3, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:fold-left");
            var f = FuncArg(a[2], "array:fold-left");
            var acc = a[1];
            foreach (var m in arr.Members) acc = f.Call([acc, m], c);
            return acc;
        }, Since);
        r.Register(N("fold-right"), 3, 3, static (c, a) =>
        {
            var arr = ArrArg(a[0], "array:fold-right");
            var f = FuncArg(a[2], "array:fold-right");
            var acc = a[1];
            for (int i = arr.Size - 1; i >= 0; i--) acc = f.Call([arr.Members[i], acc], c);
            return acc;
        }, Since);
        r.Register(N("for-each-pair"), 3, 3, static (c, a) =>
        {
            var a1 = ArrArg(a[0], "array:for-each-pair");
            var a2 = ArrArg(a[1], "array:for-each-pair");
            var f = FuncArg(a[2], "array:for-each-pair");
            int n = Math.Min(a1.Size, a2.Size);
            var res = new List<ISequence>(n);
            for (int i = 0; i < n; i++) res.Add(f.Call([a1.Members[i], a2.Members[i]], c));
            return XdmArray.Of(res);
        }, Since);
        r.Register(N("sort"), 1, 3, static (c, a) => Sort(c, a), Since);
    }

    private static void Flatten(ISequence s, ref Seq.Builder b)
    {
        StackGuard.Check();
        foreach (var item in s)
        {
            if (item is XdmArray arr)
                foreach (var m in arr.Members) Flatten(m, ref b);
            else b.Add(item);
        }
    }

    // ---- array:sort (own implementation of the fn:sort rules)

    private static ISequence Sort(DynamicContext c, ISequence[] a)
    {
        var arr = ArrArg(a[0], "array:sort");
        XPathCollation collation = c.Static.DefaultCollationInstance;
        if (a.Length > 1 && a[1].Count > 0)
        {
            var uri = Conv.StringReq(a[1], "array:sort");
            collation = c.Static.Collations.TryResolve(uri, c.Static.BaseUri)
                ?? throw new XPathDynamicException("FOCH0002", $"array:sort: unsupported collation \"{uri}\"");
        }
        XdmFunctionItem? key = a.Length > 2 && a[2].Count > 0 ? FuncArg(a[2], "array:sort") : null;

        int n = arr.Size;
        var keys = new IAtomicValue[n][];
        for (int i = 0; i < n; i++)
            keys[i] = key == null ? Atomics.Atomize(arr.Members[i]) : Atomics.Atomize(key.Call([arr.Members[i]], c));
        var order = Enumerable.Range(0, n).ToArray();
        // Stable merge sort (List.Sort / Array.Sort are unstable); exceptions from incomparable keys propagate unchanged.
        var tmp = new int[n];
        MergeSort(order, tmp, 0, n, (x, y) => CompareKeys(keys[x], keys[y], collation));
        return XdmArray.Of(order.Select(i => arr.Members[i]));
    }

    private static int CompareKeys(IAtomicValue[] x, IAtomicValue[] y, XPathCollation k)
    {
        int n = Math.Min(x.Length, y.Length);
        for (int i = 0; i < n; i++)
        {
            int c = Atomics.Compare(Norm(x[i]), Norm(y[i]), k);
            if (c != 0) return c;
        }
        return x.Length.CompareTo(y.Length);
    }

    private static IAtomicValue Norm(IAtomicValue v) => v is XsUntypedAtomic u ? XsString.Of(u.Value) : v is XsAnyUri a ? XsString.Of(a.Value) : v;

    private static void MergeSort(int[] a, int[] tmp, int lo, int hi, Comparison<int> cmp)
    {
        if (hi - lo < 2) return;
        int mid = (lo + hi) / 2;
        MergeSort(a, tmp, lo, mid, cmp);
        MergeSort(a, tmp, mid, hi, cmp);
        int i = lo, j = mid, o = lo;
        while (i < mid && j < hi) tmp[o++] = cmp(a[j], a[i]) < 0 ? a[j++] : a[i++];
        while (i < mid) tmp[o++] = a[i++];
        while (j < hi) tmp[o++] = a[j++];
        System.Array.Copy(tmp, lo, a, lo, hi - lo);
    }
}
