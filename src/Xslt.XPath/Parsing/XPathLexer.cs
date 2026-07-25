using System.Globalization;

namespace Xslt.XPath.Parsing;

/// <summary>Allocation-free pull lexer (copying the struct snapshots the position, which the parser uses for lookahead).</summary>
internal struct XPathLexer
{
    private readonly string _s;
    private readonly bool _bracedUri;
    private readonly bool _xqueryLexical;
    private int _pos;

    /// <param name="source">The expression text.</param>
    /// <param name="bracedUri">True when <c>Q{uri}local</c> is a name (XPath 3.0 and later); at level 2.0 a <c>Q</c> is an ordinary name and <c>{</c> a syntax error.</param>
    /// <param name="xqueryLexical">XQuery lexical states: the opening <c>``[</c> of a string constructor is a token (<see cref="TokenKind.StringConstructorStart"/>); the parser scans its content itself. <c>;</c> (prolog separator) and <c>%</c> (annotations) are tokens instead of lexical errors.</param>
    public XPathLexer(string source, bool bracedUri = false, bool xqueryLexical = false) { _s = source; _bracedUri = bracedUri; _xqueryLexical = xqueryLexical; _pos = 0; }

    public readonly string Source => _s;

    /// <summary>Re-seeds the lexer at a character offset (XQuery direct constructors hand control between character scanning and token lexing).</summary>
    public void Seek(int position) { _pos = Math.Clamp(position, 0, _s.Length); }

    /// <summary>The current character offset (the end of the last token returned by <see cref="Next"/>).</summary>
    public readonly int Position => _pos;

    public Token Next()
    {
        SkipTrivia();
        if (_pos >= _s.Length) return new Token(TokenKind.Eof, _pos, 0);
        int start = _pos;
        char c = _s[_pos];
        switch (c)
        {
            case '(': return Single(TokenKind.LParen);
            case ')': return Single(TokenKind.RParen);
            case '[': return Single(TokenKind.LBracket);
            case ']': return Single(TokenKind.RBracket);
            case ',': return Single(TokenKind.Comma);
            case '@': return Single(TokenKind.At);
            case '$': return Single(TokenKind.Dollar);
            case '{': return Single(TokenKind.LBrace);
            case '}': return Single(TokenKind.RBrace);
            case '#': return Single(TokenKind.Hash);
            case ';' when _xqueryLexical: return Single(TokenKind.Semicolon);
            case '%' when _xqueryLexical: return Single(TokenKind.Percent);
            case '|':
                if (Peek(1) == '|') return Make(TokenKind.DoublePipe, 2);
                return Single(TokenKind.Pipe);
            case '+': return Single(TokenKind.Plus);
            case '-': return Single(TokenKind.Minus);
            case '=':
                if (Peek(1) == '>') return Make(TokenKind.Arrow, 2);
                return Single(TokenKind.Eq);
            case '?': return Single(TokenKind.Question);
            case '/':
                if (Peek(1) == '/') return Make(TokenKind.SlashSlash, 2);
                return Single(TokenKind.Slash);
            case '!':
                if (Peek(1) == '=') return Make(TokenKind.Ne, 2);
                return Single(TokenKind.Bang);
            case '<':
                if (Peek(1) == '=') return Make(TokenKind.Le, 2);
                if (Peek(1) == '<') return Make(TokenKind.ShiftLt, 2);
                return Single(TokenKind.Lt);
            case '>':
                if (Peek(1) == '=') return Make(TokenKind.Ge, 2);
                if (Peek(1) == '>') return Make(TokenKind.ShiftGt, 2);
                return Single(TokenKind.Gt);
            case ':':
                if (Peek(1) == ':') return Make(TokenKind.ColonColon, 2);
                if (Peek(1) == '=') return Make(TokenKind.ColonEq, 2);
                return Single(TokenKind.Colon);
            case '*':
                if (Peek(1) == ':' && IsNameStart(Peek(2)))
                {
                    _pos += 2;
                    ScanNCName();
                    return new Token(TokenKind.StarColonName, start, _pos - start);
                }
                return Single(TokenKind.Star);
            case '.':
                if (Peek(1) == '.') return Make(TokenKind.DotDot, 2);
                if (IsDigit(Peek(1))) return ScanNumber();
                return Single(TokenKind.Dot);
            case '"':
            case '\'':
                return ScanString(c);
            case '`':
                if (_xqueryLexical && Peek(1) == '`' && Peek(2) == '[') return Make(TokenKind.StringConstructorStart, 3);
                break;
        }
        if (IsDigit(c)) return ScanNumber();
        if (IsNameStart(c)) return ScanName();
        throw Error($"unexpected character '{c}'", start);
    }

    private readonly char Peek(int n) => _pos + n < _s.Length ? _s[_pos + n] : '\0';

    private Token Single(TokenKind k) => Make(k, 1);

    private Token Make(TokenKind k, int len)
    {
        var t = new Token(k, _pos, len);
        _pos += len;
        return t;
    }

    private static XPathStaticException Error(string msg, int pos) => new("XPST0003", msg, pos);

    private void SkipTrivia()
    {
        while (_pos < _s.Length)
        {
            char c = _s[_pos];
            if (c == ' ' || c == '\t' || c == '\n' || c == '\r') { _pos++; continue; }
            if (c == '(' && Peek(1) == ':')
            {
                int start = _pos;
                int depth = 1;
                _pos += 2;
                while (depth > 0)
                {
                    if (_pos >= _s.Length) throw Error("unterminated comment", start);
                    if (_s[_pos] == '(' && Peek(1) == ':') { depth++; _pos += 2; }
                    else if (_s[_pos] == ':' && Peek(1) == ')') { depth--; _pos += 2; }
                    else _pos++;
                }
                continue;
            }
            break;
        }
    }

    private Token ScanString(char quote)
    {
        int start = _pos++;
        while (true)
        {
            if (_pos >= _s.Length) throw Error("unterminated string literal", start);
            if (_s[_pos] == quote)
            {
                if (Peek(1) == quote) { _pos += 2; continue; }
                _pos++;
                return new Token(TokenKind.String, start, _pos - start);
            }
            _pos++;
        }
    }

    private Token ScanNumber()
    {
        int start = _pos;
        var kind = TokenKind.Integer;
        while (IsDigit(Peek(0))) _pos++;
        if (Peek(0) == '.' && Peek(1) != '.')
        {
            kind = TokenKind.Decimal;
            _pos++;
            while (IsDigit(Peek(0))) _pos++;
        }
        if (Peek(0) is 'e' or 'E')
        {
            int q = 1;
            if (Peek(q) is '+' or '-') q++;
            if (IsDigit(Peek(q)))
            {
                kind = TokenKind.Double;
                _pos += q;
                while (IsDigit(Peek(0))) _pos++;
            }
        }
        if (IsNameStart(Peek(0))) throw Error("numeric literal must be followed by a delimiter", _pos);
        return new Token(kind, start, _pos - start);
    }

    private void ScanNCName()
    {
        _pos++;
        while (_pos < _s.Length && IsNameChar(_s[_pos])) _pos++;
    }

    private Token ScanName()
    {
        int start = _pos;
        ScanNCName();
        if (_bracedUri && _pos == start + 1 && _s[start] == 'Q' && Peek(0) == '{') return ScanBracedName(start);
        if (Peek(0) == ':')
        {
            char n = Peek(1);
            if (n == '*')
            {
                _pos += 2;
                return new Token(TokenKind.NameColonStar, start, _pos - start);
            }
            if (IsNameStart(n))
            {
                _pos++;
                ScanNCName();
            }
        }
        return new Token(TokenKind.Name, start, _pos - start);
    }

    /// <summary><c>Q{uri}local</c> (a <see cref="TokenKind.Name"/> whose text starts with <c>Q{</c>) or <c>Q{uri}*</c> (<see cref="TokenKind.BracedUriStar"/>). The cursor is on the '{'.</summary>
    private Token ScanBracedName(int start)
    {
        int open = _pos;
        int close = _s.IndexOf('}', open + 1);
        int inner = _s.IndexOf('{', open + 1);
        if (close < 0 || (inner >= 0 && inner < close)) throw Error("malformed braced URI literal", start);
        _pos = close + 1;
        if (Peek(0) == '*')
        {
            _pos++;
            return new Token(TokenKind.BracedUriStar, start, _pos - start);
        }
        if (!IsNameStart(Peek(0))) throw Error("expected a local name after the braced URI literal", _pos);
        ScanNCName();
        return new Token(TokenKind.Name, start, _pos - start);
    }

    /// <summary>The URI and local name of a braced name token text (<c>Q{uri}local</c>, local null for <c>Q{uri}*</c>); the URI has its whitespace normalized.</summary>
    internal static (string Uri, string? Local) SplitBraced(ReadOnlySpan<char> text)
    {
        int close = text.IndexOf('}');
        var uri = text[2..close].ToString();
        var rest = text[(close + 1)..];
        return (CollapseSpace(uri), rest is "*" ? null : rest.ToString());
    }

    private static string CollapseSpace(string s)
    {
        char[] ws = [' ', '\t', '\r', '\n'];
        if (s.IndexOfAny(ws) < 0) return s;
        return string.Join(' ', s.Split(ws, StringSplitOptions.RemoveEmptyEntries));
    }

    private static bool IsDigit(char c) => c >= '0' && c <= '9';

    /// <summary>
    /// NCName start character (XML 1.0 Fifth Edition NameStartChar without ':'). Surrogates are accepted as the two halves of the
    /// supplementary range U+10000-U+EFFFF (a lone surrogate is not checked).
    /// </summary>
    internal static bool IsNameStart(char c) =>
        (uint)((c | 0x20) - 'a') <= 'z' - 'a' || c == '_'
        || (c >= 0xC0 && c <= 0x2FF && c != 0xD7 && c != 0xF7)
        || (c >= 0x370 && c <= 0x1FFF && c != 0x37E)
        || c == 0x200C || c == 0x200D
        || (c >= 0x2070 && c <= 0x218F) || (c >= 0x2C00 && c <= 0x2FEF) || (c >= 0x3001 && c <= 0xD7FF)
        || (c >= 0xD800 && c <= 0xDFFF)
        || (c >= 0xF900 && c <= 0xFDCF) || (c >= 0xFDF0 && c <= 0xFFFD);

    /// <summary>NCName character (XML 1.0 Fifth Edition NameChar without ':').</summary>
    internal static bool IsNameChar(char c) =>
        IsNameStart(c) || c == '-' || c == '.' || (c >= '0' && c <= '9') || c == 0xB7
        || (c >= 0x300 && c <= 0x36F) || c == 0x203F || c == 0x2040;

    /// <summary>Resolves doubled quotes in a string-literal token (including its surrounding quotes).</summary>
    internal static string UnescapeString(string source, Token t)
    {
        char q = source[t.Start];
        var inner = source.AsSpan(t.Start + 1, t.Length - 2);
        if (inner.IndexOf(q) < 0) return inner.ToString();
        return inner.ToString().Replace(new string(q, 2), new string(q, 1));
    }
}
