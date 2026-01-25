using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class XPath10CompatibilityTests
{
    private const string Xml = "<r><n>1</n><n>2</n><n>3</n><s>abc</s><s>def</s><e/></r>";

    private static readonly StaticContext Compat = StaticContext.Default.WithXPath10Compatibility();

    private static string C(string xpath, string? xml = Xml)
    {
        var ctx = new DynamicContext(xml == null ? null : X.Parse(xml));
        return X.Str(XPathExpression.Compile(xpath, Compat).Evaluate(ctx));
    }

    private static string Std(string xpath, string? xml = Xml)
    {
        var ctx = new DynamicContext(xml == null ? null : X.Parse(xml));
        return X.Str(XPathExpression.Compile(xpath).Evaluate(ctx));
    }

    private static string CCode(string xpath, string? xml = Xml)
    {
        try { C(xpath, xml); }
        catch (XPathException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Fact]
    public void Flag_DefaultsOff_AndIsPreservedByWithMethods()
    {
        Assert.False(StaticContext.Default.XPath10Compatibility);
        Assert.True(Compat.XPath10Compatibility);
        Assert.True(Compat.WithBaseUri("file:///x").WithNamespace("p", "urn:p").WithVariableNames("v").XPath10Compatibility);
        Assert.False(Compat.WithXPath10Compatibility(false).XPath10Compatibility);
        Assert.True(StaticContext.CreateBuilder().XPath10Compatibility().Build().XPath10Compatibility);
    }

    [Theory]
    [InlineData("string(/r/n)", "1")]
    [InlineData("string-length(/r/s)", "3")]
    [InlineData("upper-case(/r/s)", "ABC")]
    [InlineData("contains(/r/s, 'b')", "true")]
    [InlineData("substring(/r/s, 2)", "bc")]
    [InlineData("concat(/r/s, '-', /r/n)", "abc-1")]
    [InlineData("number(/r/n)", "1")]
    [InlineData("name(/r/*)", "n")]
    public void FirstItemOnly_ForSingleItemParameters(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Theory]
    [InlineData("string(/r/n)")]
    [InlineData("string-length(/r/s)")]
    [InlineData("number(/r/n)")]
    [InlineData("concat(/r/s, '-')")]
    public void SameExpressions_FailInStandardMode(string xpath) => Assert.Equal("XPTY0004", X.Code(xpath, Xml));

    [Theory]
    [InlineData("string-length(12345)", "5")]
    [InlineData("contains(12345, 34)", "true")]
    [InlineData("upper-case(true())", "TRUE")]
    [InlineData("starts-with(1.5, '1')", "true")]
    [InlineData("substring-before(1234, 3)", "12")]
    public void StringParameters_ConvertedWithFnString(string xpath, string expected)
    {
        Assert.Equal(expected, C(xpath));
        Assert.Equal("XPTY0004", X.Code(xpath));
    }

    [Theory]
    [InlineData("round('2.5')", "3")]
    [InlineData("round('abc')", "NaN")]
    [InlineData("floor(true())", "1")]
    [InlineData("ceiling(/r/s)", "NaN")]
    [InlineData("abs('-3')", "3")]
    [InlineData("round(/r/n)", "1")]
    [InlineData("substring('12345', '2', '3')", "234")]
    [InlineData("substring('12345', (), 2)", "")]
    public void NumericParameters_ConvertedWithFnNumber(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Fact]
    public void RoundHalfUp_IsAlreadyTheStandardRule()
    {
        Assert.Equal("3", C("round(2.5)"));
        Assert.Equal("-2", C("round(-2.5)"));
        Assert.Equal("-2", Std("round(-2.5)"));
    }

    [Fact]
    public void EmptyStringArgument_StaysEmptyForOptionalAndBecomesEmptyStringForRequired()
    {
        Assert.Equal("0", C("string-length(())"));
        Assert.Equal("", C("substring-before('abc', ())"));
        Assert.Equal("a|b", C("string-join(('a','b'), '|')"));
    }

    [Theory]
    [InlineData("/r/n + 1", "2")]
    [InlineData("/r/n * /r/n", "1")]
    [InlineData("'3' + 4", "7")]
    [InlineData("true() + 1", "2")]
    [InlineData("'abc' + 1", "NaN")]
    [InlineData("() + 1", "NaN")]
    [InlineData("1 - ()", "NaN")]
    [InlineData("/r/e + 1", "NaN")]
    [InlineData("(10, 20) div 4", "2.5")]
    [InlineData("'7' mod 4", "3")]
    [InlineData("-/r/n", "-1")]
    [InlineData("-'abc'", "NaN")]
    [InlineData("-()", "NaN")]
    [InlineData("+'5'", "5")]
    [InlineData("- -true()", "1")]
    public void Arithmetic_OperandsGoThroughNumber_FirstItemOnly(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Fact]
    public void Arithmetic_StandardModeStillRaisesErrors()
    {
        Assert.Equal("XPTY0004", X.Code("/r/n + 1", Xml));
        Assert.Equal("XPTY0004", X.Code("'3' + 4"));
        Assert.Equal("", Std("() + 1"));
    }

    [Fact]
    public void Arithmetic_IdivByNaNRaisesFoar0002_AndDurationsStayUntouched()
    {
        Assert.Equal("FOAR0002", CCode("1 idiv 'x'"));
        Assert.Equal("P2D", C("xs:dayTimeDuration('P1D') * 2"));
        Assert.Equal("2", C("5 idiv 2"));
    }

    [Theory]
    [InlineData("1 = '1'", "true")]
    [InlineData("'1.0' = 1", "true")]
    [InlineData("'abc' = 1", "false")]
    [InlineData("'abc' != 1", "true")]
    [InlineData("/r/n = 2", "true")]
    [InlineData("/r/n = '2'", "true")]
    [InlineData("/r/n > 2", "true")]
    [InlineData("/r/n < 1", "false")]
    [InlineData("/r/n != 1", "true")]
    [InlineData("/r/s = 'def'", "true")]
    [InlineData("/r/s = /r/s", "true")]
    public void GeneralComparison_NumberAndStringRules(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Theory]
    [InlineData("'a' < 'b'", "false")]
    [InlineData("'10' > '9'", "true")]
    [InlineData("'2' <= '10'", "true")]
    [InlineData("/r/n[. = 3] > /r/n[. = 2]", "true")]
    public void GeneralComparison_RelationalOperatorsCompareAsNumbers(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Fact]
    public void GeneralComparison_RelationalOnStringsIsOrderedInStandardMode() =>
        Assert.Equal("true", Std("'a' < 'b'"));

    [Theory]
    [InlineData("/r/n = true()", "true")]
    [InlineData("/r/zzz = false()", "true")]
    [InlineData("/r/zzz = true()", "false")]
    [InlineData("'false' = true()", "true")]
    [InlineData("'' = false()", "true")]
    [InlineData("0 = false()", "true")]
    [InlineData("2 = true()", "true")]
    [InlineData("true() > false()", "true")]
    public void GeneralComparison_BooleanOperandUsesEffectiveBooleanValue(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Fact]
    public void GeneralComparison_BooleanWithMultipleAtomicsRaisesFORG0006() =>
        Assert.Equal("FORG0006", CCode("(1, 2) = true()"));

    [Fact]
    public void GeneralComparison_StandardModeUnchanged()
    {
        Assert.Equal("XPTY0004", X.Code("1 = '1'"));
        Assert.Equal("XPTY0004", X.Code("'a' = true()"));
    }

    [Fact]
    public void GeneralComparison_OtherTypesKeepTheStandardRules()
    {
        Assert.Equal("true", C("xs:date('2020-01-01') = xs:date('2020-01-01')"));
        Assert.Equal("true", C("xs:date('2020-01-01') < xs:date('2020-01-02')"));
    }

    [Fact]
    public void ValueComparison_IsNotAffected()
    {
        Assert.Equal("XPTY0004", CCode("1 eq '1'"));
        Assert.Equal("XPTY0004", CCode("/r/n eq 1"));
    }

    [Fact]
    public void Boolean_EffectiveValueOfUntypedAndPredicatesUnchanged()
    {
        Assert.Equal("true", C("boolean(/r/s)"));
        Assert.Equal("false", C("boolean(/r/e/text())"));
        Assert.Equal("2", C("/r/n[2]"));
        Assert.Equal("1 2 3", C("/r/n[. > 0]"));
    }

    [Fact]
    public void ToOperator_IsNotAffected() => Assert.Equal("XPTY0004", CCode("/r/n to 3"));

    [Fact]
    public void XsConstructor_UsesFirstItem() => Assert.Equal("1", C("xs:string(/r/n)"));

    [Fact]
    public void CompiledExpression_CarriesTheModeIntoAGenericContext()
    {
        var expr = XPathExpression.Compile("'3' + 4", Compat);
        Assert.Equal("7", X.Str(expr.Evaluate(new DynamicContext())));
        Assert.Equal("XPTY0004", X.Code("'3' + 4"));
    }
}
