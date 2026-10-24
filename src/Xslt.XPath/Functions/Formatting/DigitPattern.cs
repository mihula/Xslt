using System.Globalization;
using System.Numerics;
using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// A decimal digit pattern of a format token (F&amp;O 3.1 section 4.6.1; also the numeric presentation modifier of the date
/// component specifiers): mandatory digit signs (decimal digits of one family), optional digit signs '#' that precede them, and
/// grouping separators (any other non-alphanumeric character) between digit signs.
/// </summary>
internal sealed class DigitPattern
{
    /// <summary>The code point of the zero of the digit family.</summary>
    public int Zero { get; private init; } = '0';
    /// <summary>The number of mandatory digit signs (the minimum width).</summary>
    public int Mandatory { get; private init; }
    /// <summary>The number of digit signs, mandatory and optional.</summary>
    public int Total { get; private init; }
    /// <summary>Each grouping separator with the number of digit signs to its right.</summary>
    public IReadOnlyList<(int Position, string Separator)> Separators { get; private init; } = [];

    private static IEnumerable<int> CodePoints(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsHighSurrogate(s[i]) && i + 1 < s.Length) { yield return char.ConvertToUtf32(s[i], s[i + 1]); i++; }
            else yield return s[i];
        }
    }

    /// <summary>
    /// Null when the token is no digit pattern. Throws the exception of <paramref name="error"/> when it is one but malformed (digits of
    /// different families, an optional digit sign after a mandatory one, a misplaced grouping separator, digits mixed with letters).
    /// </summary>
    public static DigitPattern? TryParse(string token, Func<string, XPathDynamicException> error, bool fractional = false)
    {
        bool hash = false, nd = false, otherAlnum = false;
        foreach (int cp in CodePoints(token))
        {
            if (cp == '#') hash = true;
            else if (CharUnicodeInfo.GetUnicodeCategory(cp) == UnicodeCategory.DecimalDigitNumber) nd = true;
            else if (NumberFormat.IsAlphanumeric(cp)) otherAlnum = true;
        }
        if (nd && otherAlnum) throw error("The format token mixes digits with other alphanumeric characters");
        if (!(nd || (hash && !otherAlnum))) return null;

        int zero = -1, mandatory = 0, total = 0;
        bool sawMandatory = false, sawHash = false, lastWasSep = true;
        var kinds = new List<(bool Sep, int Cp)>();
        foreach (int cp in CodePoints(token))
        {
            if (cp == '#')
            {
                if (sawMandatory && !fractional) throw error("An optional digit sign may not follow a mandatory digit sign");
                sawHash = true;
                kinds.Add((false, cp)); lastWasSep = false; total++;
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(cp) == UnicodeCategory.DecimalDigitNumber)
            {
                int z = cp - CharUnicodeInfo.GetDecimalDigitValue(char.ConvertFromUtf32(cp), 0);
                if (zero >= 0 && z != zero) throw error("The digits of the token belong to different digit families");
                if (sawHash && fractional) throw error("A mandatory digit sign may not follow an optional digit sign in the fractional seconds");
                zero = z; sawMandatory = true; mandatory++; total++;
                kinds.Add((false, cp)); lastWasSep = false;
            }
            else
            {
                if (lastWasSep) throw error("A grouping separator may not be first or adjacent to another grouping separator");
                kinds.Add((true, cp)); lastWasSep = true;
            }
        }
        if (lastWasSep) throw error("The token may not end with a grouping separator");
        var seps = new List<(int, string)>();
        int right = total;
        foreach (var (isSep, cp) in kinds)
        {
            if (isSep) seps.Add((right, char.ConvertFromUtf32(cp)));
            else right--;
        }
        return new DigitPattern { Zero = zero < 0 ? '0' : zero, Mandatory = mandatory, Total = total, Separators = seps };
    }

    /// <summary>The grouping size when the separators are regular (same character at every multiple of the size, leftmost group not larger), else 0.</summary>
    private int RegularSize()
    {
        if (Separators.Count == 0) return 0;
        var positions = Separators.Select(p => p.Position).OrderBy(x => x).ToList();
        int g = positions[0];
        if (g <= 0 || Separators.Select(p => p.Separator).Distinct().Count() != 1) return 0;
        for (int i = 0; i < positions.Count; i++) if (positions[i] != g * (i + 1)) return 0;
        return Total - positions.Count * g > g ? 0 : g;
    }

    /// <summary>The digit string of <paramref name="digits"/> (ASCII digits) mapped to this digit family, grouped.</summary>
    public string Render(string digits, int? minWidth = null)
    {
        int width = minWidth ?? Mandatory;
        if (digits.Length < width) digits = new string('0', width - digits.Length) + digits;
        int g = RegularSize();
        var sb = new StringBuilder();
        for (int i = 0; i < digits.Length; i++)
        {
            sb.Append(char.ConvertFromUtf32(Zero + (digits[i] - '0')));
            int after = digits.Length - i - 1;
            if (after == 0) continue;
            if (g > 0) { if (after % g == 0) sb.Append(Separators[0].Separator); }
            else foreach (var p in Separators) if (p.Position == after) { sb.Append(p.Separator); break; }
        }
        return sb.ToString();
    }

    public string Render(BigInteger n, int? minWidth = null) => Render(n.ToString(CultureInfo.InvariantCulture), minWidth);
}
