using System.Globalization;

namespace Xslt.XPath.Xdm;

public sealed class XsString : ItemBase, IAtomicValue
{
    public static readonly XsString Empty = new("");
    public string Value { get; }
    // Derived string types (xs:normalizedString ... xs:ENTITY) reuse this class with a type tag, like XsInteger:
    // every function that pattern-matches XsString accepts them, and plain xs:string pays one field.
    private readonly XsType _type = XsType.String;
    public XsString(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    internal XsString(string value, XsType type) { Value = value; _type = type; }
    public static XsString Of(string value) => value.Length == 0 ? Empty : new XsString(value);
    public override string StringValue => Value;
    public XsType Type => _type;
    public override string ToString() => Value;
}

public sealed class XsUntypedAtomic : ItemBase, IAtomicValue
{
    public string Value { get; }
    public XsUntypedAtomic(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    public static XsUntypedAtomic Of(string value) => new(value);
    public override string StringValue => Value;
    public XsType Type => XsType.UntypedAtomic;
    public override string ToString() => Value;
}

public sealed class XsBoolean : ItemBase, IAtomicValue
{
    public static readonly XsBoolean True = new(true);
    public static readonly XsBoolean False = new(false);
    public bool Value { get; }
    private XsBoolean(bool v) { Value = v; }
    public static XsBoolean Of(bool v) => v ? True : False;
    public override string StringValue => Value ? "true" : "false";
    public XsType Type => XsType.Boolean;
    public override string ToString() => StringValue;
}

public sealed class XsInteger : ItemBase, IAtomicValue
{
    private const int CacheMin = -128, CacheMax = 1023;
    private static readonly XsInteger[] Cache = BuildCache();
    private static XsInteger[] BuildCache()
    {
        var c = new XsInteger[CacheMax - CacheMin + 1];
        for (int i = 0; i < c.Length; i++) c[i] = new XsInteger(i + CacheMin);
        return c;
    }
    // Derived integer types (xs:long ... xs:unsignedByte) reuse this class with a type tag: arithmetic, comparison and
    // function code that pattern-matches XsInteger then accepts them for free, and plain xs:integer pays nothing extra
    // beyond one field. Only xs:unsignedLong values above long.MaxValue need XsBigInteger (see Atomics.Derived.cs).
    private readonly XsType _type = XsType.Integer;
    public long Value { get; }
    public XsInteger(long value) { Value = value; }
    internal XsInteger(long value, XsType type) { Value = value; _type = type; }
    public static XsInteger Of(long v) => v >= CacheMin && v <= CacheMax ? Cache[v - CacheMin] : new XsInteger(v);
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    public XsType Type => _type;
    public override string ToString() => StringValue;
}

/// <summary>
/// xs:decimal. Values that fit System.Decimal (28 digits) are held as a plain decimal (the fast path, no extra allocation);
/// anything larger or finer is held as an exact BigInteger unscaled value and a decimal scale (value = Unscaled / 10^Scale), so
/// xs:decimal has no digit limit. The two forms never overlap: <see cref="FromScaled"/> always picks the decimal form when it fits.
/// </summary>
public sealed class XsDecimal : ItemBase, IAtomicValue
{
    private sealed class Big
    {
        public readonly System.Numerics.BigInteger U;
        public readonly int S;
        public Big(System.Numerics.BigInteger u, int s) { U = u; S = s; }
    }

    private readonly decimal _small;
    private readonly Big? _big;
    public XsDecimal(decimal value) { _small = value; }
    private XsDecimal(System.Numerics.BigInteger u, int s) { _big = new Big(u, s); }
    public static XsDecimal Of(decimal v) => new(v);

    /// <summary>True when the value does not fit System.Decimal; <see cref="Value"/> then throws.</summary>
    public bool IsBig => _big != null;

    /// <summary>The value as System.Decimal. Throws <see cref="OverflowException"/> when <see cref="IsBig"/>.</summary>
    public decimal Value => _big == null ? _small : throw new OverflowException("xs:decimal value exceeds System.Decimal");

    /// <summary>The value as System.Decimal, saturated (and rounded to 28 digits) when it does not fit.</summary>
    public decimal ToDecimalLossy()
    {
        if (_big == null) return _small;
        decimal r = (decimal)ToDouble();
        return r;
    }

    public int Sign => _big == null ? Math.Sign(_small) : _big.U.Sign;

    public double ToDouble() => _big == null ? (_small == 0m ? 0.0 : (double)_small) : double.Parse(StringValue, NumberStyles.Float, CultureInfo.InvariantCulture);

    /// <summary>The exact value as <c>Unscaled / 10^Scale</c> (Scale is never negative).</summary>
    public (System.Numerics.BigInteger Unscaled, int Scale) Parts()
    {
        if (_big != null) return (_big.U, _big.S);
        Span<int> bits = stackalloc int[4];
        decimal.GetBits(_small, bits);
        var m = ((System.Numerics.BigInteger)(uint)bits[2] << 64) | ((System.Numerics.BigInteger)(uint)bits[1] << 32) | (uint)bits[0];
        if (bits[3] < 0) m = -m;
        return (m, (bits[3] >> 16) & 0xFF);
    }

    private static readonly System.Numerics.BigInteger MaxMantissa = System.Numerics.BigInteger.Parse("79228162514264337593543950335", CultureInfo.InvariantCulture);

    /// <summary>The decimal <c>unscaled / 10^scale</c> (scale may be negative), in the decimal form when it fits.</summary>
    public static XsDecimal FromScaled(System.Numerics.BigInteger unscaled, int scale)
    {
        if (scale < 0) { unscaled *= System.Numerics.BigInteger.Pow(10, -scale); scale = 0; }
        while (scale > 0 && !unscaled.IsZero)
        {
            var q = System.Numerics.BigInteger.DivRem(unscaled, 10, out var r);
            if (!r.IsZero) break;
            unscaled = q; scale--;
        }
        if (unscaled.IsZero) return new XsDecimal(0m);
        if (scale <= 28)
        {
            var abs = System.Numerics.BigInteger.Abs(unscaled);
            if (abs <= MaxMantissa)
            {
                uint lo = (uint)(abs & uint.MaxValue), mid = (uint)((abs >> 32) & uint.MaxValue), hi = (uint)(abs >> 64);
                return new XsDecimal(new decimal((int)lo, (int)mid, (int)hi, unscaled.Sign < 0, (byte)scale));
            }
        }
        return new XsDecimal(unscaled, scale);
    }

    public override string StringValue => _big == null ? XsFormat.Decimal(_small) : XsFormat.Decimal(_big.U, _big.S);
    public XsType Type => XsType.Decimal;
    public override string ToString() => StringValue;
}

public sealed class XsDouble : ItemBase, IAtomicValue
{
    public double Value { get; }
    public XsDouble(double value) { Value = value; }
    public static XsDouble Of(double v) => new(v);
    public override string StringValue => XsFormat.Double(Value);
    public XsType Type => XsType.Double;
    public override string ToString() => StringValue;
}

public sealed class XsFloat : ItemBase, IAtomicValue
{
    public float Value { get; }
    public XsFloat(float value) { Value = value; }
    public static XsFloat Of(float v) => new(v);
    public override string StringValue => XsFormat.Float(Value);
    public XsType Type => XsType.Float;
    public override string ToString() => StringValue;
}

public sealed class XsAnyUri : ItemBase, IAtomicValue
{
    public string Value { get; }
    public XsAnyUri(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    public static XsAnyUri Of(string value) => new(value);
    public override string StringValue => Value;
    public XsType Type => XsType.AnyUri;
    public override string ToString() => Value;
}

public sealed class XsQName : ItemBase, IAtomicValue
{
    public QName Value { get; }
    public XsQName(QName value) { Value = value; }
    public static XsQName Of(QName v) => new(v);
    public override string StringValue => Value.ToString();
    public XsType Type => XsType.QName;
    public override string ToString() => StringValue;
}
