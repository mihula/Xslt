using System.Globalization;
using System.Numerics;
using System.Text;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>The per-instruction (or per-picture-marker) options of number to string conversion (XSLT 2.0 section 12.3).</summary>
internal sealed record NumberingOptions(
    string Language = "en", string? LetterValue = null, string? Ordinal = null, string? GroupingSeparator = null, int GroupingSize = 0)
{
    public static readonly NumberingOptions Default = new();

    /// <summary>True when an ordinal form was requested (a non-empty ordinal attribute).</summary>
    public bool IsOrdinal => !string.IsNullOrEmpty(Ordinal);
}

/// <summary>A parsed <c>format</c> attribute: prefix, format tokens with their separators, suffix.</summary>
internal sealed class NumberFormat
{
    public string Prefix { get; }
    public string Suffix { get; }
    /// <summary>The format tokens in order; the separator is the non-alphanumeric text before the token ("." for the first one).</summary>
    public IReadOnlyList<(string Separator, string Token)> Tokens { get; }

    private static readonly Dictionary<string, NumberFormat> Cache = [];

    private NumberFormat(string prefix, string suffix, List<(string, string)> tokens) { Prefix = prefix; Suffix = suffix; Tokens = tokens; }

    public static NumberFormat Parse(string format)
    {
        lock (Cache)
        {
            if (Cache.TryGetValue(format, out var cached)) return cached;
            var parsed = ParseCore(format);
            if (Cache.Count < 1000) Cache[format] = parsed;
            return parsed;
        }
    }

    /// <summary>Alphanumeric: Unicode category Nd, Nl, No, Lu, Ll, Lt, Lm or Lo.</summary>
    internal static bool IsAlphanumeric(int cp)
    {
        var cat = CharUnicodeInfo.GetUnicodeCategory(cp);
        return cat is UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber
            or UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter
            or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter;
    }

    private static NumberFormat ParseCore(string format)
    {
        // Split into maximal runs of alphanumeric / non-alphanumeric code points.
        var runs = new List<(bool Alnum, string Text)>();
        var cur = new StringBuilder();
        bool curAlnum = false;
        for (int i = 0; i < format.Length;)
        {
            int len = char.IsHighSurrogate(format[i]) && i + 1 < format.Length && char.IsLowSurrogate(format[i + 1]) ? 2 : 1;
            int cp = len == 2 ? char.ConvertToUtf32(format[i], format[i + 1]) : format[i];
            bool alnum = IsAlphanumeric(cp);
            if (cur.Length > 0 && alnum != curAlnum) { runs.Add((curAlnum, cur.ToString())); cur.Clear(); }
            curAlnum = alnum;
            cur.Append(format, i, len);
            i += len;
        }
        if (cur.Length > 0) runs.Add((curAlnum, cur.ToString()));

        var tokens = new List<(string, string)>();
        string prefix = "", suffix = "";
        int idx = 0;
        if (runs.Count > 0 && !runs[0].Alnum)
        {
            prefix = runs[0].Text;
            idx = 1;
            if (runs.Count == 1) suffix = prefix; // a lone non-alphanumeric token is both prefix and suffix
        }
        string pendingSep = ".";
        bool first = true;
        for (; idx < runs.Count; idx++)
        {
            var (alnum, text) = runs[idx];
            if (alnum) { tokens.Add((first ? "." : pendingSep, text)); first = false; pendingSep = "."; }
            else if (idx == runs.Count - 1) suffix = text;
            else pendingSep = text;
        }
        if (tokens.Count == 0) tokens.Add((".", "1"));
        return new NumberFormat(prefix, suffix, tokens);
    }

    /// <summary>Formats a place marker (a sequence of non-negative integers); a null entry stands for "NaN" (backwards compatible mode).</summary>
    public string Format(IReadOnlyList<BigInteger?> numbers, NumberingOptions options)
    {
        var sb = new StringBuilder(Prefix);
        for (int i = 0; i < numbers.Count; i++)
        {
            var (sep, token) = Tokens[Math.Min(i, Tokens.Count - 1)];
            if (i > 0) sb.Append(sep);
            sb.Append(numbers[i] is { } n ? Numberer.FormatNumber(n, token, options) : "NaN");
        }
        sb.Append(Suffix);
        return sb.ToString();
    }
}

/// <summary>Converts a non-negative integer to a string according to one format token.</summary>
internal static class Numberer
{
    /// <summary>A numbering sequence of consecutive code points per range, plus an optional character for zero.</summary>
    private sealed record CodePointSequence(int? Zero, (int From, int To, int Char)[] Ranges);

    /// <summary>
    /// Numbering sequences keyed by the code point that stands for 1. Numbers outside the covered ranges are formatted
    /// with the format token 1, as the specification requires; zero uses the sequence's zero character when it has one.
    /// </summary>
    private static readonly Dictionary<int, CodePointSequence> Sequences = new()
    {
        [0x2460] = new(0x24EA, [(1, 20, 0x2460), (21, 35, 0x3251), (36, 50, 0x32B1)]),     // circled digit one
        [0x2474] = new(null, [(1, 20, 0x2474)]),                                           // parenthesized digit one
        [0x2488] = new(0x1F100, [(1, 20, 0x2488)]),                                        // digit one full stop
        [0x2776] = new(0x24FF, [(1, 10, 0x2776), (11, 20, 0x24EB)]),                       // dingbat negative circled digit one
        [0x24F5] = new(null, [(1, 10, 0x24F5)]),                                           // double circled digit one
        [0x2780] = new(0x1F10B, [(1, 10, 0x2780)]),                                        // dingbat circled sans-serif digit one
        [0x278A] = new(0x1F10C, [(1, 10, 0x278A)]),                                        // dingbat negative circled sans-serif digit one
        [0x3220] = new(null, [(1, 10, 0x3220)]),                                           // parenthesized ideograph one
        [0x3280] = new(null, [(1, 10, 0x3280)]),                                           // circled ideograph one
        [0x10107] = new(null, [(1, 10, 0x10107)]),                                         // aegean number one
        [0x102E1] = new(null, [(1, 10, 0x102E1)]),                                         // coptic epact digit one
        [0x10E60] = new(null, [(1, 10, 0x10E60)]),                                         // rumi digit one
        [0x11052] = new(null, [(1, 10, 0x11052)]),                                         // brahmi number one
        [0x111E1] = new(null, [(1, 10, 0x111E1)]),                                         // sinhala archaic digit one
        [0x1D360] = new(null, [(1, 9, 0x1D360)]),                                          // counting rod unit digit one
        [0x1E8C7] = new(null, [(1, 9, 0x1E8C7)]),                                          // mende kikakui digit one
        [0x1F102] = new(0x1F101, [(1, 9, 0x1F102)]),                                       // digit one comma
    };

    public static string FormatNumber(BigInteger n, string token, NumberingOptions o)
    {
        if (n.Sign < 0) n = -n;
        if (token.Length > 0)
        {
            int last = LastCodePoint(token);
            // A decimal digit pattern: the last character has digit value 1 and any preceding characters are the zero of the same family.
            if (IsDecimalPattern(token, out int zero))
                return Decimal(n, zero, CodePointCount(token), o);
            bool small = n <= long.MaxValue;
            switch (token)
            {
                case "a" or "A":
                    if (n < 1 || !small) return Decimal(n, '0', 1, o);
                    return Alphabetic((long)n, token[0] == 'A' ? 'A' : 'a', 26);
                case "i" or "I":
                    if (n < 1 || n > 99999) return Decimal(n, '0', 1, o);
                    return token == "I" ? Roman((long)n) : Roman((long)n).ToLowerInvariant();
                case "w" or "W" or "Ww":
                    return small ? Words((long)n, token, o) : Decimal(n, '0', 1, o);
            }
            if (CodePointCount(token) == 1)
            {
                if (Sequences.TryGetValue(last, out var seq))
                {
                    if (n.IsZero && seq.Zero is { } z) return char.ConvertFromUtf32(z);
                    foreach (var (from, to, ch) in seq.Ranges)
                        if (n >= from && n <= to) return char.ConvertFromUtf32(ch + (int)(n - from));
                    return Decimal(n, '0', 1, o);
                }
                if (last == 0x4E00) return Kanji(n);
                var alphabet = Alphabets.Find(last, o.LetterValue);
                if (alphabet != null) return small ? alphabet.Format((long)n, Decimal(n, '0', 1, o)) : Decimal(n, '0', 1, o);
            }
        }
        return Decimal(n, '0', 1, o);
    }

    private const string KanjiDigits = "〇一二三四五六七八九";
    private static readonly string[] KanjiGroupUnits = ["", "万", "億", "兆", "京"];

    /// <summary>Japanese numerals (kanji): zero is 〇, the units 十 百 千 omit a coefficient of one, zeros are skipped, groups of four digits take 万 億 兆 京.</summary>
    private static string Kanji(BigInteger n)
    {
        if (n.IsZero) return KanjiDigits[0].ToString();
        var groups = new List<int>();
        for (var rest = n; !rest.IsZero; rest /= 10000) groups.Add((int)(rest % 10000));
        if (groups.Count > KanjiGroupUnits.Length) return Decimal(n, '0', 1, NumberingOptions.Default);
        var sb = new StringBuilder();
        for (int g = groups.Count - 1; g >= 0; g--)
        {
            int v = groups[g];
            if (v == 0) continue;
            int th = v / 1000, h = v / 100 % 10, t = v / 10 % 10, u = v % 10;
            if (th > 0) { if (th > 1) sb.Append(KanjiDigits[th]); sb.Append('千'); }
            if (h > 0) { if (h > 1) sb.Append(KanjiDigits[h]); sb.Append('百'); }
            if (t > 0) { if (t > 1) sb.Append(KanjiDigits[t]); sb.Append('十'); }
            if (u > 0) sb.Append(KanjiDigits[u]);
            sb.Append(KanjiGroupUnits[g]);
        }
        return sb.ToString();
    }

    private static string Words(long n, string token, NumberingOptions o)
    {
        string w = NumberWords.ToWords(n, o.Language, o.IsOrdinal ? o.Ordinal : null);
        switch (token)
        {
            case "w": return w;
            case "W": return Upper(w);
            default:
                var sb = new StringBuilder(w.Length);
                bool start = true;
                foreach (char c in w)
                {
                    sb.Append(start ? char.ToUpperInvariant(c) : c);
                    start = c == ' ';
                }
                return sb.ToString();
        }
    }

    private static string Upper(string s) => s.Replace("ß", "SS").ToUpperInvariant();

    private static int LastCodePoint(string s) =>
        s.Length >= 2 && char.IsLowSurrogate(s[^1]) && char.IsHighSurrogate(s[^2]) ? char.ConvertToUtf32(s[^2], s[^1]) : s[^1];

    private static int CodePointCount(string s)
    {
        int n = 0;
        for (int i = 0; i < s.Length; i++) { if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) i++; n++; }
        return n;
    }

    /// <summary>True when the token is a run of the zero digit of some family followed by that family's one; <paramref name="zero"/> is the zero.</summary>
    internal static bool IsDecimalPattern(string token, out int zero)
    {
        zero = '0';
        int last = LastCodePoint(token);
        string lastStr = char.ConvertFromUtf32(last);
        if (CharUnicodeInfo.GetUnicodeCategory(last) != UnicodeCategory.DecimalDigitNumber || CharUnicodeInfo.GetDecimalDigitValue(lastStr, 0) != 1) return false;
        zero = last - 1;
        for (int i = 0; i < token.Length - lastStr.Length;)
        {
            int cp = char.ConvertToUtf32(token, i);
            if (cp != zero) return false;
            i += char.IsHighSurrogate(token[i]) ? 2 : 1;
        }
        return true;
    }

    private static string Decimal(BigInteger n, int zero, int minWidth, NumberingOptions o)
    {
        string digits = n.ToString(CultureInfo.InvariantCulture);
        if (digits.Length < minWidth) digits = new string('0', minWidth - digits.Length) + digits;
        if (zero != '0')
        {
            var sb = new StringBuilder();
            foreach (char c in digits) sb.Append(char.ConvertFromUtf32(zero + (c - '0')));
            digits = sb.ToString();
        }
        // Grouping applies to decimal numbering only; one of separator and size alone is ignored.
        if (!string.IsNullOrEmpty(o.GroupingSeparator) && o.GroupingSize > 0)
        {
            var cps = new List<string>();
            for (int i = 0; i < digits.Length; i++)
                cps.Add(char.IsHighSurrogate(digits[i]) && i + 1 < digits.Length ? digits.Substring(i++, 2) : digits[i].ToString());
            var sb = new StringBuilder();
            for (int i = 0; i < cps.Count; i++)
            {
                if (i > 0 && (cps.Count - i) % o.GroupingSize == 0) sb.Append(o.GroupingSeparator);
                sb.Append(cps[i]);
            }
            digits = sb.ToString();
        }
        if (o.IsOrdinal && o.Language == "en" && zero == '0') digits += NumberWords.EnglishOrdinalSuffix((long)(n % 1000));
        return digits;
    }

    /// <summary>Bijective base-26 numbering: a, b, ... z, aa, ab, ...</summary>
    private static string Alphabetic(long n, char first, int radix)
    {
        var sb = new StringBuilder();
        while (n > 0)
        {
            n--;
            sb.Insert(0, (char)(first + (int)(n % radix)));
            n /= radix;
        }
        return sb.ToString();
    }

    private static readonly (int Value, string Text)[] RomanTable =
    [
        (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"), (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
    ];

    private static string Roman(long n)
    {
        var sb = new StringBuilder();
        foreach (var (value, text) in RomanTable)
            while (n >= value) { sb.Append(text); n -= value; }
        return sb.ToString();
    }
}
