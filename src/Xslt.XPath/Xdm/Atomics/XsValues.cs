using System.Globalization;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>xs:string and the string types derived from it; <see cref="Type"/> tells which.</summary>
public sealed class XsString : ItemBase, IAtomicValue
{
    /// <summary>The shared empty string.</summary>
    public static readonly XsString Empty = new("");
    /// <summary>The value as a <c>string</c>.</summary>
    public string Value { get; }
    // Derived string types (xs:normalizedString ... xs:ENTITY) reuse this class with a type tag, like XsInteger:
    // every function that pattern-matches XsString accepts them, and plain xs:string pays one field.
    private readonly XsType _type = XsType.String;
    /// <summary>Creates an xs:string item for the value.</summary>
    public XsString(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    internal XsString(string value, XsType type) { Value = value; _type = type; }
    /// <summary>Returns an xs:string item for the value (the empty string is shared).</summary>
    public static XsString Of(string value) => value.Length == 0 ? Empty : new XsString(value);
    /// <inheritdoc/>
    public override string StringValue => Value;
    /// <inheritdoc/>
    public XsType Type => _type;
    /// <inheritdoc/>
    public override string ToString() => Value;
}

/// <summary>xs:untypedAtomic: text with no type, as produced by atomizing untyped nodes.</summary>
public sealed class XsUntypedAtomic : ItemBase, IAtomicValue
{
    /// <summary>The value as a <c>string</c>.</summary>
    public string Value { get; }
    /// <summary>Creates an xs:untypedAtomic item for the value.</summary>
    public XsUntypedAtomic(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    /// <summary>Returns an xs:untypedAtomic item for the value.</summary>
    public static XsUntypedAtomic Of(string value) => new(value);
    /// <inheritdoc/>
    public override string StringValue => Value;
    /// <inheritdoc/>
    public XsType Type => XsType.UntypedAtomic;
    /// <inheritdoc/>
    public override string ToString() => Value;
}

/// <summary>xs:boolean.</summary>
public sealed class XsBoolean : ItemBase, IAtomicValue
{
    /// <summary>The shared <c>true</c> item.</summary>
    public static readonly XsBoolean True = new(true);
    /// <summary>The shared <c>false</c> item.</summary>
    public static readonly XsBoolean False = new(false);
    /// <summary>The value as a <c>bool</c>.</summary>
    public bool Value { get; }
    private XsBoolean(bool v) { Value = v; }
    /// <summary>Returns the shared item for the value.</summary>
    public static XsBoolean Of(bool v) => v ? True : False;
    /// <inheritdoc/>
    public override string StringValue => Value ? "true" : "false";
    /// <inheritdoc/>
    public XsType Type => XsType.Boolean;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}

/// <summary>xs:integer and the integer types derived from it that fit a <c>long</c>; <see cref="Type"/> tells which. Larger values are <see cref="XsBigInteger"/>.</summary>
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
    /// <summary>The value as a <c>long</c>.</summary>
    public long Value { get; }
    /// <summary>Creates an xs:integer (and the types derived from it that fit a long) item for the value.</summary>
    public XsInteger(long value) { Value = value; }
    internal XsInteger(long value, XsType type) { Value = value; _type = type; }
    /// <summary>Returns an xs:integer item for the value (small values are cached).</summary>
    public static XsInteger Of(long v) => v >= CacheMin && v <= CacheMax ? Cache[v - CacheMin] : new XsInteger(v);
    /// <inheritdoc/>
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    /// <inheritdoc/>
    public XsType Type => _type;
    /// <inheritdoc/>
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
    /// <summary>Creates an xs:decimal item for a <c>System.Decimal</c> value.</summary>
    public XsDecimal(decimal value) { _small = value; }
    private XsDecimal(System.Numerics.BigInteger u, int s) { _big = new Big(u, s); }
    /// <summary>Returns an xs:decimal item for the value.</summary>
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

    /// <summary>The sign of the value: -1, 0 or 1.</summary>
    public int Sign => _big == null ? Math.Sign(_small) : _big.U.Sign;

    /// <summary>The value converted to <c>double</c> (rounded to the nearest double).</summary>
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

    /// <inheritdoc/>
    public override string StringValue => _big == null ? XsFormat.Decimal(_small) : XsFormat.Decimal(_big.U, _big.S);
    /// <inheritdoc/>
    public XsType Type => XsType.Decimal;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}

/// <summary>xs:double.</summary>
public sealed class XsDouble : ItemBase, IAtomicValue
{
    /// <summary>The value as a <c>double</c>.</summary>
    public double Value { get; }
    /// <summary>Creates an xs:double item for the value.</summary>
    public XsDouble(double value) { Value = value; }
    /// <summary>Returns an xs:double item for the value.</summary>
    public static XsDouble Of(double v) => new(v);
    /// <inheritdoc/>
    public override string StringValue => XsFormat.Double(Value);
    /// <inheritdoc/>
    public XsType Type => XsType.Double;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}

/// <summary>xs:float.</summary>
public sealed class XsFloat : ItemBase, IAtomicValue
{
    /// <summary>The value as a <c>float</c>.</summary>
    public float Value { get; }
    /// <summary>Creates an xs:float item for the value.</summary>
    public XsFloat(float value) { Value = value; }
    /// <summary>Returns an xs:float item for the value.</summary>
    public static XsFloat Of(float v) => new(v);
    /// <inheritdoc/>
    public override string StringValue => XsFormat.Float(Value);
    /// <inheritdoc/>
    public XsType Type => XsType.Float;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}

/// <summary>xs:anyURI.</summary>
public sealed class XsAnyUri : ItemBase, IAtomicValue
{
    /// <summary>The value as a <c>string</c>.</summary>
    public string Value { get; }
    /// <summary>Creates an xs:anyURI item for the value.</summary>
    public XsAnyUri(string value) { Value = value ?? throw new ArgumentNullException(nameof(value)); }
    /// <summary>Returns an xs:anyURI item for the value.</summary>
    public static XsAnyUri Of(string value) => new(value);
    /// <inheritdoc/>
    public override string StringValue => Value;
    /// <inheritdoc/>
    public XsType Type => XsType.AnyUri;
    /// <inheritdoc/>
    public override string ToString() => Value;
}

/// <summary>xs:QName.</summary>
public sealed class XsQName : ItemBase, IAtomicValue
{
    /// <summary>The value as a <c>QName</c>.</summary>
    public QName Value { get; }
    /// <summary>Creates an xs:QName item for the value.</summary>
    public XsQName(QName value) { Value = value; }
    /// <summary>Returns an xs:QName item for the value.</summary>
    public static XsQName Of(QName v) => new(v);
    /// <inheritdoc/>
    public override string StringValue => Value.ToString();
    /// <inheritdoc/>
    public XsType Type => XsType.QName;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}
