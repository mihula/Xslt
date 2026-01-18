using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Evaluation;

public class DateTimeLexicalTests
{
    [Theory]
    [InlineData("xs:dateTime('2004-01-02T03:04:05')", "2004-01-02T03:04:05")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05.500Z')", "2004-01-02T03:04:05.5Z")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05.000+00:00')", "2004-01-02T03:04:05Z")]
    [InlineData("xs:dateTime('2004-01-02T24:00:00')", "2004-01-03T00:00:00")]
    [InlineData("xs:dateTime('2004-12-31T24:00:00-05:00')", "2005-01-01T00:00:00-05:00")]
    [InlineData("xs:dateTime('-0001-01-01T00:00:00')", "-0001-01-01T00:00:00")]
    [InlineData("xs:dateTime('12345-01-01T00:00:00')", "12345-01-01T00:00:00")]
    [InlineData("xs:dateTime('  2004-01-02T03:04:05  ')", "2004-01-02T03:04:05")]
    [InlineData("xs:time('24:00:00')", "00:00:00")]
    [InlineData("xs:time('13:20:00.50-05:00')", "13:20:00.5-05:00")]
    [InlineData("xs:date('2004-02-29+14:00')", "2004-02-29+14:00")]
    [InlineData("xs:gYearMonth('2004-02Z')", "2004-02Z")]
    [InlineData("xs:gYear('-0044')", "-0044")]
    [InlineData("xs:gMonthDay('--02-29')", "--02-29")]
    [InlineData("xs:gDay('---31+01:00')", "---31+01:00")]
    [InlineData("xs:gMonth('--12')", "--12")]
    [InlineData("xs:duration('P1Y14M')", "P2Y2M")]
    [InlineData("xs:duration('-P0Y')", "PT0S")]
    [InlineData("xs:duration('PT36H')", "P1DT12H")]
    [InlineData("xs:duration('P1DT0.50S')", "P1DT0.5S")]
    [InlineData("xs:yearMonthDuration('P0Y')", "P0M")]
    [InlineData("xs:yearMonthDuration('-P1Y2M')", "-P1Y2M")]
    [InlineData("xs:dayTimeDuration('PT0S')", "PT0S")]
    [InlineData("xs:dayTimeDuration('-PT90M')", "-PT1H30M")]
    public void CanonicalForms(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("xs:dateTime('2004-01-02')")]
    [InlineData("xs:dateTime('2004-13-02T00:00:00')")]
    [InlineData("xs:dateTime('2003-02-29T00:00:00')")]
    [InlineData("xs:dateTime('2004-01-02T25:00:00')")]
    [InlineData("xs:dateTime('2004-01-02T24:00:01')")]
    [InlineData("xs:dateTime('2004-01-02T10:60:00')")]
    [InlineData("xs:dateTime('2004-01-02T10:00:60')")]
    [InlineData("xs:dateTime('2004-01-02T10:00:00+14:01')")]
    [InlineData("xs:dateTime('2004-01-02T10:00:00+15:00')")]
    [InlineData("xs:dateTime('002004-01-02T10:00:00')")]
    [InlineData("xs:time('1:00:00')")]
    [InlineData("xs:time('10:00:00.')")]
    [InlineData("xs:gMonth('--13')")]
    [InlineData("xs:gMonth('--12--')")]
    [InlineData("xs:gMonthDay('--02-30')")]
    [InlineData("xs:gDay('---32')")]
    [InlineData("xs:duration('P')")]
    [InlineData("xs:duration('PT')")]
    [InlineData("xs:duration('P1YT')")]
    [InlineData("xs:duration('P1M1Y')")]
    [InlineData("xs:duration('P1.5Y')")]
    [InlineData("xs:duration('1Y')")]
    [InlineData("xs:yearMonthDuration('P1D')")]
    [InlineData("xs:dayTimeDuration('P1Y')")]
    public void InvalidLexicalForms(string xpath) => Assert.Equal("FORG0001", X.Code(xpath));

    [Fact]
    public void OverflowingDurationIsFODT0002() =>
        Assert.Equal("FODT0002", X.Code("xs:duration('P99999999999999999999Y')"));
}

public class DateTimeCastTests
{
    [Theory]
    [InlineData("xs:dateTime('2004-01-02T03:04:05+01:00') cast as xs:date", "2004-01-02+01:00")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05.25') cast as xs:time", "03:04:05.25")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05Z') cast as xs:gYearMonth", "2004-01Z")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05') cast as xs:gYear", "2004")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05') cast as xs:gMonthDay", "--01-02")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05') cast as xs:gDay", "---02")]
    [InlineData("xs:dateTime('2004-01-02T03:04:05') cast as xs:gMonth", "--01")]
    [InlineData("xs:date('2004-01-02') cast as xs:dateTime", "2004-01-02T00:00:00")]
    [InlineData("xs:date('2004-01-02-05:00') cast as xs:gMonthDay", "--01-02-05:00")]
    [InlineData("xs:duration('P1Y2M3DT4H') cast as xs:yearMonthDuration", "P1Y2M")]
    [InlineData("xs:duration('P1Y2M3DT4H') cast as xs:dayTimeDuration", "P3DT4H")]
    [InlineData("xs:yearMonthDuration('P1Y') cast as xs:duration", "P1Y")]
    [InlineData("xs:yearMonthDuration('P1Y') cast as xs:dayTimeDuration", "PT0S")]
    [InlineData("xs:dayTimeDuration('P1D') cast as xs:yearMonthDuration", "P0M")]
    [InlineData("'2004-01-02' cast as xs:date", "2004-01-02")]
    [InlineData("xs:untypedAtomic('P1D') cast as xs:dayTimeDuration", "P1D")]
    [InlineData("xs:time('10:00:00') cast as xs:string", "10:00:00")]
    public void CastTable(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("xs:time('10:00:00') cast as xs:dateTime")]
    [InlineData("xs:time('10:00:00') cast as xs:date")]
    [InlineData("xs:date('2004-01-02') cast as xs:time")]
    [InlineData("xs:gYear('2004') cast as xs:date")]
    [InlineData("xs:gYear('2004') cast as xs:gYearMonth")]
    [InlineData("xs:dateTime('2004-01-02T00:00:00') cast as xs:duration")]
    [InlineData("xs:duration('P1D') cast as xs:date")]
    [InlineData("1 cast as xs:date")]
    [InlineData("xs:double(1) cast as xs:duration")]
    [InlineData("xs:date('2004-01-02') cast as xs:integer")]
    public void CastsNotInTheTable(string xpath) => Assert.Equal("XPTY0004", X.Code(xpath));

    [Fact]
    public void BadStringCast() => Assert.Equal("FORG0001", X.Code("'nope' cast as xs:dateTime"));

    [Theory]
    [InlineData("'2004-01-02' castable as xs:date", "true")]
    [InlineData("'2004-02-30' castable as xs:date", "false")]
    [InlineData("'P1Y' castable as xs:dayTimeDuration", "false")]
    [InlineData("'P1Y' castable as xs:yearMonthDuration", "true")]
    [InlineData("xs:time('10:00:00') castable as xs:date", "false")]
    [InlineData("xs:dateTime('2004-01-02T10:00:00') castable as xs:gDay", "true")]
    [InlineData("() castable as xs:date?", "true")]
    [InlineData("() castable as xs:date", "false")]
    public void Castable(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("xs:yearMonthDuration('P1Y') instance of xs:duration", "true")]
    [InlineData("xs:dayTimeDuration('P1D') instance of xs:duration", "true")]
    [InlineData("xs:duration('P1D') instance of xs:dayTimeDuration", "false")]
    [InlineData("xs:date('2004-01-02') instance of xs:dateTime", "false")]
    [InlineData("xs:gMonth('--01') instance of xs:gMonth", "true")]
    [InlineData("xs:dateTime('2004-01-02T00:00:00') instance of xs:anyAtomicType", "true")]
    [InlineData("xs:time('10:00:00') treat as xs:time", "10:00:00")]
    public void TypeNames(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Fact]
    public void TreatAsWrongTypeFails() => Assert.Equal("XPDY0050", X.Code("xs:date('2004-01-02') treat as xs:time"));
}

public class DateTimeComparisonTests
{
    [Theory]
    [InlineData("xs:dateTime('2004-01-02T10:00:00Z') eq xs:dateTime('2004-01-02T05:00:00-05:00')", "true")]
    [InlineData("xs:dateTime('2004-01-02T10:00:00') eq xs:dateTime('2004-01-02T10:00:00Z')", "true")]
    [InlineData("xs:dateTime('2004-01-02T10:00:00Z') lt xs:dateTime('2004-01-02T10:00:00-01:00')", "true")]
    [InlineData("xs:dateTime('2004-12-31T24:00:00') eq xs:dateTime('2005-01-01T00:00:00')", "true")]
    [InlineData("xs:date('2004-01-02Z') gt xs:date('2004-01-01Z')", "true")]
    [InlineData("xs:date('2004-01-02+02:00') lt xs:date('2004-01-02Z')", "true")]
    [InlineData("xs:time('10:00:00Z') eq xs:time('11:00:00+01:00')", "true")]
    [InlineData("xs:time('23:00:00-05:00') gt xs:time('01:00:00Z')", "true")]
    [InlineData("xs:time('24:00:00') eq xs:time('00:00:00')", "true")]
    [InlineData("xs:gYear('2004') eq xs:gYear('2004Z')", "true")]
    [InlineData("xs:gYear('2004') ne xs:gYear('2005')", "true")]
    [InlineData("xs:gMonthDay('--02-29') eq xs:gMonthDay('--02-29')", "true")]
    [InlineData("xs:gDay('---01') eq xs:gDay('---01+00:00')", "true")]
    [InlineData("xs:gMonth('--01+05:00') eq xs:gMonth('--01Z')", "false")]
    [InlineData("xs:duration('P1Y') eq xs:duration('P12M')", "true")]
    [InlineData("xs:duration('PT24H') eq xs:duration('P1D')", "true")]
    [InlineData("xs:duration('P1M') eq xs:duration('P30D')", "false")]
    [InlineData("xs:yearMonthDuration('P0M') eq xs:dayTimeDuration('PT0S')", "true")]
    [InlineData("xs:yearMonthDuration('P1Y') lt xs:yearMonthDuration('P13M')", "true")]
    [InlineData("xs:dayTimeDuration('PT1H') gt xs:dayTimeDuration('PT59M')", "true")]
    [InlineData("xs:dayTimeDuration('-PT1H') le xs:dayTimeDuration('PT0S')", "true")]
    [InlineData("xs:dayTimeDuration('P1D') ge xs:dayTimeDuration('PT24H')", "true")]
    public void ValueComparisons(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("xs:duration('P1Y') lt xs:duration('P2Y')")]
    [InlineData("xs:gYear('2004') lt xs:gYear('2005')")]
    [InlineData("xs:yearMonthDuration('P1Y') lt xs:dayTimeDuration('P1D')")]
    [InlineData("xs:date('2004-01-02') eq xs:dateTime('2004-01-02T00:00:00')")]
    [InlineData("xs:time('10:00:00') lt xs:date('2004-01-02')")]
    [InlineData("xs:date('2004-01-02') eq '2004-01-02'")]
    [InlineData("xs:date('2004-01-02') lt 1")]
    public void IncomparableTypes(string xpath) => Assert.Equal("XPTY0004", X.Code(xpath));

    [Theory]
    [InlineData("xs:date('2004-01-02') = xs:untypedAtomic('2004-01-02')", "true")]
    [InlineData("xs:untypedAtomic('2004-01-03') > xs:date('2004-01-02')", "true")]
    [InlineData("xs:dayTimeDuration('PT1H') = (xs:untypedAtomic('PT1H'), 3)[1]", "true")]
    [InlineData("(xs:dateTime('2004-01-02T00:00:00'), xs:dateTime('2005-01-02T00:00:00')) = xs:untypedAtomic('2005-01-02T00:00:00')", "true")]
    public void GeneralComparisons(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Fact]
    public void GeneralComparisonWithBadUntypedIsFORG0001() =>
        Assert.Equal("FORG0001", X.Code("xs:date('2004-01-02') = xs:untypedAtomic('junk')"));

    [Theory]
    [InlineData("distinct-values((xs:date('2004-01-02Z'), xs:date('2004-01-02+00:00'), xs:date('2004-01-03Z')))", "2004-01-02Z 2004-01-03Z")]
    [InlineData("count(distinct-values((xs:dateTime('2004-01-02T10:00:00Z'), xs:dateTime('2004-01-02T05:00:00-05:00'))))", "1")]
    [InlineData("count(distinct-values((xs:duration('P1Y'), xs:yearMonthDuration('P12M'))))", "1")]
    [InlineData("index-of((xs:time('10:00:00Z'), xs:time('11:00:00Z'), xs:time('12:00:00+02:00')), xs:time('10:00:00Z'))", "1 3")]
    [InlineData("deep-equal(xs:date('2004-01-02'), xs:date('2004-01-02Z'))", "true")]
    [InlineData("deep-equal(xs:date('2004-01-02'), xs:dateTime('2004-01-02T00:00:00'))", "false")]
    [InlineData("deep-equal((xs:duration('P1D'), xs:gYear('2004')), (xs:dayTimeDuration('PT24H'), xs:gYear('2004')))", "true")]
    public void Sequences(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("min((xs:date('2004-01-02Z'), xs:date('2003-05-01Z')))", "2003-05-01Z")]
    [InlineData("max((xs:dateTime('2004-01-02T00:00:00Z'), xs:dateTime('2004-01-02T00:00:00-01:00')))", "2004-01-02T00:00:00-01:00")]
    [InlineData("max((xs:time('10:00:00Z'), xs:time('11:00:00+05:00')))", "10:00:00Z")]
    [InlineData("min((xs:yearMonthDuration('P2Y'), xs:yearMonthDuration('P1Y11M')))", "P1Y11M")]
    [InlineData("max((xs:dayTimeDuration('PT1H'), xs:dayTimeDuration('PT61M')))", "PT1H1M")]
    [InlineData("sum((xs:dayTimeDuration('PT1H'), xs:dayTimeDuration('PT30M')))", "PT1H30M")]
    [InlineData("sum((xs:yearMonthDuration('P1Y'), xs:yearMonthDuration('P3M')))", "P1Y3M")]
    [InlineData("sum((), xs:dayTimeDuration('PT0S'))", "PT0S")]
    [InlineData("avg((xs:dayTimeDuration('PT1H'), xs:dayTimeDuration('PT2H')))", "PT1H30M")]
    [InlineData("avg((xs:yearMonthDuration('P1Y'), xs:yearMonthDuration('P2Y')))", "P1Y6M")]
    public void Aggregates(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("min((xs:duration('P1Y'), xs:duration('P2Y')))", "FORG0006")]
    [InlineData("max(xs:gYear('2004'))", "FORG0006")]
    [InlineData("max((xs:date('2004-01-02'), xs:time('10:00:00')))", "FORG0006")]
    [InlineData("sum((xs:dayTimeDuration('PT1H'), 1))", "FORG0006")]
    [InlineData("sum((xs:dayTimeDuration('PT1H'), xs:yearMonthDuration('P1Y')))", "FORG0006")]
    [InlineData("sum(xs:date('2004-01-02'))", "FORG0006")]
    [InlineData("sum(xs:duration('P1D'))", "FORG0006")]
    public void AggregateErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));

    [Fact]
    public void ImplicitTimezoneIsTakenFromTheContext()
    {
        var expr = XPathExpression.Compile("xs:dateTime('2004-01-02T10:00:00') eq xs:dateTime('2004-01-02T10:00:00-05:00')");
        Assert.Equal("false", X.Str(expr.Evaluate(new DynamicContext())));
        var ctx = new DynamicContext { ImplicitTimezoneMinutes = -300 };
        Assert.Equal("true", X.Str(expr.Evaluate(ctx)));
        var tz = XPathExpression.Compile("implicit-timezone()");
        Assert.Equal("-PT5H", X.Str(tz.Evaluate(ctx)));
        Assert.Equal("PT0S", X.Str(tz.Evaluate(new DynamicContext())));
        // the setting is scoped to the evaluation
        Assert.Equal("false", X.Str(expr.Evaluate(new DynamicContext())));
    }
}

public class DateTimeArithmeticTests
{
    [Theory]
    [InlineData("xs:dateTime('2004-01-31T10:00:00') + xs:yearMonthDuration('P1M')", "2004-02-29T10:00:00")]
    [InlineData("xs:dateTime('2005-01-31T10:00:00Z') + xs:yearMonthDuration('P1M')", "2005-02-28T10:00:00Z")]
    [InlineData("xs:yearMonthDuration('P1Y') + xs:dateTime('2004-02-29T00:00:00')", "2005-02-28T00:00:00")]
    [InlineData("xs:dateTime('2004-03-31T10:00:00') - xs:yearMonthDuration('P1M')", "2004-02-29T10:00:00")]
    [InlineData("xs:dateTime('2004-01-01T00:00:00') - xs:yearMonthDuration('P1M')", "2003-12-01T00:00:00")]
    [InlineData("xs:dateTime('2004-01-01T23:00:00') + xs:dayTimeDuration('P1DT2H30.5S')", "2004-01-03T01:00:30.5")]
    [InlineData("xs:dateTime('2004-01-01T00:00:00+01:00') - xs:dayTimeDuration('PT1S')", "2003-12-31T23:59:59+01:00")]
    [InlineData("xs:dateTime('-0001-12-31T23:59:59') + xs:dayTimeDuration('PT1S')", "0000-01-01T00:00:00")]
    [InlineData("xs:date('2004-01-31') + xs:yearMonthDuration('P1M')", "2004-02-29")]
    [InlineData("xs:date('2004-01-31Z') + xs:dayTimeDuration('P1D')", "2004-02-01Z")]
    [InlineData("xs:date('2004-01-31') + xs:dayTimeDuration('PT23H')", "2004-01-31")]
    [InlineData("xs:date('2004-01-31') + xs:dayTimeDuration('PT24H')", "2004-02-01")]
    [InlineData("xs:date('2004-03-01') - xs:dayTimeDuration('P1D')", "2004-02-29")]
    [InlineData("xs:date('2004-03-01') - xs:yearMonthDuration('P1Y')", "2003-03-01")]
    [InlineData("xs:time('23:00:00') + xs:dayTimeDuration('PT2H')", "01:00:00")]
    [InlineData("xs:time('01:00:00Z') - xs:dayTimeDuration('PT2H')", "23:00:00Z")]
    [InlineData("xs:time('10:00:00') + xs:dayTimeDuration('P3DT1M')", "10:01:00")]
    public void DateTimePlusMinusDuration(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("xs:dateTime('2004-01-02T00:00:00Z') - xs:dateTime('2004-01-01T00:00:00Z')", "P1D")]
    [InlineData("xs:dateTime('2004-01-01T00:00:00Z') - xs:dateTime('2004-01-02T01:00:00Z')", "-P1DT1H")]
    [InlineData("xs:dateTime('2004-01-01T10:00:00+01:00') - xs:dateTime('2004-01-01T10:00:00Z')", "-PT1H")]
    [InlineData("xs:dateTime('2004-01-01T10:00:00') - xs:dateTime('2004-01-01T10:00:00Z')", "PT0S")]
    [InlineData("xs:dateTime('2004-01-01T10:00:00.25') - xs:dateTime('2004-01-01T10:00:00')", "PT0.25S")]
    [InlineData("xs:date('2004-03-01Z') - xs:date('2004-02-01Z')", "P29D")]
    [InlineData("xs:date('2004-03-01+05:00') - xs:date('2004-03-01Z')", "-PT5H")]
    [InlineData("xs:time('12:00:00Z') - xs:time('10:30:00Z')", "PT1H30M")]
    [InlineData("xs:time('10:00:00Z') - xs:time('12:00:00Z')", "-PT2H")]
    [InlineData("xs:dayTimeDuration('P1D') + xs:dayTimeDuration('PT1H')", "P1DT1H")]
    [InlineData("xs:dayTimeDuration('P1D') - xs:dayTimeDuration('PT25H')", "-PT1H")]
    [InlineData("xs:yearMonthDuration('P1Y') + xs:yearMonthDuration('P1M')", "P1Y1M")]
    [InlineData("xs:yearMonthDuration('P1Y') - xs:yearMonthDuration('P13M')", "-P1M")]
    [InlineData("xs:yearMonthDuration('P1Y') - xs:yearMonthDuration('P1Y')", "P0M")]
    public void Differences(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("xs:yearMonthDuration('P1Y') * 2.5", "P2Y6M")]
    [InlineData("xs:yearMonthDuration('P1M') * 2.5", "P3M")]
    [InlineData("xs:yearMonthDuration('P1M') * 1.5", "P2M")]
    [InlineData("xs:yearMonthDuration('-P1M') * 2.5", "-P2M")]
    [InlineData("2 * xs:yearMonthDuration('P1Y2M')", "P2Y4M")]
    [InlineData("xs:yearMonthDuration('P3Y') div 2", "P1Y6M")]
    [InlineData("xs:yearMonthDuration('P1M') div 2", "P1M")]
    [InlineData("xs:dayTimeDuration('PT1H') * 1.5", "PT1H30M")]
    [InlineData("0.5 * xs:dayTimeDuration('P1D')", "PT12H")]
    [InlineData("xs:dayTimeDuration('P1D') div 3", "PT8H")]
    [InlineData("xs:dayTimeDuration('PT1S') div 4", "PT0.25S")]
    [InlineData("xs:dayTimeDuration('P1D') * xs:double('0.1')", "PT2H24M")]
    [InlineData("xs:dayTimeDuration('P1D') * xs:untypedAtomic('2')", "P2D")]
    [InlineData("xs:dayTimeDuration('P1D') div xs:double('INF')", "PT0S")]
    [InlineData("xs:dayTimeDuration('P1D') * 0", "PT0S")]
    public void MultiplyAndDivide(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("xs:dayTimeDuration('P1D') div xs:dayTimeDuration('PT12H')", "2")]
    [InlineData("xs:dayTimeDuration('PT1S') div xs:dayTimeDuration('PT4S')", "0.25")]
    [InlineData("xs:yearMonthDuration('P1Y') div xs:yearMonthDuration('P3M')", "4")]
    [InlineData("xs:yearMonthDuration('-P1Y') div xs:yearMonthDuration('P8M')", "-1.5")]
    public void DurationDividedByDuration(string xpath, string expected)
    {
        Assert.Equal(expected, X.S(xpath));
        Assert.Equal("true", X.S("(" + xpath + ") instance of xs:decimal"));
    }

    [Theory]
    [InlineData("xs:dayTimeDuration('P1D') * xs:double('NaN')", "FOCA0005")]
    [InlineData("xs:yearMonthDuration('P1Y') div xs:double('NaN')", "FOCA0005")]
    [InlineData("xs:dayTimeDuration('P1D') div 0", "FODT0002")]
    [InlineData("xs:yearMonthDuration('P1Y') div 0", "FODT0002")]
    [InlineData("xs:dayTimeDuration('P1D') * xs:double('INF')", "FODT0002")]
    [InlineData("xs:yearMonthDuration('P1Y') * 1e30", "FODT0002")]
    [InlineData("xs:dayTimeDuration('P1D') div xs:dayTimeDuration('PT0S')", "FOAR0001")]
    [InlineData("xs:yearMonthDuration('P1Y') div xs:yearMonthDuration('P0M')", "FOAR0001")]
    [InlineData("xs:dateTime('9999999999999-01-01T00:00:00') + xs:yearMonthDuration('P10000000000000Y')", "FODT0001")]
    [InlineData("xs:dayTimeDuration('P1D') + xs:yearMonthDuration('P1Y')", "XPTY0004")]
    [InlineData("xs:duration('P1D') + xs:duration('P1D')", "XPTY0004")]
    [InlineData("xs:dateTime('2004-01-02T00:00:00') + xs:duration('P1D')", "XPTY0004")]
    [InlineData("xs:time('10:00:00') + xs:yearMonthDuration('P1Y')", "XPTY0004")]
    [InlineData("xs:dateTime('2004-01-02T00:00:00') + xs:dateTime('2004-01-02T00:00:00')", "XPTY0004")]
    [InlineData("xs:date('2004-01-02') - xs:dateTime('2004-01-02T00:00:00')", "XPTY0004")]
    [InlineData("xs:dayTimeDuration('P1D') * xs:dayTimeDuration('P1D')", "XPTY0004")]
    [InlineData("xs:dayTimeDuration('P1D') idiv xs:dayTimeDuration('P1D')", "XPTY0004")]
    [InlineData("xs:dayTimeDuration('P1D') mod 2", "XPTY0004")]
    [InlineData("- xs:dayTimeDuration('P1D')", "XPTY0004")]
    [InlineData("xs:date('2004-01-02') + 1", "XPTY0004")]
    [InlineData("xs:date('2004-01-02') + 'x'", "XPTY0004")]
    public void ArithmeticErrors(string xpath, string code) => Assert.Equal(code, X.Code(xpath));
}

public class DateTimeFunctionTests
{
    [Theory]
    [InlineData("year-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "-44")]
    [InlineData("month-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "3")]
    [InlineData("day-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "15")]
    [InlineData("hours-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "10")]
    [InlineData("minutes-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "20")]
    [InlineData("seconds-from-dateTime(xs:dateTime('-0044-03-15T10:20:30.5+02:00'))", "30.5")]
    [InlineData("timezone-from-dateTime(xs:dateTime('2004-01-01T00:00:00+02:30'))", "PT2H30M")]
    [InlineData("timezone-from-dateTime(xs:dateTime('2004-01-01T00:00:00-14:00'))", "-PT14H")]
    [InlineData("timezone-from-dateTime(xs:dateTime('2004-01-01T00:00:00Z'))", "PT0S")]
    [InlineData("count(timezone-from-dateTime(xs:dateTime('2004-01-01T00:00:00')))", "0")]
    [InlineData("hours-from-dateTime(xs:dateTime('2004-01-01T24:00:00'))", "0")]
    [InlineData("day-from-dateTime(xs:dateTime('2004-01-31T24:00:00'))", "1")]
    [InlineData("count(year-from-dateTime(()))", "0")]
    [InlineData("year-from-date(xs:date('2004-05-06Z'))", "2004")]
    [InlineData("month-from-date(xs:date('2004-05-06Z'))", "5")]
    [InlineData("day-from-date(xs:date('2004-05-06Z'))", "6")]
    [InlineData("timezone-from-date(xs:date('2004-05-06-05:00'))", "-PT5H")]
    [InlineData("hours-from-time(xs:time('10:20:30.25'))", "10")]
    [InlineData("minutes-from-time(xs:time('10:20:30.25'))", "20")]
    [InlineData("seconds-from-time(xs:time('10:20:30.25'))", "30.25")]
    [InlineData("hours-from-time(xs:time('24:00:00'))", "0")]
    [InlineData("timezone-from-time(xs:time('10:20:30+01:00'))", "PT1H")]
    [InlineData("year-from-date(xs:untypedAtomic('2004-05-06'))", "2004")]
    public void Components(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("years-from-duration(xs:duration('P20Y15M'))", "21")]
    [InlineData("months-from-duration(xs:duration('P20Y15M'))", "3")]
    [InlineData("months-from-duration(xs:duration('-P20Y18M'))", "-6")]
    [InlineData("years-from-duration(xs:yearMonthDuration('-P15M'))", "-1")]
    [InlineData("days-from-duration(xs:duration('P3DT55H'))", "5")]
    [InlineData("hours-from-duration(xs:duration('P3DT55H'))", "7")]
    [InlineData("minutes-from-duration(xs:duration('PT90M'))", "30")]
    [InlineData("seconds-from-duration(xs:duration('PT90.5S'))", "30.5")]
    [InlineData("seconds-from-duration(xs:duration('-PT90.5S'))", "-30.5")]
    [InlineData("hours-from-duration(xs:dayTimeDuration('-P1DT2H'))", "-2")]
    [InlineData("days-from-duration(xs:yearMonthDuration('P1Y'))", "0")]
    [InlineData("seconds-from-duration(xs:yearMonthDuration('P1Y'))", "0")]
    [InlineData("count(days-from-duration(()))", "0")]
    public void DurationComponents(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Theory]
    [InlineData("fn:dateTime(xs:date('2004-05-06'), xs:time('10:20:30'))", "2004-05-06T10:20:30")]
    [InlineData("fn:dateTime(xs:date('2004-05-06Z'), xs:time('10:20:30'))", "2004-05-06T10:20:30Z")]
    [InlineData("fn:dateTime(xs:date('2004-05-06'), xs:time('10:20:30-05:00'))", "2004-05-06T10:20:30-05:00")]
    [InlineData("fn:dateTime(xs:date('2004-05-06+01:00'), xs:time('24:00:00+01:00'))", "2004-05-06T00:00:00+01:00")]
    [InlineData("count(fn:dateTime((), xs:time('10:20:30')))", "0")]
    public void DateTimeFromParts(string xpath, string expected) => Assert.Equal(expected, X.S(xpath));

    [Fact]
    public void DateTimeFromPartsWithConflictingTimezones() =>
        Assert.Equal("FORG0008", X.Code("fn:dateTime(xs:date('2004-05-06Z'), xs:time('10:20:30-05:00'))"));

    [Theory]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00-05:00'), xs:dayTimeDuration('PT0S'))", "2004-01-01T15:00:00Z")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00'), xs:dayTimeDuration('-PT5H'))", "2004-01-01T10:00:00-05:00")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00-05:00'), ())", "2004-01-01T10:00:00")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T23:00:00-05:00'), xs:dayTimeDuration('PT14H'))", "2004-01-02T18:00:00+14:00")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00'))", "2004-01-01T10:00:00Z")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00+03:00'))", "2004-01-01T07:00:00Z")]
    [InlineData("adjust-date-to-timezone(xs:date('2004-01-01'), xs:dayTimeDuration('-PT5H'))", "2004-01-01-05:00")]
    [InlineData("adjust-date-to-timezone(xs:date('2004-01-01-05:00'), xs:dayTimeDuration('PT10H'))", "2004-01-01+10:00")]
    [InlineData("adjust-date-to-timezone(xs:date('2004-01-01+10:00'), xs:dayTimeDuration('-PT10H'))", "2003-12-31-10:00")]
    [InlineData("adjust-date-to-timezone(xs:date('2004-01-01Z'), ())", "2004-01-01")]
    [InlineData("adjust-time-to-timezone(xs:time('10:00:00'), xs:dayTimeDuration('PT1H'))", "10:00:00+01:00")]
    [InlineData("adjust-time-to-timezone(xs:time('10:00:00Z'), xs:dayTimeDuration('-PT5H'))", "05:00:00-05:00")]
    [InlineData("adjust-time-to-timezone(xs:time('23:00:00Z'), xs:dayTimeDuration('PT2H'))", "01:00:00+02:00")]
    [InlineData("adjust-time-to-timezone(xs:time('10:00:00+01:00'), ())", "10:00:00")]
    [InlineData("count(adjust-time-to-timezone((), xs:dayTimeDuration('PT1H')))", "0")]
    public void AdjustTimezone(string xpath, string expected) => Assert.Equal(expected, X.S("string(" + xpath + ")"));

    [Theory]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00'), xs:dayTimeDuration('PT14H01M'))")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00'), xs:dayTimeDuration('PT15H'))")]
    [InlineData("adjust-dateTime-to-timezone(xs:dateTime('2004-01-01T10:00:00'), xs:dayTimeDuration('PT1H0.5S'))")]
    [InlineData("adjust-date-to-timezone(xs:date('2004-01-01'), xs:dayTimeDuration('-PT14H30M'))")]
    [InlineData("adjust-time-to-timezone(xs:time('10:00:00'), xs:dayTimeDuration('P1D'))")]
    public void AdjustTimezoneOutOfRange(string xpath) => Assert.Equal("FODT0003", X.Code(xpath));

    [Fact]
    public void AdjustTimezoneRejectsWrongArgumentTypes() =>
        Assert.Equal("XPTY0004", X.Code("adjust-date-to-timezone(xs:dateTime('2004-01-01T10:00:00'))"));

    [Fact]
    public void CurrentDateTimeIsStableAndConsistentWithTheImplicitTimezone()
    {
        var expr = XPathExpression.Compile(
            "(current-dateTime() eq current-dateTime(), timezone-from-dateTime(current-dateTime()) eq implicit-timezone(), " +
            "current-date() eq xs:date(current-dateTime()), current-time() eq xs:time(current-dateTime()))");
        Assert.Equal("true true true true", X.Str(expr.Evaluate(new DynamicContext())));
        Assert.Equal("true true true true", X.Str(expr.Evaluate(new DynamicContext { ImplicitTimezoneMinutes = 150 })));
        Assert.Equal("true true true", X.S("(current-dateTime() instance of xs:dateTime, current-date() instance of xs:date, current-time() instance of xs:time)"));
    }

    [Fact]
    public void DateTimeValueClassesParseAndFormat()
    {
        Assert.Equal("2004-01-02T03:04:05.123456789Z", XsDateTime.Parse("2004-01-02T03:04:05.123456789Z").StringValue);
        Assert.Equal(XsType.GYearMonth, XsGYearMonth.Parse("2004-02").Type);
        Assert.False(XsDateTime.TryParse("2004-01-02", out _));
        Assert.Equal(14L * 12 + 2, XsDuration.Parse("P14Y2M").Months);
        Assert.Equal(90_000m, XsDuration.Parse("P1DT1H").Seconds);
        Assert.Equal("P1Y", new XsYearMonthDuration(12).StringValue);
    }
}
