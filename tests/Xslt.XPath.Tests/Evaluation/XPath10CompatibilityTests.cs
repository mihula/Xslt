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
        catch (XPathDynamicException e) { return e.ErrorCode; }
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
        // 3.5.2 rule 3: relational operators apply fn:number to every item; fn:number(xs:date) is NaN, so the comparison is false.
        Assert.Equal("false", C("xs:date('2020-01-01') < xs:date('2020-01-02')"));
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
    public void ToOperator_FollowsTheFunctionConversionRules() => Assert.Equal("1 2 3", C("/r/n to 3")); // first-item rule, QT3 backwards-042

    [Fact]
    public void XsConstructor_UsesFirstItem() => Assert.Equal("1", C("xs:string(/r/n)"));

    [Fact]
    public void CompiledExpression_CarriesTheModeIntoAGenericContext()
    {
        var expr = XPathExpression.Compile("'3' + 4", Compat);
        Assert.Equal("7", X.Str(expr.Evaluate(new DynamicContext())));
        Assert.Equal("XPTY0004", X.Code("'3' + 4"));
    }

    // ------------------------------------------------------------------ rule-by-rule additions (XPath 2.0 REC, 2nd edition)

    // XPath 2.0 3.4 (compatibility mode true), step 4: an operand that is xs:decimal (incl. xs:integer) or xs:float is converted
    // to xs:double by fn:number, so division by zero gives INF/NaN instead of FOAR0001 and the result type is xs:double.
    [Theory]
    [InlineData("5 div 0", "INF")]
    [InlineData("-5 div 0", "-INF")]
    [InlineData("0 div 0", "NaN")]
    [InlineData("1 div 3", "0.3333333333333333")]
    [InlineData("1 + 1.5", "2.5")]
    [InlineData("9223372036854775807 + 1", "9.223372036854776E18")]
    [InlineData("xs:float('1.5') + 1", "2.5")]
    [InlineData("string(3 + 4)", "7")]
    [InlineData("5 mod 0", "NaN")]
    public void Arithmetic_NumericOperandsBecomeDouble(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    [Fact]
    public void Arithmetic_NumericOperandsBecomeDouble_ResultTypeIsDouble()
    {
        Assert.Equal("true", C("(1 + 2) instance of xs:double"));
        Assert.Equal("true", C("(1 div 2) instance of xs:double"));
        Assert.Equal("false", Std("(1 + 2) instance of xs:double"));
        Assert.Equal("FOAR0001", X.Code("5 div 0"));
    }

    // 3.4 step 4: the conversion list names boolean, string, decimal, float and untypedAtomic only, so dates and durations are kept.
    [Fact]
    public void Arithmetic_DateAndDurationOperandsAreNotConverted()
    {
        Assert.Equal("P1D", C("xs:date('2020-01-02') - xs:date('2020-01-01')"));
        Assert.Equal("P2D", C("xs:dayTimeDuration('P1D') + xs:dayTimeDuration('P1D')"));
    }

    // Appendix I.1: string to number conversion differs from XPath 1.0 (leading '+', exponent, INF); 'Infinity' is NaN
    // when compatibility mode is true.
    [Theory]
    [InlineData("number('+5')", "5")]
    [InlineData("number('1.0e+3')", "1000")]
    [InlineData("number('INF')", "INF")]
    [InlineData("number('-INF')", "-INF")]
    [InlineData("number('Infinity')", "NaN")]
    [InlineData("number('-Infinity')", "NaN")]
    [InlineData("'Infinity' + 1", "NaN")]
    [InlineData("'+5' + 1", "6")]
    [InlineData("number('  12 ')", "12")]
    [InlineData("number('')", "NaN")]
    public void StringToNumber_Xpath20Lexical_AppendixI1(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // Appendix I.1: numbers outside 1E-6..1E+6 are serialised in scientific format.
    [Fact]
    public void NumberToString_ScientificOutsideRange_AppendixI1()
    {
        Assert.Equal("1.0E7", C("string(1e7)"));
        Assert.Equal("1.5E-7", C("string(1.5e-7)"));
        Assert.Equal("999999", C("string(999999e0)"));
    }

    // 3.1.5 (compat true): an expected xs:double parameter gets fn:number(V[1]); F&O declares subsequence's startingLoc and
    // length as xs:double, so an empty length is NaN (selects nothing).
    [Theory]
    [InlineData("string-join(subsequence(('a','b','c','d'), '2', '2'), ',')", "b,c")]
    [InlineData("count(subsequence(('a','b','c'), 1, ()))", "0")]
    [InlineData("count(subsequence(('a','b','c'), (), 2))", "0")]
    [InlineData("string-join(subsequence(('a','b','c'), /r/n[2]), ',')", "b,c")]
    [InlineData("substring('abc', 1, ())", "")]
    public void DoubleParameters_AreConverted(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // 3.1.5 first rule: any single-item expected type (also xs:integer) uses V[1]: insert-before/remove positions.
    [Theory]
    [InlineData("string-join(insert-before(('a','b'), /r/n, 'X'), ',')", "X,a,b")]
    [InlineData("string-join(remove(('a','b','c'), /r/n), ',')", "b,c")]
    [InlineData("string-join(remove(('a','b','c'), (2, 3)), ',')", "a,c")]
    public void IntegerPosition_UsesFirstItem(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // 3.1.5: the rule applies only when "an argument is not of the expected type": sequence-typed parameters are not truncated.
    [Fact]
    public void ArgumentsOfTheExpectedType_AreUntouched()
    {
        Assert.Equal("3", C("count(/r/n)"));
        Assert.Equal("a|b", C("string-join(('a','b'), '|')"));
        Assert.Equal("6", C("sum(/r/n)"));
        Assert.Equal("true", C("boolean(/r/n)"));
        Assert.Equal("3", C("count(distinct-values(/r/n))"));
    }

    // QT3 xpath-compat-0302 / attr/version-021 (XSLT 2.0 backwards compatible behavior): a numeric? parameter that is
    // empty becomes fn:number(()) = NaN, so round/floor/ceiling/abs of an empty sequence give NaN, not ().
    [Theory]
    [InlineData("round(())")]
    [InlineData("floor(())")]
    [InlineData("ceiling(/r/none)")]
    [InlineData("abs(())")]
    [InlineData("round-half-to-even(())")]
    public void NumericFunctionsOfEmptySequence_GiveNaN(string xpath) => Assert.Equal("NaN", C(xpath));

    [Fact]
    public void NumericFunctionsOfEmptySequence_StayEmptyInStandardMode() => Assert.Equal("0", Std("count(floor(()))"));

    // backwards-042: range operands follow the function conversion rules, so the first-item rule applies.
    [Fact]
    public void RangeOperands_UseFirstItem() => Assert.Equal("1 2 3", C("(1 to 5) to (3,4)"));

    [Fact]
    public void RangeOperands_SequencesAreATypeErrorInStandardMode() => Assert.Equal("XPTY0004", X.Code("(1 to 5) to (3,4)"));

    // xpath-compat-0102: fn:dateTime takes xs:date? and xs:time?, so a longer sequence is cut to its first item.
    [Theory]
    [InlineData("string(dateTime((xs:date('1999-11-11'), xs:date('2006-05-11')), (xs:time('07:00:11'), xs:time('12:34:56'))))", "1999-11-11T07:00:11")]
    [InlineData("string(year-from-date((xs:date('1999-11-11'), xs:date('2006-05-11'))))", "1999")]
    [InlineData("string(hours-from-time((xs:time('07:00:11'), xs:time('12:34:56'))))", "7")]
    [InlineData("string(years-from-duration((xs:yearMonthDuration('P2Y'), xs:yearMonthDuration('P5Y'))))", "2")]
    [InlineData("string(timezone-from-dateTime((xs:dateTime('2000-01-01T00:00:00Z'), xs:dateTime('2000-01-01T00:00:00+05:00'))))", "PT0S")]
    [InlineData("string(adjust-date-to-timezone((xs:date('1999-11-11Z'), xs:date('2006-05-11Z')), (xs:dayTimeDuration('PT0S'), xs:dayTimeDuration('PT1H'))))", "1999-11-11Z")]
    [InlineData("local-name-from-QName((xs:QName('a'), xs:QName('b')))", "a")]
    [InlineData("prefix-from-QName((xs:QName('a'), xs:QName('b')))", "")]
    [InlineData("namespace-uri-from-QName((xs:QName('a'), xs:QName('b')))", "")]
    [InlineData("string(count(in-scope-prefixes((/r, /r/s))))", "1")]
    [InlineData("local-name-from-QName(resolve-QName(('a','b'), /r))", "a")]
    [InlineData("local-name-from-QName(QName(('urn:a','urn:b'), ('p:y','q:z')))", "y")]
    public void DateTimeAndQNameFunctions_UseFirstItem(string xpath, string expected)
    {
        var sc = StaticContext.Default.WithXPath10Compatibility();
        var ctx = new DynamicContext(X.Parse(Xml));
        Assert.Equal(expected, X.Str(XPathExpression.Compile(xpath, sc).Evaluate(ctx)));
    }

    [Fact]
    public void DateTimeFunctions_SequencesAreATypeErrorInStandardMode() =>
        Assert.Equal("XPTY0004", X.Code("year-from-date((xs:date('1999-11-11'), xs:date('2006-05-11')))"));

    // 3.5.2 rule 1 and Appendix I.1: true() > number('0.5') is false even in compatibility mode.
    [Fact]
    public void BooleanRelationalVsNumber_UsesEffectiveBooleanValue_AppendixI1()
    {
        Assert.Equal("false", C("true() > number('0.5')"));
        Assert.Equal("true", C("true() >= number('0.5')"));
        Assert.Equal("false", C("number('0.5') > true()"));
    }

    // 3.5.2 rule 1: "single atomic value that is an instance of xs:boolean"; a boolean among several items is not a single value,
    // so the ordinary pairwise rules apply.
    [Fact]
    public void BooleanRule_AppliesOnlyToASingleAtomicBoolean()
    {
        Assert.Equal("true", C("/r/n = true()"));
        Assert.Equal("XPTY0004", CCode("(true(), false()) = 'x'"));
        Assert.Equal("FORG0001", CCode("(true(), false()) = /r/s"));
        Assert.Equal("true", C("(true(), false()) = (false(), false())"));
    }

    // 3.5.2 rule 3: with <, <=, >, >= every item goes through fn:number, including strings and untyped values.
    [Theory]
    [InlineData("('1', 'x') < ('0', '2')", "true")]
    [InlineData("'abc' < 'abd'", "false")]
    [InlineData("'abc' >= 'abc'", "false")]
    [InlineData("/r/s < /r/s", "false")]
    [InlineData("(1, 5) > ('3')", "true")]
    public void Relational_AllItemsGoThroughNumber(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // 3.5.2 magnitude rules: a numeric operand makes both sides xs:double via fn:number (never an error); untyped vs untyped
    // and untyped vs string compare as strings.
    [Theory]
    [InlineData("1 = 'x'", "false")]
    [InlineData("1 != 'x'", "true")]
    [InlineData("1.0 = '1'", "true")]
    [InlineData("xs:float('1') = '1'", "true")]
    [InlineData("/r/s = 'abc'", "true")]
    [InlineData("/r/n = /r/n", "true")]
    [InlineData("/r/n != /r/n", "true")]
    [InlineData("'a' = 'a'", "true")]
    [InlineData("'a' != 'a'", "false")]
    public void EqualityMagnitudeRules(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // 3.5.2: other type combinations keep the XPath 2.0 rules (type errors stay errors).
    [Fact]
    public void Equality_OtherCombinationsKeepXPath20Rules()
    {
        Assert.Equal("XPTY0004", CCode("'a' = xs:date('2020-01-01')"));
        Assert.Equal("true", C("xs:QName('a') = xs:QName('a')"));
    }

    // 3.5.2: an empty operand makes the comparison false whatever the operator.
    [Fact]
    public void GeneralComparison_EmptyOperand_IsFalse()
    {
        Assert.Equal("false", C("() = 1"));
        Assert.Equal("false", C("/r/zzz != 1"));
        Assert.Equal("false", C("() < ()"));
    }

    // 3.6 (logical expressions): in compatibility mode the second operand is not evaluated (raises no error) when the first
    // decides the result.
    [Fact]
    public void LogicalExpressions_ShortCircuit_Section_3_6()
    {
        Assert.Equal("false", C("1 eq 2 and 3 idiv 0 = 1"));
        Assert.Equal("true", C("1 eq 1 or 3 idiv 0 = 1"));
        Assert.Equal("FOAR0001", CCode("1 eq 1 and 3 idiv 0 = 1"));
        Assert.Equal("FOAR0001", CCode("3 idiv 0 = 1 and 1 eq 2"));
    }

    // Appendix I.1: -x|y parses as (-x)|y in XPath 2.0; in compatibility mode this always raises a type error.
    [Fact]
    public void UnaryMinusBeforeUnion_IsATypeError_AppendixI1()
    {
        Assert.Equal("XPTY0004", CCode("-/r/n | /r/n"));
        Assert.Equal("XPTY0004", CCode("-/r/zzz | /r/n"));
    }

    // Appendix I.1: syntax that XPath 2.0 no longer accepts remains a syntax error in compatibility mode.
    [Theory]
    [InlineData("10div 3")]
    [InlineData("1 < 2 < 3")]
    public void RemovedXPath10Syntax_StaysSyntaxError(string xpath)
    {
        var e = Assert.ThrowsAny<XPathErrorException>(() => XPathExpression.Compile(xpath, Compat));
        Assert.Equal("XPST0003", e.ErrorCode);
    }

    [Fact]
    public void ConsecutiveComparisonRewrittenWithParentheses_Works() => Assert.Equal("false", C("(1 < 2) < 3")); // true < 3: boolean operand, EBV(3) = true, true < true

    // 3.2.1.1 (axes): "If XPath 1.0 compatibility mode is true, the namespace axis must be supported."
    [Fact]
    public void NamespaceAxis_IsSupported() => Assert.True(int.Parse(C("count(/r/namespace::*)")) >= 1);

    // 3.2.1.2 (node tests): the PITarget may be written as a string literal for backward compatibility with XPath 1.0.
    [Fact]
    public void ProcessingInstructionWithStringLiteralTarget()
    {
        const string xml = "<r><?x a?><?y b?></r>";
        Assert.Equal("1", C("count(/r/processing-instruction('x'))", xml));
        Assert.Equal("1", C("count(/r/processing-instruction(x))", xml));
    }

    // 3.4 unary operators follow the arithmetic operand rules, including numeric to double.
    [Theory]
    [InlineData("-(1 div 0)", "-INF")]
    [InlineData("string(-5)", "-5")]
    [InlineData("(-5) instance of xs:double", "true")]
    [InlineData("(+5) instance of xs:double", "true")]
    public void UnaryOperators_ConvertNumericToDouble(string xpath, string expected) => Assert.Equal(expected, C(xpath));

    // F&O App. C (concat): "If compatibility mode on, the first node in the sequence is used."
    [Fact]
    public void Concat_UsesFirstItemOfEachArgument() => Assert.Equal("1abc", C("concat(/r/n, /r/s)"));

    // 3.1.5 first rule for node parameters (node()?).
    [Fact]
    public void NodeParameters_UseFirstNode()
    {
        Assert.Equal("n", C("local-name(/r/n)"));
        Assert.Equal("", C("namespace-uri(/r/n)"));
        Assert.Equal("r", C("name(/r/n/..)"));
    }

    // 3.2.2 (predicates): unchanged by compatibility mode: a numeric predicate value is a position test, anything else uses EBV.
    [Fact]
    public void Predicates_NumericIsPosition_OtherwiseEbv()
    {
        Assert.Equal("2", C("/r/n[1 + 1]"));
        Assert.Equal("1 2 3", C("/r/n['x']"));
        Assert.Equal("", C("/r/n[position() + 0.5]"));
    }
}
