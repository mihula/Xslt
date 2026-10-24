using System.Globalization;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Transform.Formatting;

/// <summary>
/// Registers format-number, format-date, format-time and format-dateTime in the stylesheet function library.
/// format-number reads the stylesheet's decimal formats through <paramref name="formats"/>, which belongs to the compilation.
/// </summary>
internal static class FormattingFunctions
{
    public static void Register(FunctionLibrary l, DecimalFormats formats)
    {
        l.RegisterFn("format-number", 2, 3, (c, a) =>
        {
            var value = NumericOrNull(a[0], "format-number", c.Static.XPath10Compatibility);
            string picture = StringArg(a[1], "format-number") ?? throw TypeError("format-number", "the picture must not be the empty sequence");
            string? name = a.Length > 2 ? StringArg(a[2], "format-number") : null;
            var fmt = formats.Get(name, c.Namespaces);
            return XsString.Of(NumberPicture.Format(value, picture, fmt));
        });
        Date(l, "format-dateTime", XsType.DateTime);
        Date(l, "format-date", XsType.Date);
        Date(l, "format-time", XsType.Time);
    }

    private static void Date(FunctionLibrary l, string name, XsType type)
    {
        l.RegisterFn(name, 2, 5, (c, a) =>
        {
            var v = Typed(a[0], name, type);
            if (v == null) return Seq.Empty;
            string picture = StringArg(a[1], name) ?? throw TypeError(name, "the picture must not be the empty sequence");
            string? lang = a.Length > 2 ? StringArg(a[2], name) : null;
            string? calendar = a.Length > 3 ? StringArg(a[3], name) : null;
            string? place = a.Length > 4 ? StringArg(a[4], name) : null;
            return XsString.Of(DateFormatter.Format(v, picture, lang, calendar, place, c.Namespaces, XPath.Security.LimitChecks.MaxString(c)));
        });
    }

    internal static XPathDynamicException TypeError(string fn, string message) => new("XPTY0004", $"fn:{fn}: {message}");

    private static IAtomicValue? Single(ISequence arg, string fn)
    {
        if (arg.Count == 0) return null;
        if (arg.Count > 1) throw TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        return Atomics.AtomizeItem(arg[0]);
    }

    internal static string? StringArg(ISequence arg, string fn)
    {
        var v = Single(arg, fn);
        if (v == null) return null;
        if (v is XsString or XsUntypedAtomic || v.Type == XsType.AnyUri) return v.StringValue;
        throw TypeError(fn, $"expected a string but found {v.Type}");
    }

    internal static IAtomicValue? Typed(ISequence arg, string fn, XsType expected)
    {
        var v = Single(arg, fn);
        if (v == null) return null;
        if (v is XsUntypedAtomic) v = Atomics.Cast(v, expected);
        if (v.Type != expected) throw TypeError(fn, $"expected {expected} but found {v.Type}");
        return v;
    }

    internal static IAtomicValue? NumericOrNull(ISequence arg, string fn, bool compatibility)
    {
        // XPath 1.0 compatibility mode: only the first item counts and any value converts as number() does (NaN when it is not a number).
        var v = compatibility && arg.Count > 1 ? Atomics.AtomizeItem(arg[0]) : Single(arg, fn);
        if (v == null) return null;
        if (v is XsUntypedAtomic) v = Atomics.Cast(v, XsType.Double);
        if (v is XsInteger or XsDecimal or XsFloat or XsDouble or XsBigInteger) return v;
        if (compatibility)
        {
            if (v is XsBoolean b) return new XsDouble(b.Value ? 1 : 0);
            return double.TryParse(v.StringValue.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !v.StringValue.Contains(',')
                ? new XsDouble(d)
                : new XsDouble(double.NaN);
        }
        throw TypeError(fn, $"expected a number but found {v.Type}");
    }
}
