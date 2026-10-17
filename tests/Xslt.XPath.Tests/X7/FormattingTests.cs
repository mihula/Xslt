using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Formatting;
using Xslt.XPath.Parsing;
using Xslt.XPath.Tests.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.X7;

/// <summary>Work package X7: fn:format-integer, fn:format-number, fn:format-date/-dateTime/-time and fn:parse-ietf-date.</summary>
public class FormattingTests
{
    private static XdmSequence Run(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31) =>
        XPathExpression.Compile(xpath, StaticContext.Default.WithLanguageVersion(v)).Evaluate((IItem?)null);

    private static string V(string xpath) => X.Str(Run(xpath));

    private static string Code(string xpath, XPathLanguageVersion v = XPathLanguageVersion.XPath31)
    {
        try { Run(xpath, v); }
        catch (XPathDynamicException e) { return e.ErrorCode; }
        catch (XPathStaticException e) { return e.ErrorCode; }
        return "NO-ERROR";
    }

    [Theory]
    [InlineData("format-integer(123, '0000')", "0123")]
    [InlineData("format-integer(-5, '1')", "-5")]
    [InlineData("format-integer(1234567, '#,##0')", "1,234,567")]
    [InlineData("format-integer(123456789, '000,00,00')", "12345,67,89")]      // irregular grouping is not repeated
    [InlineData("format-integer(123456789, '##,##,00')", "1,23,45,67,89")]     // regular grouping repeats
    [InlineData("format-integer(1500000, '#')", "1500000")]
    [InlineData("format-integer(5, 'a')", "e")]
    [InlineData("format-integer(27, 'A')", "AA")]
    [InlineData("format-integer(14, 'i')", "xiv")]
    [InlineData("format-integer(21, 'w')", "twenty one")]
    [InlineData("format-integer(21, 'Ww;o')", "Twenty First")]
    [InlineData("format-integer(3, '1;o')", "3rd")]
    [InlineData("format-integer(2025, '一')", "二千二十五")]
    [InlineData("format-integer(2, 'Α')", "Β")]
    [InlineData("format-integer(7, '١')", "٧")]
    [InlineData("string(format-integer((), '1'))", "")]
    public void FormatInteger(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("format-integer(1, '1o')")]
    [InlineData("format-integer(1, '1;x')")]
    [InlineData("format-integer(1, '0,')")]
    [InlineData("format-integer(1, '9#')")]
    [InlineData("format-integer(1, '')")]
    public void FormatIntegerErrors(string expr) => Assert.Equal("FODF1310", Code(expr));

    [Theory]
    [InlineData("format-number(1234.5, '#,##0.00')", "1,234.50")]
    [InlineData("format-number(-1234.5, '#,##0.00')", "-1,234.50")]
    [InlineData("format-number(-1234.5, '#,##0.00;(#,##0.00)')", "(1,234.50)")]
    [InlineData("format-number(0.256, '0.0%')", "25.6%")]
    [InlineData("format-number(0.5, '0‰')", "500‰")]
    [InlineData("format-number(0, '#.#')", ".0")]
    [InlineData("format-number((), '0')", "NaN")]
    [InlineData("format-number(xs:double('INF'), '0')", "Infinity")]
    [InlineData("format-number(1e308, '0%')", "Infinity%")]
    [InlineData("format-number(12345.678, '0.00e0')", "1.23e4")]
    [InlineData("format-number(12345.678, '000.0e00')", "123.5e02")]
    [InlineData("format-number(12345.678, '#99.99e99')", "12.35e03")]
    [InlineData("format-number(0.2, '0e0')", "2e-1")]
    [InlineData("format-number(0.2, '.#e0')", ".2e0")]
    [InlineData("format-number(0.99999999, '0.0e0')", "10.0e-1")]
    [InlineData("format-number(642120, '####,##')", "6421,20")]
    [InlineData("format-number(642120, '##,##')", "64,21,20")]
    [InlineData("format-number(3000000, ',##0')", "3,000,000")]
    [InlineData("format-number(2392.14*36.58, '000,000.000000')", "087,504.481200")]
    [InlineData("format-number(2.5, '0')", "2")]                               // half-even
    [InlineData("format-number(1234.5, '#,##', map{'decimal-separator': ',', 'grouping-separator': '.'})", "1234,5")]
    [InlineData("format-number(1234.5, '#.##0,0#', map{'decimal-separator': ',', 'grouping-separator': '.'})", "1.234,5")]
    [InlineData("format-number(1e3, '0.0E0', map{'exponent-separator': 'E'})", "1.0E3")]
    [InlineData("format-number(xs:double('NaN'), '0', map{'NaN': 'n/a'})", "n/a")]
    [InlineData("format-number(-3, '0', map{'minus-sign': '~'})", "~3")]
    [InlineData("format-number(5, '٠', map{'zero-digit': '٠'})", "٥")]
    public void FormatNumber(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("format-number(1, '')", "FODF1310")]
    [InlineData("format-number(1, 'x')", "FODF1310")]
    [InlineData("format-number(1, '0;0;0')", "FODF1310")]
    [InlineData("format-number(1, '0.0.0')", "FODF1310")]
    [InlineData("format-number(1, '#,')", "FODF1310")]
    [InlineData("format-number(1, '#,,0')", "FODF1310")]
    [InlineData("format-number(1, '0%‰')", "FODF1310")]
    [InlineData("format-number(1, '0.0e0%')", "FODF1310")]
    [InlineData("format-number(1, '0', 'nosuch')", "FODF1280")]
    [InlineData("format-number(1, '0', map{'bogus': 'x'})", "FODF1280")]
    [InlineData("format-number(1, '0', map{'decimal-separator': 'ab'})", "FODF1280")]
    [InlineData("format-number(1, '0', map{'decimal-separator': '#'})", "FODF1280")]
    [InlineData("format-number('x', '0')", "XPTY0004")]
    public void FormatNumberErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Fact]
    public void FormatNumberUsesTheDecimalFormatsOfTheScope()
    {
        var formats = new Dictionary<string, DecimalFormat>
        {
            [""] = DecimalFormat.Default with { Infinity = "INF" },
            ["Q{urn:x}de"] = DecimalFormat.Default with { DecimalSeparator = ',', GroupingSeparator = '.' },
        };
        using var _ = DecimalFormatScope.Use(formats);
        Assert.Equal("INF", V("format-number(1 div 0e0, '0')"));
        Assert.Equal("1.234,50", V("format-number(1234.5, '#.##0,00', 'Q{urn:x}de')"));
        Assert.Equal("1.234,5", V("format-number(1234.5, '#.##0,0', map{'format-name': 'Q{urn:x}de'})"));
        Assert.Equal("FODF1280", Code("format-number(1, '0', 'Q{urn:x}other')"));
    }

    [Theory]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y0001]-[M01]-[D01]')", "2024-03-05")]
    [InlineData("format-date(xs:date('2024-03-05'), '[D1o] [MNn] [Y]')", "5th March 2024")]
    [InlineData("format-date(xs:date('2024-03-05'), '[FNn], [D]. [MNn,3-3]')", "Tuesday, 5. Mar")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y,2-2]')", "24")]
    [InlineData("format-date(xs:date('2012-05-18'), '[Y9,999,*]')", "2,012")]
    [InlineData("format-date(xs:date('2016-01-01'), '[Y#.0]')", "1.6")]
    [InlineData("format-date(xs:date('2024-03-05'), '[W] [w] [d]')", "10 1 65")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Dwo]')", "fifth")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y] [E]', 'en', 'AD', ())", "2024 AD")]
    [InlineData("format-date(xs:date('2024-03-05'), '[FNn] [MNn]', 'de', (), ())", "Dienstag März")]
    [InlineData("format-date(xs:date('2024-03-05'), '[[[D]]]')", "[5]")]
    [InlineData("format-dateTime(xs:dateTime('2024-03-05T14:07:09'), '[H01]:[m01]:[s01] [h] [P]')", "14:07:09 2 pm")]
    [InlineData("format-dateTime(xs:dateTime('2011-07-01T09:15:06.456'), '[H]:[m]:[s].[f,1-1]')", "9:15:06.4")]   // truncated
    [InlineData("format-time(xs:time('12:01:01.135'), \"[f0'0'0]\")", "1'3'5")]
    [InlineData("format-time(xs:time('12:01:01.123'), '[f111,2-2]')", "123")]
    [InlineData("format-time(xs:time('12:01:01.5'), '[f1###,2-3]')", "50")]
    [InlineData("format-time(xs:time('09:05:00+05:30'), '[H01]:[m01] [Z]')", "09:05 +05:30")]
    [InlineData("format-time(xs:time('09:05:00-08:00'), '[Z0000] [z] [Z01:01t]')", "-0800 GMT-08:00 -08:00")]
    [InlineData("format-time(xs:time('09:05:00Z'), '[Z01:01t] [ZZ]')", "Z Z")]
    [InlineData("format-date(xs:date('2012-05-18+05:30'), '[Z999]')", "+530")]
    [InlineData("format-date(xs:date('2012-05-18+05:30'), '[Z٠٠:٠٠]')", "+٠٥:٣٠")]
    [InlineData("format-date(xs:date('1985-03-01-03:30'), '[z00~00]')", "GMT-03~30")]
    [InlineData("format-date((), '[Y]') => empty()", "true")]
    public void FormatDates(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("format-date(xs:date('2024-03-05'), '[bla]')", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y')", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), 'x]')", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y999#]')", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y,4-3]')", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[M01]', 'en', ':w', ())", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[M01]', 'en', 'Q{}ZODIAC', ())", "FOFD1340")]
    [InlineData("format-date(xs:date('2024-03-05'), '[H]')", "FOFD1350")]
    [InlineData("format-time(xs:time('09:00:00'), '[Y]')", "FOFD1350")]
    [InlineData("format-time(xs:time('12:01:01.123'), '[f#99]')", "FOFD1340")]
    [InlineData("format-date('2024-03-05', '[Y]')", "XPTY0004")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y]', 'en')", "XPST0017")]                 // only arity 2 and 5
    public void FormatDateErrors(string expr, string code) => Assert.Equal(code, Code(expr));

    [Fact]
    public void FormatDateAcceptsKnownCalendarsAndUnknownNamespacedOnes()
    {
        Assert.Equal("05", V("format-date(xs:date('2006-03-05'), '[D01]', 'en', 'Q{}ISO', ())"));
        Assert.StartsWith("[Calendar: AD]", V("format-date(xs:date('2006-03-05'), '[D01]', 'en', 'Q{urn:cal}CB', ())"));
    }

    [Theory]
    [InlineData("parse-ietf-date('Wed, 20 Aug 2014 19:36:01 GMT')", "2014-08-20T19:36:01Z")]
    [InlineData("parse-ietf-date('  Wed 20 Aug 2014 19:36:01 GMT   ')", "2014-08-20T19:36:01Z")]
    [InlineData("parse-ietf-date('Wednesday, 20-Aug-14 19:36:01.25 EST')", "1914-08-20T19:36:01.25-05:00")]
    [InlineData("parse-ietf-date('20 aug 2014 19:36 +0530')", "2014-08-20T19:36:00+05:30")]
    [InlineData("parse-ietf-date('Aug 20 19:36:01 UTC 1999')", "1999-08-20T19:36:01Z")]
    [InlineData("parse-ietf-date('Aug 20 19:36:01 2014')", "2014-08-20T19:36:01Z")]
    [InlineData("parse-ietf-date('20 Aug 2014 24:00:00')", "2014-08-21T00:00:00Z")]
    [InlineData("parse-ietf-date('20 Aug 2014 19:36:01 +01:00 (GMT)') => string()", "2014-08-20T19:36:01+01:00")]
    [InlineData("parse-ietf-date(()) => empty()", "true")]
    public void ParseIetfDate(string expr, string expected) => Assert.Equal(expected, V(expr));

    [Theory]
    [InlineData("parse-ietf-date('')")]
    [InlineData("parse-ietf-date('31 Feb 2014 10:00 GMT')")]
    [InlineData("parse-ietf-date('20 Aug 2014 25:00 GMT')")]
    [InlineData("parse-ietf-date('20 Aug 2014 10:00 XYZ')")]
    [InlineData("parse-ietf-date('Wed,20 Aug 2014 10:00')")]
    public void ParseIetfDateErrors(string expr) => Assert.Equal("FORG0010", Code(expr));

    [Theory]
    [InlineData("format-integer(1, '1')")]
    [InlineData("format-number(1, '0')")]
    [InlineData("format-date(xs:date('2024-03-05'), '[Y]')")]
    [InlineData("format-dateTime(xs:dateTime('2024-03-05T10:00:00'), '[Y]')")]
    [InlineData("format-time(xs:time('10:00:00'), '[H]')")]
    [InlineData("parse-ietf-date('Wed, 20 Aug 2014 19:36:01 GMT')")]
    public void NotAvailableInXPath20(string expr) => Assert.Equal("XPST0017", Code(expr, XPathLanguageVersion.XPath20));

    [Theory]
    [InlineData("parse-ietf-date('Wed, 20 Aug 2014 19:36:01 GMT')")]
    public void ParseIetfDateIsNew31(string expr) => Assert.Equal("XPST0017", Code(expr, XPathLanguageVersion.XPath30));

    [Fact]
    public void FormatFunctionsAreAvailableInXPath30() =>
        Assert.Equal("5", X.Str(Run("format-number(5, '0')", XPathLanguageVersion.XPath30)));
}
