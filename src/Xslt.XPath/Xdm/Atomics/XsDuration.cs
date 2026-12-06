using System.Globalization;
using System.Numerics;
using System.Text;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// xs:duration: a month count plus a decimal second count (both carry the duration's sign, so they are never of opposite sign).
/// The subtypes <see cref="XsYearMonthDuration"/> (seconds = 0) and <see cref="XsDayTimeDuration"/> (months = 0) fix one component.
/// </summary>
public class XsDuration : ItemBase, IAtomicValue
{
    /// <summary>The month component (total months; carries the sign).</summary>
    public long Months { get; }
    /// <summary>The seconds component (total seconds including the fraction; carries the sign).</summary>
    public decimal Seconds { get; }
    private string? _text;

    private protected XsDuration(long months, decimal seconds)
    {
        if ((months < 0 && seconds > 0) || (months > 0 && seconds < 0))
            throw new XPathDynamicException("FORG0001", "Duration components must have the same sign");
        Months = months; Seconds = seconds;
    }

    /// <summary>Creates an xs:duration; the two components must not have opposite signs (<c>FORG0001</c>).</summary>
    public static XsDuration Of(long months, decimal seconds) => new(months, seconds);

    /// <summary>The type tag: <see cref="XsType.Duration"/>, or the subtype's own tag.</summary>
    public virtual XsType Type => XsType.Duration;
    /// <summary>True when the duration is negative.</summary>
    public bool IsNegative => Months < 0 || Seconds < 0;

    /// <summary>True for the year-month subtype, so that a zero duration is written as <c>P0M</c> instead of <c>PT0S</c>.</summary>
    protected virtual bool ZeroIsMonths => false;

    /// <summary>The canonical lexical form (for example <c>P1Y2M</c>, <c>PT0.5S</c>).</summary>
    public override string StringValue => _text ??= Format();

    private string Format()
    {
        var sb = new StringBuilder();
        if (IsNegative) sb.Append('-');
        sb.Append('P');
        ulong m = (ulong)(Months < 0 ? -(Int128)Months : Months);
        decimal s = Math.Abs(Seconds);
        if (m == 0 && s == 0)
        {
            sb.Append(ZeroIsMonths ? "0M" : "T0S");
            return sb.ToString();
        }
        ulong y = m / 12, mo = m % 12;
        if (y > 0) sb.Append(y.ToString(CultureInfo.InvariantCulture)).Append('Y');
        if (mo > 0) sb.Append(mo.ToString(CultureInfo.InvariantCulture)).Append('M');
        if (s > 0)
        {
            decimal days = Math.Floor(s / 86400m);
            s -= days * 86400m;
            int h = (int)(s / 3600m);
            s -= h * 3600m;
            int mi = (int)(s / 60m);
            s -= mi * 60m;
            if (days > 0) sb.Append(XsFormat.Decimal(days)).Append('D');
            if (h > 0 || mi > 0 || s > 0)
            {
                sb.Append('T');
                if (h > 0) sb.Append(h.ToString(CultureInfo.InvariantCulture)).Append('H');
                if (mi > 0) sb.Append(mi.ToString(CultureInfo.InvariantCulture)).Append('M');
                if (s > 0) sb.Append(XsFormat.Decimal(s)).Append('S');
            }
        }
        return sb.ToString();
    }

    /// <inheritdoc/>
    public override string ToString() => StringValue;
    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is XsDuration d && d.Months == Months && d.Seconds == Seconds;
    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Months, Seconds);

    // ------------------------------------------------------------ parsing

    /// <summary>Parses the lexical form; reports which parts were present.</summary>
    internal static void ParseParts(string text, string typeName, out long months, out decimal seconds, out bool hasYm, out bool hasDt)
    {
        string s = DtLex.Trim(text);
        int i = 0;
        bool neg = false;
        if (i < s.Length && s[i] == '-') { neg = true; i++; }
        if (i >= s.Length || s[i] != 'P') throw DtLex.Bad(typeName, s);
        i++;
        BigInteger totalMonths = 0;
        decimal secs = 0;
        bool any = false, inTime = false, sawT = false, timeAny = false;
        hasYm = hasDt = false;
        int stage = 0; // 0 Y,1 M,2 D | time: 3 H,4 M,5 S
        try
        {
            while (i < s.Length)
            {
                if (s[i] == 'T')
                {
                    if (inTime) throw DtLex.Bad(typeName, s);
                    inTime = true; sawT = true; stage = 3; i++;
                    continue;
                }
                int st = i;
                while (i < s.Length && DtLex.IsDigit(s[i])) i++;
                if (i == st || i >= s.Length) throw DtLex.Bad(typeName, s);
                string digits = s.Substring(st, i - st);
                string? frac = null;
                if (s[i] == '.')
                {
                    if (!inTime) throw DtLex.Bad(typeName, s);
                    i++;
                    int fs = i;
                    while (i < s.Length && DtLex.IsDigit(s[i])) i++;
                    if (i == fs || i >= s.Length) throw DtLex.Bad(typeName, s);
                    frac = s.Substring(fs, Math.Min(i - fs, 20));
                }
                char u = s[i++];
                int order = inTime ? u switch { 'H' => 3, 'M' => 4, 'S' => 5, _ => -1 } : u switch { 'Y' => 0, 'M' => 1, 'D' => 2, _ => -1 };
                if (order < 0 || order < stage) throw DtLex.Bad(typeName, s);
                if (frac != null && u != 'S') throw DtLex.Bad(typeName, s);
                stage = order + 1;
                any = true;
                if (inTime) timeAny = true;
                var n = BigInteger.Parse(digits, CultureInfo.InvariantCulture);
                switch (u)
                {
                    case 'Y' when !inTime: totalMonths += n * 12; hasYm = true; break;
                    case 'M' when !inTime: totalMonths += n; hasYm = true; break;
                    case 'D': secs = checked(secs + (decimal)n * 86400m); hasDt = true; break;
                    case 'H': secs = checked(secs + (decimal)n * 3600m); hasDt = true; break;
                    case 'M': secs = checked(secs + (decimal)n * 60m); hasDt = true; break;
                    default:
                        secs = checked(secs + (decimal)n + (frac == null ? 0m : decimal.Parse("0." + frac, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture)));
                        hasDt = true;
                        break;
                }
            }
        }
        catch (OverflowException) { throw new XPathDynamicException("FODT0002", $"Duration \"{s}\" is out of range"); }
        if (!any || (sawT && !timeAny)) throw DtLex.Bad(typeName, s);
        if (totalMonths > long.MaxValue) throw new XPathDynamicException("FODT0002", $"Duration \"{s}\" is out of range");
        months = (long)totalMonths;
        seconds = secs;
        if (neg) { months = -months; seconds = -seconds; }
    }

    /// <summary>Parses the lexical form of xs:duration; throws <see cref="XPathDynamicException"/> (<c>FORG0001</c> for a malformed lexical form, <c>FODT*</c> codes for values out of range) when the text is not valid.</summary>
    public static XsDuration Parse(string text)
    {
        ParseParts(text, "xs:duration", out long m, out decimal s, out _, out _);
        return new XsDuration(m, s);
    }
}

/// <summary>xs:yearMonthDuration.</summary>
public sealed class XsYearMonthDuration : XsDuration
{
    /// <summary>Creates an xs:yearMonthDuration of the given number of months.</summary>
    public XsYearMonthDuration(long months) : base(months, 0m) { }
    /// <summary>Always <see cref="XsType.YearMonthDuration"/>.</summary>
    public override XsType Type => XsType.YearMonthDuration;
    /// <summary>Always true.</summary>
    protected override bool ZeroIsMonths => true;

    /// <summary>Parses the lexical form of xs:yearMonthDuration; throws <see cref="XPathDynamicException"/> (<c>FORG0001</c> for a malformed lexical form, <c>FODT*</c> codes for values out of range) when the text is not valid.</summary>
    public static new XsYearMonthDuration Parse(string text)
    {
        ParseParts(text, "xs:yearMonthDuration", out long m, out _, out _, out bool dt);
        if (dt) throw DtLex.Bad("xs:yearMonthDuration", text, "contains day/time components");
        return new XsYearMonthDuration(m);
    }
}

/// <summary>xs:dayTimeDuration.</summary>
public sealed class XsDayTimeDuration : XsDuration
{
    /// <summary>Creates an xs:dayTimeDuration of the given number of seconds.</summary>
    public XsDayTimeDuration(decimal seconds) : base(0, seconds) { }
    /// <summary>Always <see cref="XsType.DayTimeDuration"/>.</summary>
    public override XsType Type => XsType.DayTimeDuration;

    /// <summary>Parses the lexical form of xs:dayTimeDuration; throws <see cref="XPathDynamicException"/> (<c>FORG0001</c> for a malformed lexical form, <c>FODT*</c> codes for values out of range) when the text is not valid.</summary>
    public static new XsDayTimeDuration Parse(string text)
    {
        ParseParts(text, "xs:dayTimeDuration", out _, out decimal s, out bool ym, out _);
        if (ym) throw DtLex.Bad("xs:dayTimeDuration", text, "contains year/month components");
        return new XsDayTimeDuration(s);
    }
}
