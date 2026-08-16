using System.Text;

namespace SecurityFuzz;

/// <summary>Deterministic string mutations (all randomness from the supplied <see cref="Random"/>).</summary>
internal static class Mutator
{
    private static readonly string[] Tokens =
    [
        "(", ")", "[", "]", "{", "}", "$", "@", "*", "//", "..", "::", "?", "!", "||", "=>", "-", "+", "'", "\"", "&", "&amp;", "&#0;", "&#x10FFFF;", "&#xD800;", "<!--", "-->", "<![CDATA[", "]]>", "<?x ", "?>",
        "1 to 100000000", "1 to 3000000000", "9223372036854775807", "-9223372036854775808", "1e308", "1e-324", "NaN", "INF", "0", "-1", "65536", "2147483648", "4294967296",
        "matches(", "replace(", "tokenize(", "analyze-string(", "string-join(", "serialize(", "parse-json(", "parse-xml(", "parse-xml-fragment(", "doc(", "document(", "unparsed-text(", "json-doc(", "transform(", "collection(",
        "format-number(", "format-dateTime(", "format-integer(", "xs:integer(", "xs:dateTime(", "codepoints-to-string(", "fold-left(", "for-each(", "function-lookup(", "load-xquery-module(", "environment-variable(",
        "'(a+)+$'", "'(a|aa)+$'", "'(.*)*x'", "'\\1'", "'[a-[b]]'", "'\\p{IsGreek}'", "'(?:'", "'\\'", "'{1000000,2000000}'", "'a{0,65535}'", "'$99'", "(.*?)(.*?)(.*?)(.*?)b",
        "file:///", "file:///c:/windows/win.ini", "http://127.0.0.1/", "http://169.254.169.254/", "//server/share/x", "../../..", "%2e%2e/", "\\\\?\\c:\\", "nul", "con:",
        "<xsl:evaluate xpath=\"", "<xsl:result-document href=\"", "<xsl:message terminate=\"yes\">", "<xsl:value-of select=\"", "<xsl:for-each select=\"1 to 1000000\">", "<xsl:iterate select=\"1 to 1000000\">",
        "<xsl:call-template name=\"t\"/>", "<xsl:apply-templates select=\".//*\"/>", "<xsl:sort select=\"random-number-generator()?number\"/>", "<xsl:copy-of select=\"//*\"/>", "<xsl:import-schema schema-location=\"file:///x.xsd\"/>",
        "<xsl:source-document href=\"file:///x.xml\">", "<xsl:include href=\"file:///x.xsl\"/>", "<xsl:use-package name=\"urn:p\"/>", "<xsl:accumulator name=\"a\" initial-value=\"0\">", "<xsl:mode streamable=\"yes\"/>",
        "<!DOCTYPE a [<!ENTITY e \"&e;\">]>", "<!DOCTYPE a [<!ENTITY e SYSTEM \"file:///c:/windows/win.ini\">]>", "&e;", "\u0000", "\uFFFE", "\uD800", "\u202E", "\n", "\t", " ",
    ];

    private static readonly string[] OpenClose = ["()", "[]", "{}", "<x></x>", "(: :)", "<a>{ }</a>", "function(){ }", "map{'a': }", "if (1) then  else 2"];

    public static string Mutate(string s, Random rng, int rounds)
    {
        for (int i = 0; i < rounds; i++) s = One(s, rng);
        return s.Length > 400_000 ? s[..400_000] : s;
    }

    private static string One(string s, Random r)
    {
        if (s.Length == 0) return Tokens[r.Next(Tokens.Length)];
        int pos = r.Next(s.Length + 1);
        switch (r.Next(11))
        {
            case 0:   // delete a span
            {
                int len = Math.Min(s.Length - Math.Min(pos, s.Length - 1), 1 + r.Next(20));
                pos = Math.Min(pos, s.Length - 1);
                return s.Remove(pos, len);
            }
            case 1: return s.Insert(pos, Tokens[r.Next(Tokens.Length)]);
            case 2:   // replace a span by a token
            {
                pos = Math.Min(pos, s.Length - 1);
                int len = Math.Min(s.Length - pos, 1 + r.Next(10));
                return s.Remove(pos, len).Insert(pos, Tokens[r.Next(Tokens.Length)]);
            }
            case 3:   // duplicate a span many times
            {
                pos = Math.Min(pos, s.Length - 1);
                int len = Math.Min(s.Length - pos, 1 + r.Next(60));
                int k = 2 + r.Next(r.Next(4) == 0 ? 4000 : 60);
                string span = s.Substring(pos, len);
                return s.Insert(pos, new StringBuilder(span.Length * k).Insert(0, span, k).ToString());
            }
            case 4:   // wrap a span in deep nesting
            {
                pos = Math.Min(pos, s.Length - 1);
                int len = Math.Min(s.Length - pos, r.Next(40));
                string pair = OpenClose[r.Next(OpenClose.Length)];
                int cut = pair.IndexOf(' ') >= 0 ? pair.IndexOf(' ') : pair.Length / 2;
                string open = pair[..cut], close = pair[(cut == pair.Length / 2 && pair.IndexOf(' ') < 0 ? cut : cut + 1)..];
                int k = 2 + r.Next(r.Next(3) == 0 ? 5000 : 80);
                string inner = s.Substring(pos, len);
                var sb = new StringBuilder(s.Length + k * (open.Length + close.Length) + 8);
                sb.Append(s, 0, pos);
                for (int i = 0; i < k; i++) sb.Append(open);
                sb.Append(inner);
                for (int i = 0; i < k; i++) sb.Append(close);
                sb.Append(s, pos + len, s.Length - pos - len);
                return sb.ToString();
            }
            case 5:   // number mutation
            {
                var digits = new List<int>();
                for (int i = 0; i < s.Length; i++) if (char.IsAsciiDigit(s[i]) && (i == 0 || !char.IsAsciiDigit(s[i - 1]))) digits.Add(i);
                if (digits.Count == 0) return s + " " + r.Next(100);
                int at = digits[r.Next(digits.Count)], end = at;
                while (end < s.Length && char.IsAsciiDigit(s[end])) end++;
                string[] repl = ["0", "-1", "2147483647", "2147483648", "4294967295", "99999999999999999999", "1000000", "100000000", "65535", "65536", "1" + new string('0', 50)];
                return s.Remove(at, end - at).Insert(at, repl[r.Next(repl.Length)]);
            }
            case 6:   // swap two spans
            {
                if (s.Length < 4) return s;
                int a = r.Next(s.Length - 2), b = r.Next(s.Length - 2), len = 1 + r.Next(Math.Min(10, s.Length - Math.Max(a, b) - 1));
                if (Math.Abs(a - b) < len) return s;
                var arr = s.ToCharArray();
                for (int i = 0; i < len; i++) (arr[a + i], arr[b + i]) = (arr[b + i], arr[a + i]);
                return new string(arr);
            }
            case 7: return s[..Math.Min(pos, s.Length)];   // truncate
            case 8:   // flip a char
            {
                pos = Math.Min(pos, s.Length - 1);
                string special = "()[]{}<>/\\'\"&;:,.$@#%^*+-=|?!~` \t\n0a";
                return s.Remove(pos, 1).Insert(pos, special[r.Next(special.Length)].ToString());
            }
            case 9:   // repeat the whole input (concatenate)
                return s + (r.Next(2) == 0 ? " " : "") + s;
            default:   // delete one token-ish word
            {
                int a = s.IndexOf(' ', Math.Min(pos, s.Length - 1));
                if (a < 0) return s;
                int b = s.IndexOf(' ', a + 1);
                return b < 0 ? s[..a] : s.Remove(a, b - a);
            }
        }
    }
}
