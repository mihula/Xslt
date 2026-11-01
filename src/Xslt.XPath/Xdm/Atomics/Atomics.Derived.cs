using Xslt.XPath.Ast;
using System.Globalization;
using System.Numerics;

namespace Xslt.XPath.Xdm;

internal static partial class Atomics
{
    // ---------------------------------------------------------------- derived integer types

    /// <summary>True for xs:integer and every type derived from it.</summary>
    public static bool IsIntegerFamily(XsType t) =>
        t == XsType.Integer || (t >= XsType.Long && t <= XsType.UnsignedByte);

    /// <summary>Value-space bounds of the derived integer types (null = unbounded on that side).</summary>
    private static (BigInteger? Min, BigInteger? Max) Bounds(XsType t) => t switch
    {
        XsType.Long => (long.MinValue, long.MaxValue),
        XsType.Int => (int.MinValue, int.MaxValue),
        XsType.Short => (short.MinValue, short.MaxValue),
        XsType.Byte => (sbyte.MinValue, sbyte.MaxValue),
        XsType.NonNegativeInteger => (0, null),
        XsType.PositiveInteger => (1, null),
        XsType.NonPositiveInteger => (null, 0),
        XsType.NegativeInteger => (null, -1),
        XsType.UnsignedLong => (0, ulong.MaxValue),
        XsType.UnsignedInt => (0, uint.MaxValue),
        XsType.UnsignedShort => (0, ushort.MaxValue),
        XsType.UnsignedByte => (0, byte.MaxValue),
        _ => (null, null),
    };

    /// <summary>Direct base type in the XML Schema hierarchy (atomic types supported here).</summary>
    private static XsType? BaseTypeOf(XsType t) => t switch
    {
        XsType.Integer => XsType.Decimal,
        XsType.Long or XsType.NonNegativeInteger or XsType.NonPositiveInteger => XsType.Integer,
        XsType.Int => XsType.Long,
        XsType.Short => XsType.Int,
        XsType.Byte => XsType.Short,
        XsType.NegativeInteger => XsType.NonPositiveInteger,
        XsType.PositiveInteger or XsType.UnsignedLong => XsType.NonNegativeInteger,
        XsType.UnsignedInt => XsType.UnsignedLong,
        XsType.UnsignedShort => XsType.UnsignedInt,
        XsType.UnsignedByte => XsType.UnsignedShort,
        XsType.NormalizedString or XsType.Token or XsType.Language or XsType.NmToken or XsType.Name or XsType.NcName or XsType.Id or XsType.IdRef or XsType.Entity => StringBaseOf(t),
        _ => null,
    };

    /// <summary>True when <paramref name="sub"/> equals or derives (transitively) from <paramref name="sup"/> within the integer chain.</summary>
    public static bool IsDerivedFrom(XsType sub, XsType sup)
    {
        for (XsType? t = sub; t != null; t = BaseTypeOf(t.Value))
            if (t == sup) return true;
        return false;
    }

    /// <summary>Lowest common ancestor of two integer-family types (xs:integer when unrelated).</summary>
    public static XsType CommonIntegerType(XsType a, XsType b)
    {
        for (XsType? t = a; t != null; t = BaseTypeOf(t.Value))
            if (IsDerivedFrom(b, t.Value)) return t.Value == XsType.Decimal ? XsType.Integer : t.Value;
        return XsType.Integer;
    }

    private static string DerivedName(XsType t) => "xs:" + char.ToLowerInvariant(t.ToString()[0]) + t.ToString()[1..];

    private static bool InRange(XsType t, BigInteger v)
    {
        var (min, max) = Bounds(t);
        return (min == null || v >= min) && (max == null || v <= max);
    }

    /// <summary>Casts to one of the derived integer types (value-space check -> FORG0001).</summary>
    private static IAtomicValue CastToDerivedInteger(IAtomicValue v, XsType target)
    {
        BigInteger big;
        switch (v)
        {
            case XsString or XsUntypedAtomic:
                var s = Trim(v.StringValue);
                if (!IsIntegerLexical(s)) throw BadLexical(s, target);
                big = BigInteger.Parse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                break;
            case XsInteger i: big = i.Value; break;
            case XsBigInteger b: big = b.Value; break;
            case XsBoolean b: big = b.Value ? 1 : 0; break;
            case XsDecimal d: big = DecimalMath.Truncate(d); break;
            case XsDouble or XsFloat:
                double dv = v is XsDouble xd ? xd.Value : ((XsFloat)v).Value;
                if (double.IsNaN(dv) || double.IsInfinity(dv)) throw new XPathDynamicException("FOCA0002", $"Cannot cast NaN or INF to {DerivedName(target)}");
                big = new BigInteger(Math.Truncate(dv));
                break;
            default: throw BadCast(v, target);
        }
        if (!InRange(target, big)) throw new XPathDynamicException("FORG0001", $"Value {big} is out of range for {DerivedName(target)}");
        return MakeInteger(big, target);
    }

    private static BigInteger ToBig(IAtomicValue v) => v is XsBigInteger b ? b.Value : ((XsInteger)v).Value;

    /// <summary>Arithmetic when an xs:integer operand exceeds 64 bits (results are plain xs:integer, div gives xs:decimal).</summary>
    private static IAtomicValue BigIntegerOp(BinaryOp op, BigInteger x, BigInteger y)
    {
        switch (op)
        {
            case BinaryOp.Add: return MakeInteger(x + y, XsType.Integer);
            case BinaryOp.Sub: return MakeInteger(x - y, XsType.Integer);
            case BinaryOp.Mul: return MakeInteger(x * y, XsType.Integer);
            case BinaryOp.Div:
                if (y.IsZero) throw DivZero();
                return DecimalMath.Div(XsDecimal.FromScaled(x, 0), XsDecimal.FromScaled(y, 0));
            case BinaryOp.IDiv:
                if (y.IsZero) throw DivZero();
                return MakeInteger(BigInteger.Divide(x, y), XsType.Integer);
            default:
                if (y.IsZero) throw DivZero();
                return MakeInteger(BigInteger.Remainder(x, y), XsType.Integer);
        }
    }

    internal static IAtomicValue MakeInteger(BigInteger big, XsType type)
    {
        if (big >= long.MinValue && big <= long.MaxValue)
            return type == XsType.Integer ? XsInteger.Of((long)big) : new XsInteger((long)big, type);
        return new XsBigInteger(big, type);
    }

    /// <summary>Cast hook for the integer family and binary types. Returns null when <paramref name="target"/> is not handled here.</summary>
    private static IAtomicValue? CastExtra(IAtomicValue v, XsType target)
    {
        if (target >= XsType.Long && target <= XsType.UnsignedByte) return CastToDerivedInteger(v, target);
        if (target >= XsType.NormalizedString && target <= XsType.Entity) return CastToDerivedString(v, target);
        if (target == XsType.Integer && v is XsInteger { Type: not XsType.Integer } di) return XsInteger.Of(di.Value);
        if (target == XsType.Integer && v is XsBigInteger bi) return bi.Value >= long.MinValue && bi.Value <= long.MaxValue ? XsInteger.Of((long)bi.Value) : new XsBigInteger(bi.Value, XsType.Integer);
        if (v is XsBigInteger b2)
        {
            switch (target)
            {
                case XsType.Decimal: return XsDecimal.FromScaled(b2.Value, 0);
                case XsType.Double: return new XsDouble((double)b2.Value);
                case XsType.Float: return new XsFloat((float)b2.Value);
                case XsType.Boolean: return XsBoolean.Of(!b2.Value.IsZero);
            }
        }
        if (target == XsType.AnyUri && v is XsString or XsUntypedAtomic && !Functions.QNameUriFunctions.IsStructurallyValidUri(Collapse(v.StringValue)))
            throw BadLexical(v.StringValue, target);
        if (target == XsType.HexBinary || target == XsType.Base64Binary) return CastToBinary(v, target);
        return null;
    }
}

/// <summary>
/// An integer outside the 64-bit range (reachable through xs:unsignedLong above long.MaxValue). Kept separate from
/// <see cref="XsInteger"/> so the common path stays a plain long. Arithmetic treats it as a decimal (gap: result type).
/// </summary>
public sealed class XsBigInteger : ItemBase, IAtomicValue
{
    /// <summary>The value.</summary>
    public BigInteger Value { get; }
    private readonly XsType _type;
    internal XsBigInteger(BigInteger value, XsType type) { Value = value; _type = type; }
    /// <summary>The canonical lexical form.</summary>
    public override string StringValue => Value.ToString(CultureInfo.InvariantCulture);
    /// <inheritdoc/>
    public XsType Type => _type;
    /// <inheritdoc/>
    public override string ToString() => StringValue;
}
