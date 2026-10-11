using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Xdm;

public class XdmSequenceTests
{
    private static XsInteger I(long v) => XsInteger.Of(v);
    private static XsString S(string v) => new(v);
    private static XdmSequence Q(params IItem[] items) => XdmSequence.Create(items);
    private static long[] Vals(XdmSequence s)
    {
        var l = new List<long>();
        foreach (var i in s) l.Add(((XsInteger)i).Value);
        return [.. l];
    }

    [Fact]
    public void Default_IsEmpty()
    {
        XdmSequence s = default;
        Assert.True(s.IsEmpty);
        Assert.Equal(0, s.Count);
        Assert.False(s.TryGetSingle(out _));
        Assert.False(s.TryGetFirst(out _));
        Assert.Throws<InvalidOperationException>(() => s.First);
        Assert.Throws<ArgumentOutOfRangeException>(() => s[0]);
    }

    [Fact]
    public void Singleton_FromItem()
    {
        var item = I(7);
        XdmSequence s = item;
        Assert.Equal(1, s.Count);
        Assert.Same(item, s[0]);
        Assert.Same(item, s.First);
        Assert.True(s.TryGetSingle(out var one));
        Assert.Same(item, one);
        Assert.Throws<ArgumentOutOfRangeException>(() => s[1]);
    }

    [Fact]
    public void CollectionExpression_Basic()
    {
        XdmSequence s = [I(1), I(2), I(3)];
        Assert.Equal([1L, 2, 3], Vals(s));
        XdmSequence e = [];
        Assert.True(e.IsEmpty);
        XdmSequence one = [I(9)];
        Assert.Equal(1, one.Count);
    }

    [Fact]
    public void CollectionExpression_SpreadsFlatten()
    {
        XdmSequence mid = [I(2), I(3)];
        XdmSequence s = [I(1), ..mid, I(4)];
        Assert.Equal([1L, 2, 3, 4], Vals(s));
        XdmSequence t = [..mid, ..mid];
        Assert.Equal([2L, 3, 2, 3], Vals(t));
    }

    [Fact]
    public void CollectionExpression_SpreadOfLegacySequence()
    {
        ISequence legacy = new ArraySequence([I(5), I(6)]);
        XdmSequence s = [I(4), ..legacy, I(7)];
        Assert.Equal([4L, 5, 6, 7], Vals(s));
    }

    [Fact]
    public void Builder_Flattens_ItemsAndSequences()
    {
        var b = new XdmSequence.Builder();
        b.Add(I(1));
        b.Add((ISequence)I(2));
        b.Add(new ArraySequence([I(3), I(4)]));
        b.AddRange(Q(I(5), I(6)));
        b.Add(Seq.Empty);
        b.AddRange(default(XdmSequence));
        var s = b.ToSequence();
        Assert.Equal([1L, 2, 3, 4, 5, 6], Vals(s));
    }

    [Fact]
    public void Builder_Empty_And_Single()
    {
        var b = new XdmSequence.Builder();
        Assert.True(b.ToSequence().IsEmpty);
        var item = I(3);
        b.Add(item);
        var s = b.ToSequence();
        Assert.Equal(1, s.Count);
        Assert.Same(item, s[0]);
    }

    [Fact]
    public void Builder_GrowsBeyondInitialPoolBuffer()
    {
        var b = new XdmSequence.Builder();
        for (int i = 0; i < 1000; i++) b.Add(I(i));
        b.AddRange(Create(500, 500));
        var s = b.ToSequence();
        Assert.Equal(1500, s.Count);
        for (int i = 0; i < 1000; i++) Assert.Equal(i, ((XsInteger)s[i]).Value);
        Assert.Equal(999, ((XsInteger)s[1499]).Value);
    }

    private static XdmSequence Create(int from, int count)
    {
        var arr = new IItem[count];
        for (int i = 0; i < count; i++) arr[i] = I(from + i);
        return XdmSequence.FromArray(arr);
    }

    [Fact]
    public void Builder_IsReusableAfterToSequence_AndPooledResultIsIndependent()
    {
        var b = new XdmSequence.Builder();
        b.Add(I(1)); b.Add(I(2)); b.Add(I(3));
        var first = b.ToSequence();
        b.Add(I(10)); b.Add(I(20)); b.Add(I(30));
        var second = b.ToSequence();
        Assert.Equal([1L, 2, 3], Vals(first));
        Assert.Equal([10L, 20, 30], Vals(second));
    }

    [Fact]
    public void Builder_ClearReleasesContent()
    {
        var b = new XdmSequence.Builder();
        b.Add(I(1)); b.Add(I(2));
        b.Clear();
        Assert.Equal(0, b.Count);
        Assert.True(b.ToSequence().IsEmpty);
    }

    [Fact]
    public void Builder_SequenceFirstThenItem_UsesBuffer()
    {
        var b = new XdmSequence.Builder();
        b.AddRange(Q(I(1), I(2)));
        b.Add(I(3));
        Assert.Equal([1L, 2, 3], Vals(b.ToSequence()));
    }

    [Fact]
    public void Subsequence_SharesBackingArray_AndClamps()
    {
        var s = Create(0, 10);
        var sub = s.Subsequence(2, 5);
        Assert.Equal([2L, 3, 4, 5, 6], Vals(sub));
        Assert.Same(s[2], sub[0]);
        var sub2 = sub.Subsequence(1, 2);
        Assert.Equal([3L, 4], Vals(sub2));
        Assert.Equal([8L, 9], Vals(s.Subsequence(8, 100)));
        Assert.Equal([0L, 1], Vals(s.Subsequence(-3, 5)));
        Assert.True(s.Subsequence(10, 1).IsEmpty);
        Assert.True(s.Subsequence(3, 0).IsEmpty);
        Assert.Equal([7L, 8, 9], Vals(s.Subsequence(7)));
    }

    [Fact]
    public void Subsequence_OfLengthOne_CollapsesToSingleton()
    {
        var s = Create(0, 4);
        var one = s.Subsequence(2, 1);
        Assert.Equal(1, one.Count);
        Assert.True(one.TryGetSingle(out var item));
        Assert.Same(s[2], item);
        Assert.True(one.Subsequence(0, 1).Count == 1);
        Assert.True(one.Subsequence(1, 1).IsEmpty);
    }

    [Fact]
    public void Subsequence_ShareArray_NoCopy_ViaBytes()
    {
        var s = Create(0, 10000);
        long before = GC.GetAllocatedBytesForCurrentThread();
        var sub = s.Subsequence(100, 5000);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.Equal(5000, sub.Count);
        Assert.True(after - before < 256);
    }

    [Fact]
    public void StructEnumerator_VisitsSliceOnly()
    {
        var sub = Create(0, 10).Subsequence(3, 3);
        var e = sub.GetEnumerator();
        var got = new List<long>();
        while (e.MoveNext()) got.Add(((XsInteger)e.Current).Value);
        Assert.Equal([3L, 4, 5], got);
        Assert.False(e.MoveNext());
    }

    [Fact]
    public void Enumerators_EmptyAndSingle()
    {
        int n = 0;
        foreach (var _ in default(XdmSequence)) n++;
        Assert.Equal(0, n);
        foreach (var _ in XdmSequence.Of(I(1))) n++;
        Assert.Equal(1, n);
    }

    [Fact]
    public void ExplicitInterface_Enumeration_Works()
    {
        IEnumerable<IItem> seq = Q(I(1), I(2));
        Assert.Equal([1L, 2], seq.Select(i => ((XsInteger)i).Value));
        IEnumerable<IItem> empty = default(XdmSequence);
        Assert.Empty(empty);
        ISequence isq = Q(I(5), I(6), I(7));
        Assert.Equal(3, isq.Count);
        Assert.Equal(6, ((XsInteger)isq[1]).Value);
        Assert.False(isq.IsEmpty);
    }

    [Fact]
    public void Concat_Variants()
    {
        XdmSequence a = [I(1), I(2)];
        XdmSequence b = I(3);
        Assert.Equal([1L, 2, 3], Vals(a.Concat(b)));
        Assert.Equal([3L, 1, 2], Vals(b.Concat(a)));
        Assert.Equal(a, a.Concat(default(XdmSequence)));
        Assert.Equal(a, default(XdmSequence).Concat(a));
        Assert.Equal([1L, 2, 3, 4], Vals(a.Concat(new ArraySequence([I(3), I(4)]))));
    }

    [Fact]
    public void Concat_OfSlices_DoesNotAliasOriginals()
    {
        var s = Create(0, 6);
        var c = s.Subsequence(1, 2).Concat(s.Subsequence(4, 2));
        Assert.Equal([1L, 2, 4, 5], Vals(c));
    }

    [Fact]
    public void ToXdm_CheapConversions()
    {
        var item = I(1);
        Assert.Same(item, item.ToXdm()[0]);
        Assert.True(Seq.Empty.ToXdm().IsEmpty);
        var arr = new IItem[] { I(1), I(2) };
        var x = new ArraySequence(arr).ToXdm();
        Assert.Equal(2, x.Count);
        Assert.Same(arr[1], x[1]);
        XdmSequence boxed = [I(1), I(2)];
        Assert.Equal(boxed, ((ISequence)boxed).ToXdm());
    }

    [Fact]
    public void ToXdm_GenericSequence_IsFlattened()
    {
        ISequence custom = new ListSeq([I(1), I(2), I(3)]);
        Assert.Equal([1L, 2, 3], Vals(custom.ToXdm()));
        Assert.True(new ListSeq([]).ToXdm().IsEmpty);
    }

    private sealed class ListSeq(IItem[] items) : ISequence
    {
        void ISequence.Seal() { }
        public int Count => items.Length;
        public IItem this[int i] => items[i];
        public IEnumerator<IItem> GetEnumerator() => ((IEnumerable<IItem>)items).GetEnumerator();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => items.GetEnumerator();
    }

    [Fact]
    public void ToSequence_InteropBackToLegacy()
    {
        Assert.Same(Seq.Empty, default(XdmSequence).ToSequence());
        var item = I(1);
        Assert.Same(item, (XdmSequence.Of(item)).ToSequence());
        XdmSequence m = [I(1), I(2)];
        var legacy = m.ToSequence();
        Assert.IsType<ArraySequence>(legacy);
        Assert.Equal(2, legacy.Count);
        var sliced = Create(0, 5).Subsequence(1, 3).ToSequence();
        Assert.Equal(3, sliced.Count);
        Assert.Equal(1, ((XsInteger)sliced[0]).Value);
    }

    [Fact]
    public void Equality_IsItemWiseReference()
    {
        var a = I(2000); var b = I(2001);
        XdmSequence x = [a, b];
        XdmSequence y = [a, b];
        Assert.True(x == y);
        Assert.Equal(x.GetHashCode(), y.GetHashCode());
        Assert.False(x == Q(a));
        Assert.NotEqual(x, Q(a, I(2001)));
    }

    [Fact]
    public void DateItems_AreSequenceItems()
    {
        XdmSequence s = [XsDate.Parse("2024-02-29"), XsDate.Parse("2000-01-01Z")];
        Assert.Equal("2024-02-29", s[0].StringValue);
    }

    [Fact]
    public void Allocation_EmptyAndSingle_AreZeroBytes()
    {
        var item = I(5000); // not cached
        long sink = 0;
        for (int w = 0; w < 200; w++) sink += Run(item);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int k = 0; k < 1000; k++) sink += Run(item);
        long after = GC.GetAllocatedBytesForCurrentThread();
        Assert.True(sink > 0);
        Assert.Equal(0, after - before);
    }

    private static int Run(IItem item)
    {
        int n = 0;
        XdmSequence empty = default;
        foreach (var _ in empty) n++;
        XdmSequence one = XdmSequence.Of(item);
        foreach (var i in one) if (i != null) n++;
        XdmSequence viaExpr = [item];
        n += viaExpr.Count;
        var b = new XdmSequence.Builder();
        b.Add(item);
        n += b.ToSequence().Count;
        return n;
    }
}
