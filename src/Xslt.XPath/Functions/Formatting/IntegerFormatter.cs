using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>fn:format-integer (F&amp;O 3.1 section 4.6): picture = primary format token, optionally ";" and a format modifier.</summary>
public static class IntegerFormatter
{
    private static readonly Regex Modifier = new(@"^(?<co>[co](?:\((?<cov>.+)\))?)?(?<at>[at](?:\((?<atv>.+)\))?)?$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static XPathException Bad(string message) => new("FODF1310", message);

    public static string Format(BigInteger value, string picture, string? language)
    {
        string primary = picture, modifier = "";
        int semi = picture.LastIndexOf(';');
        if (semi >= 0) { primary = picture[..semi]; modifier = picture[(semi + 1)..]; }
        if (primary.Length == 0) throw Bad("The primary format token of the picture is empty");
        var mm = Modifier.Match(modifier);
        if (!mm.Success) throw Bad($"'{modifier}' is not a valid format modifier");
        string? ordinal = null, letter = null;
        if (mm.Groups["co"].Success)
        {
            if (mm.Groups["co"].Value[0] == 'o') ordinal = mm.Groups["cov"].Success ? mm.Groups["cov"].Value : "yes";
        }
        if (mm.Groups["at"].Success) letter = mm.Groups["at"].Value[0] == 'a' ? "alphabetic" : "traditional";
        string lang = NumberWords.PrimaryLanguage(language);
        var options = new NumberingOptions(lang, letter, ordinal);

        bool negative = value.Sign < 0;
        var abs = BigInteger.Abs(value);
        string body = IsDigitPattern(primary) ? DecimalPattern(abs, primary, options) : Numberer.FormatNumber(abs, primary, options);
        return negative ? "-" + body : body;
    }

    private static bool IsAlnum(int cp) => NumberFormat.IsAlphanumeric(cp);

    private static IEnumerable<int> CodePoints(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) { yield return char.ConvertToUtf32(s[i], s[i + 1]); i++; }
            else yield return s[i];
        }
    }

    /// <summary>A token is a decimal digit pattern when it contains a decimal digit or an optional digit sign and only digits, '#' and non-alphanumeric characters.</summary>
    private static bool IsDigitPattern(string token)
    {
        bool any = false;
        foreach (int cp in CodePoints(token))
        {
            if (cp == '#') { any = true; continue; }
            var cat = CharUnicodeInfo.GetUnicodeCategory(cp);
            if (cat == UnicodeCategory.DecimalDigitNumber) { any = true; continue; }
            if (IsAlnum(cp)) return false;
        }
        return any;
    }

    private static string DecimalPattern(BigInteger n, string token, NumberingOptions o)
    {
        var cps = CodePoints(token).ToList();
        // Structure: chars that are digits (mandatory), '#' (optional) or grouping separators.
        int zero = -1, mandatory = 0, digitsTotal = 0;
        bool sawMandatory = false, lastWasSep = true;
        var sepPositions = new List<(int Pos, string Sep)>();   // digits to the right of the separator
        var kinds = new List<(bool Sep, int Cp)>();
        foreach (int cp in cps)
        {
            if (cp == '#')
            {
                if (sawMandatory) throw Bad("An optional digit sign may not follow a mandatory digit sign");
                kinds.Add((false, cp)); lastWasSep = false; digitsTotal++;
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(cp) == UnicodeCategory.DecimalDigitNumber)
            {
                int z = cp - CharUnicodeInfo.GetDecimalDigitValue(char.ConvertFromUtf32(cp), 0);
                if (zero >= 0 && z != zero) throw Bad("The digits of the picture belong to different digit families");
                zero = z; sawMandatory = true; mandatory++; digitsTotal++;
                kinds.Add((false, cp)); lastWasSep = false;
            }
            else
            {
                if (lastWasSep) throw Bad("A grouping separator may not be first or adjacent to another grouping separator");
                kinds.Add((true, cp)); lastWasSep = true;
            }
        }
        if (lastWasSep) throw Bad("The picture may not end with a grouping separator");
        if (mandatory == 0) throw Bad("The picture contains no mandatory digit sign");
        // Grouping separators with the number of digit signs to their right.
        int right = digitsTotal;
        foreach (var (isSep, cp) in kinds)
        {
            if (isSep) sepPositions.Add((right, char.ConvertFromUtf32(cp)));
            else right--;
        }
        string digits = n.ToString(CultureInfo.InvariantCulture);
        if (digits.Length < mandatory) digits = new string('0', mandatory - digits.Length) + digits;
        if (zero != '0') digits = string.Concat(digits.Select(c => char.ConvertFromUtf32(zero + (c - '0'))));
        // Regular grouping: separators at multiples of the same size, all with the same character: repeat.
        var sb = new StringBuilder();
        int count = n.ToString(CultureInfo.InvariantCulture).Length;
        count = Math.Max(count, mandatory);
        int g = 0;
        if (sepPositions.Count > 0)
        {
            var positions = sepPositions.Select(p => p.Pos).OrderBy(x => x).ToList();
            g = positions[0];
            bool regular = g > 0 && sepPositions.Select(p => p.Sep).Distinct().Count() == 1;
            for (int i = 0; i < positions.Count && regular; i++) if (positions[i] != g * (i + 1)) regular = false;
            if (!regular) g = 0;
        }
        var ds = new List<string>();
        for (int i = 0; i < digits.Length; i++)
            ds.Add(zero > 0xFFFF && char.IsHighSurrogate(digits[i]) ? digits.Substring(i++, 2) : digits[i].ToString());
        for (int i = 0; i < ds.Count; i++)
        {
            int toRight = ds.Count - i;      // digits from here to the end, inclusive
            sb.Append(ds[i]);
            int after = toRight - 1;
            if (after == 0) continue;
            if (g > 0) { if (after % g == 0) sb.Append(sepPositions[0].Sep); }
            else foreach (var p in sepPositions) if (p.Pos == after) { sb.Append(p.Sep); break; }
        }
        string result = sb.ToString();
        if (o.IsOrdinal && o.Language == "en" && zero == '0') result += NumberWords.EnglishOrdinalSuffix((long)(n % 1000));
        return result;
    }
}
