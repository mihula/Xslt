using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Tests.Xdm;

public class AtomicsTests
{
    private static XsInteger I(long v) => XsInteger.Of(v);
    private static XsDouble D(double v) => new(v);
    private static XsString S(string v) => new(v);
    private static XsUntypedAtomic U(string v) => new(v);
    private static string Code(Action a) => Assert.Throws<XPathDynamicException>(a).ErrorCode;

    // ---------------- formatting

    [Theory]
    [InlineData(1e6, "1.0E6")]
    [InlineData(123456.0, "123456")]
    [InlineData(999999.0, "999999")]
    [InlineData(1.0e-7, "1.0E-7")]
    [InlineData(0.000001, "0.000001")]
    [InlineData(0.1, "0.1")]
    [InlineData(100.0, "100")]
    [InlineData(-1.5, "-1.5")]
    [InlineData(1.5e300, "1.5E300")]
    [InlineData(1234567.0, "1.234567E6")]
    [InlineData(0.00001234, "0.00001234")]
    [InlineData(0.0, "0")]
    [InlineData(-0.0, "-0")]
    [InlineData(double.PositiveInfinity, "INF")]
    [InlineData(double.NegativeInfinity, "-INF")]
    [InlineData(double.NaN, "NaN")]
    public void DoubleCanonicalForm(double v, string expected) => Assert.Equal(expected, new XsDouble(v).StringValue);

    [Theory]
    [InlineData(1.5f, "1.5")]
    [InlineData(1e10f, "1.0E10")]
    [InlineData(-0.0f, "-0")]
    [InlineData(float.NaN, "NaN")]
    public void FloatCanonicalForm(float v, string expected) => Assert.Equal(expected, new XsFloat(v).StringValue);

    [Fact]
    public void DecimalHasNoTrailingZeros()
    {
        Assert.Equal("1.1", new XsDecimal(1.10m).StringValue);
        Assert.Equal("100", new XsDecimal(100m).StringValue);
        Assert.Equal("0", new XsDecimal(0.0m).StringValue);
        Assert.Equal("-2.5", new XsDecimal(-2.50m).StringValue);
    }

    [Fact]
    public void BooleanAndIntegerForms()
    {
        Assert.Equal("true", XsBoolean.True.StringValue);
        Assert.Equal("false", XsBoolean.Of(false).StringValue);
        Assert.Same(XsBoolean.True, XsBoolean.Of(true));
        Assert.Equal("-42", I(-42).StringValue);
    }

    [Fact]
    public void IntegerCache()
    {
        Assert.Same(I(5), I(5));
        Assert.Same(I(-128), I(-128));
        Assert.Same(I(1023), I(1023));
        Assert.NotSame(I(2000), I(2000));
    }

    // ---------------- casting

    [Fact]
    public void StringToNumeric()
    {
        Assert.Equal(1000d, ((XsDouble)Atomics.Cast(S("1e3"), XsType.Double)).Value);
        Assert.Equal(12L, ((XsInteger)Atomics.Cast(S(" 12 "), XsType.Integer)).Value);
        Assert.Equal("12.5", Atomics.Cast(S("12.50"), XsType.Decimal).StringValue);
        Assert.True(double.IsPositiveInfinity(((XsDouble)Atomics.Cast(S("INF"), XsType.Double)).Value));
        Assert.True(double.IsNaN(((XsDouble)Atomics.Cast(S("NaN"), XsType.Double)).Value));
        Assert.Equal(1.5f, ((XsFloat)Atomics.Cast(S("1.5"), XsType.Float)).Value);
    }

    [Theory]
    [InlineData("abc", XsType.Double)]
    [InlineData("+INF", XsType.Double)]
    [InlineData("1.5", XsType.Integer)]
    [InlineData("", XsType.Integer)]
    [InlineData("1e3", XsType.Decimal)]
    [InlineData(".", XsType.Decimal)]
    [InlineData("yes", XsType.Boolean)]
    [InlineData("1e", XsType.Double)]
    public void InvalidLexicalIsFORG0001(string s, XsType t) => Assert.Equal("FORG0001", Code(() => Atomics.Cast(S(s), t)));

    [Fact]
    public void DoubleToIntegerTruncates()
    {
        Assert.Equal(1L, ((XsInteger)Atomics.Cast(D(1.9), XsType.Integer)).Value);
        Assert.Equal(-1L, ((XsInteger)Atomics.Cast(D(-1.9), XsType.Integer)).Value);
        Assert.Equal("FOCA0002", Code(() => Atomics.Cast(D(double.NaN), XsType.Integer)));
        Assert.Equal("FOCA0002", Code(() => Atomics.Cast(D(double.PositiveInfinity), XsType.Integer)));
        Assert.Equal("FOCA0003", Code(() => Atomics.Cast(D(1e30), XsType.Integer)));
    }

    [Fact]
    public void BooleanCasts()
    {
        Assert.True(((XsBoolean)Atomics.Cast(S("true"), XsType.Boolean)).Value);
        Assert.True(((XsBoolean)Atomics.Cast(S("1"), XsType.Boolean)).Value);
        Assert.False(((XsBoolean)Atomics.Cast(D(0), XsType.Boolean)).Value);
        Assert.False(((XsBoolean)Atomics.Cast(D(double.NaN), XsType.Boolean)).Value);
        Assert.True(((XsBoolean)Atomics.Cast(I(-3), XsType.Boolean)).Value);
        Assert.Equal(1L, ((XsInteger)Atomics.Cast(XsBoolean.True, XsType.Integer)).Value);
        Assert.Equal("1", Atomics.Cast(XsBoolean.True, XsType.Double).StringValue);
    }

    [Fact]
    public void DoubleToDecimalUsesShortestForm()
    {
        Assert.Equal("0.1", Atomics.Cast(D(0.1), XsType.Decimal).StringValue);
        Assert.Equal("1000000", Atomics.Cast(D(1e6), XsType.Decimal).StringValue);
        Assert.Equal("FOCA0002", Code(() => Atomics.Cast(D(double.NaN), XsType.Decimal)));
        Assert.Equal("FOCA0001", Code(() => Atomics.Cast(D(1e30), XsType.Decimal)));
    }

    [Fact]
    public void StringLikeCasts()
    {
        Assert.Equal("42", ((XsString)Atomics.Cast(I(42), XsType.String)).Value);
        Assert.Equal("1.0E6", ((XsUntypedAtomic)Atomics.Cast(D(1e6), XsType.UntypedAtomic)).Value);
        Assert.Equal("http://x/y", ((XsAnyUri)Atomics.Cast(S("  http://x/y "), XsType.AnyUri)).Value);
        Assert.Equal("XPTY0004", Code(() => Atomics.Cast(XsBoolean.True, XsType.AnyUri)));
        Assert.Equal("XPTY0004", Code(() => Atomics.Cast(new XsQName(new QName("", "a")), XsType.Double)));
        Assert.Equal("a", ((XsQName)Atomics.Cast(S("a"), XsType.QName)).Value.Local);
        Assert.Equal("FONS0004", Code(() => Atomics.Cast(S("p:a"), XsType.QName)));
    }

    [Fact]
    public void TryCastAndIsCastable()
    {
        Assert.True(Atomics.IsCastable(S("12"), XsType.Integer));
        Assert.False(Atomics.IsCastable(S("x"), XsType.Integer));
        Assert.False(Atomics.TryCast(S("x"), XsType.Double, out var r));
        Assert.Null(r);
        Assert.True(Atomics.TryCast(S("2"), XsType.Double, out r));
        Assert.Equal("2", r!.StringValue);
    }

    // ---------------- arithmetic

    [Fact]
    public void IntegerArithmetic()
    {
        Assert.Equal(3L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Add, I(1), I(2))).Value);
        Assert.Equal(-1L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Sub, I(1), I(2))).Value);
        Assert.Equal(6L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Mul, I(2), I(3))).Value);
        var div = Atomics.Arithmetic(BinaryOp.Div, I(5), I(2));
        Assert.IsType<XsDecimal>(div);
        Assert.Equal("2.5", div.StringValue);
        Assert.Equal(1L, ((XsInteger)Atomics.Arithmetic(BinaryOp.IDiv, I(6), I(4))).Value);
        Assert.Equal(-3L, ((XsInteger)Atomics.Arithmetic(BinaryOp.IDiv, I(-7), I(2))).Value);
        Assert.Equal(-1L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Mod, I(-7), I(2))).Value);
        Assert.Equal(1L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Mod, I(7), I(-2))).Value);
    }

    [Fact]
    public void IntegerOverflowAndDivZero()
    {
        // xs:integer is unbounded: leaving 64 bits is not an overflow.
        Assert.Equal("9223372036854775808", Atomics.Arithmetic(BinaryOp.Add, I(long.MaxValue), I(1)).StringValue);
        Assert.Equal("18446744073709551614", Atomics.Arithmetic(BinaryOp.Mul, I(long.MaxValue), I(2)).StringValue);
        Assert.Equal("9223372036854775808", Atomics.Arithmetic(BinaryOp.IDiv, I(long.MinValue), I(-1)).StringValue);
        Assert.Equal(0L, ((XsInteger)Atomics.Arithmetic(BinaryOp.Mod, I(long.MinValue), I(-1))).Value);
        Assert.Equal("FOAR0001", Code(() => Atomics.Arithmetic(BinaryOp.Div, I(1), I(0))));
        Assert.Equal("FOAR0001", Code(() => Atomics.Arithmetic(BinaryOp.IDiv, I(1), I(0))));
        Assert.Equal("FOAR0001", Code(() => Atomics.Arithmetic(BinaryOp.Mod, I(1), I(0))));
        Assert.Equal("9223372036854775808", Atomics.Negate(I(long.MinValue)).StringValue);
    }

    [Fact]
    public void DecimalArithmeticIsExact()
    {
        var r = Atomics.Arithmetic(BinaryOp.Add, new XsDecimal(0.1m), new XsDecimal(0.2m));
        Assert.Equal("0.3", r.StringValue);
        Assert.Equal("3.5", Atomics.Arithmetic(BinaryOp.Add, new XsDecimal(1.5m), I(2)).StringValue);
        Assert.Equal("1.5", Atomics.Arithmetic(BinaryOp.Mod, new XsDecimal(5.5m), I(2)).StringValue);
        Assert.Equal("FOAR0001", Code(() => Atomics.Arithmetic(BinaryOp.Div, new XsDecimal(1m), new XsDecimal(0m))));
        Assert.Equal("158456325028528675187087900670", Atomics.Arithmetic(BinaryOp.Mul, new XsDecimal(decimal.MaxValue), I(2)).StringValue);
    }

    [Fact]
    public void DoubleArithmeticIsIeee()
    {
        Assert.Equal("0.30000000000000004", Atomics.Arithmetic(BinaryOp.Add, D(0.1), D(0.2)).StringValue);
        Assert.Equal("INF", Atomics.Arithmetic(BinaryOp.Div, D(1), D(0)).StringValue);
        Assert.Equal("-INF", Atomics.Arithmetic(BinaryOp.Div, D(-1), D(0)).StringValue);
        Assert.Equal("NaN", Atomics.Arithmetic(BinaryOp.Div, D(0), D(0)).StringValue);
        Assert.Equal("NaN", Atomics.Arithmetic(BinaryOp.Mod, D(1), D(0)).StringValue);
        Assert.Equal("1.5", Atomics.Arithmetic(BinaryOp.Mod, D(5.5), D(2)).StringValue);
        Assert.Equal("-0", Atomics.Negate(D(0)).StringValue);
        Assert.Equal("0", Atomics.Negate(D(-0.0)).StringValue);
    }

    [Fact]
    public void FloatingIntegerDivision()
    {
        Assert.Equal(2L, ((XsInteger)Atomics.Arithmetic(BinaryOp.IDiv, D(5.5), D(2))).Value);
        Assert.Equal("FOAR0001", Code(() => Atomics.Arithmetic(BinaryOp.IDiv, D(1), D(0))));
        Assert.Equal("FOAR0002", Code(() => Atomics.Arithmetic(BinaryOp.IDiv, D(double.PositiveInfinity), D(1))));
        Assert.Equal("FOAR0002", Code(() => Atomics.Arithmetic(BinaryOp.IDiv, D(double.NaN), D(1))));
        Assert.Equal(0L, ((XsInteger)Atomics.Arithmetic(BinaryOp.IDiv, D(5), D(double.PositiveInfinity))).Value);
    }

    [Fact]
    public void TypePromotion()
    {
        Assert.IsType<XsDouble>(Atomics.Arithmetic(BinaryOp.Add, I(1), D(1)));
        Assert.IsType<XsFloat>(Atomics.Arithmetic(BinaryOp.Add, I(1), new XsFloat(1)));
        Assert.IsType<XsDouble>(Atomics.Arithmetic(BinaryOp.Add, new XsFloat(1), D(1)));
        Assert.IsType<XsFloat>(Atomics.Arithmetic(BinaryOp.Add, new XsDecimal(1), new XsFloat(1)));
        Assert.IsType<XsDecimal>(Atomics.Arithmetic(BinaryOp.Mul, new XsDecimal(1), I(1)));
        Assert.IsType<XsInteger>(Atomics.Arithmetic(BinaryOp.Mul, I(1), I(1)));
    }

    [Fact]
    public void UntypedAtomicIsDoubleInArithmetic()
    {
        var r = Atomics.Arithmetic(BinaryOp.Add, U("1.5"), I(1));
        Assert.IsType<XsDouble>(r);
        Assert.Equal("2.5", r.StringValue);
        Assert.Equal("FORG0001", Code(() => Atomics.Arithmetic(BinaryOp.Add, U("abc"), I(1))));
        Assert.Equal("XPTY0004", Code(() => Atomics.Arithmetic(BinaryOp.Add, S("1"), I(1))));
        Assert.Equal("XPTY0004", Code(() => Atomics.Arithmetic(BinaryOp.Add, XsBoolean.True, I(1))));
    }

    // ---------------- value comparison

    [Fact]
    public void NumericValueComparison()
    {
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, I(1), new XsDecimal(1.0m)));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, D(0.0), D(-0.0)));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, I(1), D(1.5)));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValGt, D(double.PositiveInfinity), D(double.MaxValue)));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValGe, new XsFloat(2), I(2)));
    }

    [Fact]
    public void NaNSemantics()
    {
        var nan = D(double.NaN);
        Assert.False(Atomics.ValueCompare(BinaryOp.ValEq, nan, nan));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValNe, nan, nan));
        Assert.False(Atomics.ValueCompare(BinaryOp.ValLt, nan, I(1)));
        Assert.False(Atomics.ValueCompare(BinaryOp.ValGe, I(1), nan));
    }

    [Fact]
    public void StringAndOtherValueComparison()
    {
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, S("a"), S("b")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, new XsAnyUri("x"), S("x")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, U("x"), S("x")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, XsBoolean.False, XsBoolean.True));
        var q1 = new XsQName(new QName("urn:a", "n", "p")); var q2 = new XsQName(new QName("urn:a", "n", "q"));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, q1, q2));
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValLt, q1, q2)));
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValEq, S("1"), I(1))));
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValEq, XsBoolean.True, I(1))));
    }

    [Fact]
    public void StringComparisonIsCodepointOrder()
    {
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, S("￿"), S("\U00010000")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, S("B"), S("a")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, S("ab"), S("abc")));
    }

    // ---------------- general comparison

    private static ISequence Seq_(params IItem[] items) => Seq.Of(items);

    [Fact]
    public void GeneralComparisonExistential()
    {
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, Seq_(I(1), I(2), I(3)), I(3)));
        Assert.False(Atomics.GeneralCompare(BinaryOp.GenEq, Seq.Empty, Seq.Empty));
        Assert.False(Atomics.GeneralCompare(BinaryOp.GenNe, Seq.Empty, I(1)));
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenNe, Seq_(I(1), I(2)), Seq_(I(1), I(2))));
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenLt, Seq_(I(5), I(1)), I(2)));
        Assert.False(Atomics.GeneralCompare(BinaryOp.GenGt, Seq_(I(1), I(2)), Seq_(I(3), I(4))));
    }

    [Fact]
    public void GeneralComparisonUntypedRules()
    {
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, U("5.0"), I(5)));          // untyped vs numeric -> double
        Assert.False(Atomics.GeneralCompare(BinaryOp.GenEq, U("5"), S("5.0")));        // untyped vs string -> string
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, U("5"), S("5")));
        Assert.False(Atomics.GeneralCompare(BinaryOp.GenEq, U("1"), U("1.0")));       // untyped vs untyped -> string
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, U("true"), XsBoolean.True)); // untyped vs boolean -> boolean
        Assert.Equal("FORG0001", Code(() => Atomics.GeneralCompare(BinaryOp.GenEq, U("abc"), I(5))));
        Assert.Equal("XPTY0004", Code(() => Atomics.GeneralCompare(BinaryOp.GenEq, S("1"), I(1))));
    }

    [Fact]
    public void GeneralComparisonAtomizesNodes()
    {
        var doc = XdmTreeBuilder.Parse("<a>5</a>");
        var a = doc.Root.Children.First();
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, a, I(5)));
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenEq, a, S("5")));
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenLt, a, D(6)));
    }

    // ---------------- ordering

    [Fact]
    public void OrderingCompare()
    {
        Assert.Equal(0, Atomics.Compare(I(1), new XsDecimal(1m)));
        Assert.True(Atomics.Compare(D(double.NaN), I(-100)) < 0);
        Assert.Equal(0, Atomics.Compare(D(double.NaN), D(double.NaN)));
        Assert.True(Atomics.Compare(I(1), D(double.NaN)) > 0);
        Assert.True(Atomics.Compare(S("a"), U("b")) < 0);
        Assert.True(Atomics.Compare(XsBoolean.False, XsBoolean.True) < 0);
        Assert.Equal("XPTY0004", Code(() => Atomics.Compare(S("a"), I(1))));
    }

    // ---------------- EBV / atomization

    [Fact]
    public void EffectiveBooleanValue()
    {
        Assert.False(Atomics.EffectiveBooleanValue(Seq.Empty));
        Assert.False(Atomics.EffectiveBooleanValue(S("")));
        Assert.True(Atomics.EffectiveBooleanValue(S("false")));
        Assert.False(Atomics.EffectiveBooleanValue(U("")));
        Assert.False(Atomics.EffectiveBooleanValue(I(0)));
        Assert.True(Atomics.EffectiveBooleanValue(I(7)));
        Assert.False(Atomics.EffectiveBooleanValue(D(double.NaN)));
        Assert.False(Atomics.EffectiveBooleanValue(new XsDecimal(0m)));
        Assert.True(Atomics.EffectiveBooleanValue(XsBoolean.True));
        Assert.Equal("FORG0006", Code(() => Atomics.EffectiveBooleanValue(Seq_(I(1), I(2)))));
        Assert.Equal("FORG0006", Code(() => Atomics.EffectiveBooleanValue(new XsQName(new QName("", "a")))));
    }

    [Fact]
    public void EbvOfNodeSequenceIsTrue()
    {
        var doc = XdmTreeBuilder.Parse("<a/>");
        var n = doc.Root.Children.First();
        Assert.True(Atomics.EffectiveBooleanValue(n));
        Assert.True(Atomics.EffectiveBooleanValue(Seq_(n, I(0))));
    }

    [Fact]
    public void AtomizeNodes()
    {
        var doc = XdmTreeBuilder.Parse("<a x='1'>t<!--c--></a>");
        var a = (INode)doc.Root.Children.First();
        var atoms = Atomics.Atomize(Seq_(a, I(3)));
        Assert.IsType<XsUntypedAtomic>(atoms[0]);
        Assert.Equal("t", atoms[0].StringValue);
        Assert.IsType<XsInteger>(atoms[1]);
        var comment = a.Children.Last();
        Assert.IsType<XsString>(comment.TypedValue);
        var seq = Seq_(I(1), I(2));
        Assert.Same(seq, Atomics.AtomizeToSequence(seq));
        Assert.IsType<XsUntypedAtomic>(Atomics.AtomizeToSequence(a)[0]);
        Assert.Empty(Atomics.Atomize(Seq.Empty));
    }
}
