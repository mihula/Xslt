namespace Xslt.Transform.Tests.Formatting;

public class DateFormatTests
{
    private const string Xs = "xmlns:xs='http://www.w3.org/2001/XMLSchema'";

    private static readonly XsltCompilerOptions V20 = new() { ProcessorVersion = XsltProcessorVersion.Xslt20 };   // S4a: these tests pin the XSLT 2.0 formatting path
    private static string Run(string call) => T.Out(T.Sheet($"<xsl:template match='/'><xsl:value-of select=\"{call}\"/></xsl:template>", Xs), options: V20);

    private static string? Code(string call) => T.Code(T.Sheet($"<xsl:template match='/'><xsl:value-of select=\"{call}\"/></xsl:template>", Xs), options: V20);

    private const string Dt = "xs:dateTime('2003-09-07T14:05:09.456+05:30')";

    [Theory]
    [InlineData("[Y]-[M01]-[D01]", "2003-09-07")]
    [InlineData("[D]/[M]/[Y01]", "7/9/03")]
    [InlineData("[Y0001]", "2003")]
    [InlineData("[Y,2-2]", "03")]
    [InlineData("[Y,6]", "002003")]
    [InlineData("[M1]/[D1]", "9/7")]
    [InlineData("[MI]", "IX")]
    [InlineData("[Mi]", "ix")]
    [InlineData("[Ma]", "i")]
    [InlineData("[D1o]", "7th")]
    [InlineData("[Dw]", "seven")]
    [InlineData("[Dwo]", "seventh")]
    [InlineData("[DWw]", "Seven")]
    [InlineData("[MNn]", "September")]
    [InlineData("[MN]", "SEPTEMBER")]
    [InlineData("[Mn]", "september")]
    [InlineData("[MNn,3-3]", "Sep")]
    [InlineData("[MNn,3-4]", "Sept")]
    [InlineData("[MNn,12-12]", "September   ")]
    [InlineData("[FNn]", "Sunday")]
    [InlineData("[Fn,3-3]", "sun")]
    [InlineData("[F1]", "7")]
    [InlineData("[d]", "250")]
    [InlineData("[d001]", "250")]
    [InlineData("[W]", "36")]
    [InlineData("[w]", "1")]
    [InlineData("[H01]:[m01]:[s01]", "14:05:09")]
    [InlineData("[H]:[m]:[s]", "14:05:09")]
    [InlineData("[h]:[m01] [PN]", "2:05 PM")]
    [InlineData("[h]:[m01] [Pn]", "2:05 pm")]
    [InlineData("[h][PNn,3-3]", "2Pm")]
    [InlineData("[h][PN,1-1]", "2P")]
    [InlineData("[h][Pn,2-2]", "2pm")]
    [InlineData("[h]:[m01] [PNn]", "2:05 Pm")]
    [InlineData("[f]", "456")]
    [InlineData("[f01]", "46")]
    [InlineData("[f,1-1]", "5")]
    [InlineData("[f001]", "456")]
    [InlineData("[f0001]", "4560")]
    [InlineData("[Z]", "+05:30")]
    [InlineData("[Z0]", "+5:30")]
    [InlineData("[Z01]", "+05:30")]
    [InlineData("[Z0:00]", "+5:30")]
    [InlineData("[Z00:00]", "+05:30")]
    [InlineData("[Z0000]", "+0530")]
    [InlineData("[ZZ]", "+05:30")]
    [InlineData("[z]", "GMT+05:30")]
    [InlineData("[z,6-6]", "GMT+05:30")]
    [InlineData("[C]", "AD")]
    [InlineData("[E]", "AD")]
    [InlineData("[[literal]]", "[literal]")]
    [InlineData("plain text", "plain text")]
    [InlineData("[ Y 0001 ]", "2003")]
    [InlineData("", "")]
    public void DateTimePictures(string picture, string expected) =>
        Assert.Equal(expected, Run($"format-dateTime({Dt}, '{picture}')"));

    [Theory]
    [InlineData("-10", "[Z]", "-10:00")]
    [InlineData("-5", "[Z0]", "-5")]
    [InlineData("0", "[Z0]", "+0")]
    [InlineData("0", "[Z00:00t]", "Z")]
    [InlineData("5", "[Z00:00t]", "+05:00")]
    [InlineData("-5", "[ZZ]", "R")]
    [InlineData("-10", "[ZZ]", "W")]
    [InlineData("0", "[ZZ]", "Z")]
    [InlineData("1", "[ZZ]", "A")]
    [InlineData("12", "[ZZ]", "M")]
    [InlineData("0", "[z]", "GMT+00:00")]
    [InlineData("-5", "[z]", "GMT-05:00")]
    [InlineData("13", "[Z0000]", "+1300")]
    public void Timezones(string hours, string picture, string expected) =>
        Assert.Equal(expected, Run($"format-time(xs:time('12:00:00{Offset(hours)}'), '{picture}')"));

    private static string Offset(string hours) => (hours.StartsWith('-') ? "-" : "+") + hours.TrimStart('-').PadLeft(2, '0') + ":00";

    [Fact]
    public void NoTimezoneIsIgnored() => Assert.Equal("12:00", Run("format-time(xs:time('12:00:00'), '[H]:[m][Z]')"));

    [Fact]
    public void MilitaryTimezoneWithoutOffsetIsJ() => Assert.Equal("J", Run("format-time(xs:time('12:00:00'), '[ZZ]')"));

    [Fact]
    public void DateAndTimeVariants()
    {
        Assert.Equal("2003 September 7", Run("format-date(xs:date('2003-09-07'), '[Y] [MNn] [D]')"));
        Assert.Equal("09:05", Run("format-time(xs:time('09:05:00'), '[H01]:[m01]')"));
    }

    [Fact]
    public void EmptyValueGivesEmptySequence() =>
        Assert.Equal("[]", Run("concat('[', string(format-date((), '[Y]')), ']')"));

    [Fact]
    public void FiveArgumentFormWithEmptyOptionalArguments() =>
        Assert.Equal("2003", Run("format-date(xs:date('2003-09-07'), '[Y]', (), (), ())"));

    [Fact]
    public void MidnightAndNoon() =>
        Assert.Equal("12 am 12 pm 1 pm", Run("concat(format-time(xs:time('00:30:00'), '[h] [Pn]'), ' ', format-time(xs:time('12:30:00'), '[h] [Pn]'), ' ', format-time(xs:time('13:30:00'), '[h] [Pn]'))"));

    [Theory]
    [InlineData("2003-12-28", "52")]
    [InlineData("2003-12-29", "1")]
    [InlineData("2005-01-01", "53")]
    [InlineData("2005-01-03", "1")]
    [InlineData("2004-12-31", "53")]
    public void IsoWeekOfYear(string date, string week) => Assert.Equal(week, Run($"format-date(xs:date('{date}'), '[W]')"));

    [Theory]
    [InlineData("2005-12-04", "1")]
    [InlineData("2005-12-07", "2")]
    [InlineData("2005-12-31", "5")]
    [InlineData("2006-01-01", "5")]
    [InlineData("2006-01-02", "1")]
    [InlineData("2006-01-30", "5")]
    [InlineData("2006-02-01", "1")]
    public void WeekInMonth(string date, string week) => Assert.Equal(week, Run($"format-date(xs:date('{date}'), '[w]')"));

    [Theory]
    [InlineData("2003-12-01", "1")]
    [InlineData("2003-12-07", "7")]
    [InlineData("2004-02-29", "7")]
    public void DayOfWeekIsMondayBased(string date, string dow) => Assert.Equal(dow, Run($"format-date(xs:date('{date}'), '[F1]')"));

    [Fact]
    public void NegativeYearUsesAbsoluteValueAndEra() =>
        Assert.Equal("55BC 1990AD", Run("concat(format-date(xs:date('-0055-03-01'), '[Y][EN]'), ' ', format-date(xs:date('1990-03-01'), '[Y][EN]'))"));

    [Fact]
    public void UnicodeDigitFamiliesInPresentationModifiers() =>
        Assert.Equal("(๒๐๐๓-๐๙-๐๗)",
            Run("format-date(xs:date('2003-09-07'), '([Y๐๐๐๑]-[M๐๑]-[D๐๑])')"));

    // ---------------------------------------------------------------- language and calendar

    [Fact]
    public void EnglishLanguageTagsAreAccepted() => Assert.Equal("March", Run("format-date(xs:date('2003-03-01'), '[MNn]', 'en-GB', (), ())"));

    [Fact]
    public void UnsupportedLanguageFallsBackToEnglishAndSaysSo() =>
        Assert.Equal("[Language: en]March", Run("format-date(xs:date('2003-03-01'), '[MNn]', 'xib', (), ())"));

    [Fact]
    public void UnsupportedCalendarFallsBackToAdAndSaysSo() =>
        Assert.Equal("[Calendar: AD]03", Run("format-date(xs:date('2003-03-01'), '[M01]', 'en', 'CB', ())"));

    [Fact]
    public void IsoCalendarIsSupported() => Assert.Equal("01 1 AD", Run("concat(format-date(xs:date('2003-12-01'), '[F01]', (), 'ISO', ()), ' ', format-date(xs:date('2003-12-01'), '[F1]'), ' ', format-date(xs:date('2003-12-01'), '[C]', (), 'AD', ()))"));

    [Fact]
    public void IsoCalendarHasAYearZero() => Assert.Equal("0000", Run("format-date(xs:date('-0001-03-01'), '[Y0001]', (), 'ISO', ())"));

    [Theory]
    [InlineData("'not a calendar!'")]
    [InlineData("'1x'")]
    public void InvalidCalendarIsAnError(string calendar) => Assert.Equal("XTDE1340", Code($"format-date(xs:date('2003-03-01'), '[Y]', (), {calendar}, ())"));

    // ---------------------------------------------------------------- errors

    [Theory]
    [InlineData("[Y")]
    [InlineData("Y]")]
    [InlineData("[]")]
    [InlineData("[bla]")]
    [InlineData("[Y,0]")]
    [InlineData("[Y,3-2]")]
    [InlineData("[Y,x]")]
    [InlineData("[Y,1-2-3]")]
    [InlineData("[Y[M]]")]
    public void BadPictureIsXtde1340(string picture) => Assert.Equal("XTDE1340", Code($"format-date(xs:date('2003-03-01'), '{picture}')"));

    [Theory]
    [InlineData("format-time(xs:time('12:00:00'), '[Y]')")]
    [InlineData("format-time(xs:time('12:00:00'), '[M]')")]
    [InlineData("format-time(xs:time('12:00:00'), '[D]')")]
    [InlineData("format-time(xs:time('12:00:00'), '[F]')")]
    [InlineData("format-time(xs:time('12:00:00'), '[E]')")]
    [InlineData("format-date(xs:date('2003-03-01'), '[H]')")]
    [InlineData("format-date(xs:date('2003-03-01'), '[m]')")]
    [InlineData("format-date(xs:date('2003-03-01'), '[s]')")]
    [InlineData("format-date(xs:date('2003-03-01'), '[f]')")]
    [InlineData("format-date(xs:date('2003-03-01'), '[P]')")]
    public void ComponentNotAvailableIsXtde1350(string call) => Assert.Equal("XTDE1350", Code(call));

    [Fact]
    public void WrongValueTypeIsATypeError() => Assert.Equal("XPTY0004", Code("format-date(xs:time('12:00:00'), '[Y]')"));
}
