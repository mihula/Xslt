using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// xs:date. Proleptic Gregorian calendar; year 0 = 1 BCE (XML Schema 1.1 semantics, so "0000-01-01" is accepted).
/// Timezone is an optional offset in minutes (-840..840); null = no timezone.
/// </summary>
public sealed class XsDate : ItemBase, IAtomicValue, IEquatable<XsDate>
{
    /// <summary>Largest absolute year supported (keeps minute arithmetic inside long).</summary>
    public const long MaxAbsYear = 4_294_967_296;   // 2^32: larger years are FODT0001 (the W3C XSLT suite assumes no processor goes beyond)

    /// <summary>The year (may be negative or exceed four digits).</summary>
    public long Year { get; }
    /// <summary>The month (1 to 12).</summary>
    public int Month { get; }
    /// <summary>The day of the month.</summary>
    public int Day { get; }
    /// <summary>Timezone offset from UTC in minutes, or null when the value has no timezone.</summary>
    public int? TimezoneMinutes { get; }

    private string? _text;

    /// <summary>
    /// Creates an xs:date; <paramref name="timezoneMinutes"/> is the offset from UTC in minutes, or null for none. Throws <see cref="XPathDynamicException"/> (<c>FORG0001</c> or <c>FODT*</c>) for components out of range.
    /// </summary>
    /// <param name="year">The year; its absolute value must not exceed <see cref="MaxAbsYear"/>.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <param name="day">The day of the month, valid for the month and year.</param>
    /// <param name="timezoneMinutes">The offset from UTC in minutes (-840 to 840), or <c>null</c> for no timezone.</param>
    /// <exception cref="XPathDynamicException">The year is out of range (<c>FODT0001</c>), or the month, day or timezone is invalid (<c>FORG0001</c>).</exception>
    public XsDate(long year, int month, int day, int? timezoneMinutes = null)
    {
        if (year < -MaxAbsYear || year > MaxAbsYear)
            throw new XPathDynamicException("FODT0001", "Year out of supported range for xs:date");
        if (month < 1 || month > 12 || day < 1 || day > DaysInMonth(year, month))
            throw new XPathDynamicException("FORG0001", $"Invalid xs:date {year}-{month}-{day}");
        if (timezoneMinutes is int tz && (tz < -840 || tz > 840))
            throw new XPathDynamicException("FORG0001", "Timezone offset must be within -14:00..+14:00");
        Year = year; Month = month; Day = day; TimezoneMinutes = timezoneMinutes;
    }

    /// <inheritdoc/>
    public XsType Type => XsType.Date;
    /// <summary>True when the value has a timezone.</summary>
    public bool HasTimezone => TimezoneMinutes.HasValue;

    // ------------------------------------------------------------ calendar helpers

    /// <summary>True when the proleptic Gregorian year is a leap year.</summary>
    /// <param name="year">The year.</param>
    /// <returns><c>true</c> when the year is a leap year.</returns>
    public static bool IsLeapYear(long year) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

    /// <summary>The number of days in the month of the year.</summary>
    /// <param name="year">The year.</param>
    /// <param name="month">The month, 1 to 12.</param>
    /// <returns>The number of days; 31 for a month outside 1 to 12.</returns>
    public static int DaysInMonth(long year, int month) => month switch
    {
        2 => IsLeapYear(year) ? 29 : 28,
        4 or 6 or 9 or 11 => 30,
        _ => 31,
    };

    private static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q; }

    /// <summary>Days since 1970-01-01 (proleptic Gregorian, astronomical year numbering).</summary>
    /// <param name="y">The year.</param>
    /// <param name="m">The month, 1 to 12.</param>
    /// <param name="d">The day of the month.</param>
    /// <returns>The day count; negative before 1970-01-01.</returns>
    public static long DaysFromCivil(long y, int m, int d)
    {
        y -= m <= 2 ? 1 : 0;
        long era = FloorDiv(y, 400);
        long yoe = y - era * 400;
        long doy = (153 * (m + (m > 2 ? -3 : 9)) + 2) / 5 + d - 1;
        long doe = yoe * 365 + yoe / 4 - yoe / 100 + doy;
        return era * 146097 + doe - 719468;
    }

    /// <summary>Converts a day count since 1970-01-01 to year, month and day.</summary>
    /// <param name="z">The day count since 1970-01-01.</param>
    /// <param name="year">Receives the year.</param>
    /// <param name="month">Receives the month, 1 to 12.</param>
    /// <param name="day">Receives the day of the month.</param>
    public static void CivilFromDays(long z, out long year, out int month, out int day)
    {
        z += 719468;
        long era = FloorDiv(z, 146097);
        long doe = z - era * 146097;
        long yoe = (doe - doe / 1460 + doe / 36524 - doe / 146096) / 365;
        long y = yoe + era * 400;
        long doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
        long mp = (5 * doy + 2) / 153;
        day = (int)(doy - (153 * mp + 2) / 5 + 1);
        month = (int)(mp < 10 ? mp + 3 : mp - 9);
        year = y + (month <= 2 ? 1 : 0);
    }

    // ------------------------------------------------------------ instants

    /// <summary>
    /// Minutes since 1970-01-01T00:00:00Z of the start of this day, using <paramref name="implicitTimezoneMinutes"/>
    /// when the value has no timezone (F&amp;O 10.4 comparison semantics for xs:date).
    /// </summary>
    /// <param name="implicitTimezoneMinutes">The timezone offset in minutes used when the value has none.</param>
    /// <returns>The minute count; negative before the epoch.</returns>
    public long ToUtcMinutes(int implicitTimezoneMinutes) =>
        DaysFromCivil(Year, Month, Day) * 1440L - (TimezoneMinutes ?? implicitTimezoneMinutes);

    /// <summary>Same instant in .NET-style 100ns ticks (relative to 1970-01-01 UTC).</summary>
    /// <param name="implicitTimezoneMinutes">The timezone offset in minutes used when the value has none.</param>
    /// <returns>The tick count; negative before the epoch.</returns>
    public long ToUtcTicks(int implicitTimezoneMinutes) => ToUtcMinutes(implicitTimezoneMinutes) * TimeSpan.TicksPerMinute;

    /// <summary>Uses <see cref="Atomics.ImplicitTimezoneMinutes"/>.</summary>
    public long ToUtcTicks() => ToUtcTicks(Atomics.ImplicitTimezoneMinutes);

    /// <summary>
    /// Returns this date moved to another timezone (null removes it). For a value that has a timezone the instant
    /// "date T00:00:00 at tz" is converted and the date part of the result is taken (fn:adjust-date-to-timezone);
    /// a value without timezone simply gains the new one.
    /// </summary>
    /// <param name="newTimezoneMinutes">The new offset from UTC in minutes (-840 to 840), or <c>null</c> to remove the timezone.</param>
    /// <returns>The adjusted date.</returns>
    /// <exception cref="XPathDynamicException">The offset is out of range (<c>FODT0003</c>).</exception>
    public XsDate AdjustToTimezone(int? newTimezoneMinutes)
    {
        if (newTimezoneMinutes is int n && (n < -840 || n > 840))
            throw new XPathDynamicException("FODT0003", "Invalid timezone offset");
        if (TimezoneMinutes is not int old || newTimezoneMinutes is null)
            return new XsDate(Year, Month, Day, newTimezoneMinutes);
        long local = DaysFromCivil(Year, Month, Day) * 1440L - old + newTimezoneMinutes.Value;
        CivilFromDays(FloorDiv(local, 1440), out long y, out int m, out int d);
        return new XsDate(y, m, d, newTimezoneMinutes);
    }

    /// <summary>Normalizes to timezone Z (UTC); a value without timezone is first given the implicit timezone.</summary>
    /// <param name="implicitTimezoneMinutes">The timezone offset in minutes given to a value that has none.</param>
    /// <returns>The date in timezone Z.</returns>
    public XsDate NormalizeToUtc(int implicitTimezoneMinutes = 0) =>
        TimezoneMinutes is null ? new XsDate(Year, Month, Day, implicitTimezoneMinutes).AdjustToTimezone(0) : AdjustToTimezone(0);

    // ------------------------------------------------------------ parsing

    /// <summary>Parses the lexical form of xs:date; throws <see cref="XPathDynamicException"/> (<c>FORG0001</c> for a malformed lexical form, <c>FODT*</c> codes for values out of range) when the text is not valid.</summary>
    /// <param name="text">The lexical form; surrounding XML whitespace is ignored.</param>
    /// <returns>The parsed date.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">The text is not a valid xs:date (<c>FORG0001</c>, or a <c>FODT*</c> code for a year out of range).</exception>
    public static XsDate Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var r = TryParseCore(text.AsSpan(), out var date, out var error);
        if (!r) throw new XPathDynamicException(error!.Value.code, error.Value.message);
        return date!;
    }

    /// <summary>Parses the lexical form of xs:date; returns false instead of throwing when the text is not valid.</summary>
    /// <param name="text">The lexical form; surrounding XML whitespace is ignored.</param>
    /// <param name="result">Receives the date, or <c>null</c> when parsing fails.</param>
    /// <returns><c>true</c> when the text is a valid xs:date.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out XsDate? result)
    {
        if (text == null) { result = null; return false; }
        return TryParseCore(text.AsSpan(), out result, out _);
    }

    /// <summary>Parses the lexical form of xs:date; returns false instead of throwing when the text is not valid.</summary>
    /// <param name="text">The lexical form; surrounding XML whitespace is ignored.</param>
    /// <param name="result">Receives the date, or <c>null</c> when parsing fails.</param>
    /// <returns><c>true</c> when the text is a valid xs:date.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, [NotNullWhen(true)] out XsDate? result) =>
        TryParseCore(text, out result, out _);

    private static bool Fail(string message, out XsDate? result, out (string code, string message)? error, string code = "FORG0001")
    {
        result = null;
        error = (code, message);
        return false;
    }

    private static bool TryParseCore(ReadOnlySpan<char> s, out XsDate? result, out (string code, string message)? error)
    {
        error = null;
        // whitespace facet "collapse": trim XML whitespace.
        int a = 0, b = s.Length;
        while (a < b && IsWs(s[a])) a++;
        while (b > a && IsWs(s[b - 1])) b--;
        s = s.Slice(a, b - a);
        string shown = s.ToString();
        int i = 0;
        bool neg = false;
        if (i < s.Length && s[i] == '-') { neg = true; i++; }
        int ys = i;
        while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
        int ylen = i - ys;
        if (ylen < 4 || (ylen > 4 && s[ys] == '0'))
            return Fail($"Invalid xs:date \"{shown}\": bad year", out result, out error);
        if (ylen > 12)
            return Fail($"Year out of supported range in \"{shown}\"", out result, out error, "FODT0001");
        long year = long.Parse(s.Slice(ys, ylen), NumberStyles.None, CultureInfo.InvariantCulture);
        if (neg) year = -year;
        if (!Two(s, ref i, out int month) || !Two(s, ref i, out int day))
            return Fail($"Invalid xs:date \"{shown}\"", out result, out error);
        int? tz = null;
        if (i < s.Length)
        {
            if (s[i] == 'Z' && i + 1 == s.Length) tz = 0;
            else if ((s[i] == '+' || s[i] == '-') && s.Length - i == 6 && s[i + 3] == ':'
                     && IsDigit(s[i + 1]) && IsDigit(s[i + 2]) && IsDigit(s[i + 4]) && IsDigit(s[i + 5]))
            {
                int hh = (s[i + 1] - '0') * 10 + (s[i + 2] - '0');
                int mm = (s[i + 4] - '0') * 10 + (s[i + 5] - '0');
                if (mm > 59 || hh > 14 || (hh == 14 && mm != 0))
                    return Fail($"Invalid timezone in \"{shown}\"", out result, out error);
                tz = (hh * 60 + mm) * (s[i] == '-' ? -1 : 1);
            }
            else return Fail($"Invalid xs:date \"{shown}\": bad timezone", out result, out error);
        }
        if (month < 1 || month > 12 || day < 1 || day > DaysInMonth(year, month))
            return Fail($"Invalid xs:date \"{shown}\": day or month out of range", out result, out error);
        result = new XsDate(year, month, day, tz);
        return true;
    }

    // Parses "-DD" (a separator then two digits).
    private static bool Two(ReadOnlySpan<char> s, ref int i, out int value)
    {
        value = 0;
        if (i + 3 > s.Length || s[i] != '-' || !IsDigit(s[i + 1]) || !IsDigit(s[i + 2])) return false;
        value = (s[i + 1] - '0') * 10 + (s[i + 2] - '0');
        i += 3;
        return true;
    }

    private static bool IsDigit(char c) => c >= '0' && c <= '9';
    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    // ------------------------------------------------------------ formatting / equality

    /// <summary>Canonical lexical form: year with at least 4 digits, timezone "Z" for offset 0.</summary>
    public override string StringValue => _text ??= Format();

    private string Format()
    {
        var sb = new StringBuilder(16);
        long y = Year;
        if (y < 0) { sb.Append('-'); y = -y; }
        if (y < 1000) sb.Append(y.ToString("D4", CultureInfo.InvariantCulture));
        else sb.Append(y.ToString(CultureInfo.InvariantCulture));
        sb.Append('-').Append(Month.ToString("D2", CultureInfo.InvariantCulture));
        sb.Append('-').Append(Day.ToString("D2", CultureInfo.InvariantCulture));
        if (TimezoneMinutes is int tz)
        {
            if (tz == 0) sb.Append('Z');
            else
            {
                int abs = Math.Abs(tz);
                sb.Append(tz < 0 ? '-' : '+')
                  .Append((abs / 60).ToString("D2", CultureInfo.InvariantCulture)).Append(':')
                  .Append((abs % 60).ToString("D2", CultureInfo.InvariantCulture));
            }
        }
        return sb.ToString();
    }

    /// <summary>Structural equality of the components (same lexical value); use Atomics.ValueCompare for xs:date eq.</summary>
    /// <param name="other">The date to compare with.</param>
    /// <returns><c>true</c> when year, month, day and timezone are the same.</returns>
    public bool Equals(XsDate? other) =>
        other is not null && Year == other.Year && Month == other.Month && Day == other.Day && TimezoneMinutes == other.TimezoneMinutes;

    /// <summary>True when <paramref name="obj"/> is an <see cref="XsDate"/> equal to this one (see <see cref="Equals(XsDate?)"/>).</summary>
    /// <param name="obj">The object to compare with.</param>
    /// <returns><c>true</c> when the objects are equal.</returns>
    public override bool Equals(object? obj) => obj is XsDate d && Equals(d);
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Year, Month, Day, TimezoneMinutes);
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}
