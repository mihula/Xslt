using System.Globalization;
using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

// Direct constructors (package XQ5): XQuery 3.1 section 3.9.1 and the lexical states of A.2.2/A.2.3.
// The parser takes over from the token lexer at a '<' that starts a constructor, scans tags, attributes and content character by
// character, calls ParseExpr after re-seeding the lexer on every '{', and re-seeds the lexer after the construct. Nothing here is
// reachable unless the language level has the XQuery lexical states; the XPath and XSLT levels never allocate or call any of it.
internal sealed partial class ParserCore
{
    private const int MaxDirectNesting = 512;

    // Direct-constructor parse state lives in the lazily created PrologState, so ParserCore itself stays the same size for XPath and XSLT.
    private int _dirDepth { get => _prologState?.DirDepth ?? 0; set => Prolog.DirDepth = value; }

    // Namespaces declared by the direct element constructors that enclose the current position (prefix "" = default namespace); null outside any.
    private Dictionary<string, string>? _dirScope { get => _prologState?.DirScope; set => Prolog.DirScope = value; }
    private NamespaceDecl[]? _dirSnapshot { get => _prologState?.DirSnapshot; set => Prolog.DirSnapshot = value; }

    /// <summary>The namespaces of the enclosing direct constructors, for a constructor that sits in an enclosed expression (null when there are none).</summary>
    private NamespaceDecl[]? SnapshotDirScope()
    {
        if (_dirScope == null || _dirScope.Count == 0) return null;
        if (_dirSnapshot != null) return _dirSnapshot;
        var a = new NamespaceDecl[_dirScope.Count];
        int i = 0;
        foreach (var kv in _dirScope) a[i++] = new NamespaceDecl(kv.Key, kv.Value);
        return _dirSnapshot = a;
    }

    private bool TryParseDirectConstructor(out Expr expr)
    {
        expr = null!;
        if (_cur.Kind != TokenKind.Lt || !Has(LanguageFeatures.XQueryLexical)) return false;
        int pos = _cur.Start;
        char n = pos + 1 < _src.Length ? _src[pos + 1] : '\0';
        int end;
        if (n == '!' && string.CompareOrdinal(_src, pos, "<!--", 0, 4) == 0) expr = ParseDirComment(pos, out end);
        else if (n == '?') expr = ParseDirPI(pos, out end);
        else if (XPathLexer.IsNameStart(n)) expr = ParseDirElem(pos, out end);
        else return false;
        _lex.Seek(end);
        _cur = _lex.Next();
        return true;
    }

    private static bool IsDirSpace(char c) => c is ' ' or '\t' or '\n' or '\r';

    private bool SkipXmlSpace(ref int pos)
    {
        int start = pos;
        while (pos < _src.Length && IsDirSpace(_src[pos])) pos++;
        return pos > start;
    }

    /// <summary>Scans <c>NCName(:NCName)?</c> at <paramref name="pos"/>; null when there is no name.</summary>
    private string? ScanDirQName(ref int pos)
    {
        int start = pos;
        if (pos >= _src.Length || !XPathLexer.IsNameStart(_src[pos])) return null;
        pos++;
        while (pos < _src.Length && XPathLexer.IsNameChar(_src[pos])) pos++;
        if (pos + 1 < _src.Length && _src[pos] == ':' && XPathLexer.IsNameStart(_src[pos + 1]))
        {
            pos++;
            while (pos < _src.Length && XPathLexer.IsNameChar(_src[pos])) pos++;
        }
        return _src.Substring(start, pos - start);
    }

    // ---------------------------------------------------------------- comments and processing instructions

    private static string NormalizeLineEnds(string s) =>
        s.IndexOf('\r') < 0 ? s : s.Replace("\r\n", "\n").Replace('\r', '\n');

    private DirComment ParseDirComment(int pos, out int end)
    {
        int close = _src.IndexOf("-->", pos + 4, StringComparison.Ordinal);
        if (close < 0) throw Fail("unterminated direct comment constructor", pos);
        var text = _src.Substring(pos + 4, close - pos - 4);
        if (text.Contains("--", StringComparison.Ordinal) || text.EndsWith('-'))
            throw Fail("a direct comment constructor cannot contain '--' or end with '-'", pos);
        end = close + 3;
        return new DirComment(NormalizeLineEnds(text));
    }

    private DirPI ParseDirPI(int pos, out int end)
    {
        int p = pos + 2;
        int tstart = p;
        if (p >= _src.Length || !XPathLexer.IsNameStart(_src[p])) throw Fail("a processing instruction constructor needs a target name", pos);
        p++;
        while (p < _src.Length && XPathLexer.IsNameChar(_src[p])) p++;
        string target = _src.Substring(tstart, p - tstart);
        if (p < _src.Length && _src[p] == ':') throw Fail($"'{target}:' is not a valid processing instruction target (NCName expected)", tstart);
        if (target.Equals("xml", StringComparison.OrdinalIgnoreCase)) throw Fail("a processing instruction target cannot be 'xml'", tstart);
        int close;
        string content;
        if (string.CompareOrdinal(_src, p, "?>", 0, 2) == 0)
        {
            close = p;
            content = "";
        }
        else
        {
            if (!SkipXmlSpace(ref p)) throw Fail("whitespace is required between a processing instruction target and its content", p);
            close = _src.IndexOf("?>", p, StringComparison.Ordinal);
            if (close < 0) throw Fail("unterminated processing instruction constructor", pos);
            content = NormalizeLineEnds(_src.Substring(p, close - p));
        }
        end = close + 2;
        return new DirPI(target, content);
    }

    // ---------------------------------------------------------------- references

    /// <summary>Reads the entity or character reference at <paramref name="pos"/> (on the '&amp;') and appends its value.</summary>
    private void ReadReference(ref int pos, StringBuilder sb)
    {
        int semi = _src.IndexOf(';', pos + 1);
        if (semi < 0) throw Fail("an '&' must start an entity or character reference", pos);
        var r = _src.AsSpan(pos + 1, semi - pos - 1);
        switch (r)
        {
            case "lt": sb.Append('<'); break;
            case "gt": sb.Append('>'); break;
            case "amp": sb.Append('&'); break;
            case "quot": sb.Append('"'); break;
            case "apos": sb.Append('\''); break;
            default:
            {
                if (r.Length < 2 || r[0] != '#') throw Fail($"unknown entity reference '&{r.ToString()};'", pos);
                bool hex = r[1] == 'x';
                var digits = hex ? r[2..] : r[1..];
                bool wellFormed = digits.Length > 0;
                foreach (char d in digits) if (!(hex ? char.IsAsciiHexDigit(d) : char.IsAsciiDigit(d))) wellFormed = false;
                if (!wellFormed) throw Fail($"malformed character reference '&{r.ToString()};'", pos);
                int cp = int.MaxValue;
                if (digits.Length <= 8) int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out cp);
                if (!(cp is 9 or 10 or 13 || (cp >= 0x20 && cp <= 0xD7FF) || (cp >= 0xE000 && cp <= 0xFFFD) || (cp >= 0x10000 && cp <= 0x10FFFF)))
                    throw new XPathStaticException("XQST0090", $"character reference '&{r.ToString()};' is not a valid XML character", pos);
                sb.Append(char.ConvertFromUtf32(cp));
                break;
            }
        }
        pos = semi + 1;
    }

    // ---------------------------------------------------------------- enclosed expressions

    /// <summary>Parses the enclosed expression whose '{' is at <paramref name="pos"/>; on return <paramref name="pos"/> is after the '}'.</summary>
    private Expr ParseEnclosed(ref int pos)
    {
        _lex.Seek(pos + 1);
        _cur = _lex.Next();
        Expr e = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr();
        if (_cur.Kind != TokenKind.RBrace) throw Fail($"expected '}}' at the end of an enclosed expression but found {Describe(_cur)}", _cur.Start);
        pos = _cur.Start + 1;
        return e;
    }

    /// <summary>Position after the '}' that closes the enclosed expression opened at <paramref name="pos"/>, found by token lexing only (no parsing).</summary>
    private int SkipEnclosed(int pos)
    {
        var lx = _lex;
        lx.Seek(pos + 1);
        int depth = 1;
        while (true)
        {
            Poll();
            var t = lx.Next();
            if (t.Kind == TokenKind.Eof) throw Fail("unterminated enclosed expression", pos);
            if (t.Kind == TokenKind.LBrace) depth++;
            else if (t.Kind == TokenKind.RBrace && --depth == 0) return t.Start + 1;
            else if (t.Kind == TokenKind.StringConstructorStart) lx.Seek(SkipStringConstructor(t.Start + t.Length));
        }
    }

    /// <summary>Position after the <c>]``</c> that closes the string constructor whose content starts at <paramref name="pos"/>; the content is not token-lexable, so it is scanned by characters and nested <c>`{ ... }`</c> through <see cref="SkipEnclosed"/>.</summary>
    private int SkipStringConstructor(int pos)
    {
        int start = pos;
        while (pos < _src.Length)
        {
            Poll();
            if (_src[pos] == '`' && pos + 1 < _src.Length && _src[pos + 1] == '{')
            {
                pos = SkipEnclosed(pos + 1);
                if (pos < _src.Length && _src[pos] == '`') pos++;
            }
            else if (_src[pos] == ']' && pos + 2 < _src.Length &&_src[pos + 1] == '`' && _src[pos + 2] == '`') return pos + 3;
            else pos++;
        }
        throw Fail("unterminated string constructor", start);
    }

    // ---------------------------------------------------------------- attribute values

    private enum AttrMode { Parse, Skip, NamespaceDecl }

    /// <summary>
    /// Scans the attribute value whose opening quote is at <paramref name="pos"/>; on return <paramref name="pos"/> is after the closing quote.
    /// Parse builds the content parts (literal text and enclosed expressions), Skip only finds the end, NamespaceDecl forbids enclosed expressions (XQST0022).
    /// </summary>
    private List<Expr>? ScanAttrValue(ref int pos, AttrMode mode)
    {
        char quote = _src[pos];
        int start = pos++;
        var parts = mode == AttrMode.Parse ? new List<Expr>(2) : null;
        var sb = new StringBuilder();
        void FlushLiteral()
        {
            if (sb.Length == 0) return;
            parts?.Add(new Literal(Literals.String(sb.ToString())));
            sb.Clear();
        }
        while (true)
        {
            Poll();
            if (pos >= _src.Length) throw Fail("unterminated attribute value", start);
            char c = _src[pos];
            if (c == quote)
            {
                if (pos + 1 < _src.Length && _src[pos + 1] == quote) { sb.Append(quote); pos += 2; continue; }
                pos++;
                break;
            }
            switch (c)
            {
                case '{':
                    if (pos + 1 < _src.Length && _src[pos + 1] == '{') { sb.Append('{'); pos += 2; break; }
                    if (mode == AttrMode.NamespaceDecl) throw new XPathStaticException("XQST0022", "The value of a namespace declaration attribute must be a literal string", pos);
                    if (mode == AttrMode.Skip) { pos = SkipEnclosed(pos); break; }
                    FlushLiteral();
                    parts!.Add(ParseEnclosed(ref pos));
                    break;
                case '}':
                    if (pos + 1 < _src.Length && _src[pos + 1] == '}') { sb.Append('}'); pos += 2; break; }
                    throw Fail("a '}' in an attribute value must be doubled", pos);
                case '<':
                    throw Fail("a '<' is not allowed in an attribute value", pos);
                case '&':
                    ReadReference(ref pos, sb);
                    break;
                case '\r':
                    sb.Append(' ');
                    pos += pos + 1 < _src.Length && _src[pos + 1] == '\n' ? 2 : 1;
                    break;
                case '\n':
                case '\t':
                    sb.Append(' ');
                    pos++;
                    break;
                default:
                    sb.Append(c);
                    pos++;
                    break;
            }
        }
        if (mode == AttrMode.NamespaceDecl) return [new Literal(Literals.String(sb.ToString()))];
        FlushLiteral();
        return parts;
    }

    // ---------------------------------------------------------------- elements

    private DirElem ParseDirElem(int pos, out int end)
    {
        if (++_dirDepth > MaxDirectNesting) throw Fail("direct element constructors are nested too deeply", pos);
        int elemStart = pos;
        var enclosing = SnapshotDirScope();
        pos++;
        string tag = ScanDirQName(ref pos)!;

        // Pass A: names and namespace declarations. Enclosed expressions of ordinary attributes are skipped here because the
        // xmlns attributes of the same tag (wherever they stand) are in scope for them.
        var raw = new List<(string Name, int NamePos, int ValuePos)>();
        List<NamespaceDecl>? decls = null;
        bool selfClosing;
        int p = pos;
        while (true)
        {
            Poll();
            bool space = SkipXmlSpace(ref p);
            if (p >= _src.Length) throw Fail($"unterminated start tag <{tag}>", elemStart);
            char c = _src[p];
            if (c == '>') { p++; selfClosing = false; break; }
            if (c == '/')
            {
                if (p + 1 < _src.Length && _src[p + 1] == '>') { p += 2; selfClosing = true; break; }
                throw Fail("expected '/>'", p);
            }
            if (!space) throw Fail("whitespace is required between the attributes of a direct element constructor", p);
            int namePos = p;
            string an = ScanDirQName(ref p) ?? throw Fail($"expected an attribute name or the end of the start tag <{tag}>", p);
            SkipXmlSpace(ref p);
            if (p >= _src.Length || _src[p] != '=') throw Fail($"expected '=' after the attribute name '{an}'", p);
            p++;
            SkipXmlSpace(ref p);
            if (p >= _src.Length || (_src[p] != '"' && _src[p] != '\'')) throw Fail($"expected a quoted value for the attribute '{an}'", p);
            if (an == "xmlns" || an.StartsWith("xmlns:", StringComparison.Ordinal))
            {
                int valuePos = p;
                var value = ((Literal)ScanAttrValue(ref p, AttrMode.NamespaceDecl)![0]).Value.StringValue;
                decls ??= [];
                string prefix = an.Length == 5 ? "" : an[6..];
                CheckNamespaceDecl(prefix, ref value, decls, valuePos);
                decls.Add(new NamespaceDecl(prefix, value));
            }
            else
            {
                raw.Add((an, namePos, p));
                ScanAttrValue(ref p, AttrMode.Skip);
            }
        }
        pos = p;

        // Apply the declarations to the parse-time namespaces for this element (names, attribute values, content), undone below.
        string savedDefault = _ns.DefaultElementNamespace;
        List<(string Prefix, string? Old)>? saved = null;
        var savedDirScope = _dirScope;
        var savedDirSnapshot = _dirSnapshot;
        if (decls != null)
        {
            saved = [];
            _dirSnapshot = null;
            _dirScope = _dirScope == null ? [] : new Dictionary<string, string>(_dirScope, StringComparer.Ordinal);
            foreach (var d in decls)
            {
                if (d.Uri.Length == 0) _dirScope.Remove(d.Prefix); else _dirScope[d.Prefix] = d.Uri;
                if (d.Prefix.Length == 0) { _ns.DefaultElementNamespace = d.Uri; continue; }
                saved.Add((d.Prefix, _ns.TryResolve(d.Prefix, out var old) ? old : null));
                _ns.Add(d.Prefix, d.Uri);
            }
        }
        try
        {
            var name = Resolve(tag, _ns.DefaultElementNamespace, elemStart + 1);
            DirAttribute[] attrs = [];
            if (raw.Count > 0)
            {
                attrs = new DirAttribute[raw.Count];
                var seen = new HashSet<(string, string)>();
                for (int i = 0; i < raw.Count; i++)
                {
                    var (an, namePos, valuePos) = raw[i];
                    var aq = Resolve(an, "", namePos);
                    if (!seen.Add((aq.Namespace, aq.Local)))
                        throw new XPathStaticException("XQST0040", $"The attribute '{an}' occurs twice in the direct element constructor <{tag}>", namePos);
                    int vp = valuePos;
                    attrs[i] = new DirAttribute(aq, ScanAttrValue(ref vp, AttrMode.Parse)!.ToArray());
                }
            }
            Expr[] content = [];
            if (!selfClosing) content = ParseDirContent(ref pos, tag);
            end = pos;
            return new DirElem(name, decls?.ToArray() ?? [], attrs, content, enclosing);
        }
        finally
        {
            _dirDepth--;
            if (decls != null)
            {
                _ns.DefaultElementNamespace = savedDefault;
                _dirScope = savedDirScope;
                _dirSnapshot = savedDirSnapshot;
                for (int i = saved!.Count - 1; i >= 0; i--)
                {
                    if (saved[i].Old != null) _ns.Add(saved[i].Prefix, saved[i].Old!);
                    else _ns.Remove(saved[i].Prefix);
                }
            }
        }
    }

    private void CheckNamespaceDecl(string prefix, ref string uri, List<NamespaceDecl> others, int pos)
    {
        foreach (var o in others)
            if (o.Prefix == prefix) throw new XPathStaticException("XQST0071", $"The namespace declaration for '{prefix}' occurs twice in one direct element constructor", pos);
        if (uri.AsSpan().IndexOfAny(" \t\r\n") >= 0) uri = string.Join(' ', uri.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        for (int i = uri.IndexOf('%'); i >= 0; i = uri.IndexOf('%', i + 1))
            if (i + 2 >= uri.Length || !char.IsAsciiHexDigit(uri[i + 1]) || !char.IsAsciiHexDigit(uri[i + 2]))
                throw new XPathStaticException("XQST0046", $"'{uri}' is not a valid URI (bad percent escape)", pos);
        if (prefix == "xmlns" || uri == XmlnsNamespace || (prefix == "xml" && uri != XmlNamespace) || (prefix != "xml" && uri == XmlNamespace))
            throw new XPathStaticException("XQST0070", $"The namespace declaration '{prefix}' = '{uri}' is not allowed", pos);
        if (prefix.Length > 0 && uri.Length == 0)
            throw new XPathStaticException("XQST0085", $"The namespace prefix '{prefix}' cannot be bound to the empty URI in a direct element constructor", pos);
    }

    // ---------------------------------------------------------------- element content

    /// <summary>Scans element content up to and including the matching end tag; <paramref name="pos"/> is after the content start on entry and after the end tag on return.</summary>
    private Expr[] ParseDirContent(ref int pos, string tag)
    {
        var items = new List<Expr>();
        var sb = new StringBuilder();
        bool solid = false; // the pending run holds a character that is not boundary whitespace (non-space, reference or CDATA)
        bool preserve = _settings.BoundarySpacePreserve;
        void Flush()
        {
            if (sb.Length == 0) { solid = false; return; }
            if (solid || preserve) items.Add(new Literal(Literals.String(sb.ToString())));
            sb.Clear();
            solid = false;
        }
        int open = pos;
        while (true)
        {
            Poll();
            if (pos >= _src.Length) throw Fail($"the direct element constructor <{tag}> is not closed", open);
            char c = _src[pos];
            switch (c)
            {
                case '<':
                {
                    char n = pos + 1 < _src.Length ? _src[pos + 1] : '\0';
                    if (n == '/')
                    {
                        Flush();
                        int q = pos + 2;
                        string? endName = ScanDirQName(ref q);
                        SkipXmlSpace(ref q);
                        if (endName == null || q >= _src.Length || _src[q] != '>') throw Fail("malformed end tag", pos);
                        if (endName != tag) throw new XPathStaticException("XQST0118", $"the end tag </{endName}> does not match the start tag <{tag}>", pos);
                        pos = q + 1;
                        return items.ToArray();
                    }
                    if (n == '!' && string.CompareOrdinal(_src, pos, "<!--", 0, 4) == 0)
                    {
                        Flush();
                        items.Add(ParseDirComment(pos, out pos));
                    }
                    else if (n == '!' && string.CompareOrdinal(_src, pos, "<![CDATA[", 0, 9) == 0)
                    {
                        int close = _src.IndexOf("]]>", pos + 9, StringComparison.Ordinal);
                        if (close < 0) throw Fail("unterminated CDATA section", pos);
                        sb.Append(NormalizeLineEnds(_src.Substring(pos + 9, close - pos - 9)));
                        solid = true;
                        pos = close + 3;
                    }
                    else if (n == '?')
                    {
                        Flush();
                        items.Add(ParseDirPI(pos, out pos));
                    }
                    else if (XPathLexer.IsNameStart(n))
                    {
                        Flush();
                        items.Add(ParseDirElem(pos, out pos));
                    }
                    else throw Fail("a '<' in element content must start a tag, comment, processing instruction or CDATA section", pos);
                    break;
                }
                case '{':
                    if (pos + 1 < _src.Length && _src[pos + 1] == '{') { sb.Append('{'); solid = true; pos += 2; break; }
                    Flush();
                    items.Add(ParseEnclosed(ref pos));
                    break;
                case '}':
                    if (pos + 1 < _src.Length && _src[pos + 1] == '}') { sb.Append('}'); solid = true; pos += 2; break; }
                    throw Fail("a '}' in element content must be doubled", pos);
                case '&':
                    ReadReference(ref pos, sb);
                    solid = true;
                    break;
                case '\r':
                    sb.Append('\n');
                    pos += pos + 1 < _src.Length && _src[pos + 1] == '\n' ? 2 : 1;
                    break;
                default:
                    sb.Append(c);
                    if (!IsDirSpace(c)) solid = true;
                    pos++;
                    break;
            }
        }
    }
}
