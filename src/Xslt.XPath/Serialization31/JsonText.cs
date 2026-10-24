using System.Globalization;
using System.Text;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Serialization31;

/// <summary>Escaping rules of the JSON output method (Serialization 3.1 section 10), shared by <c>fn:serialize</c> and <c>fn:xml-to-json</c>.</summary>
internal static class JsonEscape
{
    /// <summary>Escapes a string for use between double quotes; characters the encoding cannot represent become <c>\uXXXX</c>.</summary>
    public static string String(string s, Func<int, bool>? canEncode = null, IReadOnlyDictionary<int, string>? characterMap = null)
    {
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            int cp = c;
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) cp = char.ConvertToUtf32(c, s[i + 1]);
            if (characterMap != null && characterMap.TryGetValue(cp, out var mapped)) sb.Append(mapped);   // a character map entry replaces the character and is not escaped
            else AppendCodePoint(sb, cp, canEncode);
            if (cp > 0xFFFF) i++;
        }
        return sb.ToString();
    }

    private static void AppendCodePoint(StringBuilder sb, int cp, Func<int, bool>? canEncode)
    {
        switch (cp)
        {
            case '"': sb.Append("\\\""); return;
            case '\\': sb.Append("\\\\"); return;
            case '/': sb.Append("\\/"); return;
            case '\b': sb.Append("\\b"); return;
            case '\f': sb.Append("\\f"); return;
            case '\n': sb.Append("\\n"); return;
            case '\r': sb.Append("\\r"); return;
            case '\t': sb.Append("\\t"); return;
        }
        bool surrogate = cp is >= 0xD800 and <= 0xDFFF;
        if (cp < 0x20 || cp is >= 0x7F and <= 0x9F || surrogate || (canEncode != null && !canEncode(cp)))
        {
            if (cp > 0xFFFF)
            {
                string pair = char.ConvertFromUtf32(cp);
                sb.Append("\\u").Append(((int)pair[0]).ToString("X4", CultureInfo.InvariantCulture))
                  .Append("\\u").Append(((int)pair[1]).ToString("X4", CultureInfo.InvariantCulture));
            }
            else sb.Append("\\u").Append(cp.ToString("X4", CultureInfo.InvariantCulture));
            return;
        }
        if (cp > 0xFFFF) sb.Append(char.ConvertFromUtf32(cp)); else sb.Append((char)cp);
    }

    /// <summary>
    /// Escapes a string that is already partly JSON-escaped (<c>escaped="true"</c>): valid backslash escape sequences are kept as they are,
    /// every other character is escaped as in <see cref="String"/>. FOJS0007 for an invalid escape sequence.
    /// </summary>
    public static string PartlyEscaped(string s, Func<int, bool>? canEncode = null)
    {
        var sb = new StringBuilder(s.Length + 8);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c == '\\')
            {
                if (i + 1 >= s.Length) throw Bad(s);
                char n = s[i + 1];
                if (n is '"' or '\\' or '/' or 'b' or 'f' or 'n' or 'r' or 't') { sb.Append(c).Append(n); i++; continue; }
                if (n == 'u' && i + 6 <= s.Length && IsHex4(s, i + 2)) { sb.Append(s, i, 6); i += 5; continue; }
                throw Bad(s);
            }
            int cp = c;
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1])) cp = char.ConvertToUtf32(c, s[i + 1]);
            AppendCodePoint(sb, cp, canEncode);
            if (cp > 0xFFFF) i++;
        }
        return sb.ToString();
    }

    /// <summary>Decodes a string that holds JSON escape sequences (for comparing keys); FOJS0007 when an escape sequence is invalid.</summary>
    public static string Unescape(string s)
    {
        if (s.IndexOf('\\') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c != '\\') { sb.Append(c); continue; }
            if (i + 1 >= s.Length) throw Bad(s);
            char n = s[++i];
            switch (n)
            {
                case '"' or '\\' or '/': sb.Append(n); break;
                case 'b': sb.Append('\b'); break;
                case 'f': sb.Append('\f'); break;
                case 'n': sb.Append('\n'); break;
                case 'r': sb.Append('\r'); break;
                case 't': sb.Append('\t'); break;
                case 'u':
                    if (i + 5 > s.Length || !IsHex4(s, i + 1)) throw Bad(s);
                    sb.Append((char)int.Parse(s.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    i += 4;
                    break;
                default: throw Bad(s);
            }
        }
        return sb.ToString();
    }

    private static bool IsHex4(string s, int start)
    {
        if (start + 4 > s.Length) return false;
        for (int k = 0; k < 4; k++) if (!Uri.IsHexDigit(s[start + k])) return false;
        return true;
    }

    private static XPathDynamicException Bad(string s) => new("FOJS0007", $"Invalid JSON escape sequence in \"{s}\"");
}

/// <summary>Builds JSON text, optionally indented.</summary>
internal sealed class JsonTextWriter(bool indent)
{
    private readonly StringBuilder _sb = new();
    private readonly Stack<bool> _nonEmpty = new();
    private bool _afterKey;

    public override string ToString() => _sb.ToString();

    private void Newline()
    {
        if (!indent) return;
        _sb.Append('\n').Append(' ', 2 * _nonEmpty.Count);
    }

    private void Prefix()
    {
        if (_afterKey) { _afterKey = false; return; }
        if (_nonEmpty.Count == 0) return;
        if (_nonEmpty.Pop()) _sb.Append(',');
        _nonEmpty.Push(true);
        Newline();
    }

    public void Open(char bracket) { Prefix(); _sb.Append(bracket); _nonEmpty.Push(false); }

    public void Close(char bracket)
    {
        bool nonEmpty = _nonEmpty.Pop();
        if (nonEmpty) Newline();
        _sb.Append(bracket);
    }

    /// <summary>Writes an object key; <paramref name="escapedContent"/> is the already escaped text between the quotes.</summary>
    public void Key(string escapedContent)
    {
        Prefix();
        _sb.Append('"').Append(escapedContent).Append('"').Append(indent ? ": " : ":");
        _afterKey = true;
    }

    public void Raw(string literal) { Prefix(); _sb.Append(literal); }

    public void QuotedString(string escapedContent) { Prefix(); _sb.Append('"').Append(escapedContent).Append('"'); }
}
