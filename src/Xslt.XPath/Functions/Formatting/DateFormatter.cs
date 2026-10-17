using System.Globalization;
using System.Text;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// format-date, format-time and format-dateTime (XSLT 2.0 section 16.5, F&amp;O 3.0 section 9.8). Implementation-defined choices:
/// the only language with names is English (any other language falls back to it with a "[Language: en]" prefix); the calendars
/// are AD (the default) and ISO (any other calendar falls back to AD with a "[Calendar: AD]" prefix); timezone names ([ZN]) are
/// not provided and use the numeric fallback; the day of the week is numbered from Monday (1) to Sunday (7).
/// </summary>
internal static class DateFormatter
{
    private static readonly string[] MonthNames =
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"];

    private static readonly string[] DayNames = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

    private static readonly string[] MonthNamesDe =
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    private static readonly string[] DayNamesDe = ["Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag", "Sonntag"];

    private enum Kind { DateTime, Date, Time }

    private sealed record Fields(Kind Kind, long Year, int Month, int Day, int Hour, int Minute, decimal Second, int? Tz, string? Zone = null);

    private static XPathDynamicException Syntax(string message) => new("FOFD1340", message);

    public static string Format(IAtomicValue value, string picture, string? language, string? calendar, string? place, StaticNamespaces? namespaces) =>
        Format(value, picture, language, calendar, place, namespaces, null);

    /// <summary>SECREV2-5: as above; a width modifier or a result longer than <paramref name="maxLength"/> (<c>MaxStringLength</c>) is XSEC0002, before the padding is allocated.</summary>
    internal static string Format(IAtomicValue value, string picture, string? language, string? calendar, string? place, StaticNamespaces? namespaces, long? maxLength)
    {
        var f = value switch
        {
            XsDateTime dt => new Fields(Kind.DateTime, dt.Year, dt.Month, dt.Day, dt.Hour, dt.Minute, dt.Second, dt.TimezoneMinutes),
            XsDate d => new Fields(Kind.Date, d.Year, d.Month, d.Day, 0, 0, 0, d.TimezoneMinutes),
            XsTime t => new Fields(Kind.Time, 0, 0, 0, t.Hour, t.Minute, t.Second, t.TimezoneMinutes),
            _ => throw new XPathDynamicException("XPTY0004", "The value must be an xs:dateTime, xs:date or xs:time"),
        };

        // An Olson place name adjusts a dateTime (or time, taken on a winter reference date) that has a timezone to the offset in force there at that instant
        // (daylight saving included).
        if (f is { Kind: Kind.DateTime or Kind.Time, Tz: { } fromTz } && (f.Kind == Kind.Time || f.Year is >= 1 and <= 9999) && !string.IsNullOrWhiteSpace(place))
        {
            var local = f.Kind == Kind.Time ? new DateTime(1970, 1, 1, f.Hour, f.Minute, 0, DateTimeKind.Unspecified)
                : new DateTime((int)f.Year, f.Month, f.Day, f.Hour, f.Minute, 0, DateTimeKind.Unspecified);
            if (OlsonZones.At(place, local.AddMinutes(-fromTz)) is var (offset, abbreviation))
            {
                var adjusted = local.AddMinutes(-fromTz + offset);
                f = f.Kind == Kind.Time
                    ? f with { Hour = adjusted.Hour, Minute = adjusted.Minute, Tz = offset, Zone = abbreviation }
                    : f with { Year = adjusted.Year, Month = adjusted.Month, Day = adjusted.Day, Hour = adjusted.Hour, Minute = adjusted.Minute, Tz = offset, Zone = abbreviation };
            }
            else if (place.Trim().Length == 2 && char.IsAsciiLetter(place.Trim()[0]) && char.IsAsciiLetter(place.Trim()[1]))
                f = f with { Zone = CountryZoneName(fromTz, f.Kind == Kind.Time) };   // an ISO 3166 country code: a zone name for the offset where there is a common one
        }

        string prefix = "";
        string lang = ResolveLanguage(language, ref prefix);
        string cal = ResolveCalendar(calendar, namespaces, ref prefix);

        var sb = new StringBuilder(prefix);
        int i = 0;
        while (i < picture.Length)
        {
            char c = picture[i];
            if (c == '[')
            {
                if (i + 1 < picture.Length && picture[i + 1] == '[') { sb.Append('['); i += 2; continue; }
                int end = picture.IndexOf(']', i + 1);
                if (end < 0) throw Syntax("Unterminated variable marker in the picture string");
                string marker = picture.Substring(i + 1, end - i - 1);
                if (marker.Contains('[')) throw Syntax("Nested '[' in a variable marker");
                sb.Append(Marker(marker, f, lang, cal, maxLength));
                if (maxLength is { } mx && sb.Length > mx) Security.LimitChecks.String(sb.Length, mx);
                i = end + 1;
            }
            else if (c == ']')
            {
                if (i + 1 < picture.Length && picture[i + 1] == ']') { sb.Append(']'); i += 2; continue; }
                throw Syntax("Unmatched ']' in the picture string");
            }
            else { sb.Append(c); i++; }
        }
        return sb.ToString();
    }

    // ---------------------------------------------------------------- language and calendar

    private static string ResolveLanguage(string? language, ref string prefix)
    {
        if (string.IsNullOrWhiteSpace(language)) return "en";
        string primary = language.Trim();
        int dash = primary.IndexOf('-');
        if (dash >= 0) primary = primary[..dash];
        if (primary.Equals("en", StringComparison.OrdinalIgnoreCase)) return "en";
        if (primary.Equals("de", StringComparison.OrdinalIgnoreCase)) return "de";
        prefix += "[Language: en]";
        return "en";
    }

    private static string ResolveCalendar(string? calendar, StaticNamespaces? namespaces, ref string prefix)
    {
        if (string.IsNullOrWhiteSpace(calendar)) return "AD";
        string s = calendar.Trim();
        if (s.StartsWith("Q{", StringComparison.Ordinal))
        {
            int close = s.IndexOf('}');
            if (close < 0 || !DecimalFormat.IsNCName(s[(close + 1)..])) throw Syntax($"'{calendar}' is not a valid calendar name");
            if (close > 2) { prefix += "[Calendar: AD]"; return "AD"; }
            s = s[(close + 1)..];
        }
        int colon = s.IndexOf(':');
        string local = colon < 0 ? s : s[(colon + 1)..];
        if (!DecimalFormat.IsNCName(local) || (colon >= 0 && !DecimalFormat.IsNCName(s[..colon])))
            throw Syntax($"'{calendar}' is not a valid calendar name");
        if (colon >= 0)
        {
            string uri = "";
            if (namespaces == null || !namespaces.TryResolve(s[..colon], out uri!) || uri.Length == 0)
                throw Syntax($"The prefix of the calendar name '{calendar}' is not declared");
            prefix += "[Calendar: AD]";
            return "AD";
        }
        if (local is "AD" or "ISO") return local;
        if (local is "AH" or "AME" or "AM" or "AP" or "AS" or "BE" or "CB" or "CE" or "CL" or "CS" or "EE" or "FE" or "JE" or "KE" or "KY" or "ME"
            or "MS" or "NS" or "OS" or "RS" or "SE" or "SH" or "SS" or "TE" or "VE" or "VS")
        {
            prefix += "[Calendar: AD]";
            return "AD";
        }
        throw Syntax($"'{calendar}' is not a known calendar designator");
    }

    // ---------------------------------------------------------------- one variable marker

    private static string Marker(string raw, Fields f, string lang, string cal, long? maxLength = null)
    {
        string m = new string(raw.Where(ch => !char.IsWhiteSpace(ch)).ToArray());
        if (m.Length == 0) throw Syntax("Empty variable marker");
        char spec = m[0];
        string rest = m[1..];
        int comma = rest.LastIndexOf(',');
        string pres = comma < 0 ? rest : rest[..comma];
        int? minW = null, maxW = null;
        if (comma >= 0) (minW, maxW) = ParseWidth(rest[(comma + 1)..]);
        if (maxLength is { } limit && minW is { } wanted && wanted > limit) Security.LimitChecks.String(wanted, limit);   // SECREV2-5

        // Split the first and second presentation modifiers.
        string first = pres;
        char second = '\0';
        if (pres.Length > 1)
        {
            char last = pres[^1];
            if (last is 'a' or 't' or 'c' or 'o' && !IsPlainToken(pres)) { first = pres[..^1]; second = last; }
        }

        bool dateOk = f.Kind != Kind.Time, timeOk = f.Kind != Kind.Date;
        switch (spec)
        {
            case 'Y': Need(dateOk, spec); return Year(f, first, second, minW, maxW, lang, cal);
            case 'M': Need(dateOk, spec); return Integer(f.Month, "1", first, second, minW, maxW, lang, name: MonthName(f.Month, first, lang));
            case 'D': Need(dateOk, spec); return Integer(f.Day, "1", first, second, minW, maxW, lang);
            case 'd': Need(dateOk, spec); return Integer(DayOfYear(f), "1", first, second, minW, maxW, lang);
            case 'F': Need(dateOk, spec); return DayOfWeekComponent(f, first, second, minW, maxW, lang);
            case 'W': Need(dateOk, spec); return Integer(IsoWeekOfYear(f), "1", first, second, minW, maxW, lang);
            case 'w': Need(dateOk, spec); return Integer(WeekOfMonth(f), "1", first, second, minW, maxW, lang);
            case 'H': Need(timeOk, spec); return Integer(f.Hour, "1", first, second, minW, maxW, lang);
            case 'h': Need(timeOk, spec); return Integer(f.Hour % 12 == 0 ? 12 : f.Hour % 12, "1", first, second, minW, maxW, lang);
            // The am/pm marker is never padded to a minimum width (the suite expects "12Am" for [PNn,3-3]).
            case 'P': Need(timeOk, spec); return Named(f.Hour < 12 ? "am" : "pm", first, null, maxW, lang);
            case 'm': Need(timeOk, spec); return Integer(f.Minute, "01", first, second, minW, maxW, lang);
            case 's': Need(timeOk, spec); return Integer((long)Math.Floor(f.Second), "01", first, second, minW, maxW, lang);
            case 'f': Need(timeOk, spec); return Fraction(f.Second, first, minW, maxW);
            case 'Z' or 'z': return Timezone(spec, f.Tz, first, second, minW, maxW, f.Zone);
            case 'C': Need(dateOk, spec); return Named(cal, first, minW, maxW, lang, keepCase: true);
            case 'E': Need(dateOk, spec); return Era(f, cal, first, minW, maxW);
            default: throw Syntax($"Unknown component specifier '{spec}'");
        }
    }

    private static void Need(bool available, char spec)
    {
        if (!available) throw new XPathDynamicException("FOFD1350", $"The component '{spec}' is not available in the supplied value");
    }

    /// <summary>A token such as "w", "Ww" or "a" that is itself a format token and not a token plus a modifier.</summary>
    private static bool IsPlainToken(string pres) => pres is "Nn" or "Ww";

    private static (int? Min, int? Max) ParseWidth(string w)
    {
        if (w.Length == 0) throw Syntax("Empty width modifier");
        string[] parts = w.Split('-');
        if (parts.Length > 2) throw Syntax($"Invalid width modifier '{w}'");
        int? One(string s)
        {
            if (s == "*") return null;
            if (!int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out int v) || v < 1) throw Syntax($"Invalid width '{s}'");
            return v;
        }
        int? min = One(parts[0]);
        int? max = parts.Length == 2 ? One(parts[1]) : null;
        if (min != null && max != null && max < min) throw Syntax("The maximum width is less than the minimum width");
        return (min, max);
    }

    // ---------------------------------------------------------------- numbers and names

    private static string MonthName(int month, string first, string lang) => first is "n" or "N" or "Nn" ? (lang == "de" ? MonthNamesDe : MonthNames)[month - 1] : "";

    private static string Case(string name, string token) => token switch
    {
        "n" => name.ToLowerInvariant(),
        "N" => name.ToUpperInvariant(),
        _ => name,
    };

    /// <summary>A component output by name: case from the token, abbreviated or padded to the width.</summary>
    private static string Named(string full, string token, int? minW, int? maxW, string lang, bool keepCase = false)
    {
        if (token is not ("n" or "N" or "Nn")) token = "n";
        string s = keepCase && token == "n" ? full : Case(full, token);
        if (token == "Nn" && !keepCase) s = full.Length == 0 ? s : char.ToUpperInvariant(full[0]) + full[1..].ToLowerInvariant();
        if (maxW is { } mx && s.Length > mx) s = Abbreviate(full, token, mx, keepCase);
        if (minW is { } mn && s.Length < mn) s = s.PadRight(mn);
        return s;
    }

    /// <summary>Conventional English abbreviations, longest first for each name.</summary>
    private static readonly Dictionary<string, string[]> Abbreviations = new()
    {
        ["Tuesday"] = ["Tues", "Tue"], ["Wednesday"] = ["Weds", "Wed"], ["Thursday"] = ["Thurs", "Thur", "Thu"],
        ["September"] = ["Sept", "Sep"], ["Monday"] = ["Mon"], ["Friday"] = ["Fri"], ["Saturday"] = ["Sat"], ["Sunday"] = ["Sun"],
    };

    /// <summary>The longest conventional abbreviation that fits, else the name cut off at the maximum width.</summary>
    private static string Abbreviate(string full, string token, int max, bool keepCase)
    {
        string result = full[..max];
        if (Abbreviations.TryGetValue(full, out var list))
        {
            var fit = list.FirstOrDefault(a => a.Length <= max);
            if (fit != null) result = fit;
        }
        else if (full.Length > 3 && max >= 3 && MonthNames.Contains(full)) result = full[..3];
        if (keepCase) return result;
        return token switch { "n" => result.ToLowerInvariant(), "N" => result.ToUpperInvariant(), _ => result.Length == 0 ? result : char.ToUpperInvariant(result[0]) + result[1..] };
    }

    private static string Integer(long value, string dflt, string first, char second, int? minW, int? maxW, string lang, string name = "")
    {
        if (first is "n" or "N" or "Nn")
        {
            if (name.Length > 0) return Named(name, first, minW, maxW, lang);
            first = dflt; // names are not available for this component: the default presentation applies
        }
        if (first.Length == 0) first = dflt;
        return Numeric(value, first, second, minW, maxW, lang) ?? Numeric(value, dflt, second, minW, maxW, lang)!;
    }

    /// <summary>Formats a non-negative integer with a numeric presentation modifier; null when the token is not supported.</summary>
    private static string? Numeric(long value, string token, char second, int? minW, int? maxW, string lang)
    {
        if (DigitPattern.TryParse(token, Syntax) is { } pattern)
        {
            string s = pattern.Render(value.ToString(CultureInfo.InvariantCulture), minW ?? (pattern.Mandatory > 1 ? pattern.Mandatory : 1));
            if (second == 'o' && lang == "en" && pattern.Zero == '0') s += NumberWords.EnglishOrdinalSuffix(value);
            return s;
        }
        if (token is "a" or "A" or "i" or "I" or "w" or "W" or "Ww")
        {
            var options = new NumberingOptions(lang, second == 't' ? "traditional" : second == 'a' ? "alphabetic" : null, second == 'o' ? "yes" : null);
            string s = Numberer.FormatNumber(value, token, options);
            if (minW is { } mn && s.Length < mn) s = s.PadRight(mn);
            return s;
        }
        return null;
    }

    private static string Year(Fields f, string first, char second, int? minW, int? maxW, string lang, string cal)
    {
        long year = f.Year;
        if (cal == "ISO") { if (year < 0) year += 1; } // ISO year numbering has a year zero
        long abs = Math.Abs(year);
        if (first.Length == 0) first = "1";
        int? modulo = maxW;
        if (modulo == null && DigitPattern.TryParse(first, Syntax) is { Total: >= 2 } yp) modulo = yp.Total;
        if (modulo is { } n && n < 18)
        {
            long p = 1;
            for (int i = 0; i < n; i++) p *= 10;
            abs %= p;
        }
        if (first is "n" or "N" or "Nn") first = "1";
        string? s = Numeric(abs, first, second, minW, null, lang) ?? Numeric(abs, "1", second, minW, null, lang)!;
        return s;
    }

    private static string Era(Fields f, string cal, string first, int? minW, int? maxW)
    {
        if (cal == "ISO") return f.Year < 0 ? "-" : "";
        return Named(f.Year < 0 ? "BC" : "AD", first, minW, maxW, "en", keepCase: true);
    }

    private static string DayOfWeekComponent(Fields f, string first, char second, int? minW, int? maxW, string lang)
    {
        int dow = IsoDayOfWeek(f);
        if (first.Length == 0) first = "n";
        if (first is "n" or "N" or "Nn") return Named((lang == "de" ? DayNamesDe : DayNames)[dow - 1], first, minW, maxW, lang);
        return Integer(dow, "1", first, second, minW, maxW, lang);
    }

    // ---------------------------------------------------------------- calendar arithmetic

    private static long Days(Fields f) => Xslt.XPath.Xdm.XsDate.DaysFromCivil(f.Year, f.Month, f.Day);

    /// <summary>ISO day of the week: Monday is 1, Sunday is 7.</summary>
    private static int IsoDayOfWeek(Fields f)
    {
        long days = Days(f); // days since 1970-01-01, a Thursday
        return (int)(((days % 7) + 7 + 3) % 7) + 1;
    }

    private static int DayOfYear(Fields f) => (int)(Days(f) - Xslt.XPath.Xdm.XsDate.DaysFromCivil(f.Year, 1, 1)) + 1;

    private static (long Year, int Month, int Day) Civil(long days)
    {
        Xslt.XPath.Xdm.XsDate.CivilFromDays(days, out long y, out int m, out int d);
        return (y, m, d);
    }

    private static int IsoWeekOfYear(Fields f)
    {
        long thursday = Days(f) + (4 - IsoDayOfWeek(f));
        var (y, _, _) = Civil(thursday);
        return (int)((thursday - Xslt.XPath.Xdm.XsDate.DaysFromCivil(y, 1, 1)) / 7) + 1;
    }

    /// <summary>
    /// Week in month, by the ISO convention applied to months: week 1 is the week (Monday to Sunday) that contains the first Thursday
    /// of the month. Days before that week count in the last week of the previous month.
    /// </summary>
    private static int WeekOfMonth(Fields f)
    {
        long days = Days(f);
        var (y, m, _) = Civil(days);
        long start = FirstWeekStart(y, m);
        if (days < start)
        {
            if (m == 1) { y--; m = 12; } else m--;
            start = FirstWeekStart(y, m);
        }
        return (int)((days - start) / 7) + 1;
    }

    private static long FirstWeekStart(long year, int month)
    {
        long first = Xslt.XPath.Xdm.XsDate.DaysFromCivil(year, month, 1);
        int dow = (int)(((first % 7) + 7 + 3) % 7) + 1;      // ISO day of week of the first of the month
        long firstThursday = first + (4 - dow + 7) % 7;
        return firstThursday - 3;
    }

    // ---------------------------------------------------------------- fractional seconds

    private static string Fraction(decimal seconds, string first, int? minW, int? maxW)
    {
        if (first.Length == 0) first = "1";
        var pattern = DigitPattern.TryParse(first, Syntax, fractional: true) ?? DigitPattern.TryParse("1", Syntax)!;
        int digits = pattern.Mandatory, total = pattern.Total;
        decimal fraction = seconds - Math.Floor(seconds);
        int min = Math.Max(Math.Max(digits, 1), minW ?? 1);
        int max = maxW is { } mw ? Math.Max(mw, min) : total > 1 ? Math.Max(total, min) : int.MaxValue;
        // Truncated (not rounded) to the maximum number of digits.
        if (max < 28) { decimal scale = 1m; for (int i = 0; i < max; i++) scale *= 10; fraction = Math.Truncate(fraction * scale) / scale; }
        string all = fraction.ToString("0.#############################", CultureInfo.InvariantCulture);
        string frac = all.StartsWith("0.") ? all[2..].TrimEnd('0') : "";
        if (frac.Length < min) frac = frac.PadRight(min, '0');
        return pattern.Render(frac, frac.Length);
    }

    // ---------------------------------------------------------------- timezones

    private static string Timezone(char spec, int? tz, string first, char second, int? minW, int? maxW, string? zoneName = null)
    {
        if (first.Length == 0) first = "01:01";
        string body;
        if (tz == null)
        {
            if (first == "Z") body = "J"; else return "";
        }
        else if (first == "Z")
        {
            body = Military(tz.Value) ?? Offset(tz.Value, "01:01", 't' == second);
        }
        else if (first is "N" or "n" or "Nn")
        {
            if (zoneName != null) return Pad(first == "n" ? zoneName.ToLowerInvariant() : zoneName, minW);
            body = Offset(tz.Value, "01:01", false);
            if (spec == 'z') body = "GMT" + body;
            return Pad(body, minW);
        }
        else
        {
            string pattern = IsNumericPattern(first) ? first : "01:01";
            body = Offset(tz.Value, pattern, second == 't');
            // A maximum width asks for a shorter form where possible: whole hours need no minutes.
            if (maxW is { } mx && body.Length > mx && tz.Value % 60 == 0 && body[0] is '+' or '-') body = ShortenWholeHours(body);
        }
        if (spec == 'z' && tz != null && first != "Z" && !body.StartsWith('Z')) body = "GMT" + body;
        return Pad(body, minW);
    }

    /// <summary>"+05:00" or "+0500" becomes "+05" (the sign and the hours).</summary>
    private static string ShortenWholeHours(string body)
    {
        int colon = body.IndexOfAny([':', '.', ',', ';']);
        return colon > 0 ? body[..colon] : body.Length >= 5 ? body[..3] : body;
    }

    /// <summary>A name for an offset when only a country is known: GMT, IST, HST and EST (times only), or GMT with the offset for whole-hour negative offsets; else null (the offset itself).</summary>
    private static string? CountryZoneName(int minutes, bool time) =>
        minutes == 0 ? "GMT" : minutes == 330 ? "IST" : time && minutes == -600 ? "HST" : time && minutes == -300 ? "EST" : minutes < 0 && minutes % 60 == 0 ? "GMT" + Offset(minutes, "01:01", false) : null;

    private static string Pad(string s, int? minW) => minW is { } mn && s.Length < mn ? s.PadRight(mn) : s;

    private static bool IsNumericPattern(string p)
    {
        foreach (var r in p.EnumerateRunes())
            if (IsNd(r.Value)) return true;
        return false;
    }

    private static bool IsNd(int cp) => CharUnicodeInfo.GetUnicodeCategory(cp) == UnicodeCategory.DecimalDigitNumber;

    private static string? Military(int minutes)
    {
        if (minutes % 60 != 0) return null;
        int h = minutes / 60;
        if (h == 0) return "Z";
        if (h is >= 1 and <= 9) return ((char)('A' + h - 1)).ToString();
        if (h is >= 10 and <= 12) return ((char)('A' + h)).ToString(); // K, L, M (J is skipped)
        if (h is <= -1 and >= -9) return ((char)('N' + (-h) - 1)).ToString();
        if (h is <= -10 and >= -12) return ((char)('N' + (-h) - 1)).ToString();
        return null;
    }

    private static string Offset(int minutes, string pattern, bool zeroAsZ)
    {
        if (minutes == 0 && zeroAsZ) return "Z";
        // With a separator the digits before it give the minimum width of the hours and the minutes follow with two digits ("01:01",
        // "00~00"); without one the last two digits of a pattern of three or more are the minutes ("0000", "999"), and a pattern of one
        // or two digits gives the hours, followed by ":mm" only when the minutes are not zero.
        string sign = minutes < 0 ? "-" : "+";
        int abs = Math.Abs(minutes);
        string h = (abs / 60).ToString(CultureInfo.InvariantCulture), m = (abs % 60).ToString("00", CultureInfo.InvariantCulture);
        var runes = pattern.EnumerateRunes().Select(r => r.Value).ToList();
        int d0 = runes.First(IsNd);
        int zero = d0 - CharUnicodeInfo.GetDecimalDigitValue(char.ConvertFromUtf32(d0), 0);
        string Map(string ascii) => string.Concat(ascii.Select(c => char.ConvertFromUtf32(zero + (c - '0'))));
        int sepIdx = runes.FindIndex(c => !IsNd(c));
        int count = runes.Count(IsNd);
        if (sepIdx < 0)
        {
            if (count <= 2) return sign + Map(h.PadLeft(count, '0')) + (abs % 60 != 0 ? ":" + Map(m) : "");
            return sign + Map(h.PadLeft(count - 2, '0')) + Map(m);
        }
        int hourDigits = runes.Take(sepIdx).Count(IsNd);
        return sign + Map(h.PadLeft(hourDigits, '0')) + char.ConvertFromUtf32(runes[sepIdx]) + Map(m);
    }
}
