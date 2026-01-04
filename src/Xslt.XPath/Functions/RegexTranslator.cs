using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>Translates XPath 2.0 (XSD-flavoured) regular expressions and flags to System.Text.RegularExpressions.</summary>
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
        var opts = RegexOptions.CultureInvariant;
        bool dotAll = false, multi = false, ignoreWs = false;
        foreach (char f in flags)
        {
            switch (f)
            {
                case 's': dotAll = true; opts |= RegexOptions.Singleline; break;
                case 'm': multi = true; opts |= RegexOptions.Multiline; break;
                case 'i': opts |= RegexOptions.IgnoreCase; break;
                case 'x': ignoreWs = true; break;
                default: throw new XPathException("FORX0001", $"Invalid regular expression flag '{f}'");
            }
        }
        string translated = Translate(pattern, dotAll, multi, ignoreWs);
        try { return new Regex(translated, opts); }
        catch (ArgumentException ex) { throw new XPathException("FORX0002", $"Invalid regular expression \"{pattern}\": {ex.Message}"); }
    }

    private const string NameStart = @"\p{L}_:";
    private const string NameChar = @"\p{L}\p{N}_:.\-\p{M}";
    private const string WordChars = @"\p{L}\p{M}\p{N}\p{S}";
    private const string NonWordChars = @"\p{P}\p{Z}\p{C}";
    private const string Space = @"\x20\t\n\r";

    private static string Translate(string p, bool dotAll, bool multi, bool ignoreWs)
    {
        var sb = new StringBuilder(p.Length + 16);
        int depth = 0; // character class nesting
        for (int i = 0; i < p.Length; i++)
        {
            char ch = p[i];
            bool inClass = depth > 0;
            switch (ch)
            {
                case '\\':
                    {
                        if (++i >= p.Length) throw new XPathException("FORX0002", "Regular expression ends with a backslash");
                        char e = p[i];
                        switch (e)
                        {
                            case 'i': Emit(sb, inClass, NameStart, false); break;
                            case 'I': if (inClass) throw Unsupported(@"\I inside a character class"); Emit(sb, false, NameStart, true); break;
                            case 'c': Emit(sb, inClass, NameChar, false); break;
                            case 'C': if (inClass) throw Unsupported(@"\C inside a character class"); Emit(sb, false, NameChar, true); break;
                            case 'w': Emit(sb, inClass, WordChars, false); break;
                            case 'W': Emit(sb, inClass, NonWordChars, false); break;
                            case 's': Emit(sb, inClass, Space, false); break;
                            case 'S': if (inClass) throw Unsupported(@"\S inside a character class"); Emit(sb, false, Space, true); break;
                            case 'd': sb.Append(@"\p{Nd}"); break;
                            case 'D': sb.Append(@"\P{Nd}"); break;
                            case 'p':
                            case 'P':
                                {
                                    int close = p.IndexOf('}', i);
                                    if (i + 1 >= p.Length || p[i + 1] != '{' || close < 0) throw new XPathException("FORX0002", "Malformed \\p escape");
                                    sb.Append('\\').Append(e).Append(p, i + 1, close - i);
                                    i = close;
                                    break;
                                }
                            case 'n': case 'r': case 't': case '\\': case '|': case '.': case '-': case '^': case '?':
                            case '*': case '+': case '{': case '}': case '(': case ')': case '[': case ']': case '$':
                                sb.Append('\\').Append(e);
                                break;
                            default:
                                if (e >= '1' && e <= '9' && !inClass) { sb.Append('\\').Append(e); break; }
                                throw new XPathException("FORX0002", $"Invalid escape \\{e} in regular expression");
                        }
                        break;
                    }
                case '[':
                    depth++;
                    sb.Append('[');
                    if (depth == 1 && i + 1 < p.Length && p[i + 1] == '^') { sb.Append('^'); i++; }
                    break;
                case ']':
                    if (depth > 0) depth--;
                    sb.Append(']');
                    break;
                case '.':
                    sb.Append(inClass || dotAll ? "." : @"[^\n\r]");
                    break;
                case '$':
                    sb.Append(inClass ? "$" : multi ? "$" : @"\z");
                    break;
                case '(':
                    if (!inClass && i + 1 < p.Length && p[i + 1] == '?')
                    {
                        if (i + 2 < p.Length && p[i + 2] == ':') { sb.Append("(?:"); i += 2; break; }
                        throw Unsupported("(? constructs");
                    }
                    sb.Append('(');
                    break;
                case ' ': case '\t': case '\n': case '\r':
                    if (ignoreWs && !inClass) break;
                    sb.Append(ch);
                    break;
                default:
                    sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }

    private static XPathException Unsupported(string what) => new("FORX0002", $"Unsupported regular expression feature: {what}");

    private static void Emit(StringBuilder sb, bool inClass, string chars, bool negate)
    {
        if (inClass) sb.Append(chars);
        else sb.Append('[').Append(negate ? "^" : "").Append(chars).Append(']');
    }
}
