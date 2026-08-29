using System.Globalization;
using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

// Package XQ4: typeswitch, try/catch (ExprSingle forms), pragmas, ordered/unordered, validate and string constructors (primary forms).
internal sealed partial class ParserCore
{
    /// <summary>The namespace of the predeclared <c>err</c> prefix (error codes and the <c>$err:*</c> catch variables).</summary>
    internal const string XQueryErrorNamespace = "http://www.w3.org/2005/xqt-errors";

    // ---------------------------------------------------------------- ExprSingle forms

    private bool TryParseXQueryMisc(out Expr expr)
    {
        expr = null!;
        if (_cur.Kind != TokenKind.Name) return false;
        var next = Peek();
        if (IsKw("typeswitch") && next.Kind == TokenKind.LParen) { expr = ParseTypeswitch(); return true; }
        if (IsKw("try") && next.Kind == TokenKind.LBrace) { expr = ParseTryCatch(); return true; }
        return false;
    }

    private Expr ParseTypeswitch()
    {
        Advance(); // typeswitch
        Expect(TokenKind.LParen, "'('");
        var operand = ParseExpr();
        Expect(TokenKind.RParen, "')'");
        var cases = new List<TypeswitchCase>();
        while (IsKw("case"))
        {
            Advance();
            QName? v = null;
            if (_cur.Kind == TokenKind.Dollar)
            {
                v = ParseVarName();
                ExpectKw("as");
            }
            var types = new List<SequenceType> { ParseSequenceType() };
            while (_cur.Kind == TokenKind.Pipe) { Advance(); types.Add(ParseSequenceType()); }
            ExpectKw("return");
            cases.Add(new TypeswitchCase(v, types.ToArray(), ParseExprSingle()));
        }
        if (cases.Count == 0) throw Fail("typeswitch requires at least one case clause", _cur.Start);
        ExpectKw("default");
        QName? dv = null;
        if (_cur.Kind == TokenKind.Dollar) dv = ParseVarName();
        ExpectKw("return");
        return new Typeswitch(operand, cases.ToArray(), dv, ParseExprSingle());
    }

    private Expr ParseTryCatch()
    {
        Advance(); // try
        Expect(TokenKind.LBrace, "'{'");
        Expr body = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr(); // XQuery 3.1 allows an empty try body
        Expect(TokenKind.RBrace, "'}'");
        if (!IsKw("catch")) throw Fail($"expected 'catch' but found {Describe(_cur)}", _cur.Start);
        var catches = new List<CatchClause>();
        while (IsKw("catch"))
        {
            Advance();
            var names = new List<CatchNameTest> { ParseCatchNameTest() };
            while (_cur.Kind == TokenKind.Pipe) { Advance(); names.Add(ParseCatchNameTest()); }
            Expect(TokenKind.LBrace, "'{'");
            Expr handler = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr();
            Expect(TokenKind.RBrace, "'}'");
            catches.Add(new CatchClause(names.ToArray(), handler));
        }
        return new TryCatch(body, catches.ToArray());
    }

    /// <summary>A catch name test; unprefixed names are in no namespace (error codes are never in the default element namespace).</summary>
    private CatchNameTest ParseCatchNameTest()
    {
        var t = _cur;
        switch (t.Kind)
        {
            case TokenKind.Star:
                Advance();
                return new CatchNameTest(NodeTestKind.Wildcard);
            case TokenKind.StarColonName:
                Advance();
                return new CatchNameTest(NodeTestKind.NsWildcard, Local: Text(t)[2..]);
            case TokenKind.NameColonStar:
            {
                var text = Text(t);
                string prefix = text[..^2];
                if (!_ns.TryResolve(prefix, out var uri) && !TryPredeclared(prefix, out uri))
                    throw new XPathStaticException("XPST0081", $"namespace prefix '{prefix}' is not declared", t.Start);
                Advance();
                return new CatchNameTest(NodeTestKind.PrefixWildcard, Namespace: uri);
            }
            case TokenKind.BracedUriStar:
            {
                var (uri, _) = XPathLexer.SplitBraced(_src.AsSpan(t.Start, t.Length));
                Advance();
                return new CatchNameTest(NodeTestKind.PrefixWildcard, Namespace: uri);
            }
            case TokenKind.Name:
            {
                var q = Resolve(Text(t), "", t.Start);
                Advance();
                return new CatchNameTest(NodeTestKind.Name, q);
            }
            default:
                throw Fail($"expected a name test but found {Describe(t)}", t.Start);
        }
    }

    // ---------------------------------------------------------------- primary forms

    /// <summary>True when the current name (<c>ordered</c>, <c>unordered</c>, <c>validate</c>) followed by <paramref name="next"/> starts one of the XQ4 primary forms.</summary>
    private bool IsXQueryMiscPrimaryStart(Token next)
    {
        if (_cur.Kind != TokenKind.Name) return false;
        if (IsKw("ordered") || IsKw("unordered")) return next.Kind == TokenKind.LBrace;
        if (IsKw("validate"))
            return next.Kind == TokenKind.LBrace
                || (next.Kind == TokenKind.Name && Text(next) is "lax" or "strict" or "type");
        return false;
    }

    private bool IsPragmaStart() =>
        _cur.Kind == TokenKind.LParen && _cur.Start + 1 < _src.Length && _src[_cur.Start + 1] == '#';

    private bool TryParseXQueryMiscPrimary(out Expr expr)
    {
        expr = null!;
        if (_cur.Kind == TokenKind.StringConstructorStart) { expr = ParseStringConstructor(); return true; }
        if (IsPragmaStart()) { expr = ParseExtensionExpr(); return true; }
        if (_cur.Kind == TokenKind.Percent) { expr = ParseAnnotatedInlineFunction(); return true; }
        if (_cur.Kind != TokenKind.Name || !IsXQueryMiscPrimaryStart(Peek())) return false;
        if (IsKw("validate")) { expr = ParseValidate(); return true; }
        bool ordered = IsKw("ordered");
        Advance();
        Expect(TokenKind.LBrace, "'{'");
        Expr body = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr(); // EnclosedExpr: the expression is optional in XQuery 3.1
        Expect(TokenKind.RBrace, "'}'");
        expr = new OrderedExpr(ordered, body);
        return true;
    }

    /// <summary>Annotated inline function (<c>%eg:note("x") function() {...}</c>, XQ9a): the annotations are validated and ignored; %public and %private are XQST0125.</summary>
    private Expr ParseAnnotatedInlineFunction()
    {
        int pos = _cur.Start;
        while (_cur.Kind == TokenKind.Percent)
        {
            var a = ParseAnnotation();
            if (a.Name.Namespace == XQueryAnnotationNamespace)
                throw new XPathStaticException("XQST0125", $"An inline function cannot be annotated with %{a.Name.Local}", pos);
        }
        if (!IsKw("function")) throw Fail($"expected 'function' after the annotations but found {Describe(_cur)}", _cur.Start);
        return ParseInlineFunction();
    }

    private Expr ParseValidate()
    {
        int pos = _cur.Start;
        Advance(); // validate
        string mode = "strict";
        QName? type = null;
        if (IsKw("lax") || IsKw("strict")) { mode = Text(_cur); Advance(); }
        else if (IsKw("type"))
        {
            mode = "type";
            Advance();
            if (_cur.Kind != TokenKind.Name) throw Fail("expected a type name", _cur.Start);
            type = Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start);
            Advance();
        }
        Expect(TokenKind.LBrace, "'{'");
        var body = ParseExpr();
        Expect(TokenKind.RBrace, "'}'");
        // A schema-aware context that can validate nodes supports the feature; otherwise it is a static error (XQuery 3.1 section 3.24).
        if (SchemaContext is Xslt.XPath.Schema.ISchemaNodeValidator)
        {
            if (type != null && !SchemaContext.TryGetType(type.Value, out _))
                throw new XPathStaticException("XQST0104", $"The type {type} of a validate expression is not in the in-scope schema types", pos);
            return new ValidateExpr(mode, type, body);
        }
        throw new XPathStaticException("XQST0075", "The Schema Validation Feature is not supported: validate expressions cannot be evaluated", pos);
    }

    /// <summary><c>(# name content #)</c> pragmas followed by <c>{ expr? }</c>. No pragma is recognised, so the body is the result; without a body XQST0079 is raised.</summary>
    private Expr ParseExtensionExpr()
    {
        int startPos = _cur.Start;
        var pragmas = new List<Pragma>();
        while (IsPragmaStart())
        {
            int p = _cur.Start + 2;
            while (p < _src.Length && IsXmlSpace(_src[p])) p++;
            int ns = p;
            if (string.CompareOrdinal(_src, p, "Q{", 0, 2) == 0)
            {
                int cb = _src.IndexOf('}', p);
                if (cb < 0) throw Fail("unterminated URI-qualified pragma name", p);
                p = cb + 1;
            }
            int ls = p;
            while (p < _src.Length && (XPathLexer.IsNameChar(_src[p]) || _src[p] == ':')) p++;
            if (p == ns) throw Fail("expected a pragma name", ns);
            string local = _src[ls..p];
            int colon = local.IndexOf(':');
            if (local.Length == 0 || !XPathLexer.IsNameStart(local[0]) || local[^1] == ':' || (colon >= 0 && (ls != ns || local.IndexOf(':', colon + 1) >= 0 || !XPathLexer.IsNameStart(local[colon + 1]))))
                throw Fail("the pragma name is not a valid QName", ns);
            string name = _src[ns..p];
            int close = _src.IndexOf("#)", p, StringComparison.Ordinal);
            if (close < 0) throw Fail("unterminated pragma", startPos);
            if (close > p && !IsXmlSpace(_src[p])) throw Fail("whitespace is required between the pragma name and its content", p);
            var qname = Resolve(name, "", ns);
            string content = _src[p..close].Trim(' ', '\t', '\r', '\n');
            pragmas.Add(new Pragma(qname, content));
            _lex.Seek(close + 2);
            Advance();
        }
        Expect(TokenKind.LBrace, "'{'");
        Expr? body = null;
        if (_cur.Kind != TokenKind.RBrace) body = ParseExpr();
        Expect(TokenKind.RBrace, "'}'");
        if (body == null) throw new XPathStaticException("XQST0079", "An extension expression with no recognised pragma must have an enclosed expression", startPos);
        return new ExtensionExpr(pragmas.ToArray(), body);
    }

    private static bool IsXmlSpace(char c) => c is ' ' or '\t' or '\r' or '\n';

    // ---------------------------------------------------------------- string constructor

    /// <summary>``[ chars `{ expr }` chars ]``: the lexer stopped after <c>``[</c>; the content is scanned here, enclosed expressions through the token parser.</summary>
    private Expr ParseStringConstructor()
    {
        int start = _cur.Start;
        int pos = _cur.Start + _cur.Length;
        var parts = new List<Expr>();
        var text = new StringBuilder();
        void FlushText()
        {
            if (text.Length == 0) return;
            parts.Add(new Literal(Literals.String(text.ToString())));
            text.Clear();
        }
        while (true)
        {
            if (pos >= _src.Length) throw Fail("unterminated string constructor", start);
            char ch = _src[pos];
            if (ch == ']' && string.CompareOrdinal(_src, pos, "]``", 0, 3) == 0)
            {
                FlushText();
                _lex.Seek(pos + 3);
                Advance();
                return new StringConstructor(parts.ToArray());
            }
            if (ch == '`' && pos + 1 < _src.Length && _src[pos + 1] == '{')
            {
                FlushText();
                _lex.Seek(pos + 2);
                Advance();
                if (_cur.Kind == TokenKind.RBrace) parts.Add(new Literal(Literals.String("")));
                else parts.Add(ParseExpr());
                if (_cur.Kind != TokenKind.RBrace || _cur.Start + 1 >= _src.Length || _src[_cur.Start + 1] != '`')
                    throw Fail("expected '}`' to close an enclosed expression of a string constructor", _cur.Start);
                pos = _cur.Start + 2;
                continue;
            }
            text.Append(ch);
            pos++;
        }
    }

    // ---------------------------------------------------------------- string literals

    /// <summary>The value of a string literal token. XQuery string literals also resolve predefined entity and character references.</summary>
    private string StringLiteralValue(Token t)
    {
        var s = XPathLexer.UnescapeString(_src, t);
        if (!Has(LanguageFeatures.XQueryLexical) || s.IndexOf('&') < 0) return s;
        var sb = new StringBuilder(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            char ch = s[i];
            if (ch != '&') { sb.Append(ch); continue; }
            int semi = s.IndexOf(';', i);
            if (semi < 0) throw Fail("an '&' in a string literal must start an entity or character reference", t.Start);
            var r = s.AsSpan(i + 1, semi - i - 1);
            switch (r)
            {
                case "lt": sb.Append('<'); break;
                case "gt": sb.Append('>'); break;
                case "amp": sb.Append('&'); break;
                case "quot": sb.Append('"'); break;
                case "apos": sb.Append('\''); break;
                default:
                {
                    if (r.Length < 2 || r[0] != '#') throw Fail($"unknown entity reference '&{r.ToString()};'", t.Start);
                    bool hex = r[1] == 'x';
                    var digits = hex ? r[2..] : r[1..];
                    if (digits.Length == 0
                        || !int.TryParse(digits, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture, out int cp)
                        )
                    {
                        // An out-of-range value is an invalid character; a malformed one is a syntax error.
                        bool wellFormed = digits.Length > 0;
                        foreach (char d in digits) if (!(hex ? Uri.IsHexDigit(d) : char.IsAsciiDigit(d))) wellFormed = false;
                        if (wellFormed) throw new XPathStaticException("XQST0090", $"character reference '&{r.ToString()};' is not a valid XML character", t.Start);
                        throw Fail($"malformed character reference '&{r.ToString()};'", t.Start);
                    }
                    bool valid = cp is 9 or 10 or 13 || (cp >= 0x20 && cp <= 0xD7FF) || (cp >= 0xE000 && cp <= 0xFFFD) || (cp >= 0x10000 && cp <= 0x10FFFF);
                    if (!valid) throw new XPathStaticException("XQST0090", $"character reference '&{r.ToString()};' is not a valid XML character", t.Start);
                    sb.Append(char.ConvertFromUtf32(cp));
                    break;
                }
            }
            i = semi;
        }
        return sb.ToString();
    }
}
