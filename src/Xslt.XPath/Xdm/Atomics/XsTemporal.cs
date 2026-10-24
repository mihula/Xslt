using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Xslt.XPath.Xdm;

/// <summary>Common base of xs:dateTime, xs:time and the xs:gXxx types (xs:date is <see cref="XsDate"/>).</summary>
public abstract class XsTemporal : ItemBase, IAtomicValue
{
    private string? _text;

    /// <summary>Timezone offset from UTC in minutes, or null when the value has no timezone.</summary>
    public int? TimezoneMinutes { get; }
    public bool HasTimezone => TimezoneMinutes.HasValue;
    public abstract XsType Type { get; }

    private protected XsTemporal(int? tz)
    {
        DtLex.CheckTz(tz);
        TimezoneMinutes = tz;
    }

    protected abstract void Format(StringBuilder sb);

    public override string StringValue
    {
        get
        {
            if (_text != null) return _text;
            var sb = new StringBuilder(32);
            Format(sb);
            DtLex.AppendTz(sb, TimezoneMinutes);
            return _text = sb.ToString();
        }
    }

    public override string ToString() => StringValue;
    public override bool Equals(object? obj) => obj is XsTemporal t && t.Type == Type && t.StringValue == StringValue;
    public override int GetHashCode() => StringValue.GetHashCode();
}

/// <summary>xs:dateTime: proleptic Gregorian, year 0 = 1 BCE, decimal seconds, optional timezone.</summary>
public sealed class XsDateTime : XsTemporal
{
    public long Year { get; }
    public int Month { get; }
    public int Day { get; }
    public int Hour { get; }
    public int Minute { get; }
    /// <summary>Seconds including the fraction (0 &lt;= value &lt; 60).</summary>
    public decimal Second { get; }

    public XsDateTime(long year, int month, int day, int hour, int minute, decimal second, int? tz = null) : base(tz)
    {
        DtLex.CheckYear(year);
        if (month < 1 || month > 12 || day < 1 || day > XsDate.DaysInMonth(year, month)
            || hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second >= 60)
            throw new XPathDynamicException("FORG0001", "Invalid xs:dateTime component");
        Year = year; Month = month; Day = day; Hour = hour; Minute = minute; Second = second;
    }

    public override XsType Type => XsType.DateTime;

    /// <summary>Whole days since 1970-01-01 of the local date.</summary>
    public long LocalDays => XsDate.DaysFromCivil(Year, Month, Day);
    /// <summary>Seconds since local midnight.</summary>
    public decimal SecondsOfDay => Hour * 3600m + Minute * 60m + Second;

    public static XsDateTime FromLocal(long days, decimal secondsOfDay, int? tz)
    {
        // normalise secondsOfDay into [0, 86400)
        decimal carry = Math.Floor(secondsOfDay / 86400m);
        if (carry != 0) { days = checked(days + (long)carry); secondsOfDay -= carry * 86400m; }
        XsDate.CivilFromDays(days, out long y, out int m, out int d);
        int h = (int)(secondsOfDay / 3600m);
        secondsOfDay -= h * 3600m;
        int mi = (int)(secondsOfDay / 60m);
        return new XsDateTime(y, m, d, h, mi, secondsOfDay - mi * 60m, tz);
    }

    /// <summary>Adds seconds to the local time, keeping the timezone.</summary>
    public XsDateTime AddSeconds(decimal seconds)
    {
        try { return FromLocal(LocalDays, SecondsOfDay + seconds, TimezoneMinutes); }
        catch (OverflowException) { throw new XPathDynamicException("FODT0001", "xs:dateTime overflow"); }
    }

    /// <summary>Adds months (XML Schema Appendix E: the day is clamped to the length of the target month).</summary>
    public XsDateTime AddMonths(long months)
    {
        try
        {
            long total = checked(Year * 12 + (Month - 1) + months);
            long y = DtLex.FloorDiv(total, 12);
            int m = (int)(total - y * 12) + 1;
            DtLex.CheckYear(y);
            return new XsDateTime(y, m, Math.Min(Day, XsDate.DaysInMonth(y, m)), Hour, Minute, Second, TimezoneMinutes);
        }
        catch (OverflowException) { throw new XPathDynamicException("FODT0001", "xs:dateTime overflow"); }
    }

    public XsDateTime WithTimezone(int? tz) => new(Year, Month, Day, Hour, Minute, Second, tz);

    protected override void Format(StringBuilder sb)
    {
        DtLex.AppendYear(sb, Year);
        sb.Append('-'); DtLex.Append2(sb, Month);
        sb.Append('-'); DtLex.Append2(sb, Day);
        sb.Append('T'); DtLex.Append2(sb, Hour);
        sb.Append(':'); DtLex.Append2(sb, Minute);
        sb.Append(':'); DtLex.AppendSeconds(sb, Second);
    }

    public static XsDateTime Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        long y = DtLex.Year(s, ref i, "xs:dateTime", s);
        if (!DtLex.Expect(s, ref i, '-') || !DtLex.Digits(s, ref i, 2, out int mo) || !DtLex.Expect(s, ref i, '-')
            || !DtLex.Digits(s, ref i, 2, out int d) || !DtLex.Expect(s, ref i, 'T'))
            throw DtLex.Bad("xs:dateTime", s);
        DtLex.Time(s, ref i, "xs:dateTime", s, out int h, out int mi, out decimal sec);
        int? tz = DtLex.Timezone(s, i, "xs:dateTime", s);
        if (mo < 1 || mo > 12 || d < 1 || d > XsDate.DaysInMonth(y, mo)) throw DtLex.Bad("xs:dateTime", s, "day or month out of range");
        if (h == 24)
        {
            var dt = new XsDateTime(y, mo, d, 0, 0, 0, tz);
            return dt.AddSeconds(86400m);
        }
        return new XsDateTime(y, mo, d, h, mi, sec, tz);
    }

    public static bool TryParse(string? text, [NotNullWhen(true)] out XsDateTime? result)
    {
        result = null;
        if (text == null) return false;
        try { result = Parse(text); return true; } catch (XPathDynamicException) { return false; }
    }
}

/// <summary>xs:time.</summary>
public sealed class XsTime : XsTemporal
{
    public int Hour { get; }
    public int Minute { get; }
    public decimal Second { get; }

    public XsTime(int hour, int minute, decimal second, int? tz = null) : base(tz)
    {
        if (hour < 0 || hour > 23 || minute < 0 || minute > 59 || second < 0 || second >= 60)
            throw new XPathDynamicException("FORG0001", "Invalid xs:time component");
        Hour = hour; Minute = minute; Second = second;
    }

    public override XsType Type => XsType.Time;
    public decimal SecondsOfDay => Hour * 3600m + Minute * 60m + Second;

    /// <summary>Time from seconds since midnight, wrapping modulo 24 hours.</summary>
    public static XsTime FromSeconds(decimal secondsOfDay, int? tz)
    {
        secondsOfDay -= Math.Floor(secondsOfDay / 86400m) * 86400m;
        int h = (int)(secondsOfDay / 3600m);
        secondsOfDay -= h * 3600m;
        int mi = (int)(secondsOfDay / 60m);
        return new XsTime(h, mi, secondsOfDay - mi * 60m, tz);
    }

    protected override void Format(StringBuilder sb)
    {
        DtLex.Append2(sb, Hour);
        sb.Append(':'); DtLex.Append2(sb, Minute);
        sb.Append(':'); DtLex.AppendSeconds(sb, Second);
    }

    public static XsTime Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        DtLex.Time(s, ref i, "xs:time", s, out int h, out int mi, out decimal sec);
        int? tz = DtLex.Timezone(s, i, "xs:time", s);
        return new XsTime(h == 24 ? 0 : h, mi, sec, tz);
    }
}

/// <summary>xs:gYearMonth.</summary>
public sealed class XsGYearMonth : XsTemporal
{
    public long Year { get; }
    public int Month { get; }
    public XsGYearMonth(long year, int month, int? tz = null) : base(tz)
    {
        DtLex.CheckYear(year);
        if (month < 1 || month > 12) throw new XPathDynamicException("FORG0001", "Invalid xs:gYearMonth");
        Year = year; Month = month;
    }
    public override XsType Type => XsType.GYearMonth;
    protected override void Format(StringBuilder sb) { DtLex.AppendYear(sb, Year); sb.Append('-'); DtLex.Append2(sb, Month); }

    public static XsGYearMonth Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        long y = DtLex.Year(s, ref i, "xs:gYearMonth", s, deferRange: true);
        if (!DtLex.Expect(s, ref i, '-') || !DtLex.Digits(s, ref i, 2, out int mo) || mo < 1 || mo > 12) throw DtLex.Bad("xs:gYearMonth", s);
        return new XsGYearMonth(y, mo, DtLex.Timezone(s, i, "xs:gYearMonth", s));
    }
}

/// <summary>xs:gYear.</summary>
public sealed class XsGYear : XsTemporal
{
    public long Year { get; }
    public XsGYear(long year, int? tz = null) : base(tz) { DtLex.CheckYear(year); Year = year; }
    public override XsType Type => XsType.GYear;
    protected override void Format(StringBuilder sb) => DtLex.AppendYear(sb, Year);

    public static XsGYear Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        long y = DtLex.Year(s, ref i, "xs:gYear", s, deferRange: true);
        return new XsGYear(y, DtLex.Timezone(s, i, "xs:gYear", s));
    }
}

/// <summary>xs:gMonthDay.</summary>
public sealed class XsGMonthDay : XsTemporal
{
    public int Month { get; }
    public int Day { get; }
    public XsGMonthDay(int month, int day, int? tz = null) : base(tz)
    {
        if (month < 1 || month > 12 || day < 1 || day > XsDate.DaysInMonth(2000, month))
            throw new XPathDynamicException("FORG0001", "Invalid xs:gMonthDay");
        Month = month; Day = day;
    }
    public override XsType Type => XsType.GMonthDay;
    protected override void Format(StringBuilder sb) { sb.Append("--"); DtLex.Append2(sb, Month); sb.Append('-'); DtLex.Append2(sb, Day); }

    public static XsGMonthDay Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        if (!DtLex.Expect(s, ref i, '-') || !DtLex.Expect(s, ref i, '-') || !DtLex.Digits(s, ref i, 2, out int mo)
            || !DtLex.Expect(s, ref i, '-') || !DtLex.Digits(s, ref i, 2, out int d)
            || mo < 1 || mo > 12 || d < 1 || d > XsDate.DaysInMonth(2000, mo))
            throw DtLex.Bad("xs:gMonthDay", s);
        return new XsGMonthDay(mo, d, DtLex.Timezone(s, i, "xs:gMonthDay", s));
    }
}

/// <summary>xs:gDay.</summary>
public sealed class XsGDay : XsTemporal
{
    public int Day { get; }
    public XsGDay(int day, int? tz = null) : base(tz)
    {
        if (day < 1 || day > 31) throw new XPathDynamicException("FORG0001", "Invalid xs:gDay");
        Day = day;
    }
    public override XsType Type => XsType.GDay;
    protected override void Format(StringBuilder sb) { sb.Append("---"); DtLex.Append2(sb, Day); }

    public static XsGDay Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        if (!DtLex.Expect(s, ref i, '-') || !DtLex.Expect(s, ref i, '-') || !DtLex.Expect(s, ref i, '-')
            || !DtLex.Digits(s, ref i, 2, out int d) || d < 1 || d > 31)
            throw DtLex.Bad("xs:gDay", s);
        return new XsGDay(d, DtLex.Timezone(s, i, "xs:gDay", s));
    }
}

/// <summary>xs:gMonth.</summary>
public sealed class XsGMonth : XsTemporal
{
    public int Month { get; }
    public XsGMonth(int month, int? tz = null) : base(tz)
    {
        if (month < 1 || month > 12) throw new XPathDynamicException("FORG0001", "Invalid xs:gMonth");
        Month = month;
    }
    public override XsType Type => XsType.GMonth;
    protected override void Format(StringBuilder sb) { sb.Append("--"); DtLex.Append2(sb, Month); }

    public static XsGMonth Parse(string text)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        if (!DtLex.Expect(s, ref i, '-') || !DtLex.Expect(s, ref i, '-')
            || !DtLex.Digits(s, ref i, 2, out int mo) || mo < 1 || mo > 12)
            throw DtLex.Bad("xs:gMonth", s);
        return new XsGMonth(mo, DtLex.Timezone(s, i, "xs:gMonth", s));
    }
}
