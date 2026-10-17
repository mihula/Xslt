using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Tests.Xdm;

public class XsDateTests
{
    private static XsDate D(string s) => XsDate.Parse(s);
    private static string Code(Action a) => Assert.Throws<XPathDynamicException>(a).ErrorCode;

    [Theory]
    [InlineData("2024-02-29", "2024-02-29")]
    [InlineData("2000-02-29", "2000-02-29")]
    [InlineData("1999-12-31", "1999-12-31")]
    [InlineData("0001-01-01", "0001-01-01")]
    [InlineData("0000-01-01", "0000-01-01")]
    [InlineData("-0001-12-31", "-0001-12-31")]
    [InlineData("-12345-06-07", "-12345-06-07")]
    [InlineData("12345-06-07", "12345-06-07")]
    [InlineData("2020-05-05Z", "2020-05-05Z")]
    [InlineData("2020-05-05+00:00", "2020-05-05Z")]
    [InlineData("2020-05-05-00:00", "2020-05-05Z")]
    [InlineData("2020-05-05+05:30", "2020-05-05+05:30")]
    [InlineData("2020-05-05-14:00", "2020-05-05-14:00")]
    [InlineData("2020-05-05+14:00", "2020-05-05+14:00")]
    [InlineData("  2020-05-05  ", "2020-05-05")]
    public void Parse_Canonical(string input, string canonical)
    {
        var d = D(input);
        Assert.Equal(canonical, d.StringValue);
        Assert.Equal(d, D(d.StringValue)); // round trip
        Assert.Equal(XsType.Date, d.Type);
    }

    [Fact]
    public void Components_AreExposed()
    {
        var d = D("-0044-03-15+02:00");
        Assert.Equal(-44, d.Year);
        Assert.Equal(3, d.Month);
        Assert.Equal(15, d.Day);
        Assert.Equal(120, d.TimezoneMinutes);
        Assert.True(D("2020-01-01Z").HasTimezone);
        Assert.False(D("2020-01-01").HasTimezone);
    }

    [Theory]
    [InlineData("1900-02-29")]
    [InlineData("2023-02-29")]
    [InlineData("2100-02-29")]
    [InlineData("2024-04-31")]
    [InlineData("2024-13-01")]
    [InlineData("2024-00-10")]
    [InlineData("2024-01-00")]
    [InlineData("2024-01-32")]
    public void InvalidCalendarValues_Forg0001(string s)
    {
        Assert.Equal("FORG0001", Code(() => XsDate.Parse(s)));
        Assert.False(XsDate.TryParse(s, out _));
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("2024-1-01")]
    [InlineData("24-01-01")]
    [InlineData("02024-01-01")]
    [InlineData("2024-01-01T00:00:00")]
    [InlineData("2024-01-01+5:00")]
    [InlineData("2024-01-01+14:01")]
    [InlineData("2024-01-01+15:00")]
    [InlineData("2024-01-01+05:60")]
    [InlineData("2024-01-01z")]
    [InlineData("+2024-01-01")]
    [InlineData("2024/01/01")]
    [InlineData("2024-01-01ZZ")]
    public void InvalidLexical_Forg0001(string s)
    {
        Assert.Equal("FORG0001", Code(() => XsDate.Parse(s)));
    }

    [Theory]
    [InlineData(1900, false)]
    [InlineData(2000, true)]
    [InlineData(2024, true)]
    [InlineData(2023, false)]
    [InlineData(0, true)]
    [InlineData(-4, true)]
    [InlineData(-100, false)]
    [InlineData(-400, true)]
    public void LeapYears(long year, bool leap)
    {
        Assert.Equal(leap, XsDate.IsLeapYear(year));
        Assert.Equal(leap ? 29 : 28, XsDate.DaysInMonth(year, 2));
    }

    [Fact]
    public void Constructor_Validates()
    {
        Assert.Equal("FORG0001", Code(() => new XsDate(1900, 2, 29)));
        Assert.Equal("FORG0001", Code(() => new XsDate(2000, 1, 1, 841)));
        Assert.NotNull(new XsDate(2000, 2, 29));
    }

    [Fact]
    public void CivilDays_RoundTrip()
    {
        Assert.Equal(0, XsDate.DaysFromCivil(1970, 1, 1));
        Assert.Equal(-1, XsDate.DaysFromCivil(1969, 12, 31));
        foreach (long z in new long[] { -800000, -1, 0, 59, 11016, 19782, 900000 })
        {
            XsDate.CivilFromDays(z, out long y, out int m, out int d);
            Assert.Equal(z, XsDate.DaysFromCivil(y, m, d));
        }
    }

    [Fact]
    public void UtcMinutes_UsesImplicitTimezoneWhenMissing()
    {
        Assert.Equal(0, D("1970-01-01Z").ToUtcMinutes(123));
        Assert.Equal(-60, D("1970-01-01+01:00").ToUtcMinutes(0));
        Assert.Equal(-120, D("1970-01-01").ToUtcMinutes(120));
        Assert.Equal(D("1970-01-01Z").ToUtcMinutes(0) * TimeSpan.TicksPerMinute, D("1970-01-01Z").ToUtcTicks(0));
    }

    [Fact]
    public void AdjustToTimezone_MovesDateAcrossMidnight()
    {
        // 2020-01-01T00:00+05:00 = 2019-12-31T19:00Z -> date part 2019-12-31
        Assert.Equal("2019-12-31Z", D("2020-01-01+05:00").AdjustToTimezone(0).StringValue);
        Assert.Equal("2020-01-01+02:00", D("2020-01-01").AdjustToTimezone(120).StringValue);
        Assert.Equal("2020-01-01", D("2020-01-01Z").AdjustToTimezone(null).StringValue);
        Assert.Equal("2019-12-31-10:00", D("2020-01-01+14:00").AdjustToTimezone(-600).StringValue);
    }

    [Fact]
    public void NormalizeToUtc_Works()
    {
        Assert.Equal("2019-12-31Z", D("2020-01-01+05:00").NormalizeToUtc().StringValue);
        Assert.Equal("2020-01-01Z", D("2020-01-01").NormalizeToUtc().StringValue);
    }

    // ---------------------------------------------------------------- Atomics

    [Fact]
    public void Cast_StringAndUntypedToDate()
    {
        var d1 = (XsDate)Atomics.Cast(new XsString(" 2024-02-29 "), XsType.Date);
        Assert.Equal("2024-02-29", d1.StringValue);
        var d2 = (XsDate)Atomics.Cast(new XsUntypedAtomic("2000-12-31Z"), XsType.Date);
        Assert.Equal(2000, d2.Year);
        Assert.Same(d2, Atomics.Cast(d2, XsType.Date));
    }

    [Fact]
    public void Cast_DateToStringAndUntyped()
    {
        var d = D("2024-02-29+01:00");
        Assert.Equal("2024-02-29+01:00", ((XsString)Atomics.Cast(d, XsType.String)).Value);
        Assert.IsType<XsUntypedAtomic>(Atomics.Cast(d, XsType.UntypedAtomic));
    }

    [Fact]
    public void Cast_InvalidAndWrongSource()
    {
        Assert.Equal("FORG0001", Code(() => Atomics.Cast(new XsString("1900-02-29"), XsType.Date)));
        Assert.Equal("XPTY0004", Code(() => Atomics.Cast(XsInteger.Of(1), XsType.Date)));
        Assert.Equal("XPTY0004", Code(() => Atomics.Cast(D("2020-01-01"), XsType.Integer)));
        Assert.True(Atomics.IsCastable(new XsString("2020-01-01"), XsType.Date));
        Assert.False(Atomics.IsCastable(new XsString("nope"), XsType.Date));
    }

    [Fact]
    public void ValueCompare_SameTimezone()
    {
        var a = D("2020-01-01Z"); var b = D("2020-01-02Z");
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, a, b));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLe, a, a));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValGt, b, a));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValGe, b, b));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValNe, a, b));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, a, D("2020-01-01+00:00")));
    }

    [Fact]
    public void ValueCompare_AcrossTimezones()
    {
        // 2020-01-01+05:00 starts at 2019-12-31T19:00Z, earlier than 2020-01-01Z.
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, D("2020-01-01+05:00"), D("2020-01-01Z")));
        // 2020-01-01-05:00 starts at 05:00Z, later.
        Assert.True(Atomics.ValueCompare(BinaryOp.ValGt, D("2020-01-01-05:00"), D("2020-01-01Z")));
        // Same instant: 2020-01-02+24h? 2020-01-01-14:00 = 14:00Z on Jan 1; 2020-01-02+10:00 = Jan 1 14:00Z
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, D("2020-01-01-14:00"), D("2020-01-02+10:00")));
    }

    [Fact]
    public void ValueCompare_ImplicitTimezoneDefaultsToUtc()
    {
        Assert.Equal(0, Atomics.ImplicitTimezoneMinutes);
        Assert.True(Atomics.ValueCompare(BinaryOp.ValEq, D("2020-01-01"), D("2020-01-01Z")));
        Assert.True(Atomics.ValueCompare(BinaryOp.ValLt, D("2020-01-01"), D("2020-01-01-01:00")));
    }

    [Fact]
    public void ValueCompare_Date_VsOtherTypes_Xpty0004()
    {
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValEq, D("2020-01-01"), XsInteger.Of(1))));
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValEq, D("2020-01-01"), new XsString("2020-01-01"))));
        Assert.Equal("XPTY0004", Code(() => Atomics.ValueCompare(BinaryOp.ValLt, XsBoolean.True, D("2020-01-01"))));
        Assert.Equal("XPTY0004", Code(() => Atomics.Compare(D("2020-01-01"), XsInteger.Of(1))));
    }

    [Fact]
    public void Compare_TotalOrder_SortsDates()
    {
        var list = new List<XsDate> { D("2021-01-01Z"), D("-0005-01-01Z"), D("2020-06-01Z"), D("2020-01-01+12:00") };
        list.Sort((x, y) => Atomics.Compare(x, y));
        Assert.Equal(["-0005-01-01Z", "2020-01-01+12:00", "2020-06-01Z", "2021-01-01Z"], list.Select(x => x.StringValue));
    }

    [Fact]
    public void GeneralComparison_UntypedVsDate_CastsToDate()
    {
        var u = new XsUntypedAtomic("2020-01-01");
        Assert.True(Atomics.GeneralPair(BinaryOp.ValEq, u, D("2020-01-01Z")));
        Assert.Equal("FORG0001", Code(() => Atomics.GeneralPair(BinaryOp.ValEq, new XsUntypedAtomic("bad"), D("2020-01-01Z"))));
        Assert.True(Atomics.GeneralCompare(BinaryOp.GenLt, D("2020-01-01Z"), D("2020-01-02Z")));
    }

    [Fact]
    public void ToUtcTicks_Ordering_MatchesCompare()
    {
        var a = D("2020-01-01+05:00"); var b = D("2020-01-01Z");
        Assert.True(a.ToUtcTicks() < b.ToUtcTicks());
    }
}
