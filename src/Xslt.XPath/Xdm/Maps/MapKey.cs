using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

/// <summary>
/// Key equality of XDM maps: <c>op:same-key</c> (F&amp;O 3.1 section 17.1.1). Numeric keys are the same when they are equal under <c>eq</c>
/// (NaN equals NaN); xs:string, xs:anyURI and xs:untypedAtomic compare as strings by codepoints; date/time keys are the same when both have or
/// both lack a timezone and compare equal; values of unrelated types are never the same key. Never throws.
/// </summary>
public sealed class MapKeyComparer : IEqualityComparer<IAtomicValue>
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
        }
        else if (a.Type != b.Type && !(IsDuration(a.Type) && IsDuration(b.Type)))
            return false;
        if (HasTimezone(a) != HasTimezone(b)) return false;
        try { return Atomics.ValueCompare(BinaryOp.ValEq, a, b); }
        catch (XPathException) { return false; }
    }

    public int GetHashCode(IAtomicValue v)
    {
        if (IsStringLike(v)) return string.GetHashCode(v.StringValue, StringComparison.Ordinal);
        if (IsNumeric(v, out double d))
        {
            if (double.IsNaN(d)) return 0x7ff8;
            float f = (float)d;                  // eq may compare as float (xs:float with xs:decimal), so hash at float precision
            return f == 0 ? 0 : f.GetHashCode();
        }
        if (v is XsBoolean b) return b.Value ? 1 : 2;
        return (int)v.Type;                       // dates, durations, QNames, binary: bucket by type, resolved by eq
    }
}
