using System.Text;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// Numbers written as words, per language. English and German are provided; any other language falls back to English
/// (the documented implementation-defined default). Words are lower case here; the caller applies upper or title case.
/// </summary>
internal static class NumberWords
{
    public static bool IsSupportedLanguage(string lang) => lang is "en" or "de" or "it";

    /// <summary>Normalises a language tag to the primary subtag in lower case ("en-US" becomes "en").</summary>
    public static string PrimaryLanguage(string? lang)
    {
        if (string.IsNullOrEmpty(lang)) return "en";
        int dash = lang.IndexOf('-');
        string primary = (dash < 0 ? lang : lang[..dash]).ToLowerInvariant();
        return IsSupportedLanguage(primary) ? primary : "en";
    }

    /// <summary>The number as lower-case words. <paramref name="ordinal"/> is null for cardinals, otherwise the ordinal request (a German ending such as "-e", or "yes").</summary>
    public static string ToWords(long n, string lang, string? ordinal)
    {
        if (n < 0) n = -n;
        if (lang == "it" && ordinal != null && n is >= 1 and <= 10)
            return ItalianOrdinalStems[n - 1] + (ordinal.Contains("feminine", StringComparison.OrdinalIgnoreCase) || ordinal.EndsWith("-a") ? "a" : "o");
        return lang == "de" ? German(n, ordinal) : English(n, ordinal);
    }

    // Italian is provided only for the ordinals 1 to 10 (masculine "o" or feminine "a"); everything else in Italian uses English words.
    private static readonly string[] ItalianOrdinalStems = ["prim", "second", "terz", "quart", "quint", "sest", "settim", "ottav", "non", "decim"];

    // ---------------------------------------------------------------- English

    private static readonly string[] EnUnits =
    [
        "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen",
        "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
    ];

    private static readonly string[] EnTens = ["", "", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety"];

    private static readonly (long Value, string Name)[] EnScales =
    [
        (1_000_000_000_000_000_000L, "quintillion"), (1_000_000_000_000_000L, "quadrillion"), (1_000_000_000_000L, "trillion"),
        (1_000_000_000L, "billion"), (1_000_000L, "million"), (1000L, "thousand"),
    ];

    private static string English(long n, string? ordinal)
    {
        string cardinal = EnCardinal(n);
        return ordinal == null ? cardinal : EnOrdinalize(cardinal);
    }

    private static string EnCardinal(long n)
    {
        if (n < 20) return EnUnits[n];
        if (n < 100) return EnTens[n / 10] + (n % 10 == 0 ? "" : " " + EnUnits[n % 10]);
        if (n < 1000) return EnUnits[n / 100] + " hundred" + (n % 100 == 0 ? "" : " and " + EnCardinal(n % 100));
        foreach (var (value, name) in EnScales)
        {
            if (n < value) continue;
            long rem = n % value;
            return EnCardinal(n / value) + " " + name + (rem == 0 ? "" : (rem < 100 ? " and " : " ") + EnCardinal(rem));
        }
        return n.ToString();
    }

    private static string EnOrdinalize(string cardinal)
    {
        int sp = cardinal.LastIndexOf(' ');
        string head = sp < 0 ? "" : cardinal[..(sp + 1)];
        string last = sp < 0 ? cardinal : cardinal[(sp + 1)..];
        string ord = last switch
        {
            "one" => "first", "two" => "second", "three" => "third", "five" => "fifth", "eight" => "eighth", "nine" => "ninth",
            "twelve" => "twelfth", "zero" => "zeroth",
            _ when last.EndsWith('y') => last[..^1] + "ieth",
            _ => last + "th",
        };
        return head + ord;
    }

    /// <summary>English ordinal suffix of a decimal numeral: st, nd, rd or th.</summary>
    public static string EnglishOrdinalSuffix(long n)
    {
        long mod100 = n % 100;
        if (mod100 is >= 11 and <= 13) return "th";
        return (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
    }

    // ---------------------------------------------------------------- German

    private static readonly string[] DeUnits =
    [
        "null", "eins", "zwei", "drei", "vier", "fünf", "sechs", "sieben", "acht", "neun", "zehn", "elf", "zwölf", "dreizehn",
        "vierzehn", "fünfzehn", "sechzehn", "siebzehn", "achtzehn", "neunzehn",
    ];

    private static readonly string[] DeTens = ["", "", "zwanzig", "dreißig", "vierzig", "fünfzig", "sechzig", "siebzig", "achtzig", "neunzig"];

    private static string German(long n, string? ordinal)
    {
        string s = DeCardinal(n);
        if (ordinal == null) return s;
        string ending = ordinal.StartsWith('-') && ordinal.Length > 1 ? ordinal[1..] : "e";
        return DeOrdinalStem(s) + ending;
    }

    /// <summary>Cardinal in one word below a million; large scales are separate words ("zwei Millionen einhundert...").</summary>
    private static string DeCardinal(long n)
    {
        if (n == 0) return "null";
        var parts = new List<string>();
        (long Value, string Singular, string Plural)[] big =
        [
            (1_000_000_000_000_000_000L, "Trillion", "Trillionen"), (1_000_000_000_000_000L, "Billiarde", "Billiarden"),
            (1_000_000_000_000L, "Billion", "Billionen"), (1_000_000_000L, "Milliarde", "Milliarden"), (1_000_000L, "Million", "Millionen"),
        ];
        foreach (var (value, singular, plural) in big)
        {
            if (n < value) continue;
            long q = n / value;
            parts.Add(q == 1 ? "eine " + singular : DeBelowMillion(q, false) + " " + plural);
            n %= value;
        }
        if (n > 0) parts.Add(DeBelowMillion(n, true));
        return string.Join(" ", parts);
    }

    private static string DeBelowMillion(long n, bool endsNumber)
    {
        var sb = new StringBuilder();
        if (n >= 1000)
        {
            long th = n / 1000;
            sb.Append(DeBelowThousand(th, th == 1 ? "ein" : null)).Append("tausend");
            n %= 1000;
        }
        if (n > 0) sb.Append(DeBelowThousand(n, null, endsNumber));
        return sb.ToString();
    }

    /// <summary>1..999 in one word. <paramref name="oneForm"/> replaces "eins" for a lone one (for example "ein" in "eintausend").</summary>
    private static string DeBelowThousand(long n, string? oneForm, bool endsNumber = true)
    {
        var sb = new StringBuilder();
        if (n >= 100)
        {
            sb.Append(n / 100 == 1 ? "ein" : DeBelowThousand(n / 100, "ein")).Append("hundert");
            n %= 100;
        }
        if (n == 0) return sb.ToString();
        if (n < 20) sb.Append(n == 1 ? oneForm ?? "eins" : DeUnits[n]);
        else
        {
            long u = n % 10;
            if (u > 0) sb.Append(u == 1 ? "ein" : DeUnits[u]).Append("und");
            sb.Append(DeTens[n / 10]);
        }
        return sb.ToString();
    }

    private static string DeOrdinalStem(string s)
    {
        if (s.EndsWith("eins")) return s[..^4] + "erst";
        if (s.EndsWith("drei")) return s[..^4] + "dritt";
        if (s.EndsWith("sieben")) return s[..^6] + "siebt";
        if (s.EndsWith("acht")) return s;
        if (s.EndsWith("zig") || s.EndsWith("ßig") || s.EndsWith("hundert") || s.EndsWith("tausend") || s.EndsWith("illion") || s.EndsWith("illionen") || s.EndsWith("illiarde") || s.EndsWith("illiarden"))
            return s + "st";
        return s + "t";
    }
}
