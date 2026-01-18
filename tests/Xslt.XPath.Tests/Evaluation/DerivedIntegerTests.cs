namespace Xslt.XPath.Tests.Evaluation;

public class DerivedIntegerTests
{
    [Theory]
    [InlineData("xs:long('9223372036854775807')", "9223372036854775807")]
    [InlineData("xs:int('-2147483648')", "-2147483648")]
    [InlineData("xs:short('+32767')", "32767")]
    [InlineData("xs:byte('-0')", "0")]
    [InlineData("xs:unsignedByte('255')", "255")]
    [InlineData("xs:unsignedLong('18446744073709551615')", "18446744073709551615")]
    [InlineData("xs:positiveInteger('007')", "7")]
    [InlineData("xs:nonPositiveInteger('0')", "0")]
    [InlineData("xs:negativeInteger(-1.9)", "-1")]
    [InlineData("xs:int(xs:double('1e3'))", "1000")]
    [InlineData("xs:byte(true())", "1")]
    [InlineData("'5' cast as xs:unsignedInt", "5")]
    public void ValidValues(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("xs:byte('128')")]
    [InlineData("xs:unsignedByte('-1')")]
    [InlineData("xs:unsignedShort('65536')")]
    [InlineData("xs:positiveInteger('0')")]
    [InlineData("xs:negativeInteger('0')")]
    [InlineData("xs:nonNegativeInteger('-1')")]
    [InlineData("xs:long('9223372036854775808')")]
    [InlineData("xs:unsignedLong('18446744073709551616')")]
    [InlineData("xs:int('1.5')")]
    [InlineData("xs:int(xs:double('1e10'))")]
    [InlineData("xs:short(false()) + xs:positiveInteger(false())")]
    public void OutOfRangeIsFORG0001(string expr) => Assert.Equal("FORG0001", X.Code(expr));

    [Fact]
    public void NaNIsFOCA0002() => Assert.Equal("FOCA0002", X.Code("xs:int(xs:double('NaN'))"));

    [Theory]
    [InlineData("xs:byte(1) instance of xs:byte", "true")]
    [InlineData("xs:byte(1) instance of xs:short", "true")]
    [InlineData("xs:byte(1) instance of xs:long", "true")]
    [InlineData("xs:byte(1) instance of xs:integer", "true")]
    [InlineData("xs:byte(1) instance of xs:decimal", "true")]
    [InlineData("xs:byte(1) instance of xs:unsignedByte", "false")]
    [InlineData("xs:unsignedByte(1) instance of xs:nonNegativeInteger", "true")]
    [InlineData("xs:positiveInteger(1) instance of xs:nonNegativeInteger", "true")]
    [InlineData("xs:positiveInteger(1) instance of xs:unsignedLong", "false")]
    [InlineData("xs:negativeInteger(-1) instance of xs:nonPositiveInteger", "true")]
    [InlineData("1 instance of xs:long", "false")]
    [InlineData("xs:int(1) instance of xs:double", "false")]
    [InlineData("xs:unsignedLong('18446744073709551615') instance of xs:nonNegativeInteger", "true")]
    public void SubtypeRelations(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("xs:byte(3) + xs:byte(4)", "7")]
    [InlineData("(xs:byte(3) + xs:byte(4)) instance of xs:integer", "true")]
    [InlineData("(xs:byte(3) + xs:byte(4)) instance of xs:byte", "false")]
    [InlineData("xs:int(7) idiv xs:short(2)", "3")]
    [InlineData("xs:int(7) div xs:short(2)", "3.5")]
    [InlineData("xs:int(2) eq 2", "true")]
    [InlineData("xs:unsignedByte(2) lt xs:long(3)", "true")]
    [InlineData("xs:int(1) = 1.0", "true")]
    [InlineData("abs(xs:byte(-5))", "5")]
    [InlineData("sum((xs:byte(1), xs:int(2)))", "3")]
    [InlineData("max((xs:positiveInteger(123), xs:unsignedShort(124))) instance of xs:nonNegativeInteger", "true")]
    [InlineData("max(xs:unsignedShort(1)) instance of xs:unsignedShort", "true")]
    [InlineData("xs:int(5) cast as xs:string", "5")]
    [InlineData("string(xs:unsignedInt(42))", "42")]
    [InlineData("substring('abcdef', xs:byte(2))", "bcdef")]
    [InlineData("xs:long(3) to xs:int(5)", "3 4 5")]
    public void ActAsInteger(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Theory]
    [InlineData("'x' castable as xs:byte", "false")]
    [InlineData("'127' castable as xs:byte", "true")]
    [InlineData("'128' castable as xs:byte", "false")]
    [InlineData("1.5 castable as xs:unsignedByte", "true")]
    [InlineData("xs:untypedAtomic('300') castable as xs:unsignedByte", "false")]
    public void Castable(string expr, string expected) => Assert.Equal(expected, X.S(expr));

    [Fact]
    public void CastFromQNameIsXPTY0004() => Assert.Equal("XPTY0004", X.Code("xs:QName('a') cast as xs:long"));

    [Theory]
    [InlineData("1 cast as xs:NOTATION")]
    [InlineData("1 cast as xs:anyAtomicType")]
    public void IllegalCastTargetsAreXPST0080(string expr) => Assert.Equal("XPST0080", X.Code(expr));

    [Fact]
    public void UnknownCastTargetIsXPST0051() => Assert.Equal("XPST0051", X.Code("1 cast as xs:nosuchtype"));

    [Theory]
    [InlineData("100000000000000000000 + 1", "100000000000000000001")]
    [InlineData("100000000000000000000 eq 100000000000000000000", "true")]
    [InlineData("100000000000000000000 gt 5", "true")]
    [InlineData("100000000000000000000 instance of xs:integer", "true")]
    [InlineData("count(1000000000000000000000 to 1000000000000000000003)", "4")]
    [InlineData("xs:unsignedLong('18446744073709551615') eq 18446744073709551615", "true")]
    public void IntegersBeyondInt64(string expr, string expected) => Assert.Equal(expected, X.S(expr));
}
