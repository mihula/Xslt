using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// The format-number function (F&amp;O 3.1 section 4.7 (XSLT 2.0 section 16.4)): analysis of the picture string and formatting of the number.
/// Numbers are handled as exact decimal digit strings, so doubles and decimals of any magnitude are formatted without loss.
/// </summary>
internal static class NumberPicture
{
    /// <summary>The analysed form of one sub-picture.</summary>
    private sealed class SubPicture
    {
        public string Prefix = "";
        public string Suffix = "";
        public int MinInt;
        public int MinFrac;
        public int MaxFrac;
        public List<int> IntGrouping = [];      // positions as written (digits to the right of each separator)
        public List<int> FracGrouping = [];
        public bool HasPercent;
        public bool HasPerMille;
        public bool HasDecimalSeparator;
        public int MaxInt;                      // digit signs in the integer part
        public bool HasExponent;
        public int ExpDigits;                   // minimum digits of the exponent
        public int RegularIntGroup;            // N when the integer groupings are N, 2N, 3N... (0 otherwise)
    }

    public static string Format(IAtomicValue? value, string picture, DecimalFormat fmt)
    {
        // Split the picture into sub-pictures (code point aware).
        var cps = ToCodePoints(picture);
        var parts = new List<List<int>> { new() };
        foreach (int cp in cps)
        {
            if (cp == fmt.PatternSeparator) parts.Add([]);
            else parts[^1].Add(cp);
        }
        if (parts.Count > 2) throw Error("The picture string contains more than one pattern separator");
        var positive = Analyse(parts[0], fmt);
        var negative = parts.Count == 2 ? Analyse(parts[1], fmt) : null;

        // NaN: the NaN symbol alone.
        bool negativeValue = false;
        bool isNaN = false, isInf = false;
        string intDigits = "", fracDigits = "";
        if (value == null) isNaN = true;
        else
        {
            switch (value)
            {
                case XsDouble d: isNaN = double.IsNaN(d.Value); isInf = double.IsInfinity(d.Value); negativeValue = double.IsNegative(d.Value); break;
                case XsFloat f: isNaN = float.IsNaN(f.Value); isInf = float.IsInfinity(f.Value); negativeValue = float.IsNegative(f.Value); break;
                case XsDecimal dec: negativeValue = dec.Sign < 0; break;
                case XsInteger i: negativeValue = i.Value < 0; break;
                case XsBigInteger bi: negativeValue = bi.Value.Sign < 0; break;
            }
        }
        if (isNaN) return fmt.NaN;

        var sub = negativeValue ? negative ?? positive : positive;
        string prefix = sub.Prefix, suffix = sub.Suffix;
        if (negativeValue && negative == null) prefix = DecimalFormat.Str(fmt.MinusSign) + positive.Prefix;
        if (isInf) return prefix + fmt.Infinity + suffix;

        int scale = sub.HasPercent ? 2 : sub.HasPerMille ? 3 : 0;
        // A double or float that overflows when scaled by 100 or 1000 is infinite.
        if (scale > 0 && (value is XsDouble { Value: var dv } && double.IsInfinity(dv * (scale == 2 ? 100 : 1000)) || value is XsFloat { Value: var fv } && float.IsInfinity(fv * (scale == 2 ? 100f : 1000f))))
            return prefix + fmt.Infinity + suffix;
        // Doubles and floats are scaled by the arithmetic of their own type (as the multiplication of the specification), decimals exactly.
        if (scale > 0 && value is XsDouble sd) value = new XsDouble(sd.Value * (scale == 2 ? 100 : 1000));
        else if (scale > 0 && value is XsFloat sf) value = new XsFloat(sf.Value * (scale == 2 ? 100f : 1000f));
        (intDigits, fracDigits) = Digits(value!);
        if (scale > 0 && value is not (XsDouble or XsFloat)) (intDigits, fracDigits) = Shift(intDigits, fracDigits, scale);
        int exponent = 0;
        int maxFrac = sub.MaxFrac, minFrac = sub.MinFrac;
        if (sub.HasExponent)
        {
            // The mantissa has exactly MinInt integer digits (none when MinInt is zero: the mantissa is then below one).
            if (intDigits.Length > 0 || fracDigits.Length > 0)
            {
                int n = intDigits.Length > 0 ? intDigits.Length : -(fracDigits.Length - fracDigits.TrimStart('0').Length);
                exponent = n - sub.MinInt;
                (intDigits, fracDigits) = Shift(intDigits, fracDigits, -exponent);
            }
            if (sub.MinInt == 0 && maxFrac == 0) maxFrac = 1;
            (intDigits, fracDigits) = RoundHalfEven(intDigits, fracDigits, maxFrac);
        }
        else (intDigits, fracDigits) = RoundHalfEven(intDigits, fracDigits, maxFrac);

        // Pad.
        if (intDigits.Length < sub.MinInt) intDigits = new string('0', sub.MinInt - intDigits.Length) + intDigits;
        if (sub.HasExponent && intDigits.Length == 0 && sub.MaxInt > 0) intDigits = "0";
        if (!sub.HasExponent && intDigits.Length == 0 && fracDigits.Length == 0 && sub.HasDecimalSeparator && maxFrac > 0) fracDigits = "0";
        if (sub.HasExponent && intDigits.Length > sub.MaxInt && fracDigits.Length == 0) fracDigits = "0";
        if (fracDigits.Length < minFrac) fracDigits += new string('0', minFrac - fracDigits.Length);

        var sb = new StringBuilder();
        sb.Append(prefix);
        // Integer part with grouping.
        var intPart = new StringBuilder();
        for (int i = 0; i < intDigits.Length; i++)
        {
            int rightCount = intDigits.Length - i; // digits from here to the decimal point, inclusive
            intPart.Append(MapDigit(intDigits[i], fmt));
            int after = rightCount - 1;
            if (after > 0 && IsGroupPosition(sub, after)) intPart.Append(DecimalFormat.Str(fmt.GroupingSeparator));
        }
        sb.Append(intPart);
        if (fracDigits.Length > 0)
        {
            sb.Append(DecimalFormat.Str(fmt.DecimalSeparator));
            for (int i = 0; i < fracDigits.Length; i++)
            {
                if (i > 0 && sub.FracGrouping.Contains(i)) sb.Append(DecimalFormat.Str(fmt.GroupingSeparator));
                sb.Append(MapDigit(fracDigits[i], fmt));
            }
        }
        else if (intDigits.Length == 0 && !sub.HasExponent)
        {
            // A value of zero with no minimum integer digits and no fraction digits: format as a single zero.
            sb.Append(MapDigit('0', fmt));
        }
        if (sub.HasExponent)
        {
            sb.Append(DecimalFormat.Str(fmt.ExponentSeparator));
            if (exponent < 0) sb.Append(DecimalFormat.Str(fmt.MinusSign));
            string e = Math.Abs(exponent).ToString(CultureInfo.InvariantCulture);
            if (e.Length < sub.ExpDigits) e = new string('0', sub.ExpDigits - e.Length) + e;
            foreach (char ch in e) sb.Append(MapDigit(ch, fmt));
        }
        sb.Append(suffix);
        return sb.ToString();
    }

    private static bool IsGroupPosition(SubPicture sub, int digitsToRight)
    {
        if (sub.RegularIntGroup > 0) return digitsToRight % sub.RegularIntGroup == 0;
        return sub.IntGrouping.Contains(digitsToRight);
    }

    private static string MapDigit(char c, DecimalFormat fmt) => DecimalFormat.Str(fmt.ZeroDigit + (c - '0'));

    private static XPathDynamicException Error(string message) => new("FODF1310", message);

    private static List<int> ToCodePoints(string s)
    {
        var list = new List<int>(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) { list.Add(char.ConvertToUtf32(s[i], s[i + 1])); i++; }
            else list.Add(s[i]);
        }
        return list;
    }

    // ---------------------------------------------------------------- analysis

    private static bool IsZeroDigitFamily(int cp, DecimalFormat fmt) => cp >= fmt.ZeroDigit && cp <= fmt.ZeroDigit + 9;

    private static SubPicture Analyse(List<int> cps, DecimalFormat fmt)
    {
        var sp = new SubPicture();
        bool IsActive(int c) => c == fmt.DecimalSeparator || c == fmt.GroupingSeparator || c == fmt.Digit || IsZeroDigitFamily(c, fmt);
        // An exponent separator follows an active character and is followed by a digit; the digits after it are the exponent.
        for (int i = 1; i + 1 < cps.Count; i++)
        {
            if (cps[i] != fmt.ExponentSeparator || !IsZeroDigitFamily(cps[i + 1], fmt) || !IsActive(cps[i - 1])) continue;
            int j = i + 1;
            while (j < cps.Count && IsZeroDigitFamily(cps[j], fmt)) j++;
            var tail = cps.GetRange(j, cps.Count - j);
            if (tail.Any(IsActive))
                throw Error("The exponent of a sub-picture may only contain zero digit signs");
            sp.HasExponent = true;
            sp.ExpDigits = j - i - 1;
            cps = [.. cps.GetRange(0, i), .. tail];
            break;
        }
        int firstActive = -1, lastActive = -1;
        for (int i = 0; i < cps.Count; i++)
            if (IsActive(cps[i])) { if (firstActive < 0) firstActive = i; lastActive = i; }
        if (firstActive < 0 || !cps.Any(c => c == fmt.Digit || IsZeroDigitFamily(c, fmt)))
            throw Error("A sub-picture must contain at least one digit sign or zero digit sign");

        // Passive characters between active ones are not allowed.
        for (int i = firstActive; i <= lastActive; i++)
            if (!IsActive(cps[i])) throw Error("A passive character may not appear between active characters in the picture");

        var prefix = new StringBuilder();
        for (int i = 0; i < firstActive; i++) { Account(cps[i], sp, fmt); prefix.Append(DecimalFormat.Str(cps[i])); }
        var suffix = new StringBuilder();
        for (int i = lastActive + 1; i < cps.Count; i++) { Account(cps[i], sp, fmt); suffix.Append(DecimalFormat.Str(cps[i])); }
        sp.Prefix = prefix.ToString();
        sp.Suffix = suffix.ToString();
        if (sp.HasPercent && sp.HasPerMille) throw Error("A sub-picture may not contain both a percent and a per-mille sign");
        if (sp.HasExponent && (sp.HasPercent || sp.HasPerMille)) throw Error("A sub-picture with an exponent may not contain a percent or per-mille sign");

        // Active part.
        int decimalAt = -1;
        for (int i = firstActive; i <= lastActive; i++)
            if (cps[i] == fmt.DecimalSeparator)
            {
                if (decimalAt >= 0) throw Error("A sub-picture may not contain more than one decimal separator");
                decimalAt = i;
            }
        sp.HasDecimalSeparator = decimalAt >= 0;
        int intEnd = decimalAt >= 0 ? decimalAt : lastActive + 1;

        // Integer part.
        int digitsInInt = 0;
        for (int i = firstActive; i < intEnd; i++) if (cps[i] != fmt.GroupingSeparator) digitsInInt++;
        sp.MaxInt = digitsInInt;
        int seen = 0;
        bool sawOptionalAfterMandatory = false, sawMandatory = false;
        for (int i = firstActive; i < intEnd; i++)
        {
            int c = cps[i];
            if (c == fmt.GroupingSeparator)
            {
                if (i + 1 == intEnd && decimalAt >= 0 || i == firstActive && false) throw Error("A grouping separator may not be adjacent to the decimal separator");
                if (i == intEnd - 1) throw Error("The integer part may not end with a grouping separator");
                if (i > firstActive && cps[i - 1] == fmt.GroupingSeparator) throw Error("Grouping separators may not be adjacent");
                sp.IntGrouping.Add(digitsInInt - seen);
            }
            else
            {
                seen++;
                if (c == fmt.Digit) { if (sawMandatory) sawOptionalAfterMandatory = true; }
                else { sawMandatory = true; sp.MinInt++; }
            }
        }
        if (sawOptionalAfterMandatory) throw Error("The integer part of a sub-picture may not contain a digit sign after a zero digit sign");
        if (decimalAt >= 0 && decimalAt > firstActive && cps[decimalAt - 1] == fmt.GroupingSeparator)
            throw Error("A grouping separator may not be adjacent to the decimal separator");
        if (decimalAt >= 0 && decimalAt + 1 <= lastActive && cps[decimalAt + 1] == fmt.GroupingSeparator)
            throw Error("A grouping separator may not be adjacent to the decimal separator");
        // Trailing grouping separators with no digit to their right are meaningless but legal only without digits to the right.
        sp.IntGrouping = sp.IntGrouping.Where(g => g > 0).ToList();
        if (sp.IntGrouping.Count > 0)
        {
            var sorted = sp.IntGrouping.OrderBy(x => x).ToList();
            int n = sorted[0];
            bool regular = n > 0;
            for (int i = 0; i < sorted.Count && regular; i++) if (sorted[i] != n * (i + 1)) regular = false;
            if (regular && digitsInInt - sorted.Count * n > n) regular = false;   // the leftmost group may not exceed the grouping size
            if (regular) sp.RegularIntGroup = n;
        }

        // Fractional part.
        if (decimalAt >= 0)
        {
            int digitsLeft = 0;
            bool sawOptional = false;
            for (int i = decimalAt + 1; i <= lastActive; i++)
            {
                int c = cps[i];
                if (c == fmt.GroupingSeparator)
                {
                    if (i > decimalAt + 1 && cps[i - 1] == fmt.GroupingSeparator) throw Error("Grouping separators may not be adjacent");
                    sp.FracGrouping.Add(digitsLeft);
                }
                else
                {
                    digitsLeft++;
                    sp.MaxFrac++;
                    if (c == fmt.Digit) sawOptional = true;
                    else
                    {
                        if (sawOptional) throw Error("The fractional part of a sub-picture may not contain a zero digit sign after a digit sign");
                        sp.MinFrac++;
                    }
                }
            }
        }
        // Minimum integer size: one when there is no zero digit sign and no decimal separator.
        if (sp.MinInt == 0 && decimalAt < 0 && !sp.HasExponent) sp.MinInt = 1;
        // Rule of the specification (also used by Saxon): with no digits at all in the integer part but a fraction, no integer digit is printed.
        return sp;
    }

    private static void Account(int c, SubPicture sp, DecimalFormat fmt)
    {
        if (c == fmt.Percent) { if (sp.HasPercent) throw Error("More than one percent sign"); sp.HasPercent = true; }
        else if (c == fmt.PerMille) { if (sp.HasPerMille) throw Error("More than one per-mille sign"); sp.HasPerMille = true; }
    }

    // ---------------------------------------------------------------- digits

    /// <summary>The magnitude of a numeric value as integer and fraction digit strings (no leading zeros in the integer part, no trailing zeros in the fraction).</summary>
    private static (string Int, string Frac) Digits(IAtomicValue v)
    {
        string text = v switch
        {
            XsDouble d => Math.Abs(d.Value).ToString("R", CultureInfo.InvariantCulture),
            XsFloat f => Math.Abs(f.Value).ToString("R", CultureInfo.InvariantCulture),
            XsDecimal dec => dec.StringValue.TrimStart('-'),
            XsInteger i => i.Value == long.MinValue ? "9223372036854775808" : Math.Abs(i.Value).ToString(CultureInfo.InvariantCulture),
            XsBigInteger bi => System.Numerics.BigInteger.Abs(bi.Value).ToString(CultureInfo.InvariantCulture),
            _ => throw new XPathDynamicException("XPTY0004", "format-number requires a numeric value"),
        };
        int e = text.IndexOfAny(['E', 'e']);
        int exp = 0;
        if (e >= 0) { exp = int.Parse(text[(e + 1)..], CultureInfo.InvariantCulture); text = text[..e]; }
        int dot = text.IndexOf('.');
        string ip = dot < 0 ? text : text[..dot];
        string fp = dot < 0 ? "" : text[(dot + 1)..];
        (ip, fp) = exp != 0 ? Shift(ip, fp, exp) : (ip, fp);
        return (ip.TrimStart('0'), fp.TrimEnd('0'));
    }

    /// <summary>Multiplies by 10^<paramref name="places"/> (negative divides).</summary>
    private static (string Int, string Frac) Shift(string ip, string fp, int places)
    {
        string all = ip + fp;
        int point = ip.Length + places;
        if (point < 0) { all = new string('0', -point) + all; point = 0; }
        else if (point > all.Length) all += new string('0', point - all.Length);
        return (all[..point].TrimStart('0'), all[point..].TrimEnd('0'));
    }

    /// <summary>round-half-to-even to <paramref name="maxFrac"/> fraction digits.</summary>
    private static (string Int, string Frac) RoundHalfEven(string ip, string fp, int maxFrac)
    {
        if (fp.Length <= maxFrac) return (ip, fp);
        string kept = fp[..maxFrac];
        string rest = fp[maxFrac..];
        bool up;
        if (rest[0] > '5') up = true;
        else if (rest[0] < '5') up = false;
        else if (rest.AsSpan(1).IndexOfAnyExcept('0') >= 0) up = true;
        else
        {
            // exact half: round to even
            char last = kept.Length > 0 ? kept[^1] : ip.Length > 0 ? ip[^1] : '0';
            up = (last - '0') % 2 == 1;
        }
        string all = ip + kept;
        if (up)
        {
            var chars = all.ToCharArray();
            int i = chars.Length - 1;
            while (i >= 0)
            {
                if (chars[i] == '9') { chars[i] = '0'; i--; }
                else { chars[i]++; break; }
            }
            all = (i < 0 ? "1" : "") + new string(chars);
        }
        int point = all.Length - kept.Length;
        return (all[..point].TrimStart('0'), all[point..].TrimEnd('0'));
    }
}
