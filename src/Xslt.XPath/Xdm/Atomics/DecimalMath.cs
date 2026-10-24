using System.Globalization;
using System.Numerics;
using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

/// <summary>
/// Exact arithmetic for <see cref="XsDecimal"/> values that do not fit System.Decimal (or whose result would not). The callers keep
/// a System.Decimal fast path and come here only when an operand is big or the decimal result would round or overflow.
/// </summary>
internal static class DecimalMath
{
    /// <summary>Significant digits kept by division (the specification leaves the precision to the implementation).</summary>
    private const int DivisionDigits = 28;

    private static BigInteger Pow10(int n) => BigInteger.Pow(10, n);

    private static void Align(XsDecimal a, XsDecimal b, out BigInteger ua, out BigInteger ub, out int s)
    {
        var (x, sx) = a.Parts();
        var (y, sy) = b.Parts();
        s = Math.Max(sx, sy);
        ua = sx == s ? x : x * Pow10(s - sx);
        ub = sy == s ? y : y * Pow10(s - sy);
    }

    public static XsDecimal FromInteger(IAtomicValue v) => v switch
    {
        XsInteger i => new XsDecimal(i.Value),
        XsBigInteger b => XsDecimal.FromScaled(b.Value, 0),
        XsDecimal d => d,
        _ => throw new InvalidOperationException(),
    };

    public static XsDecimal Add(XsDecimal a, XsDecimal b) { Align(a, b, out var x, out var y, out int s); return XsDecimal.FromScaled(x + y, s); }
    public static XsDecimal Sub(XsDecimal a, XsDecimal b) { Align(a, b, out var x, out var y, out int s); return XsDecimal.FromScaled(x - y, s); }

    public static XsDecimal Mul(XsDecimal a, XsDecimal b)
    {
        var (x, sx) = a.Parts();
        var (y, sy) = b.Parts();
        return XsDecimal.FromScaled(x * y, sx + sy);
    }

    public static XsDecimal Div(XsDecimal a, XsDecimal b)
    {
        var (x, sx) = a.Parts();
        var (y, sy) = b.Parts();
        if (y.IsZero) throw new XPathDynamicException("FOAR0001", "Division by zero");
        if (x.IsZero) return new XsDecimal(0m);
        // value = x * 10^sy / (y * 10^sx); keep DivisionDigits significant digits.
        var num = x * Pow10(sy);
        var den = y * Pow10(sx);
        int p = DivisionDigits + Math.Max(0, Digits(den) - Digits(num));
        return XsDecimal.FromScaled(RoundDiv(num * Pow10(p), den), p);
    }

    public static XsDecimal Mod(XsDecimal a, XsDecimal b)
    {
        Align(a, b, out var x, out var y, out int s);
        if (y.IsZero) throw new XPathDynamicException("FOAR0001", "Division by zero");
        return XsDecimal.FromScaled(BigInteger.Remainder(x, y), s);
    }

    public static BigInteger IDiv(XsDecimal a, XsDecimal b)
    {
        Align(a, b, out var x, out var y, out _);
        if (y.IsZero) throw new XPathDynamicException("FOAR0001", "Division by zero");
        return BigInteger.Divide(x, y);
    }

    public static int Compare(XsDecimal a, XsDecimal b)
    {
        if (!a.IsBig && !b.IsBig) return a.Value.CompareTo(b.Value);
        int sa = a.Sign, sb = b.Sign;
        if (sa != sb) return sa < sb ? -1 : 1;
        Align(a, b, out var x, out var y, out _);
        return x.CompareTo(y);
    }

    public static XsDecimal Negate(XsDecimal a)
    {
        if (!a.IsBig) return new XsDecimal(-a.Value);
        var (u, s) = a.Parts();
        return XsDecimal.FromScaled(-u, s);
    }

    public static XsDecimal Abs(XsDecimal a) => a.Sign >= 0 ? a : Negate(a);

    /// <summary>The integer part (truncated toward zero).</summary>
    public static BigInteger Truncate(XsDecimal a)
    {
        if (!a.IsBig) return new BigInteger(decimal.Truncate(a.Value));
        var (u, s) = a.Parts();
        return BigInteger.Divide(u, Pow10(s));
    }

    public enum Mode { Floor, Ceiling, HalfUp, HalfEven }

    /// <summary>Rounds to <paramref name="scale"/> fractional digits (negative: to a power of ten) and returns the exact result.</summary>
    public static XsDecimal Round(XsDecimal a, int scale, Mode mode)
    {
        var (u, s) = a.Parts();
        if (scale >= s) return a;
        int shift = s - scale;
        // A target far beyond the value's magnitude: everything rounds to zero (or, for floor/ceiling, one unit).
        if (shift > Digits(u) + 2)
            return XsDecimal.FromScaled(u.Sign < 0 && mode == Mode.Floor ? -1 : u.Sign > 0 && mode == Mode.Ceiling ? 1 : 0, scale);
        var div = Pow10(shift);
        var q = BigInteger.DivRem(u, div, out var r);
        int sign = u.Sign;
        switch (mode)
        {
            case Mode.Floor: if (r.Sign < 0) q -= 1; break;
            case Mode.Ceiling: if (r.Sign > 0) q += 1; break;
            case Mode.HalfUp:
                {
                    int c = (BigInteger.Abs(r) * 2).CompareTo(div);
                    if (c > 0) q += r.Sign;
                    else if (c == 0 && sign > 0) q += 1;
                    break;
                }
            default:
                {
                    int c = (BigInteger.Abs(r) * 2).CompareTo(div);
                    if (c > 0 || (c == 0 && !q.IsEven)) q += sign;
                    break;
                }
        }
        return XsDecimal.FromScaled(q, scale);
    }

    private static BigInteger RoundDiv(BigInteger n, BigInteger d)
    {
        var q = BigInteger.DivRem(n, d, out var r);
        int c = (BigInteger.Abs(r) * 2).CompareTo(BigInteger.Abs(d));
        if (c > 0 || (c == 0 && !q.IsEven)) q += n.Sign * d.Sign;
        return q;
    }

    private static int Digits(BigInteger x) => x.IsZero ? 1 : (int)Math.Floor(BigInteger.Log10(BigInteger.Abs(x))) + 1;

    /// <summary>Applies an arithmetic operator on exact values; the integer-division result is an xs:integer.</summary>
    public static IAtomicValue Op(BinaryOp op, XsDecimal a, XsDecimal b) => op switch
    {
        BinaryOp.Add => Add(a, b),
        BinaryOp.Sub => Sub(a, b),
        BinaryOp.Mul => Mul(a, b),
        BinaryOp.Div => Div(a, b),
        BinaryOp.IDiv => Atomics.MakeInteger(IDiv(a, b), XsType.Integer),
        _ => Mod(a, b),
    };

    /// <summary>Parses the lexical form of xs:decimal (already checked: optional sign, digits with at most one dot).</summary>
    public static XsDecimal Parse(string s)
    {
        int digits = 0;
        foreach (char c in s) if (c >= '0' && c <= '9') digits++;
        if (digits <= 28 && decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d))
            return new XsDecimal(d);
        bool neg = s.Length > 0 && s[0] == '-';
        if (s.Length > 0 && (s[0] == '+' || s[0] == '-')) s = s[1..];
        int dot = s.IndexOf('.');
        string all = dot < 0 ? s : s.Remove(dot, 1);
        int scale = dot < 0 ? 0 : s.Length - dot - 1;
        var u = BigInteger.Parse(all, NumberStyles.None, CultureInfo.InvariantCulture);
        return XsDecimal.FromScaled(neg ? -u : u, scale);
    }
}
