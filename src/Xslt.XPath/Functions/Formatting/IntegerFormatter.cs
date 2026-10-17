using System.Numerics;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>fn:format-integer (F&amp;O 3.1 section 4.6): picture = primary format token, optionally ";" and a format modifier.</summary>
internal static class IntegerFormatter
{
    private static readonly Regex Modifier = new(@"^(?<co>[co](?:\((?<cov>.+)\))?)?(?<at>[at](?:\((?<atv>.+)\))?)?$", RegexOptions.CultureInvariant | RegexOptions.Singleline);

    private static XPathDynamicException Bad(string message) => new("FODF1310", message);

    public static string Format(BigInteger value, string picture, string? language)
    {
        string primary = picture, modifier = "";
        int semi = picture.LastIndexOf(';');
        if (semi >= 0) { primary = picture[..semi]; modifier = picture[(semi + 1)..]; }
        if (primary.Length == 0) throw Bad("The primary format token of the picture is empty");
        var mm = Modifier.Match(modifier);
        if (!mm.Success) throw Bad($"'{modifier}' is not a valid format modifier");
        string? ordinal = null, letter = null;
        if (mm.Groups["co"].Success && mm.Groups["co"].Value[0] == 'o') ordinal = mm.Groups["cov"].Success ? mm.Groups["cov"].Value : "yes";
        if (mm.Groups["at"].Success) letter = mm.Groups["at"].Value[0] == 'a' ? "alphabetic" : "traditional";
        string lang = NumberWords.PrimaryLanguage(language);
        var options = new NumberingOptions(lang, letter, ordinal);

        bool negative = value.Sign < 0;
        var abs = BigInteger.Abs(value);
        string body;
        if (DigitPattern.TryParse(primary, Bad) is { } pattern)
        {
            body = pattern.Render(abs);
            if (options.IsOrdinal && lang == "en" && pattern.Zero == '0') body += NumberWords.EnglishOrdinalSuffix((long)(abs % 1000));
        }
        else body = Numberer.FormatNumber(abs, primary, options);
        return negative ? "-" + body : body;
    }
}
