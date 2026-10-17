using System.Globalization;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions.Formatting;

/// <summary>fn:parse-ietf-date (F&amp;O 3.1 section 9.8.5): the grammar of RFC 822 / RFC 1123 / asctime style dates.</summary>
internal static class IetfDate
{
    private const string S = @"[ \t\r\n]+";
    private const string Dsep = @"(?:[ \t\r\n]+|[ \t\r\n]*-[ \t\r\n]*)";
    private const string DayName = "(?:Mon(?:day)?|Tue(?:s|sday)?|Wed(?:nesday)?|Thu(?:r|rs|rsday)?|Fri(?:day)?|Sat(?:urday)?|Sun(?:day)?)";
    private const string MonthName = "(?:Jan|Feb|Mar|Apr|May|Jun|Jul|Aug|Sep|Oct|Nov|Dec)";
    private const string TzName = "(?:UTC|UT|GMT|EST|EDT|CST|CDT|MST|MDT|PST|PDT)";
    private const string Time =
        @"(?<h>[0-9][0-9]?):(?<mi>[0-9][0-9])(?::(?<s>[0-9][0-9])(?:\.(?<f>[0-9]+))?)?" +
        @"(?:[ \t\r\n]*(?:(?<tzn>" + TzName + @")|(?<tzs>[+-])(?<tzh>[0-9][0-9]?):?(?<tzm>[0-9][0-9])?(?:[ \t\r\n]*\([ \t\r\n]*" + TzName + @"[ \t\r\n]*\))?))?";

    private static readonly Regex Grammar = new(
        "^[ \\t\\r\\n]*(?:" + DayName + ",?" + S + ")?(?:" +
        "(?<d>[0-9][0-9]?)" + Dsep + "(?<mon>" + MonthName + ")" + Dsep + "(?<y>[0-9][0-9](?:[0-9][0-9])?)" + S + Time +
        "|(?<mon>" + MonthName + ")" + Dsep + "(?<d>[0-9][0-9]?)" + S + Time + S + "(?<y>[0-9][0-9](?:[0-9][0-9])?)" +
        ")[ \\t\\r\\n]*$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

    private static readonly string[] Months = ["jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec"];

    public static XsDateTime Parse(string input)
    {
        var m = Grammar.Match(input);
        if (!m.Success) throw new XPathDynamicException("FORG0010", $"'{input}' is not a valid IETF date");
        int day = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
        int month = Array.IndexOf(Months, m.Groups["mon"].Value.ToLowerInvariant()) + 1;
        string ys = m.Groups["y"].Value;
        long year = long.Parse(ys, CultureInfo.InvariantCulture);
        if (ys.Length == 2) year += 1900;
        int hour = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
        int minute = int.Parse(m.Groups["mi"].Value, CultureInfo.InvariantCulture);
        decimal second = 0;
        if (m.Groups["s"].Success)
        {
            second = int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture);
            if (m.Groups["f"].Success)
            {
                string f = m.Groups["f"].Value;
                second += decimal.Parse("0." + (f.Length > 28 ? f[..28] : f), CultureInfo.InvariantCulture);
            }
        }
        int tz = 0;
        if (m.Groups["tzn"].Success)
        {
            tz = m.Groups["tzn"].Value.ToUpperInvariant() switch
            {
                "EST" => -300, "EDT" => -240, "CST" => -360, "CDT" => -300, "MST" => -420, "MDT" => -360, "PST" => -480, "PDT" => -420, _ => 0,
            };
        }
        else if (m.Groups["tzs"].Success)
        {
            int th = int.Parse(m.Groups["tzh"].Value, CultureInfo.InvariantCulture);
            int tm = m.Groups["tzm"].Success ? int.Parse(m.Groups["tzm"].Value, CultureInfo.InvariantCulture) : 0;
            if (th > 14 || tm > 59 || th * 60 + tm > 14 * 60) throw new XPathDynamicException("FORG0010", $"'{input}' has an invalid timezone");
            tz = (th * 60 + tm) * (m.Groups["tzs"].Value == "-" ? -1 : 1);
        }
        if (month < 1 || day < 1 || day > XsDate.DaysInMonth(year, month) || minute > 59 || second >= 60 || hour > 24 || (hour == 24 && (minute != 0 || second != 0)))
            throw new XPathDynamicException("FORG0010", $"'{input}' is not a valid IETF date");
        if (hour == 24) return new XsDateTime(year, month, day, 0, 0, 0, tz).AddSeconds(86400m);
        return new XsDateTime(year, month, day, hour, minute, second, tz);
    }
}
