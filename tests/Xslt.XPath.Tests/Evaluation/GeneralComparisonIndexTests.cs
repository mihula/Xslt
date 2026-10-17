using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Evaluation;

/// <summary>
/// The hash-indexed general comparison (<c>=</c> against a large atomic sequence) must be indistinguishable from the pairwise
/// definition: same result, same type errors, for every combination of operand types.
/// </summary>
public class GeneralComparisonIndexTests
{
    private const int Big = 100;

    private sealed class CaseInsensitive : XPathCollation
    {
        public override string Uri => "urn:test:ci";
        public override int Compare(string a, string b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
        public override string Key(string s) => s.ToUpperInvariant();
    }

    /// <summary>The comparison with both operands marked as stable (variable values), the case the cache is meant for.</summary>
    private static bool Gc(BinaryOp op, ISequence a, ISequence b, XPathCollation? collation = null) =>
        Atomics.GeneralCompare(op, a, b, collation, aIsStable: true, bIsStable: true);

    private static ISequence Seq_(params IItem[] items) => new ArraySequence(items);

    private static ISequence Ints(int from, int count) => Seq_(Enumerable.Range(from, count).Select(i => (IItem)XsInteger.Of(i)).ToArray());

    /// <summary>The definition: existential pairwise comparison, no index.</summary>
    private static (bool Result, string? Error) Naive(BinaryOp op, ISequence a, ISequence b, XPathCollation? collation = null)
    {
        try
        {
            var vop = op switch { BinaryOp.GenEq => BinaryOp.ValEq, BinaryOp.GenNe => BinaryOp.ValNe, _ => throw new ArgumentException() };
            for (int i = 0; i < a.Count; i++)
                for (int j = 0; j < b.Count; j++)
                    if (Atomics.GeneralPair(vop, Atomics.AtomizeItem(a[i]), Atomics.AtomizeItem(b[j]), collation)) return (true, null);
            return (false, null);
        }
        catch (XPathDynamicException e) { return (false, e.ErrorCode); }
    }

    private static (bool Result, string? Error) Real(BinaryOp op, ISequence a, ISequence b, XPathCollation? collation = null)
    {
        try { return (Gc(op, a, b, collation), null); }
        catch (XPathDynamicException e) { return (false, e.ErrorCode); }
    }

    /// <summary>Compares naive and real three times, so the second and third call run against a built index.</summary>
    private static void AssertSame(ISequence a, ISequence b, XPathCollation? collation = null)
    {
        var expected = Naive(BinaryOp.GenEq, a, b, collation);
        for (int k = 0; k < 3; k++)
            Assert.Equal(expected, Real(BinaryOp.GenEq, a, b, collation));
        // Operands that are not variable values (fresh per evaluation) take the uncached route; the answer must not change.
        for (int k = 0; k < 3; k++)
        {
            try { Assert.Equal(expected, (Atomics.GeneralCompare(BinaryOp.GenEq, a, b, collation), (string?)null)); }
            catch (XPathDynamicException e) { Assert.Equal(expected, (false, e.ErrorCode)); }
        }
    }

    [Fact]
    public void LargeOperandsOfEveryShapeAgreeWithThePairwiseDefinition()
    {
        const int n = 3000;
        var ints = Ints(0, n);
        var strs = Seq_(Enumerable.Range(0, n).Select(i => (IItem)new XsString("s" + i)).ToArray());
        var doubles = Seq_(Enumerable.Range(0, n).Select(i => (IItem)new XsDouble(i)).ToArray());
        var untyped = Seq_(Enumerable.Range(0, n).Select(i => (IItem)new XsUntypedAtomic(i.ToString())).ToArray());
        foreach (var seq in new[] { ints, strs, doubles, untyped })
            foreach (IItem probe in new IItem[] { XsInteger.Of(7), XsInteger.Of(-7), new XsString("s7"), new XsString("7"), new XsDouble(7), new XsDouble(double.NaN),
                         new XsUntypedAtomic("7"), new XsUntypedAtomic("s7"), new XsDecimal(7m) })
            {
                AssertSame(probe, seq);
                AssertSame(seq, probe);
            }
        AssertSame(ints, Ints(2990, 100));
        AssertSame(ints, Ints(3000, 100));
        AssertSame(strs, untyped);
        AssertSame(ints, strs);
    }

    [Fact]
    public void IntegerSequenceHitAndMiss()
    {
        var big = Ints(0, Big);
        foreach (var probe in new long[] { -1, 0, 1, 50, Big - 1, Big, 1000 })
            AssertSame(XsInteger.Of(probe), big);
        foreach (var probe in new long[] { -1, 0, 50, Big, 1000 })
            AssertSame(big, XsInteger.Of(probe));
    }

    [Fact]
    public void BigVersusBigIntegers()
    {
        AssertSame(Ints(0, Big), Ints(Big - 1, Big));       // overlap at one value
        AssertSame(Ints(0, Big), Ints(Big, Big));           // disjoint
        AssertSame(Ints(0, Big), Seq_(Enumerable.Range(0, 40).Select(i => (IItem)XsInteger.Of(1000 + i)).ToArray()));
    }

    [Fact]
    public void EmptyOperandsAreFalse()
    {
        var big = Ints(0, Big);
        Assert.False(Gc(BinaryOp.GenEq, big, Seq.Empty));
        Assert.False(Gc(BinaryOp.GenEq, Seq.Empty, big));
        Assert.False(Gc(BinaryOp.GenNe, Seq.Empty, big));
    }

    [Fact]
    public void NotEqualsStillExistential()
    {
        var big = Ints(0, Big);
        for (int k = 0; k < 3; k++)
        {
            Assert.True(Gc(BinaryOp.GenNe, XsInteger.Of(5), big));
            Assert.True(Gc(BinaryOp.GenNe, XsInteger.Of(-5), big));
            Assert.False(Gc(BinaryOp.GenNe, XsInteger.Of(7), Seq_(Enumerable.Repeat((IItem)XsInteger.Of(7), Big).ToArray())));
        }
    }

    [Fact]
    public void DerivedIntegerTypesCompareByValue()
    {
        var big = Ints(0, Big);
        var asByte = Atomics.Cast(XsInteger.Of(42), XsType.Byte);
        var asUnsignedLong = Atomics.Cast(XsInteger.Of(42), XsType.UnsignedLong);
        for (int k = 0; k < 3; k++)
        {
            Assert.True(Gc(BinaryOp.GenEq, (IItem)asByte, big));
            Assert.True(Gc(BinaryOp.GenEq, big, (IItem)asUnsignedLong));
        }
    }

    [Fact]
    public void DoubleDecimalAndFloatProbesAgainstIntegerIndex()
    {
        var big = Ints(0, Big);
        foreach (IItem probe in new IItem[] { new XsDouble(5), new XsDouble(5.5), new XsDouble(double.NaN), new XsDecimal(7m),
                     new XsDecimal(7.25m), new XsFloat(9f), new XsDouble(double.PositiveInfinity) })
            AssertSame(probe, big);
    }

    [Fact]
    public void NaNNeverEqualsAnything()
    {
        var withNaN = Seq_(Enumerable.Range(0, Big).Select(i => (IItem)new XsDouble(i)).Append(new XsDouble(double.NaN)).ToArray());
        for (int k = 0; k < 3; k++)
        {
            Assert.False(Gc(BinaryOp.GenEq, new XsDouble(double.NaN), withNaN));
            Assert.True(Gc(BinaryOp.GenEq, new XsDouble(3), withNaN));
        }
        var onlyNaN = Seq_(Enumerable.Repeat((IItem)new XsDouble(double.NaN), Big).ToArray());
        for (int k = 0; k < 3; k++) Assert.False(Gc(BinaryOp.GenEq, new XsDouble(double.NaN), onlyNaN));
    }

    [Fact]
    public void MixedIntegerAndDoubleSequence()
    {
        var mixed = Seq_(Enumerable.Range(0, Big).Select(i => i % 2 == 0 ? (IItem)XsInteger.Of(i) : new XsDouble(i + 0.5)).ToArray());
        foreach (IItem probe in new IItem[] { XsInteger.Of(2), XsInteger.Of(3), new XsDouble(3.5), new XsDouble(4), new XsDecimal(5.5m) })
            AssertSame(probe, mixed);
    }

    [Fact]
    public void IntegerAgainstStringsRaisesTypeError()
    {
        var ints = Ints(0, Big);
        var strings = Seq_(Enumerable.Range(0, Big).Select(i => (IItem)new XsString("s" + i)).ToArray());
        for (int k = 0; k < 3; k++)
        {
            Assert.Equal("XPTY0004", Real(BinaryOp.GenEq, XsInteger.Of(1), strings).Error);
            Assert.Equal("XPTY0004", Real(BinaryOp.GenEq, new XsString("x"), ints).Error);
            Assert.Equal("XPTY0004", Real(BinaryOp.GenEq, ints, strings).Error);
        }
    }

    [Fact]
    public void StringSequences()
    {
        var strings = Seq_(Enumerable.Range(0, Big).Select(i => (IItem)new XsString("s" + i)).ToArray());
        foreach (IItem probe in new IItem[] { new XsString("s5"), new XsString("S5"), new XsString(""), new XsAnyUri("s7"),
                     new XsUntypedAtomic("s9"), new XsUntypedAtomic("nope") })
        {
            AssertSame(probe, strings);
            AssertSame(strings, probe);
        }
    }

    [Fact]
    public void UntypedAtomicAgainstNumbersIsCastToDouble()
    {
        var ints = Ints(0, Big);
        AssertSame(new XsUntypedAtomic("5"), ints);
        AssertSame(new XsUntypedAtomic("5.0"), ints);
        AssertSame(new XsUntypedAtomic("1e1"), ints);
        AssertSame(new XsUntypedAtomic("1000"), ints);
        for (int k = 0; k < 3; k++)
            Assert.Equal("FORG0001", Real(BinaryOp.GenEq, new XsUntypedAtomic("abc"), ints).Error);
    }

    [Fact]
    public void UntypedAtomicSequenceAgainstStringAndNumber()
    {
        var untyped = Seq_(Enumerable.Range(0, Big).Select(i => (IItem)new XsUntypedAtomic(i.ToString())).ToArray());
        AssertSame(new XsString("7"), untyped);
        AssertSame(new XsUntypedAtomic("7"), untyped);
        AssertSame(XsInteger.Of(7), untyped);           // untyped is cast to double: numeric comparison, "7" = 7
        AssertSame(XsInteger.Of(1000), untyped);
        AssertSame(new XsString("07"), untyped);
    }

    [Fact]
    public void NodesAtomizeToUntypedAtomic()
    {
        var doc = XdmTreeBuilder.Parse("<r>" + string.Concat(Enumerable.Range(0, Big).Select(i => $"<c d=\"{i}\">v{i}</c>")) + "</r>").Root;
        var nodes = XPathEvaluator.Evaluate("/r/c", doc);
        var attrs = XPathEvaluator.Evaluate("/r/c/@d", doc);
        AssertSame(new XsString("v3"), nodes);
        AssertSame(new XsString("v3x"), nodes);
        AssertSame(XsInteger.Of(3), attrs);
        AssertSame(XsInteger.Of(300), attrs);
        AssertSame(attrs, Ints(50, 10));
    }

    [Fact]
    public void NonCodepointCollationBypassesTheStringIndex()
    {
        var strings = Seq_(Enumerable.Range(0, Big).Select(i => (IItem)new XsString("s" + i)).ToArray());
        var ci = new CaseInsensitive();
        for (int k = 0; k < 3; k++)
        {
            Assert.True(Gc(BinaryOp.GenEq, new XsString("S5"), strings, ci));
            Assert.False(Gc(BinaryOp.GenEq, new XsString("S5"), strings));
        }
    }

    [Fact]
    public void RangeOperandIsAnsweredFromItsBounds()
    {
        var range = XPathEvaluator.Evaluate("1000 to 100000", null);
        var probes = Seq_(XsInteger.Of(5), XsInteger.Of(999), XsInteger.Of(50000));
        Assert.True(Gc(BinaryOp.GenEq, probes, range));
        Assert.False(Gc(BinaryOp.GenEq, Seq_(XsInteger.Of(5), XsInteger.Of(999), XsInteger.Of(100001)), range));
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(100001), range));
        Assert.True(Gc(BinaryOp.GenEq, range, XsInteger.Of(100000)));
        Assert.Equal("XPTY0004", Real(BinaryOp.GenEq, new XsString("a"), range).Error);
    }

    [Fact]
    public void RangeNearLongMinValueDoesNotOverflow()
    {
        var range = XPathEvaluator.Evaluate("-9223372036854775807 to -9223372036854775700", null);
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(5), range));
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(long.MaxValue), range));
        Assert.True(Gc(BinaryOp.GenEq, XsInteger.Of(-9223372036854775750), range));
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(-9223372036854775699), range));
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(long.MinValue), range));
    }

    [Fact]
    public void IndexIsKeyedToTheSequenceNotItsContent()
    {
        var first = Ints(0, Big);
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(500), first));
        Assert.False(Gc(BinaryOp.GenEq, XsInteger.Of(500), first));   // index built now
        var second = Ints(450, Big);                                                       // a different sequence, same shape
        Assert.True(Gc(BinaryOp.GenEq, XsInteger.Of(500), second));
        Assert.True(Gc(BinaryOp.GenEq, XsInteger.Of(500), second));
    }

    // ------------------------------------------------------------ through the evaluator (variables are reused across iterations)

    [Fact]
    public void FilterWithNotEqualsToVariableSequence()
    {
        var vars = new Dictionary<QName, ISequence> { [new QName("", "c")] = Seq_(Enumerable.Range(0, 200).Where(i => i % 2 == 0).Select(i => (IItem)XsInteger.Of(i)).ToArray()) };
        Assert.Equal("100", X.S("count((0 to 199)[not(. = $c)])", null, null, vars));
        Assert.Equal("1 3 5", X.S("subsequence((0 to 199)[not(. = $c)], 1, 3)", null, null, vars));
        Assert.Equal("true", X.S("every $i in (0 to 199) satisfies ($i = $c) = ($i mod 2 = 0)", null, null, vars));
    }

    [Theory]
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz', 'abcdefghijklmnopqrstuvwxyz', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ')", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz', 'abcdefghijklmnopqrstuvwxyz', 'ABC')", "ABC")]                 // unmapped map characters are deleted
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz', 'abcdefghijklmnopqrstuvwxyzaaa', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ123')", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")] // first occurrence wins
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz-', 'abcdefghijklmnopqrstuvwxyz', '')", "-")]
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz', 'xyz', 'XYZ')", "abcdefghijklmnopqrstuvwXYZ")]
    [InlineData("translate('abcdefghijklmnopqrstuvwxyz', 'abcdefghijklmnopqrstuvwxyz&#x10400;', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ&#x10401;')", "ABCDEFGHIJKLMNOPQRSTUVWXYZ")]
    [InlineData("string-length(translate('&#x10400;&#x10401;abcdefghijklmnopqrstuvwxyz', 'abcdefghijklmnopqrstuvwxyz&#x10400;', 'ABCDEFGHIJKLMNOPQRSTUVWXYZ&#x10401;'))", "28")]
    public void TranslateWithLargeMapMatchesTheDefinition(string xpath, string expected) =>
        Assert.Equal(expected, X.S(xpath.Replace("&#x10400;", "\U00010400").Replace("&#x10401;", "\U00010401")));

    [Fact]
    public void TranslateOfHugeStringIsLinear()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal("true", X.S("for $s in string-join(for $i in 1 to 20000 return codepoints-to-string(65 + $i mod 1000), '') return translate($s, $s, $s) = $s"));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(20), $"took {sw.Elapsed}");
    }

    [Theory]
    [InlineData("1 = 1", "true")]
    [InlineData("1 != 1", "false")]
    [InlineData("1 < 2", "true")]
    [InlineData("2 <= 1", "false")]
    [InlineData("9223372036854775807 > -9223372036854775808", "true")]
    [InlineData("5 >= 5", "true")]
    [InlineData("(1, 2, 3) = (3, 4)", "true")]
    [InlineData("(1, 2, 3) != (1, 1)", "true")]
    [InlineData("(1, 1) != (1, 1)", "false")]
    [InlineData("'a' = 'a'", "true")]
    [InlineData("'a' != 'a'", "false")]
    [InlineData("'a' != 'b'", "true")]
    [InlineData("'a' < 'b'", "true")]
    [InlineData("'\U00010000' > '�'", "true")]       // codepoint order, not UTF-16 order
    [InlineData("xs:integer(3) = xs:byte(3)", "true")]
    [InlineData("xs:normalizedString('a') = 'a'", "true")]
    [InlineData("1 = 1.0", "true")]
    [InlineData("1 = 'a'", "XPTY0004")]
    public void PairFastPathsKeepTheComparisonSemantics(string xpath, string expected)
    {
        string actual;
        try { actual = X.S(xpath); } catch (XPathDynamicException e) { actual = e.ErrorCode; }
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void ErrorsStillRaisedThroughEvaluator()
    {
        var vars = new Dictionary<QName, ISequence> { [new QName("", "c")] = Ints(0, Big) };
        Assert.Equal("XPTY0004", X.Code("for $i in 1 to 5 return 'a' = $c", null, null, vars));
        Assert.Equal("FORG0001", X.Code("for $i in 1 to 5 return xs:untypedAtomic('zz') = $c", null, null, vars));
    }
}
