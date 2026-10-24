using System.Globalization;
using System.Text;

namespace Xslt.XPath.Xdm;

/// <summary>Lexical helpers shared by the date/time value classes.</summary>
internal static class DtLex
{
    public const long MaxAbsYear = XsDate.MaxAbsYear;

    public static bool IsDigit(char c) => c >= '0' && c <= '9';
    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    public static string Trim(string s)
    {
        int a = 0, b = s.Length;
        while (a < b && IsWs(s[a])) a++;
        while (b > a && IsWs(s[b - 1])) b--;
        return a == 0 && b == s.Length ? s : s.Substring(a, b - a);
    }

    public static XPathDynamicException Bad(string type, string text, string? why = null) =>
        new("FORG0001", $"Invalid {type} \"{text}\"" + (why == null ? "" : ": " + why));

    public static long FloorDiv(long a, long b) { long q = a / b; return (a % b != 0 && (a < 0) != (b < 0)) ? q - 1 : q; }

    /// <summary>Exactly n digits at position i.</summary>
    public static bool Digits(string s, ref int i, int n, out int value)
    {
        value = 0;
        if (i + n > s.Length) return false;
        for (int k = 0; k < n; k++)
        {
            if (!IsDigit(s[i + k])) return false;
            value = value * 10 + (s[i + k] - '0');
        }
        i += n;
        return true;
    }

    public static bool Expect(string s, ref int i, char c)
    {
        if (i < s.Length && s[i] == c) { i++; return true; }
        return false;
    }

    /// <summary>"-"? followed by at least 4 digits (no leading zeros beyond 4).</summary>
    public static long Year(string s, ref int i, string type, string text, bool deferRange = false)
    {
        bool neg = false;
        if (i < s.Length && s[i] == '-') { neg = true; i++; }
        int st = i;
        while (i < s.Length && IsDigit(s[i])) i++;
        int len = i - st;
        if (len < 4 || (len > 4 && s[st] == '0')) throw Bad(type, text, "bad year");
        if (len > 12 && deferRange) return neg ? -long.MaxValue : long.MaxValue; // the caller validates the rest first, its constructor then raises FODT0001
        if (len > 12) throw new XPathDynamicException("FODT0001", $"Year out of supported range in \"{text}\"");
        long y = long.Parse(s.AsSpan(st, len), NumberStyles.None, CultureInfo.InvariantCulture);
        return neg ? -y : y;
    }

    /// <summary>Optional timezone at the end of the text; i must be at its start.</summary>
    public static int? Timezone(string s, int i, string type, string text)
    {
        if (i == s.Length) return null;
        if (s[i] == 'Z' && i + 1 == s.Length) return 0;
        if ((s[i] == '+' || s[i] == '-') && s.Length - i == 6 && s[i + 3] == ':'
            && IsDigit(s[i + 1]) && IsDigit(s[i + 2]) && IsDigit(s[i + 4]) && IsDigit(s[i + 5]))
        {
            int hh = (s[i + 1] - '0') * 10 + (s[i + 2] - '0');
            int mm = (s[i + 4] - '0') * 10 + (s[i + 5] - '0');
            if (mm > 59 || hh > 14 || (hh == 14 && mm != 0)) throw Bad(type, text, "invalid timezone");
            return (hh * 60 + mm) * (s[i] == '-' ? -1 : 1);
        }
        throw Bad(type, text, "bad timezone or trailing characters");
    }

    /// <summary>hh:mm:ss(.fff)? ; hour 24 only as 24:00:00 (returned as hour 24).</summary>
    public static void Time(string s, ref int i, string type, string text, out int h, out int m, out decimal sec)
    {
        if (!Digits(s, ref i, 2, out h) || !Expect(s, ref i, ':') || !Digits(s, ref i, 2, out m)
            || !Expect(s, ref i, ':') || !Digits(s, ref i, 2, out int si))
            throw Bad(type, text);
        decimal frac = 0;
        if (i < s.Length && s[i] == '.')
        {
            i++;
            int st = i;
            while (i < s.Length && IsDigit(s[i])) i++;
            if (i == st) throw Bad(type, text, "empty fraction");
            string f = s.Substring(st, Math.Min(i - st, 20));
            frac = decimal.Parse("0." + f, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        }
        sec = si + frac;
        if (m > 59 || sec >= 60 || h > 24 || (h == 24 && (m != 0 || sec != 0)))
            throw Bad(type, text, "time component out of range");
    }

    // ---------------------------------------------------------------- formatting

    public static void AppendYear(StringBuilder sb, long y)
    {
        if (y < 0) { sb.Append('-'); y = -y; }
        if (y < 1000) sb.Append(y.ToString("D4", CultureInfo.InvariantCulture));
        else sb.Append(y.ToString(CultureInfo.InvariantCulture));
    }

    public static void Append2(StringBuilder sb, int v) => sb.Append(v.ToString("D2", CultureInfo.InvariantCulture));

    public static void AppendSeconds(StringBuilder sb, decimal sec)
    {
        if (sec < 10) sb.Append('0');
        sb.Append(XsFormat.Decimal(sec));
    }

    public static void AppendTz(StringBuilder sb, int? tz)
    {
        if (tz is not int t) return;
        if (t == 0) { sb.Append('Z'); return; }
        int abs = Math.Abs(t);
        sb.Append(t < 0 ? '-' : '+');
        Append2(sb, abs / 60);
        sb.Append(':');
        Append2(sb, abs % 60);
    }

    public static void CheckTz(int? tz)
    {
        if (tz is int t && (t < -840 || t > 840))
            throw new XPathDynamicException("FORG0001", "Timezone offset must be within -14:00..+14:00");
    }

    public static void CheckYear(long y)
    {
        if (y < -MaxAbsYear || y > MaxAbsYear) throw new XPathDynamicException("FODT0001", "Year out of supported range");
    }
}
