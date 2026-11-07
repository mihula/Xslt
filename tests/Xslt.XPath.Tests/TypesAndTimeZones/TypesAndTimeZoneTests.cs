using Xslt.XPath.Tests.Functions31;

namespace Xslt.XPath.Tests.TypesAndTimeZones;

/// <summary>XSD 1.1 types at XPath 3.1, list-type casts, Olson time zones, numeric collation substring matching.</summary>
public class TypesAndTimeZoneTests
{
    private static string S(string x) => F31.S(x);
    private static string Code(string x) => F31.Code(x);

    [Theory]
    [InlineData("xs:dateTimeStamp('2011-07-28T12:34:56-08:00')", "2011-07-28T12:34:56-08:00")]
    [InlineData("xs:dateTimeStamp(xs:date('2011-07-28+01:00'))", "2011-07-28T00:00:00+01:00")]
    [InlineData("count(xs:dateTimeStamp(()))", "0")]
    [InlineData("xs:dateTime('2011-07-28T12:34:56Z') instance of xs:dateTimeStamp", "true")]
    [InlineData("xs:dateTime('2011-07-28T12:34:56') instance of xs:dateTimeStamp", "false")]
    [InlineData("'2011-07-28T12:34:56' castable as xs:dateTimeStamp", "false")]
    public void DateTimeStamp(string x, string expected) => Assert.Equal(expected, S(x));

    [Theory]
    [InlineData("xs:dateTimeStamp('2011-07-28T12:34:56')")]
    [InlineData("xs:error(1)")]
    [InlineData("1 cast as xs:error")]
    public void NoValueCases(string x) => Assert.Equal("FORG0001", Code(x));

    [Theory]
    [InlineData("count(xs:error(()))", "0")]
    [InlineData("xs:error#1 instance of function(xs:anyAtomicType?) as empty-sequence()", "true")]
    [InlineData("(() castable as xs:error?)", "true")]
    [InlineData("(() castable as xs:error)", "false")]
    [InlineData("1 instance of xs:error", "false")]
    public void ErrorType(string x, string expected) => Assert.Equal(expected, S(x));

    [Theory]
    [InlineData("'a b c' castable as xs:NMTOKENS", "true")]
    [InlineData("'' castable as xs:NMTOKENS", "false")]
    [InlineData("count('a b c' cast as xs:NMTOKENS)", "3")]
    [InlineData("count('x y' cast as xs:IDREFS)", "2")]
    public void ListTypeCasts(string x, string expected) => Assert.Equal(expected, S(x));

    [Theory]
    [InlineData("format-dateTime(xs:dateTime('2015-02-15T12:00:00Z'), '[H01]:[m01] [Z]', 'en', (), 'America/New_York')", "07:00 -05:00")]
    [InlineData("format-dateTime(xs:dateTime('2015-08-15T12:00:00Z'), '[H01]:[m01] [ZN]', 'en', (), 'America/New_York')", "08:00 EDT")]
    [InlineData("format-dateTime(xs:dateTime('2015-08-15T12:00:00Z'), '[H01]:[m01] [ZN]', 'en', (), 'Europe/Paris')", "14:00 CEST")]
    public void OlsonPlace(string x, string expected) => Assert.Equal(expected, S(x));

    [Theory]
    [InlineData("contains('Chapter-001', 'Chapter-1', 'http://www.w3.org/2013/collation/UCA?numeric=yes')", "true")]
    [InlineData("contains('Chapter-100', 'Chapter-10', 'http://www.w3.org/2013/collation/UCA?numeric=yes')", "false")]
    [InlineData("compare('database', 'Database', 'http://www.w3.org/2013/collation/UCA?lang=en;strength=tertiary;caseFirst=upper')", "1")]
    public void Collations(string x, string expected) => Assert.Equal(expected, S(x));

    [Fact]
    public void JsonToXmlValidateMustBeBoolean() => Assert.Equal("XPTY0004", Code("json-to-xml('[1]', map{'validate': 'EMCA-262'})"));

    [Fact]
    public void YearsBeyond2Pow32AreFODT0001() => Assert.Equal("FODT0001", Code("xs:date('4294967297-01-02')"));
}
