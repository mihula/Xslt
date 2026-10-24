using System.Globalization;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// The symbols of one decimal format (F&amp;O 3.1 section 4.7.2, XSLT 3.0 section 16.4.1). Characters are Unicode code points.
/// </summary>
internal sealed record DecimalFormat(
    int DecimalSeparator, int GroupingSeparator, string Infinity, int MinusSign, string NaN,
    int Percent, int PerMille, int ZeroDigit, int Digit, int PatternSeparator, int ExponentSeparator = 'e')
{
    /// <summary>The default (unnamed) decimal format.</summary>
    public static readonly DecimalFormat Default = new('.', ',', "Infinity", '-', "NaN", '%', 0x2030, '0', '#', ';');

    public static string Str(int codePoint) => char.ConvertFromUtf32(codePoint);

    /// <summary>True for a lexical NCName.</summary>
    public static bool IsNCName(string s)
    {
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; } catch (Exception e) when (e is System.Xml.XmlException or ArgumentException) { return false; }
    }

    private static readonly string[] CharKeys =
        ["decimal-separator", "grouping-separator", "exponent-separator", "minus-sign", "percent", "per-mille", "zero-digit", "digit", "pattern-separator"];

    /// <summary>
    /// Builds a decimal format from the options map of fn:format-number (properties not present take the default). FODF1280 for an unknown
    /// property, a value of the wrong kind or an invalid combination.
    /// </summary>
    public static DecimalFormat FromMap(XdmMap map, DecimalFormat? baseFormat = null)
    {
        var d = baseFormat ?? Default;
        foreach (var k in map.Keys)
        {
            if (k is not XsString ks || (Array.IndexOf(CharKeys, ks.Value) < 0 && ks.Value is not ("infinity" or "NaN" or "format-name")))
                throw new XPathDynamicException("FODF1280", $"'{k.StringValue}' is not a decimal format property");
        }
        int Cp(string key, int dflt)
        {
            if (!map.TryGet(XsString.Of(key), out var v)) return dflt;
            string s = SingleString(v, key);
            if (s.Length == 0 || s.Length != (char.IsHighSurrogate(s[0]) ? 2 : 1))
                throw new XPathDynamicException("FODF1280", $"The decimal format property '{key}' must be a single character");
            return char.ConvertToUtf32(s, 0);
        }
        string Str2(string key, string dflt) => map.TryGet(XsString.Of(key), out var v) ? SingleString(v, key) : dflt;
        var fmt = new DecimalFormat(
            Cp("decimal-separator", d.DecimalSeparator), Cp("grouping-separator", d.GroupingSeparator),
            Str2("infinity", d.Infinity), Cp("minus-sign", d.MinusSign), Str2("NaN", d.NaN),
            Cp("percent", d.Percent), Cp("per-mille", d.PerMille), Cp("zero-digit", d.ZeroDigit),
            Cp("digit", d.Digit), Cp("pattern-separator", d.PatternSeparator), Cp("exponent-separator", d.ExponentSeparator));
        fmt.Validate();
        return fmt;
    }

    private static string SingleString(ISequence v, string key)
    {
        if (v.Count != 1 || Atomics.AtomizeItem(v[0]) is not { } a || a is not (XsString or XsUntypedAtomic))
            throw new XPathDynamicException("XPTY0004", $"The decimal format property '{key}' must be a single string");
        return a.StringValue;
    }

    /// <summary>Checks that the zero digit is a digit of value zero and that the picture-significant characters are distinct (FODF1280).</summary>
    public void Validate()
    {
        string zd = Str(ZeroDigit);
        if (CharUnicodeInfo.GetUnicodeCategory(ZeroDigit) != UnicodeCategory.DecimalDigitNumber || CharUnicodeInfo.GetDecimalDigitValue(zd, 0) != 0)
            throw new XPathDynamicException("FODF1280", $"The zero-digit '{zd}' is not a digit with the value zero");
        var signs = new[] { DecimalSeparator, GroupingSeparator, ExponentSeparator, Percent, PerMille, ZeroDigit, Digit, PatternSeparator };
        if (signs.Distinct().Count() != signs.Length)
            throw new XPathDynamicException("FODF1280", "The characters of the decimal format are not distinct");
    }
}
