using Xslt.XPath.Ast;

namespace Xslt.XPath.Xdm;

/// <summary>Date, time and duration support: casting, comparison and arithmetic (F&amp;O 10, 17).</summary>
internal static partial class Atomics
{
    [ThreadStatic] private static int? _ambientTimezone;

    /// <summary>The implicit timezone in effect for comparisons (the evaluating context's, else the process-wide default).</summary>
    internal static int EffectiveTimezone => _ambientTimezone ?? ImplicitTimezoneMinutes;

    private sealed class TzScope(int? previous) : IDisposable
    {
        public void Dispose() => _ambientTimezone = previous;
    }

    /// <summary>Makes <paramref name="tz"/> the implicit timezone of this thread until disposed (null leaves it unchanged).</summary>
    internal static IDisposable? PushTimezone(int? tz)
    {
        if (tz == null) return null;
        var scope = new TzScope(_ambientTimezone);
        _ambientTimezone = tz;
        return scope;
    }

    public static bool IsDateTimeFamily(XsType t) => t >= XsType.Date && t <= XsType.GMonth;
    public static bool IsDuration(IAtomicValue v) => v is XsDuration;
    private static bool IsYm(IAtomicValue v) => v.Type == XsType.YearMonthDuration;
    private static bool IsDt(IAtomicValue v) => v.Type == XsType.DayTimeDuration;

    private static XPathDynamicException Bad2(string op, IAtomicValue a, IAtomicValue b) =>
        new("XPTY0004", $"Operator {op} is not defined for {a.Type} and {b.Type}");

    // ================================================================ casting

    private static IAtomicValue CastDateTime(IAtomicValue v, XsType target)
    {
        if (v is XsString or XsUntypedAtomic)
        {
            string s = v.StringValue;
            return target switch
            {
                XsType.Date => XsDate.Parse(s),
                XsType.DateTime => XsDateTime.Parse(s),
                XsType.Time => XsTime.Parse(s),
                XsType.Duration => XsDuration.Parse(s),
                XsType.YearMonthDuration => XsYearMonthDuration.Parse(s),
                XsType.DayTimeDuration => XsDayTimeDuration.Parse(s),
                XsType.GYearMonth => XsGYearMonth.Parse(s),
                XsType.GYear => XsGYear.Parse(s),
                XsType.GMonthDay => XsGMonthDay.Parse(s),
                XsType.GDay => XsGDay.Parse(s),
                XsType.GMonth => XsGMonth.Parse(s),
                _ => throw BadCast(v, target),
            };
        }
        switch (v)
        {
            case XsDateTime dt:
                {
                    int? tz = dt.TimezoneMinutes;
                    switch (target)
                    {
                        case XsType.Date: return new XsDate(dt.Year, dt.Month, dt.Day, tz);
                        case XsType.Time: return new XsTime(dt.Hour, dt.Minute, dt.Second, tz);
                        case XsType.GYearMonth: return new XsGYearMonth(dt.Year, dt.Month, tz);
                        case XsType.GYear: return new XsGYear(dt.Year, tz);
                        case XsType.GMonthDay: return new XsGMonthDay(dt.Month, dt.Day, tz);
                        case XsType.GDay: return new XsGDay(dt.Day, tz);
                        case XsType.GMonth: return new XsGMonth(dt.Month, tz);
                    }
                    break;
                }
            case XsDate d:
                {
                    int? tz = d.TimezoneMinutes;
                    switch (target)
                    {
                        case XsType.DateTime: return new XsDateTime(d.Year, d.Month, d.Day, 0, 0, 0, tz);
                        case XsType.GYearMonth: return new XsGYearMonth(d.Year, d.Month, tz);
                        case XsType.GYear: return new XsGYear(d.Year, tz);
                        case XsType.GMonthDay: return new XsGMonthDay(d.Month, d.Day, tz);
                        case XsType.GDay: return new XsGDay(d.Day, tz);
                        case XsType.GMonth: return new XsGMonth(d.Month, tz);
                    }
                    break;
                }
            case XsDuration du:
                switch (target)
                {
                    case XsType.Duration: return XsDuration.Of(du.Months, du.Seconds);
                    case XsType.YearMonthDuration: return new XsYearMonthDuration(du.Months);
                    case XsType.DayTimeDuration: return new XsDayTimeDuration(du.Seconds);
                }
                break;
        }
        throw BadCast(v, target);
    }

    // ================================================================ instants

    /// <summary>Seconds since 1970-01-01T00:00:00Z of the (first moment of the) value; timezone-less values use <paramref name="tz"/>.</summary>
    internal static decimal Instant(IAtomicValue v, int tz)
    {
        switch (v)
        {
            case XsDateTime dt: return dt.LocalDays * 86400m + dt.SecondsOfDay - (dt.TimezoneMinutes ?? tz) * 60m;
            case XsDate d: return XsDate.DaysFromCivil(d.Year, d.Month, d.Day) * 86400m - (d.TimezoneMinutes ?? tz) * 60m;
            case XsTime t: return t.SecondsOfDay - (t.TimezoneMinutes ?? tz) * 60m;
            case XsGYearMonth g: return XsDate.DaysFromCivil(g.Year, g.Month, 1) * 86400m - (g.TimezoneMinutes ?? tz) * 60m;
            case XsGYear g: return XsDate.DaysFromCivil(g.Year, 1, 1) * 86400m - (g.TimezoneMinutes ?? tz) * 60m;
            case XsGMonthDay g: return XsDate.DaysFromCivil(1972, g.Month, g.Day) * 86400m - (g.TimezoneMinutes ?? tz) * 60m;
            case XsGDay g: return XsDate.DaysFromCivil(1972, 12, g.Day) * 86400m - (g.TimezoneMinutes ?? tz) * 60m;
            case XsGMonth g: return XsDate.DaysFromCivil(1972, g.Month, 1) * 86400m - (g.TimezoneMinutes ?? tz) * 60m;
            default: throw new InvalidOperationException();
        }
    }

    /// <summary>Hash consistent with <see cref="DateTimeEquals"/>.</summary>
    internal static int DateTimeHash(IAtomicValue v) =>
        v is XsDuration d ? HashCode.Combine(d.Months, d.Seconds) : HashCode.Combine((int)v.Type, Instant(v, EffectiveTimezone));

    /// <summary>The "eq" relation of two date/time/duration values; false (never an error) when the types are not comparable.</summary>
    internal static bool DateTimeEquals(IAtomicValue a, IAtomicValue b)
    {
        if (a is XsDuration da) return b is XsDuration db && da.Months == db.Months && da.Seconds == db.Seconds;
        if (a.Type != b.Type) return false;
        int tz = EffectiveTimezone;
        return Instant(a, tz) == Instant(b, tz);
    }

    private static bool DtValueCompare(BinaryOp op, IAtomicValue a, IAtomicValue b)
    {
        if (a is XsDuration da && b is XsDuration db)
        {
            if (op == BinaryOp.ValEq) return da.Months == db.Months && da.Seconds == db.Seconds;
            if (op == BinaryOp.ValNe) return da.Months != db.Months || da.Seconds != db.Seconds;
            return Apply(op, CompareDurations(da, db), false);
        }
        if (a.Type != b.Type || a is XsDuration) throw new XPathDynamicException("XPTY0004", $"Cannot compare {a.Type} with {b.Type}");
        bool ordered = a.Type is XsType.DateTime or XsType.Date or XsType.Time;
        if (!ordered && op != BinaryOp.ValEq && op != BinaryOp.ValNe)
            throw new XPathDynamicException("XPTY0004", $"{a.Type} supports only eq and ne");
        int tz = EffectiveTimezone;
        return Apply(op, Instant(a, tz).CompareTo(Instant(b, tz)), false);
    }

    private static int CompareDurations(XsDuration a, XsDuration b)
    {
        if (IsYm(a) && IsYm(b)) return a.Months.CompareTo(b.Months);
        if (IsDt(a) && IsDt(b)) return a.Seconds.CompareTo(b.Seconds);
        throw new XPathDynamicException("XPTY0004", $"Cannot order {a.Type} with {b.Type}");
    }

    private static int DtCompare(IAtomicValue a, IAtomicValue b)
    {
        if (a is XsDuration da && b is XsDuration db) return CompareDurations(da, db);
        if (a.Type != b.Type || a.Type is not (XsType.DateTime or XsType.Date or XsType.Time))
            throw new XPathDynamicException("XPTY0004", $"Cannot order {a.Type} with {b.Type}");
        int tz = EffectiveTimezone;
        return Instant(a, tz).CompareTo(Instant(b, tz));
    }

    // ================================================================ arithmetic

    private static bool IsDateLike(IAtomicValue v) => v is XsDateTime or XsDate or XsTime;
    private static bool IsNumber(IAtomicValue v) => v.Type is XsType.Integer or XsType.Decimal or XsType.Float or XsType.Double;

    private static XPathDynamicException DurOverflow() => new("FODT0002", "Duration overflow");

    private static IAtomicValue DtArithmetic(BinaryOp op, IAtomicValue a, IAtomicValue b)
    {
        if (a is XsUntypedAtomic) a = Cast(a, XsType.Double);
        if (b is XsUntypedAtomic) b = Cast(b, XsType.Double);
        try
        {
            switch (op)
            {
                case BinaryOp.Add:
                    if (a is XsDuration x && b is XsDuration y)
                    {
                        if (IsYm(x) && IsYm(y)) return new XsYearMonthDuration(checked(x.Months + y.Months));
                        if (IsDt(x) && IsDt(y)) return new XsDayTimeDuration(x.Seconds + y.Seconds);
                    }
                    else if (IsDateLike(a) && b is XsDuration d1) return AddDuration(a, d1, 1);
                    else if (a is XsDuration d2 && IsDateLike(b)) return AddDuration(b, d2, 1);
                    throw Bad2("+", a, b);
                case BinaryOp.Sub:
                    if (a is XsDuration sx && b is XsDuration sy)
                    {
                        if (IsYm(sx) && IsYm(sy)) return new XsYearMonthDuration(checked(sx.Months - sy.Months));
                        if (IsDt(sx) && IsDt(sy)) return new XsDayTimeDuration(sx.Seconds - sy.Seconds);
                    }
                    else if (IsDateLike(a) && IsDateLike(b) && a.Type == b.Type)
                    {
                        int tz = EffectiveTimezone;
                        return new XsDayTimeDuration(Instant(a, tz) - Instant(b, tz));
                    }
                    else if (IsDateLike(a) && b is XsDuration sd) return AddDuration(a, sd, -1);
                    throw Bad2("-", a, b);
                case BinaryOp.Mul:
                    if (a is XsDuration ma && IsNumber(b)) return ScaleDuration(ma, b, false);
                    if (b is XsDuration mb && IsNumber(a)) return ScaleDuration(mb, a, false);
                    throw Bad2("*", a, b);
                case BinaryOp.Div:
                    if (a is XsDuration da && IsNumber(b)) return ScaleDuration(da, b, true);
                    if (a is XsDuration n && b is XsDuration m)
                    {
                        if (IsYm(n) && IsYm(m))
                            return m.Months == 0 ? throw new XPathDynamicException("FOAR0001", "Division by zero") : new XsDecimal((decimal)n.Months / m.Months);
                        if (IsDt(n) && IsDt(m))
                            return m.Seconds == 0 ? throw new XPathDynamicException("FOAR0001", "Division by zero") : new XsDecimal(n.Seconds / m.Seconds);
                    }
                    throw Bad2("div", a, b);
                default:
                    throw Bad2(op.ToString(), a, b);
            }
        }
        catch (OverflowException) { throw DurOverflow(); }
    }

    private static IAtomicValue AddDuration(IAtomicValue t, XsDuration d, int sign)
    {
        if (IsYm(d))
        {
            long months = checked(sign * d.Months);
            switch (t)
            {
                case XsDateTime dt: return dt.AddMonths(months);
                case XsDate date:
                    {
                        var r = new XsDateTime(date.Year, date.Month, date.Day, 0, 0, 0, date.TimezoneMinutes).AddMonths(months);
                        return new XsDate(r.Year, r.Month, r.Day, date.TimezoneMinutes);
                    }
            }
        }
        else if (IsDt(d))
        {
            decimal secs = sign * d.Seconds;
            switch (t)
            {
                case XsDateTime dt: return dt.AddSeconds(secs);
                case XsDate date:
                    {
                        var r = new XsDateTime(date.Year, date.Month, date.Day, 0, 0, 0, date.TimezoneMinutes).AddSeconds(secs);
                        return new XsDate(r.Year, r.Month, r.Day, date.TimezoneMinutes);
                    }
                case XsTime time: return XsTime.FromSeconds(time.SecondsOfDay + secs, time.TimezoneMinutes);
            }
        }
        throw Bad2(sign > 0 ? "+" : "-", t, d);
    }

    private static long RoundHalfUp(decimal x)
    {
        decimal r = Math.Floor(x + 0.5m);
        if (r < long.MinValue || r > long.MaxValue) throw DurOverflow();
        return (long)r;
    }

    private static IAtomicValue ScaleDuration(XsDuration d, IAtomicValue n, bool divide)
    {
        if (d.Type is not (XsType.YearMonthDuration or XsType.DayTimeDuration)) throw Bad2(divide ? "div" : "*", d, n);
        bool ym = IsYm(d);
        decimal factor;
        if (n is XsBigInteger big) n = new XsDouble((double)big.Value);   // SEC12 (F8): beyond 64 bits the factor goes through the floating-point branch
        if (n is XsDouble or XsFloat)
        {
            double f = n is XsDouble dd ? dd.Value : ((XsFloat)n).Value;
            if (double.IsNaN(f)) throw new XPathDynamicException("FOCA0005", "NaN supplied as a duration operand");
            if (double.IsInfinity(f))
            {
                if (divide) return ym ? new XsYearMonthDuration(0) : new XsDayTimeDuration(0);
                if ((ym ? d.Months : d.Seconds) == 0) throw new XPathDynamicException("FOCA0005", "INF * 0");
                throw DurOverflow();
            }
            if (divide && f == 0) throw DurOverflow();
            double af = Math.Abs(f);
            if (f != 0 && (af >= 1e27 || af < 1e-27))
            {
                // outside the decimal range: compute in floating point
                double basis = ym ? d.Months : (double)d.Seconds;
                double r = divide ? basis / f : basis * f;
                if (double.IsNaN(r) || double.IsInfinity(r) || Math.Abs(r) >= 7e28) throw DurOverflow();
                if (ym)
                {
                    double rr = Math.Floor(r + 0.5);
                    if (rr < -9.2e18 || rr > 9.2e18) throw DurOverflow();
                    return new XsYearMonthDuration((long)rr);
                }
                return new XsDayTimeDuration((decimal)r);
            }
            factor = (decimal)f;
        }
        else factor = n is XsInteger i ? i.Value : ((XsDecimal)n).ToDecimalLossy();
        if (divide && factor == 0) throw DurOverflow();
        if (ym)
        {
            decimal v = divide ? d.Months / factor : d.Months * factor;
            return new XsYearMonthDuration(RoundHalfUp(v));
        }
        return new XsDayTimeDuration(divide ? d.Seconds / factor : d.Seconds * factor);
    }
}
