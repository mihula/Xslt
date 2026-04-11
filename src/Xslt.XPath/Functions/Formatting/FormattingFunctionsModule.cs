using System.Globalization;
using System.Numerics;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// Work package X7: fn:format-integer, fn:format-number, fn:format-date/-dateTime/-time and fn:parse-ietf-date (XPath 3.0/3.1, never
/// registered for 2.0). This directory is the single implementation of the formatting logic; the XSLT side adapts to it later.
/// Named decimal formats need a stylesheet, which a plain XPath context lacks: a name is FODF1280 here.
/// </summary>
public sealed class FormattingFunctionsModule : IFunctionModule
{
    public void Register(FunctionRegistry r)
    {
        const XPathLanguageVersion V30 = XPathLanguageVersion.XPath30;
        const XPathLanguageVersion V31 = XPathLanguageVersion.XPath31;

        r.RegisterFn("format-integer", 2, 3, static (_, a) => FormatInteger(a), V30);
        r.RegisterFn("format-number", 2, 3, static (c, a) => FormatNumber(c, a), V30);
        foreach (var (name, type) in new[] { ("format-dateTime", XsType.DateTime), ("format-date", XsType.Date), ("format-time", XsType.Time) })
        {
            string n = name; var t = type;
            XPathFunction fn = (c, a) => FormatDate(c, a, n, t);
            r.RegisterFn(n, 2, 2, fn, V30);
            r.RegisterFn(n, 5, 5, fn, V30);
        }
        r.RegisterFn("parse-ietf-date", 1, 1, static (_, a) =>
        {
            string? s = Conv.StringOpt(a[0], "fn:parse-ietf-date");
            return s == null ? Seq.Empty : IetfDate.Parse(s);
        }, V31);
    }

    private static XPathException TypeError(string fn, string message) => new("XPTY0004", $"fn:{fn}: {message}");

    private static IAtomicValue? Single(ISequence arg, string fn)
    {
        if (arg.Count == 0) return null;
        if (arg.Count > 1) throw TypeError(fn, "a sequence of more than one item is not allowed as the argument");
        return Atomics.AtomizeItem(arg[0]);
    }

    private static string? StringArg(ISequence arg, string fn)
    {
        var v = Single(arg, fn);
        if (v == null) return null;
        if (v is XsString or XsUntypedAtomic || v.Type == XsType.AnyUri) return v.StringValue;
        throw TypeError(fn, $"expected a string but found {v.Type}");
    }

    private static ISequence FormatInteger(ISequence[] a)
    {
        var v = Single(a[0], "format-integer");
        if (v is XsUntypedAtomic u) v = Atomics.Cast(u, XsType.Integer);
        string picture = StringArg(a[1], "format-integer") ?? throw TypeError("format-integer", "the picture must not be the empty sequence");
        string? lang = a.Length > 2 ? StringArg(a[2], "format-integer") : null;
        if (v == null) return XsString.Empty;
        BigInteger n = v switch
        {
            XsInteger i => i.Value,
            XsBigInteger b => b.Value,
            _ => throw TypeError("format-integer", $"expected xs:integer but found {v.Type}"),
        };
        return XsString.Of(IntegerFormatter.Format(n, picture, lang));
    }

    private static ISequence FormatNumber(DynamicContext c, ISequence[] a)
    {
        var v = Single(a[0], "format-number");
        if (v is XsUntypedAtomic u) v = Atomics.Cast(u, XsType.Double);
        if (v != null && v is not (XsInteger or XsDecimal or XsFloat or XsDouble or XsBigInteger))
            throw TypeError("format-number", $"expected a number but found {v.Type}");
        string picture = StringArg(a[1], "format-number") ?? throw TypeError("format-number", "the picture must not be the empty sequence");
        var fmt = DecimalFormat.Default;
        if (a.Length > 2 && a[2].Count > 0)
        {
            if (a[2].Count > 1) throw TypeError("format-number", "the third argument must be a single item");
            switch (a[2][0])
            {
                case XdmMap map: fmt = DecimalFormat.FromMap(map); break;
                case IItem item:
                    string name = Atomics.AtomizeItem(item) is { } at && (at is XsString or XsUntypedAtomic || at.Type == XsType.AnyUri)
                        ? at.StringValue
                        : throw TypeError("format-number", "the third argument must be a string or a map");
                    fmt = NamedFormat(name, c);
                    break;
            }
        }
        return XsString.Of(NumberPicture.Format(v, picture, fmt));
    }

    private static DecimalFormat NamedFormat(string name, DynamicContext c)
    {
        string s = name.Trim();
        bool valid;
        if (s.StartsWith("Q{")) { int close = s.IndexOf('}'); valid = close > 0 && DecimalFormat.IsNCName(s[(close + 1)..]); }
        else
        {
            int colon = s.IndexOf(':');
            valid = colon < 0 ? DecimalFormat.IsNCName(s) : DecimalFormat.IsNCName(s[..colon]) && DecimalFormat.IsNCName(s[(colon + 1)..]);
        }
        throw new XPathException("FODF1280", valid ? $"No decimal format named '{name}' is available" : $"'{name}' is not a valid decimal format name");
    }

    private static ISequence FormatDate(DynamicContext c, ISequence[] a, string name, XsType expected)
    {
        var v = Single(a[0], name);
        if (v is XsUntypedAtomic u) v = Atomics.Cast(u, expected);
        if (v != null && v.Type != expected) throw TypeError(name, $"expected {expected} but found {v.Type}");
        string picture = StringArg(a[1], name) ?? throw TypeError(name, "the picture must not be the empty sequence");
        if (v == null)
        {
            if (a.Length == 5) { StringArg(a[2], name); StringArg(a[3], name); StringArg(a[4], name); }
            return Seq.Empty;
        }
        string? lang = a.Length > 2 ? StringArg(a[2], name) : null;
        string? calendar = a.Length > 3 ? StringArg(a[3], name) : null;
        string? place = a.Length > 4 ? StringArg(a[4], name) : null;
        return XsString.Of(DateFormatter.Format(v, picture, lang, calendar, place, c.Namespaces));
    }
}
