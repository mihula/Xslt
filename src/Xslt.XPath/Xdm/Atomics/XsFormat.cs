using System.Globalization;
using System.Text;

namespace Xslt.XPath.Xdm;

/// <summary>Canonical XPath lexical forms for numerics (F&amp;O 17.1.2).</summary>
internal static class XsFormat
{
    public static string Decimal(decimal d)
    {
        string s = d.ToString(CultureInfo.InvariantCulture);
        if (s.Contains('.'))
        {
            s = s.TrimEnd('0');
            if (s[^1] == '.') s = s[..^1];
        }
        return s == "-0" ? "0" : s;
    }

    /// <summary>Canonical form of the exact decimal <c>u / 10^scale</c> (no exponent, no trailing zeros).</summary>
    public static string Decimal(System.Numerics.BigInteger u, int scale)
    {
        if (u.IsZero) return "0";
        string digits = System.Numerics.BigInteger.Abs(u).ToString(CultureInfo.InvariantCulture);
        string sign = u.Sign < 0 ? "-" : "";
        if (scale <= 0) return sign + digits + new string('0', -scale);
        if (digits.Length <= scale) digits = new string('0', scale - digits.Length + 1) + digits;
        string ip = digits[..^scale], fp = digits[^scale..].TrimEnd('0');
        return fp.Length == 0 ? sign + ip : sign + ip + "." + fp;
    }

    public static string Double(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "INF";
        if (double.IsNegativeInfinity(d)) return "-INF";
        if (d == 0) return double.IsNegative(d) ? "-0" : "0";
        double abs = Math.Abs(d);
        return Layout(d.ToString("R", CultureInfo.InvariantCulture), abs >= 1e-6 && abs < 1e6);
    }

    public static string Float(float d)
    {
        if (float.IsNaN(d)) return "NaN";
        if (float.IsPositiveInfinity(d)) return "INF";
        if (float.IsNegativeInfinity(d)) return "-INF";
        if (d == 0) return float.IsNegative(d) ? "-0" : "0";
        float abs = Math.Abs(d);
        return Layout(d.ToString("R", CultureInfo.InvariantCulture), abs >= 1e-6f && abs < 1e6f);
    }

    // r: shortest round-trip text like "123.45", "1E+16", "1.5E-07".
    private static string Layout(string r, bool plain)
    {
        bool neg = r[0] == '-';
        if (neg) r = r.Substring(1);
        int e = 0;
        int ei = r.IndexOfAny(['E', 'e']);
        if (ei >= 0)
        {
            e = int.Parse(r.AsSpan(ei + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            r = r.Substring(0, ei);
        }
        int dot = r.IndexOf('.');
        string digits;
        int pointPos;
        if (dot >= 0) { digits = r.Remove(dot, 1); pointPos = dot; }
        else { digits = r; pointPos = r.Length; }
        int lead = 0;
        while (lead < digits.Length - 1 && digits[lead] == '0') lead++;
        digits = digits.Substring(lead);
        pointPos -= lead;
        digits = digits.TrimEnd('0');
        if (digits.Length == 0) digits = "0";
        int exp10 = pointPos + e; // value = 0.DIGITS x 10^exp10
        var sb = new StringBuilder(24);
        if (neg) sb.Append('-');
        if (plain)
        {
            if (exp10 <= 0) sb.Append("0.").Append('0', -exp10).Append(digits);
            else if (exp10 >= digits.Length) sb.Append(digits).Append('0', exp10 - digits.Length);
            else sb.Append(digits, 0, exp10).Append('.').Append(digits, exp10, digits.Length - exp10);
        }
        else
        {
            sb.Append(digits[0]).Append('.');
            if (digits.Length > 1) sb.Append(digits, 1, digits.Length - 1); else sb.Append('0');
            sb.Append('E').Append((exp10 - 1).ToString(CultureInfo.InvariantCulture));
        }
        return sb.ToString();
    }
}
