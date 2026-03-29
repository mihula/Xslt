using System.Numerics;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Misc31;

/// <summary>fn:round#2 (F&amp;O 3.0): rounds half toward positive infinity at a given precision, keeping the argument's type.</summary>
internal static class RoundFunction
{
    private const string Fn = "fn:round";

    public static ISequence Round(ISequence[] a)
    {
        var v = Conv.NumericOpt(a[0], Fn);
        long prec = Conv.IntegerReq(a[1], Fn);
        if (v == null) return Seq.Empty;
        switch (v)
        {
            case XsInteger i:
                if (prec >= 0) return v;
                return Atomics.MakeInteger(DecimalMath.Truncate(DecimalMath.Round(XsDecimal.FromScaled(i.Value, 0), Clamp(prec, 0), DecimalMath.Mode.HalfUp)), XsType.Integer);
            case XsBigInteger bi:
                if (prec >= 0) return v;
                return Atomics.MakeInteger(DecimalMath.Truncate(DecimalMath.Round(XsDecimal.FromScaled(bi.Value, 0), Clamp(prec, 0), DecimalMath.Mode.HalfUp)), XsType.Integer);
            case XsDecimal d:
                return DecimalMath.Round(d, Clamp(prec, 100000), DecimalMath.Mode.HalfUp);
            case XsFloat f:
                return new XsFloat((float)RoundDouble(f.Value, prec));
            default:
                return new XsDouble(RoundDouble(((XsDouble)v).Value, prec));
        }
    }

    private static int Clamp(long prec, int max) => (int)Math.Clamp(prec, -100000, max == 0 ? 0 : max);

    // Rounds the exact binary value of x (not its floating-point product with 10^prec) half toward +infinity.
    private static double RoundDouble(double x, long prec)
    {
        if (double.IsNaN(x) || double.IsInfinity(x) || x == 0) return x;
        if (prec > 400) return x;
        if (prec < -400) return x < 0 ? -0.0 : 0.0;
        long bits = BitConverter.DoubleToInt64Bits(x);
        int exp = (int)((bits >> 52) & 0x7FF);
        long frac = bits & 0xFFFFFFFFFFFFFL;
        long mant = exp == 0 ? frac : frac | (1L << 52);
        int e2 = (exp == 0 ? 1 : exp) - 1075;
        var num = new BigInteger(mant);
        var den = BigInteger.One;
        if (e2 >= 0) num <<= e2; else den <<= -e2;
        var ten = BigInteger.Pow(10, (int)Math.Abs(prec));
        if (prec >= 0) num *= ten; else den *= ten;
        var q = BigInteger.DivRem(num, den, out var rem);
        int cmp = (rem * 2).CompareTo(den);
        // half toward +infinity: a tie rounds the magnitude up for positive values and down for negative ones
        if (cmp > 0 || (cmp == 0 && x > 0)) q += 1;
        if (q.IsZero) return x < 0 ? -0.0 : 0.0;
        double r = double.Parse($"{(x < 0 ? "-" : "")}{q}E{-prec}", System.Globalization.CultureInfo.InvariantCulture);
        return double.IsInfinity(r) || double.IsNaN(r) ? x : r;
    }
}
