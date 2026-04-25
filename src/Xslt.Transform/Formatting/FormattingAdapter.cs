using System.Numerics;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using XP = Xslt.XPath.Functions.Formatting;

namespace Xslt.Transform.Formatting;

/// <summary>
/// Work package S4a: in XSLT 3.0 mode format-number, format-date/-time/-dateTime and xsl:number delegate to the single implementation of
/// number pictures, date pictures and numbering in <c>Xslt.XPath.Functions.Formatting</c> (X7). The XSLT 2.0 path keeps the classes of this
/// directory unchanged. What stays XSLT's: the named decimal formats come from the stylesheet's <c>xsl:decimal-format</c> declarations
/// (XTDE1280 for an unknown name), and the error codes are the ones XSLT 3.0 specifies.
/// </summary>
internal static class FormattingAdapter
{
    /// <summary>Overrides the 2.0 registrations of the formatting functions in a 3.0 library.</summary>
    public static void Register30(FunctionLibrary l, DecimalFormats formats)
    {
        l.RegisterFn("format-number", 2, 3, (c, a) =>
        {
            var value = FormattingFunctions.NumericOrNull(a[0], "format-number", c.Static.XPath10Compatibility);
            string picture = FormattingFunctions.StringArg(a[1], "format-number") ?? throw FormattingFunctions.TypeError("format-number", "the picture must not be the empty sequence");
            string? name = a.Length > 2 ? FormattingFunctions.StringArg(a[2], "format-number") : null;
            DecimalFormat df;
            try { df = formats.Get(name, c.Namespaces); }
            catch (XPathException e) when (e.ErrorCode == "XTDE1280") { throw new XPathException("FODF1280", e.Message); }   // XSLT 3.0: the error is the function's (F&O 3.0)
            var fmt = ToXPath(df);
            return XsString.Of(XP.NumberPicture.Format(value, picture, fmt));
        });
        Date(l, "format-dateTime", XsType.DateTime);
        Date(l, "format-date", XsType.Date);
        Date(l, "format-time", XsType.Time);
    }

    private static void Date(FunctionLibrary l, string name, XsType type)
    {
        l.RegisterFn(name, 2, 5, (c, a) =>
        {
            var v = FormattingFunctions.Typed(a[0], name, type);
            if (v == null) return Seq.Empty;
            string picture = FormattingFunctions.StringArg(a[1], name) ?? throw FormattingFunctions.TypeError(name, "the picture must not be the empty sequence");
            string? lang = a.Length > 2 ? FormattingFunctions.StringArg(a[2], name) : null;
            string? calendar = a.Length > 3 ? FormattingFunctions.StringArg(a[3], name) : null;
            string? place = a.Length > 4 ? FormattingFunctions.StringArg(a[4], name) : null;
            return XsString.Of(XP.DateFormatter.Format(v, picture, lang, calendar, place, c.Namespaces));
        });
    }

    public static XP.DecimalFormat ToXPath(DecimalFormat f) =>
        new(f.DecimalSeparator, f.GroupingSeparator, f.Infinity, f.MinusSign, f.NaN, f.Percent, f.PerMille, f.ZeroDigit, f.Digit, f.PatternSeparator, f.ExponentSeparator);

    /// <summary>xsl:number: the format token string applied to the place marker, by the shared numberer.</summary>
    public static string FormatNumbers(string format, IReadOnlyList<BigInteger?> numbers, NumberingOptions o) =>
        XP.NumberFormat.Parse(format).Format(numbers, new XP.NumberingOptions(o.Language, o.LetterValue, o.Ordinal, o.GroupingSeparator, o.GroupingSize));
}
