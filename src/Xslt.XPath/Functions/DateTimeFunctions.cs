using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>Date, time and duration functions of F&amp;O 1.0 (sections 10.5 to 10.8) and the corresponding xs: constructors.</summary>
internal static class DateTimeFunctions
{
    public static readonly (string Name, XsType Type)[] ConstructorTypes =
    [
        ("date", XsType.Date), ("dateTime", XsType.DateTime), ("time", XsType.Time),
        ("duration", XsType.Duration), ("yearMonthDuration", XsType.YearMonthDuration), ("dayTimeDuration", XsType.DayTimeDuration),
        ("gYearMonth", XsType.GYearMonth), ("gYear", XsType.GYear), ("gMonthDay", XsType.GMonthDay),
        ("gDay", XsType.GDay), ("gMonth", XsType.GMonth),
    ];

    /// <summary>Single optional atomic argument converted to <paramref name="expected"/> (untypedAtomic is cast).</summary>
    private static IAtomicValue? Opt(ISequence arg, string fn, XsType expected)
    {
        if (arg.Count == 0) return null;
        if (arg.Count > 1) throw Conv.TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        var v = Atomics.AtomizeItem(arg[0]);
        if (v is XsUntypedAtomic) v = Atomics.Cast(v, expected);
        if (!AtomicTypes.IsInstance(v, expected)) throw Conv.TypeError(fn, $"expected {expected} but found {v.Type}");
        return v;
    }

    private static XsDayTimeDuration TzDuration(int? tz) => new((decimal)tz!.Value * 60m);

    public static void Register(FunctionLibrary l)
    {
        l.RegisterFn("current-dateTime", 0, 0, static (c, _) => Now(c));
        l.RegisterFn("current-date", 0, 0, static (c, _) => Atomics.Cast(Now(c), XsType.Date));
        l.RegisterFn("current-time", 0, 0, static (c, _) => Atomics.Cast(Now(c), XsType.Time));
        l.RegisterFn("implicit-timezone", 0, 0, static (c, _) => TzDuration(c.ImplicitTimezoneMinutes));

        l.RegisterFn("dateTime", 2, 2, static (_, a) => MakeDateTime(a));

        // durations
        Dur(l, "years-from-duration", d => XsInteger.Of(d.Months / 12));
        Dur(l, "months-from-duration", d => XsInteger.Of(d.Months % 12));
        Dur(l, "days-from-duration", d => XsInteger.Of((long)Math.Truncate(d.Seconds / 86400m)));
        Dur(l, "hours-from-duration", d => XsInteger.Of((long)Math.Truncate(d.Seconds % 86400m / 3600m)));
        Dur(l, "minutes-from-duration", d => XsInteger.Of((long)Math.Truncate(d.Seconds % 3600m / 60m)));
        Dur(l, "seconds-from-duration", d => new XsDecimal(d.Seconds % 60m));

        // dateTime
        Get<XsDateTime>(l, "year-from-dateTime", XsType.DateTime, v => XsInteger.Of(v.Year));
        Get<XsDateTime>(l, "month-from-dateTime", XsType.DateTime, v => XsInteger.Of(v.Month));
        Get<XsDateTime>(l, "day-from-dateTime", XsType.DateTime, v => XsInteger.Of(v.Day));
        Get<XsDateTime>(l, "hours-from-dateTime", XsType.DateTime, v => XsInteger.Of(v.Hour));
        Get<XsDateTime>(l, "minutes-from-dateTime", XsType.DateTime, v => XsInteger.Of(v.Minute));
        Get<XsDateTime>(l, "seconds-from-dateTime", XsType.DateTime, v => new XsDecimal(v.Second));
        Get<XsDateTime>(l, "timezone-from-dateTime", XsType.DateTime, v => Tz(v.TimezoneMinutes));
        // date
        Get<XsDate>(l, "year-from-date", XsType.Date, v => XsInteger.Of(v.Year));
        Get<XsDate>(l, "month-from-date", XsType.Date, v => XsInteger.Of(v.Month));
        Get<XsDate>(l, "day-from-date", XsType.Date, v => XsInteger.Of(v.Day));
        Get<XsDate>(l, "timezone-from-date", XsType.Date, v => Tz(v.TimezoneMinutes));
        // time
        Get<XsTime>(l, "hours-from-time", XsType.Time, v => XsInteger.Of(v.Hour));
        Get<XsTime>(l, "minutes-from-time", XsType.Time, v => XsInteger.Of(v.Minute));
        Get<XsTime>(l, "seconds-from-time", XsType.Time, v => new XsDecimal(v.Second));
        Get<XsTime>(l, "timezone-from-time", XsType.Time, v => Tz(v.TimezoneMinutes));

        l.RegisterFn("adjust-dateTime-to-timezone", 1, 2, static (c, a) => Adjust(c, a, "fn:adjust-dateTime-to-timezone", XsType.DateTime));
        l.RegisterFn("adjust-date-to-timezone", 1, 2, static (c, a) => Adjust(c, a, "fn:adjust-date-to-timezone", XsType.Date));
        l.RegisterFn("adjust-time-to-timezone", 1, 2, static (c, a) => Adjust(c, a, "fn:adjust-time-to-timezone", XsType.Time));
    }

    private static ISequence Tz(int? tz) => tz == null ? Seq.Empty : TzDuration(tz);

    private static void Dur(FunctionLibrary l, string name, Func<XsDuration, IAtomicValue> f) =>
        l.RegisterFn(name, 1, 1, (_, a) => Opt(a[0], "fn:" + name, XsType.Duration) is XsDuration d ? f(d) : Seq.Empty);

    private static void Get<T>(FunctionLibrary l, string name, XsType type, Func<T, ISequence> f) where T : class, IAtomicValue =>
        l.RegisterFn(name, 1, 1, (_, a) => Opt(a[0], "fn:" + name, type) is T v ? f(v) : Seq.Empty);

    private static XsDateTime Now(DynamicContext c)
    {
        int tz = c.ImplicitTimezoneMinutes;
        var local = c.CurrentDateTime.UtcDateTime.AddMinutes(tz);
        decimal sec = local.Second + (local.Ticks % TimeSpan.TicksPerSecond) / 10_000_000m;
        return new XsDateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, sec, tz);
    }

    private static ISequence MakeDateTime(ISequence[] a)
    {
        var d = (XsDate?)Opt(a[0], "fn:dateTime", XsType.Date);
        var t = (XsTime?)Opt(a[1], "fn:dateTime", XsType.Time);
        if (d == null || t == null) return Seq.Empty;
        if (d.TimezoneMinutes != null && t.TimezoneMinutes != null && d.TimezoneMinutes != t.TimezoneMinutes)
            throw new XPathDynamicException("FORG0008", "fn:dateTime: the date and time arguments have different timezones");
        return new XsDateTime(d.Year, d.Month, d.Day, t.Hour, t.Minute, t.Second, d.TimezoneMinutes ?? t.TimezoneMinutes);
    }

    private static ISequence Adjust(DynamicContext c, ISequence[] a, string fn, XsType type)
    {
        var v = Opt(a[0], fn, type);
        int? tz;
        if (a.Length == 1) tz = c.ImplicitTimezoneMinutes;
        else
        {
            var z = Opt(a[1], fn, XsType.DayTimeDuration) as XsDuration;
            if (z == null) tz = null;
            else
            {
                if (z.Seconds % 60m != 0 || Math.Abs(z.Seconds) > 14 * 3600m)
                    throw new XPathDynamicException("FODT0003", $"{fn}: invalid timezone duration {z.StringValue}");
                tz = (int)(z.Seconds / 60m);
            }
        }
        if (v == null) return Seq.Empty;
        switch (v)
        {
            case XsDate d: return d.AdjustToTimezone(tz);
            case XsDateTime dt:
                {
                    if (dt.TimezoneMinutes is not int old || tz is null) return dt.WithTimezone(tz);
                    return dt.AddSeconds((tz.Value - old) * 60m).WithTimezone(tz);
                }
            default:
                {
                    var t = (XsTime)v;
                    if (t.TimezoneMinutes is not int old || tz is null) return new XsTime(t.Hour, t.Minute, t.Second, tz);
                    return XsTime.FromSeconds(t.SecondsOfDay + (tz.Value - old) * 60m, tz);
                }
        }
    }
}
