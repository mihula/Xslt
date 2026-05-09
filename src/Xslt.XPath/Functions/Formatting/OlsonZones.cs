namespace Xslt.XPath.Functions.Formatting;

/// <summary>
/// Olson (IANA) time zone names for the <c>$place</c> argument of <c>fn:format-dateTime</c>: the offset in force in the zone at a given instant
/// (daylight saving included) comes from the platform time zone database; the abbreviations (EST, CEST, ...) from a table of the common zones.
/// A name the platform does not know is not recognized (the place is then ignored, which F&amp;O allows).
/// </summary>
internal static class OlsonZones
{
    private static readonly Dictionary<string, (string Standard, string Daylight)> Abbreviations = BuildAbbreviations();

    private static Dictionary<string, (string, string)> BuildAbbreviations()
    {
        var d = new Dictionary<string, (string, string)>(StringComparer.Ordinal)
        {
            ["America/New_York"] = ("EST", "EDT"), ["America/Toronto"] = ("EST", "EDT"), ["America/Detroit"] = ("EST", "EDT"),
            ["America/Chicago"] = ("CST", "CDT"), ["America/Mexico_City"] = ("CST", "CDT"),
            ["America/Denver"] = ("MST", "MDT"), ["America/Phoenix"] = ("MST", "MST"),
            ["America/Los_Angeles"] = ("PST", "PDT"), ["America/Vancouver"] = ("PST", "PDT"),
            ["America/Anchorage"] = ("AKST", "AKDT"), ["Pacific/Honolulu"] = ("HST", "HST"),
            ["Europe/London"] = ("GMT", "BST"), ["Europe/Dublin"] = ("GMT", "IST"), ["Europe/Lisbon"] = ("WET", "WEST"),
            ["Europe/Moscow"] = ("MSK", "MSK"), ["Asia/Tokyo"] = ("JST", "JST"), ["Asia/Seoul"] = ("KST", "KST"),
            ["Asia/Kolkata"] = ("IST", "IST"), ["Asia/Shanghai"] = ("CST", "CST"), ["Asia/Hong_Kong"] = ("HKT", "HKT"),
            ["Australia/Sydney"] = ("AEST", "AEDT"), ["Australia/Melbourne"] = ("AEST", "AEDT"), ["Australia/Brisbane"] = ("AEST", "AEST"),
            ["Pacific/Auckland"] = ("NZST", "NZDT"), ["UTC"] = ("UTC", "UTC"), ["Etc/UTC"] = ("UTC", "UTC"), ["GMT"] = ("GMT", "GMT"),
        };
        foreach (var city in new[] { "Paris", "Berlin", "Madrid", "Rome", "Amsterdam", "Brussels", "Vienna", "Zurich", "Stockholm", "Oslo", "Copenhagen",
                     "Prague", "Warsaw", "Budapest", "Belgrade", "Zagreb", "Luxembourg", "Monaco", "Malta" })
            d["Europe/" + city] = ("CET", "CEST");
        foreach (var city in new[] { "Athens", "Helsinki", "Kiev", "Kyiv", "Bucharest", "Sofia", "Riga", "Tallinn", "Vilnius" })
            d["Europe/" + city] = ("EET", "EEST");
        return d;
    }

    /// <summary>The offset (minutes from UTC) and zone abbreviation in force in <paramref name="place"/> at the UTC instant; null when the place is not a known zone.</summary>
    public static (int OffsetMinutes, string? Abbreviation)? At(string place, DateTime utc)
    {
        if (string.IsNullOrWhiteSpace(place) || !place.Contains('/') && place is not ("UTC" or "GMT")) return null;
        try
        {
            var zone = TimeZoneInfo.FindSystemTimeZoneById(place.Trim());
            var offset = zone.GetUtcOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
            string? abbreviation = null;
            if (Abbreviations.TryGetValue(place.Trim(), out var names))
                abbreviation = zone.IsDaylightSavingTime(DateTime.SpecifyKind(utc, DateTimeKind.Utc)) ? names.Daylight : names.Standard;
            return ((int)offset.TotalMinutes, abbreviation);
        }
        catch (Exception e) when (e is TimeZoneNotFoundException or InvalidTimeZoneException or ArgumentException) { return null; }
    }
}
