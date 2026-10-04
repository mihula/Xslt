using System.Globalization;
using System.Numerics;
using System.Text;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.Schema.SimpleTypes;

/// <summary>
/// The XSD 1.0 value spaces (XSD Part 2, chapter 3) over the engine's atomic values: identity and equality per primitive, the order relation
/// (partial for xs:duration and for date/time values with and without timezone, <see cref="TryCompare"/> answers null for incomparable values),
/// digit counts for decimals and the canonical lexical representation. Annotated values are unwrapped first.
/// </summary>
internal static class ValueSpace
{
    /// <summary>The primitive value space an atomic type tag belongs to; the integer and string derivations share the space of their ancestor.</summary>
    public static XsType Primitive(XsType t) => t switch
    {
        XsType.Integer or XsType.Long or XsType.Int or XsType.Short or XsType.Byte or XsType.NonNegativeInteger or XsType.PositiveInteger
            or XsType.NonPositiveInteger or XsType.NegativeInteger or XsType.UnsignedLong or XsType.UnsignedInt or XsType.UnsignedShort
            or XsType.UnsignedByte => XsType.Decimal,
        XsType.NormalizedString or XsType.Token or XsType.Language or XsType.NmToken or XsType.Name or XsType.NcName or XsType.Id
            or XsType.IdRef or XsType.Entity => XsType.String,
        XsType.YearMonthDuration or XsType.DayTimeDuration => XsType.Duration,
        _ => t,
    };

    public static bool IsIntegerDerived(XsType t) => t != XsType.Decimal && Primitive(t) == XsType.Decimal;

    /// <summary>Equality in the value space; values of different primitive types are never equal (xs:float 1 is not xs:double 1).</summary>
    public static bool AreEqual(IAtomicValue a, IAtomicValue b)
    {
        a = XsAnnotated.Unwrap(a); b = XsAnnotated.Unwrap(b);
        var pa = Primitive(a.Type);
        if (pa != Primitive(b.Type)) return false;
        switch (pa)
        {
            case XsType.Float or XsType.Double:
                double x = ToDouble(a), y = ToDouble(b);
                return x == y || (double.IsNaN(x) && double.IsNaN(y));
            case XsType.QName:
                return ((XsQName)a).Value == ((XsQName)b).Value;
            case XsType.HexBinary or XsType.Base64Binary:
                return ((XsBinary)a).ValueEquals((XsBinary)b);
            case XsType.Boolean:
                return ((XsBoolean)a).Value == ((XsBoolean)b).Value;
            case XsType.Decimal:
                return DecimalCompare(a, b) == 0;
            case XsType.Duration:
                var da = (XsDuration)a; var db = (XsDuration)b;
                return da.Months == db.Months && da.Seconds == db.Seconds;
            default:
                if (a is XsTemporal or XsDate) return TryCompare(a, b) == 0;
                return string.Equals(a.StringValue, b.StringValue, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The order relation of the value space: negative, zero or positive, or null when the values are incomparable (different primitives, a duration
    /// pair without a definite order, a date/time with and without timezone whose order depends on the timezone, NaN).
    /// </summary>
    public static int? TryCompare(IAtomicValue a, IAtomicValue b)
    {
        a = XsAnnotated.Unwrap(a); b = XsAnnotated.Unwrap(b);
        var pa = Primitive(a.Type);
        if (pa != Primitive(b.Type)) return null;
        switch (pa)
        {
            case XsType.Decimal: return DecimalCompare(a, b);
            case XsType.Float or XsType.Double:
                double x = ToDouble(a), y = ToDouble(b);
                if (double.IsNaN(x) || double.IsNaN(y)) return null;
                return x.CompareTo(y);
            case XsType.Duration: return DurationCompare((XsDuration)a, (XsDuration)b);
            case XsType.Boolean: return ((XsBoolean)a).Value.CompareTo(((XsBoolean)b).Value);
            case XsType.DateTime or XsType.Time or XsType.Date or XsType.GYearMonth or XsType.GYear or XsType.GMonthDay or XsType.GDay or XsType.GMonth:
                return TemporalCompare(a, b);
            default: return null;
        }
    }

    // ---- numbers

    private static double ToDouble(IAtomicValue v) => v switch { XsDouble d => d.Value, XsFloat f => f.Value, _ => double.NaN };

    /// <summary>The exact value of a decimal-family value as unscaled / 10^scale with the trailing zeros of the fraction removed.</summary>
    public static (BigInteger Unscaled, int Scale) DecimalParts(IAtomicValue v)
    {
        v = XsAnnotated.Unwrap(v);
        BigInteger u; int s;
        switch (v)
        {
            case XsInteger i: u = i.Value; s = 0; break;
            case XsBigInteger bi: u = bi.Value; s = 0; break;
            case XsDecimal d: (u, s) = d.Parts(); break;
            default: throw new ArgumentException("Not a decimal-family value");
        }
        while (s > 0 && !u.IsZero && (u % 10).IsZero) { u /= 10; s--; }
        if (u.IsZero) s = 0;
        return (u, s);
    }

    private static int DecimalCompare(IAtomicValue a, IAtomicValue b)
    {
        var (ua, sa) = DecimalParts(a); var (ub, sb) = DecimalParts(b);
        if (sa < sb) ua *= BigInteger.Pow(10, sb - sa); else if (sb < sa) ub *= BigInteger.Pow(10, sa - sb);
        return ua.CompareTo(ub);
    }

    /// <summary>XSD totalDigits and fractionDigits of a decimal-family value (leading zeros and trailing fraction zeros do not count).</summary>
    public static (int Total, int Fraction) Digits(IAtomicValue v)
    {
        var (u, s) = DecimalParts(v);
        int digits = u.IsZero ? 1 : BigInteger.Abs(u).ToString(CultureInfo.InvariantCulture).Length;
        return (Math.Max(digits, s), s);
    }

    // ---- durations: partial order through four reference date/times (XSD Part 2, 3.2.6.2)

    private static readonly (long Y, int M, int D)[] DurationRefs = [(1696, 9, 1), (1697, 2, 1), (1903, 3, 1), (1903, 7, 1)];

    private static decimal AddDuration((long Y, int M, int D) r, XsDuration d)
    {
        long total = r.Y * 12 + (r.M - 1) + d.Months;
        long y = (long)Math.Floor(total / 12.0), m = total - y * 12 + 1;
        int day = Math.Min(r.D, XsDate.DaysInMonth(y, (int)m));
        return XsDate.DaysFromCivil(y, (int)m, day) * 86400m + d.Seconds;
    }

    private static int? DurationCompare(XsDuration a, XsDuration b)
    {
        if (a.Months == b.Months && a.Seconds == b.Seconds) return 0;
        int less = 0, greater = 0, equal = 0;
        foreach (var r in DurationRefs)
        {
            int c = AddDuration(r, a).CompareTo(AddDuration(r, b));
            if (c < 0) less++; else if (c > 0) greater++; else equal++;
        }
        if (less == DurationRefs.Length) return -1;
        if (greater == DurationRefs.Length) return 1;
        if (equal == DurationRefs.Length) return 0;
        return null;
    }

    // ---- date/time: UTC-normalised key; with and without timezone are ordered through the +-14:00 window (XSD Part 2, 3.2.7.3)

    private static (decimal Local, int? Tz) TemporalKey(IAtomicValue v)
    {
        const long LeapYear = 1972;
        switch (v)
        {
            case XsDateTime dt: return (XsDate.DaysFromCivil(dt.Year, dt.Month, dt.Day) * 86400m + dt.Hour * 3600 + dt.Minute * 60 + dt.Second, dt.TimezoneMinutes);
            case XsDate d: return (XsDate.DaysFromCivil(d.Year, d.Month, d.Day) * 86400m, d.TimezoneMinutes);
            case XsTime t: return (XsDate.DaysFromCivil(LeapYear, 12, 31) * 86400m + t.Hour * 3600 + t.Minute * 60 + t.Second, t.TimezoneMinutes);
            case XsGYearMonth ym: return (XsDate.DaysFromCivil(ym.Year, ym.Month, 1) * 86400m, ym.TimezoneMinutes);
            case XsGYear y: return (XsDate.DaysFromCivil(y.Year, 1, 1) * 86400m, y.TimezoneMinutes);
            case XsGMonthDay md: return (XsDate.DaysFromCivil(LeapYear, md.Month, md.Day) * 86400m, md.TimezoneMinutes);
            case XsGDay gd: return (XsDate.DaysFromCivil(LeapYear, 12, gd.Day) * 86400m, gd.TimezoneMinutes);
            case XsGMonth gm: return (XsDate.DaysFromCivil(LeapYear, gm.Month, 1) * 86400m, gm.TimezoneMinutes);
            default: throw new ArgumentException("Not a date/time value");
        }
    }

    private static int? TemporalCompare(IAtomicValue a, IAtomicValue b)
    {
        var (la, ta) = TemporalKey(a); var (lb, tb) = TemporalKey(b);
        const decimal Window = 14 * 3600m;
        if (ta is { } x && tb is { } y) return (la - x * 60m).CompareTo(lb - y * 60m);
        if (ta is null && tb is null) return la.CompareTo(lb);
        if (ta is null)
        {
            decimal q = lb - tb!.Value * 60m;      // a has no timezone: its UTC instant lies in [la - 14h, la + 14h]
            if (la + Window < q) return -1;
            if (la - Window > q) return 1;
            return null;
        }
        else
        {
            decimal p = la - ta.Value * 60m;
            if (p < lb - Window) return -1;
            if (p > lb + Window) return 1;
            return null;
        }
    }

    // ---- canonical lexical representation (XSD Part 2, section 3 "canonical representation")

    /// <summary>The XSD canonical lexical form of a value (for example <c>1.0E0</c> for xs:double 1, <c>5.0</c> for xs:decimal 5, <c>INF</c>).</summary>
    public static string Canonical(IAtomicValue v)
    {
        v = XsAnnotated.Unwrap(v);
        switch (Primitive(v.Type))
        {
            case XsType.Double: return CanonicalFloating(((XsDouble)v).Value, false);
            case XsType.Float: return CanonicalFloating(((XsFloat)v).Value, true);
            case XsType.Decimal:
                if (IsIntegerDerived(v.Type)) return v.StringValue;
                var s = v.StringValue;
                return s.Contains('.') ? s : s + ".0";
            case XsType.Boolean: return ((XsBoolean)v).Value ? "true" : "false";
            default: return v.StringValue;
        }
    }

    private static string CanonicalFloating(double d, bool single)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "INF";
        if (double.IsNegativeInfinity(d)) return "-INF";
        if (d == 0) return double.IsNegative(d) ? "-0.0E0" : "0.0E0";
        string r = single ? ((float)Math.Abs(d)).ToString("R", CultureInfo.InvariantCulture) : Math.Abs(d).ToString("R", CultureInfo.InvariantCulture);
        // r is digits with an optional point and optional exponent; rebuild as d.dddE(exp).
        int exp = 0;
        int e = r.IndexOfAny(['E', 'e']);
        if (e >= 0) { exp = int.Parse(r[(e + 1)..], CultureInfo.InvariantCulture); r = r[..e]; }
        int point = r.IndexOf('.');
        string digits = point < 0 ? r : r.Remove(point, 1);
        int intLen = point < 0 ? r.Length : point;
        int lead = 0;
        while (lead < digits.Length - 1 && digits[lead] == '0') lead++;
        digits = digits[lead..];
        exp += intLen - lead - 1;
        digits = digits.TrimEnd('0');
        if (digits.Length == 0) digits = "0";
        var sb = new StringBuilder();
        if (d < 0) sb.Append('-');
        sb.Append(digits[0]).Append('.').Append(digits.Length > 1 ? digits[1..] : "0").Append('E').Append(exp.ToString(CultureInfo.InvariantCulture));
        return sb.ToString();
    }

    /// <summary>Number of XML characters (Unicode code points) of a string, the unit of the length facets.</summary>
    public static int CodePointLength(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++) { n++; if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) i++; }
        return n;
    }
}
