using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>
/// Translates XPath 2.0 (XML Schema flavoured, F&amp;O 7.6.1) regular expressions to System.Text.RegularExpressions.
/// The pattern is parsed with a real recursive-descent parser that validates the grammar (FORX0002), so constructs
/// the XSD grammar rejects (unescaped <c>{ } ]</c>, bad quantifiers, back-references to groups that do not exist or
/// are not closed yet, a stray <c>-</c> in a character class, reversed ranges, unknown escapes or categories)
/// are errors instead of being passed through to .NET.
/// <para>
/// Matching is by code point: <c>.</c>, negated classes and astral (non-BMP) literals and ranges are expanded to
/// UTF-16 surrogate-pair alternatives. Limitation: .NET has no Unicode categories for astral characters, so
/// <c>\p{..}</c> never matches a non-BMP character (it is treated as "not in any category").
/// Flags: <c>s</c>/<c>m</c>/<c>x</c> are implemented here; <c>i</c> is applied per literal and per range
/// (<c>(?i:..)</c>), never to <c>\p{..}</c> categories, as the specification requires (<c>\p{Lu}</c> with <c>i</c> does not match "m").
/// </para>
/// </summary>
internal static class RegexTranslator
{
    private static readonly ConcurrentDictionary<(string, string), Regex> Cache = new();

    public static Regex Get(string pattern, string flags)
    {
        if (Cache.TryGetValue((pattern, flags), out var rx)) return rx;
        rx = Build(pattern, flags);
        if (Cache.Count > 512) Cache.Clear();
        Cache[(pattern, flags)] = rx;
        return rx;
    }

    private static Regex Build(string pattern, string flags)
    {
        bool dotAll = false, multi = false, ignoreWs = false, ci = false;
        foreach (char f in flags)
        {
            switch (f)
            {
                case 's': dotAll = true; break;
                case 'm': multi = true; break;
                case 'i': ci = true; break;
                case 'x': ignoreWs = true; break;
                default: throw new XPathException("FORX0001", $"Invalid regular expression flag '{f}'");
            }
        }
        if (ignoreWs) pattern = StripWhitespace(pattern);
        string translated = new Parser(pattern, dotAll, multi, ci).Run();
        try { return new Regex(translated, RegexOptions.CultureInvariant); }
        catch (ArgumentException ex) { throw new XPathException("FORX0002", $"Invalid regular expression \"{pattern}\": {ex.Message}"); }
    }

    /// <summary>Flag x: whitespace outside character classes is removed before the pattern is parsed (also between a backslash and its character).</summary>
    private static string StripWhitespace(string p)
    {
        var sb = new StringBuilder(p.Length);
        int depth = 0;
        for (int i = 0; i < p.Length; i++)
        {
            char c = p[i];
            if (c == '\\')
            {
                sb.Append(c);
                int j = i + 1;
                if (depth == 0) while (j < p.Length && IsWs(p[j])) j++;
                if (j < p.Length) sb.Append(p[j]);
                i = j;
                continue;
            }
            if (c == '[') depth++;
            else if (c == ']' && depth > 0) depth--;
            else if (depth == 0 && IsWs(c)) continue;
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static bool IsWs(char c) => c == ' ' || c == '\t' || c == '\n' || c == '\r';

    private const string NameStart = @"\p{L}_:";
    private const string NameChar = @"\p{L}\p{N}_:.\-\p{M}";
    private const string WordChars = @"\p{L}\p{M}\p{N}\p{S}";
    private const string NonWordChars = @"\p{P}\p{Z}\p{C}";
    private const string Space = @"\x20\t\n\r";
    private const string AnyCodePoint = @"(?:[^\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])";

    private static readonly HashSet<string> Categories =
    [
        "L", "Lu", "Ll", "Lt", "Lm", "Lo", "M", "Mn", "Mc", "Me", "N", "Nd", "Nl", "No",
        "P", "Pc", "Pd", "Ps", "Pe", "Pi", "Pf", "Po", "Z", "Zs", "Zl", "Zp",
        "S", "Sm", "Sc", "Sk", "So", "C", "Cc", "Cf", "Co", "Cn",
    ];

    private sealed class CharClass
    {
        public bool Negated;
        public readonly List<(int Lo, int Hi)> Bmp = [];     // never contains surrogate code units
        public readonly List<(int Lo, int Hi)> Astral = [];
        public readonly List<string> Frags = [];              // fragments valid inside a .NET character class
        public readonly List<string> Alts = [];               // stand-alone single-code-point matchers
        public CharClass? Subtract;

        public void AddRange(int lo, int hi)
        {
            if (lo <= 0xFFFF)
            {
                int bh = Math.Min(hi, 0xFFFF);
                if (lo < 0xD800) Bmp.Add((lo, Math.Min(bh, 0xD7FF)));
                if (bh >= 0xE000) Bmp.Add((Math.Max(lo, 0xE000), bh));
            }
            if (hi >= 0x10000) Astral.Add((Math.Max(lo, 0x10000), hi));
        }
    }

    private sealed class Parser(string p, bool dotAll, bool multi, bool ci)
    {
        private int _i;
        private int _groupsOpened;
        private readonly HashSet<int> _closed = [];
        private readonly StringBuilder _sb = new(p.Length + 16);

        private static XPathException Fail(string msg) => new("FORX0002", "Invalid regular expression: " + msg);

        public string Run()
        {
            ParseRegExp();
            if (_i < p.Length) throw Fail("unmatched ')'");
            return _sb.ToString();
        }

        private void ParseRegExp()
        {
            ParseBranch();
            while (_i < p.Length && p[_i] == '|')
            {
                _sb.Append('|');
                _i++;
                ParseBranch();
            }
        }

        private void ParseBranch()
        {
            while (_i < p.Length && p[_i] != '|' && p[_i] != ')') ParsePiece();
        }

        private void ParsePiece()
        {
            ParseAtom();
            if (_i >= p.Length) return;
            char q = p[_i];
            if (q == '*' || q == '+' || q == '?') { _sb.Append(q); _i++; }
            else if (q == '{') ParseQuantity();
            else return;
            if (_i < p.Length && p[_i] == '?') { _sb.Append('?'); _i++; } // reluctant
        }

        private void ParseQuantity()
        {
            int close = p.IndexOf('}', _i);
            if (close < 0) throw Fail("unterminated quantifier");
            string body = p.Substring(_i + 1, close - _i - 1);
            int comma = body.IndexOf(',');
            string a = comma < 0 ? body : body[..comma];
            string b = comma < 0 ? body : body[(comma + 1)..];
            if (!IsDigits(a) || !int.TryParse(a, NumberStyles.None, CultureInfo.InvariantCulture, out int min)) throw Fail("invalid quantifier");
            if (comma >= 0 && b.Length > 0)
            {
                if (!IsDigits(b) || !int.TryParse(b, NumberStyles.None, CultureInfo.InvariantCulture, out int max)) throw Fail("invalid quantifier");
                if (max < min) throw Fail("quantifier maximum is smaller than the minimum");
            }
            _sb.Append('{').Append(body).Append('}');
            _i = close + 1;
        }

        private static bool IsDigits(string s)
        {
            if (s.Length == 0) return false;
            foreach (char c in s) if (c < '0' || c > '9') return false;
            return true;
        }

        private void ParseAtom()
        {
            char c = p[_i];
            switch (c)
            {
                case '(':
                {
                    _i++;
                    int number = 0;
                    if (_i < p.Length && p[_i] == '?')
                    {
                        if (_i + 1 < p.Length && p[_i + 1] == ':') { _sb.Append("(?:"); _i += 2; }
                        else throw Fail("unsupported (? construct");
                    }
                    else { number = ++_groupsOpened; _sb.Append('('); }
                    ParseRegExp();
                    if (_i >= p.Length || p[_i] != ')') throw Fail("unmatched '('");
                    _i++;
                    _sb.Append(')');
                    if (number > 0) _closed.Add(number);
                    return;
                }
                case '[':
                    _sb.Append(EmitClass(ParseClass()));
                    return;
                case '\\':
                    ParseEscapeOutsideClass();
                    return;
                case '.':
                    _i++;
                    _sb.Append(dotAll ? AnyCodePoint : @"(?:[^\n\r\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])");
                    return;
                case '^':
                    _i++;
                    _sb.Append(multi ? @"(?:\A|(?<=\n)(?!\z))" : @"\A");
                    return;
                case '$':
                    _i++;
                    _sb.Append(multi ? @"(?=\n|\z)" : @"\z");
                    return;
                case '*': case '+': case '?': case '{':
                    throw Fail($"quantifier '{c}' has nothing to repeat");
                case '}': case ']':
                    throw Fail($"'{c}' must be escaped");
                default:
                    EmitLiteral(ReadCodePoint());
                    return;
            }
        }

        private int ReadCodePoint()
        {
            char c = p[_i];
            if (char.IsHighSurrogate(c) && _i + 1 < p.Length && char.IsLowSurrogate(p[_i + 1]))
            {
                int cp = char.ConvertToUtf32(c, p[_i + 1]);
                _i += 2;
                return cp;
            }
            _i++;
            return c;
        }

        private static string Hex(int c) => "\\u" + c.ToString("X4", CultureInfo.InvariantCulture);

        private static string LiteralText(int cp)
        {
            if (cp > 0xFFFF)
            {
                string s = char.ConvertFromUtf32(cp);
                return "(?:" + Hex(s[0]) + Hex(s[1]) + ")";
            }
            char c = (char)cp;
            return c < 128 && char.IsAsciiLetterOrDigit(c) ? c.ToString() : Hex(c);
        }

        private void EmitLiteral(int cp)
        {
            string t = LiteralText(cp);
            bool cased = cp <= 0xFFFF && (char.ToUpperInvariant((char)cp) != (char)cp || char.ToLowerInvariant((char)cp) != (char)cp);
            _sb.Append(ci && cased ? "(?i:" + t + ")" : t);
        }

        // ---------------------------------------------------------------- escapes

        /// <summary>Parses the escape at <c>p[_i] == '\\'</c>. Returns a literal code point, or null with the multi-character escape added to <paramref name="cls"/>.</summary>
        private int? ParseEscape(CharClass cls, bool inClass)
        {
            if (++_i >= p.Length) throw Fail("pattern ends with a backslash");
            char e = p[_i++];
            switch (e)
            {
                case 'n': return '\n';
                case 'r': return '\r';
                case 't': return '\t';
                case '\\': case '|': case '.': case '-': case '^': case '?': case '*': case '+':
                case '{': case '}': case '(': case ')': case '[': case ']': case '$':
                    return e;
                case 's': cls.Frags.Add(Space); return null;
                case 'S': cls.Alts.Add($"[^{Space}]"); return null;
                case 'i': cls.Frags.Add(NameStart); return null;
                case 'I': cls.Alts.Add($"[^{NameStart}]"); return null;
                case 'c': cls.Frags.Add(NameChar); return null;
                case 'C': cls.Alts.Add($"[^{NameChar}]"); return null;
                case 'd': cls.Frags.Add(@"\p{Nd}"); return null;
                case 'D': cls.Frags.Add(@"\P{Nd}"); return null;
                case 'w': cls.Frags.Add(WordChars); return null;
                case 'W': cls.Frags.Add(NonWordChars); return null;
                case 'p':
                case 'P':
                {
                    if (_i >= p.Length || p[_i] != '{') throw Fail("malformed \\p escape");
                    int close = p.IndexOf('}', _i);
                    if (close < 0) throw Fail("malformed \\p escape");
                    string name = p.Substring(_i + 1, close - _i - 1);
                    if (!Categories.Contains(name) && !(name.StartsWith("Is", StringComparison.Ordinal) && name.Length > 2 && IsBlockName(name)))
                        throw Fail($"unknown category or block '{name}'");
                    cls.Frags.Add("\\" + e + "{" + name + "}");
                    _i = close + 1;
                    return null;
                }
                default:
                    throw Fail($"invalid escape \\{e}");
            }
        }

        private static bool IsBlockName(string name)
        {
            foreach (char c in name) if (!char.IsAsciiLetterOrDigit(c) && c != '-') return false;
            return true; // the name itself is validated when .NET compiles the pattern
        }

        private void ParseEscapeOutsideClass()
        {
            if (_i + 1 < p.Length && p[_i + 1] >= '1' && p[_i + 1] <= '9')
            {
                // Back-reference (F&O errata FO.E24): the longest digit sequence whose value does not exceed the number of
                // groups opened so far; the group must exist and be closed already.
                int n = p[_i + 1] - '0';
                int j = _i + 2;
                if (n > _groupsOpened) throw Fail($"back-reference \\{n} to a group that does not exist");
                while (j < p.Length && p[j] >= '0' && p[j] <= '9' && n * 10 + (p[j] - '0') <= _groupsOpened) n = n * 10 + (p[j++] - '0');
                if (!_closed.Contains(n)) throw Fail($"back-reference \\{n} to a group that is not closed");
                _sb.Append(ci ? $"(?i:\\k<{n}>)" : $"(?:\\k<{n}>)");
                _i = j;
                return;
            }
            var cls = new CharClass();
            int? lit = ParseEscape(cls, false);
            if (lit != null) EmitLiteral(lit.Value);
            else _sb.Append(EmitClass(cls));
        }

        // ---------------------------------------------------------------- character classes

        /// <summary>Parses <c>[...]</c> at <c>p[_i] == '['</c> including an optional <c>-[subtraction]</c>.</summary>
        private CharClass ParseClass()
        {
            _i++; // [
            var cls = new CharClass();
            if (_i < p.Length && p[_i] == '^') { cls.Negated = true; _i++; }
            bool first = true;
            while (true)
            {
                if (_i >= p.Length) throw Fail("unterminated character class");
                char c = p[_i];
                if (c == ']')
                {
                    if (first) throw Fail("empty character class");
                    _i++;
                    return cls;
                }
                if (c == '[') throw Fail("'[' must be escaped inside a character class");
                if (c == '-')
                {
                    char next = _i + 1 < p.Length ? p[_i + 1] : '\0';
                    if (next == '[')
                    {
                        _i++;
                        cls.Subtract = ParseClass();
                        if (_i >= p.Length || p[_i] != ']') throw Fail("a character class subtraction must end the class");
                        _i++;
                        return cls;
                    }
                    if (!first && next != ']') throw Fail("'-' must be escaped unless first or last in a character class");
                    _i++;
                    cls.AddRange('-', '-');
                    first = false;
                    continue;
                }
                int? lo = c == '\\' ? ParseEscape(cls, true) : ReadCodePoint();
                first = false;
                if (lo == null) continue;
                if (_i + 1 < p.Length && p[_i] == '-' && p[_i + 1] != ']' && p[_i + 1] != '[')
                {
                    _i++;
                    int? hi = p[_i] == '\\' ? ParseEscape(new CharClass(), true) : p[_i] == '-' ? throw Fail("invalid range") : ReadCodePoint();
                    if (hi == null) throw Fail("a range endpoint cannot be a multi-character escape");
                    if (hi < lo) throw Fail("character range is in reverse order");
                    cls.AddRange(lo.Value, hi.Value);
                }
                else cls.AddRange(lo.Value, lo.Value);
            }
        }

        private static void AppendBmp(StringBuilder sb, List<(int Lo, int Hi)> ranges)
        {
            foreach (var (lo, hi) in ranges)
            {
                sb.Append(Hex(lo));
                if (hi != lo) sb.Append('-').Append(Hex(hi));
            }
        }

        private string EmitClass(CharClass cls)
        {
            bool simple = cls.Alts.Count == 0 && cls.Astral.Count == 0 && cls.Subtract == null && !(ci && cls.Bmp.Count > 0);
            if (simple)
            {
                var body = new StringBuilder();
                AppendBmp(body, cls.Bmp);
                foreach (var f in cls.Frags) body.Append(f);
                if (!cls.Negated) return "[" + body + "]";
                return "(?:[^" + body + @"\uD800-\uDFFF]|[\uD800-\uDBFF][\uDC00-\uDFFF])";
            }

            var alts = new List<string>();
            if (cls.Bmp.Count > 0)
            {
                var body = new StringBuilder();
                AppendBmp(body, cls.Bmp);
                alts.Add(ci ? "(?i:[" + body + "])" : "[" + body + "]");
            }
            if (cls.Frags.Count > 0) alts.Add("[" + string.Concat(cls.Frags) + "]");
            foreach (var (lo, hi) in cls.Astral) AddAstral(alts, lo, hi);
            alts.AddRange(cls.Alts);
            string pos = alts.Count == 0 ? "(?!)" : "(?:" + string.Join('|', alts) + ")";
            if (cls.Subtract != null) pos = "(?:(?!" + EmitClass(cls.Subtract) + ")" + pos + ")";
            return cls.Negated ? "(?:(?!" + pos + ")" + AnyCodePoint + ")" : pos;
        }

        private static void AddAstral(List<string> alts, int lo, int hi)
        {
            string a = char.ConvertFromUtf32(lo), b = char.ConvertFromUtf32(hi);
            char h1 = a[0], l1 = a[1], h2 = b[0], l2 = b[1];
            if (h1 == h2) { alts.Add($"{Hex(h1)}[{Hex(l1)}-{Hex(l2)}]"); return; }
            alts.Add($"{Hex(h1)}[{Hex(l1)}-\\uDFFF]");
            if (h2 - h1 > 1) alts.Add($"[{Hex(h1 + 1)}-{Hex(h2 - 1)}][\\uDC00-\\uDFFF]");
            alts.Add($"{Hex(h2)}[\\uDC00-{Hex(l2)}]");
        }
    }
}
