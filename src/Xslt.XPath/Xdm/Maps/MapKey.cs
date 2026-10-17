using System.Numerics;
using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

/// <summary>
/// Key equality of XDM maps: <c>op:same-key</c> (F&amp;O 3.1 section 17.1.1). Numeric keys are the same when they are equal under <c>eq</c>
/// (NaN equals NaN); xs:string, xs:anyURI and xs:untypedAtomic compare as strings by codepoints; date/time keys are the same when both have or
/// both lack a timezone and compare equal; values of unrelated types are never the same key. Never throws.
/// </summary>
internal sealed class MapKeyComparer : IEqualityComparer<IAtomicValue>
{
    public static readonly MapKeyComparer Instance = new();

    private static bool IsStringLike(IAtomicValue v) => v.Type is XsType.UntypedAtomic or XsType.AnyUri || Atomics.IsStringFamily(v.Type);

    private static bool IsNumeric(IAtomicValue v, out double d)
    {
        switch (v)
        {
            case XsInteger i: d = i.Value; return true;
            case XsBigInteger b: d = (double)b.Value; return true;
            case XsDecimal m: d = m.ToDouble(); return true;
            case XsDouble x: d = x.Value; return true;
            case XsFloat f: d = f.Value; return true;
            default: d = 0; return false;
        }
    }

    private static bool? HasTimezone(IAtomicValue v) => v switch
    {
        XsTemporal t => t.HasTimezone,
        XsDate d => d.HasTimezone,
        _ => null,
    };

    private static bool IsDuration(XsType t) => t is XsType.Duration or XsType.YearMonthDuration or XsType.DayTimeDuration;

    public bool Equals(IAtomicValue? a, IAtomicValue? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        bool sa = IsStringLike(a), sb = IsStringLike(b);
        if (sa || sb) return sa && sb && string.Equals(a.StringValue, b.StringValue, StringComparison.Ordinal);
        bool na = IsNumeric(a, out double x), nb = IsNumeric(b, out double y);
        if (na || nb)
        {
            if (!(na && nb)) return false;
            // NaN is the same key as NaN; every other pair is decided by eq (which promotes to the common type).
            bool nanA = a is XsDouble or XsFloat && double.IsNaN(x), nanB = b is XsDouble or XsFloat && double.IsNaN(y);
            if (nanA || nanB) return nanA && nanB;
            return NumericSame(a, b, x, y);
        }
        else if (a.Type != b.Type && !(IsDuration(a.Type) && IsDuration(b.Type)))
            return false;
        if (HasTimezone(a) != HasTimezone(b)) return false;
        try { return Atomics.ValueCompare(BinaryOp.ValEq, a, b); }
        catch (XPathDynamicException) { return false; }
    }

    /// <summary>Numeric keys are the same when their exact mathematical values are equal (xs:decimal 1.1 is not the same key as xs:double 1.1E0).</summary>
    private static bool NumericSame(IAtomicValue a, IAtomicValue b, double x, double y)
    {
        bool fa = a is XsDouble or XsFloat, fb = b is XsDouble or XsFloat;
        if (fa && fb) return x == y;
        if (fa) return !double.IsInfinity(x) && ExactEqual(ExactOf(x), ExactOf(b));
        if (fb) return !double.IsInfinity(y) && ExactEqual(ExactOf(a), ExactOf(y));
        return ExactEqual(ExactOf(a), ExactOf(b));
    }

    private static (BigInteger Unscaled, int Scale) ExactOf(IAtomicValue v) => v switch
    {
        XsInteger i => (i.Value, 0),
        XsBigInteger bi => (bi.Value, 0),
        XsDecimal d => d.Parts(),
        _ => (0, 0),
    };

    /// <summary>The exact value of a finite double as <c>unscaled / 10^scale</c>.</summary>
    private static (BigInteger Unscaled, int Scale) ExactOf(double d)
    {
        if (d == 0) return (0, 0);
        long bits = BitConverter.DoubleToInt64Bits(d);
        bool neg = bits < 0;
        int exp = (int)((bits >> 52) & 0x7FF);
        long mant = bits & 0xFFFFFFFFFFFFFL;
        if (exp == 0) exp++; else mant |= 1L << 52;
        exp -= 1075;                              // value = mant * 2^exp
        BigInteger m = neg ? -mant : mant;
        if (exp >= 0) return (m << exp, 0);
        return (m * BigInteger.Pow(5, -exp), -exp);   // mant / 2^k = mant * 5^k / 10^k
    }

    private static bool ExactEqual((BigInteger Unscaled, int Scale) a, (BigInteger Unscaled, int Scale) b)
    {
        var (ua, sa) = Normalize(a);
        var (ub, sb) = Normalize(b);
        return sa == sb && ua == ub;
    }

    private static (BigInteger, int) Normalize((BigInteger Unscaled, int Scale) v)
    {
        var (u, s) = v;
        if (u.IsZero) return (0, 0);
        while (s > 0)
        {
            var q = BigInteger.DivRem(u, 10, out var r);
            if (!r.IsZero) break;
            u = q; s--;
        }
        return (u, s);
    }

    public int GetHashCode(IAtomicValue v)
    {
        if (IsStringLike(v)) return string.GetHashCode(v.StringValue, StringComparison.Ordinal);
        if (IsNumeric(v, out double d))
        {
            if (double.IsNaN(d)) return 0x7ff8;
            return d == 0 ? 0 : d.GetHashCode();
        }
        if (v is XsBoolean b) return b.Value ? 1 : 2;
        if (IsDuration(v.Type)) return (int)XsType.Duration;   // xs:duration, yearMonthDuration and dayTimeDuration keys compare equal across types
        return (int)v.Type;                       // dates, durations, QNames, binary: bucket by type, resolved by eq
    }
}
