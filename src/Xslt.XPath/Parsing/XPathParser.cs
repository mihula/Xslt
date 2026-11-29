using System.Globalization;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.XPath.Parsing;

internal static class XPathParser
{
    /// <summary>
    /// Parses an expression at the given language level (default XPath 2.0, which rejects every 3.x construct with XPST0003).
    /// Throws <see cref="XPathStaticException"/> on static errors.
    /// </summary>
    internal static Expr Parse(string expression, StaticNamespaces? ns = null, bool strictQNameConstructor = false,
        XPathLanguageVersion version = XPathLanguageVersion.XPath20, int maxDepth = ParserCore.DefaultMaxDepth, Xslt.XPath.Schema.ISchemaContext? schema = null, CancellationToken token = default, Xslt.XPath.Security.ExecutionBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new ParserCore(expression, ns ?? new StaticNamespaces(), LanguageFeatureTable.For(version))
        {
            StrictQNameConstructor = strictQNameConstructor,
            MaxDepth = maxDepth,
            SchemaContext = schema is { IsSchemaAware: true } ? schema : null,
            Budget = budget ?? Xslt.XPath.Security.ExecutionBudget.Create(null, null, token),
        }.ParseTop();
    }
}

internal sealed partial class ParserCore
{
    private readonly string _src;
    private readonly StaticNamespaces _ns;
    private XPathLexer _lex;
    private Token _cur;

    private static readonly Expr[] NoPreds = [];

    /// <summary>XPath 2.0: <c>xs:QName(x)</c> is <c>x cast as xs:QName?</c> (a string operand must be a literal).</summary>
    public bool StrictQNameConstructor { get; init; }

    /// <summary>
    /// The in-scope schema, or null (the default: no schema in scope, <c>schema-element()</c> and <c>schema-attribute()</c> are rejected with XPST0008 as they
    /// always were). Only a schema-aware context makes the parser accept them, when the declaration exists.
    /// </summary>
    public Xslt.XPath.Schema.ISchemaContext? SchemaContext { get; init; }

    /// <summary>The syntax switches of the language level; read from the caller's static context, never from ambient state.</summary>
    public LanguageFeatures Features { get; }

    /// <summary>Maximum nesting depth of the recursive-descent entry points (SEC3); exceeding it raises XSEC0002 instead of overflowing the stack.</summary>
    public int MaxDepth { get; init; } = DefaultMaxDepth;

    /// <summary>Default nesting limit of the parser (expression levels, not characters).</summary>
    public const int DefaultMaxDepth = 500;

    private int _depth;

    private void EnterDepth()
    {
        // The counter is not unwound on a thrown error: a static error aborts the whole parse.
        if (++_depth > MaxDepth || ((_depth & 3) == 0 && !System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()))
            throw new XPathStaticException("XSEC0002", $"The expression is nested too deeply (limit {MaxDepth}); depth limit exceeded", _cur.Start);
    }

    private int _chain;

    /// <summary>
    /// Left-associative operator chains (<c>1+1+1+...</c>, <c>a[1][1]...</c>) are parsed by loops, so they do not deepen the call stack here, but they build
    /// an AST as deep as the chain and every later recursive pass (checks, evaluation, analysis) walks it. Only a link actually applied counts (a primary without postfix operators is free); the links of one top-level expression share a budget, reset in <see cref="ParseExprSingle"/> at depth 0.
    /// </summary>
    private void ChainLink()
    {
        if (++_chain > MaxDepth * 8)
            throw new XPathStaticException("XSEC0002", $"The expression has too many chained operators (limit {MaxDepth * 8}); depth limit exceeded", _cur.Start);
    }

    private bool Has(LanguageFeatures f) => (Features & f) != 0;

    public ParserCore(string src, StaticNamespaces ns, LanguageFeatures features = LanguageFeatures.None)
    {
        _src = src;
        _ns = ns;
        Features = features;
        _lex = new XPathLexer(src, (features & LanguageFeatures.BracedUriLiteral) != 0, (features & LanguageFeatures.XQueryLexical) != 0);
        _cur = _lex.Next();
    }

    // ---------- helpers ----------

    /// <summary>
    /// RT-05: cooperative cancellation while parsing. The budget carries the token and the wall-clock deadline (R5: a deadline without a token stops the parse too, XSEC0003; a cancel is XSEC0004) and is polled every
    /// <see cref="PollInterval"/> tokens; null (no token, no deadline) is one field read and a branch. A token alone is turned into a budget by the entry points, so the parser holds one field for both.
    /// </summary>
    public Xslt.XPath.Security.ExecutionBudget? Budget { get; init; }

    private const int PollInterval = 256;
    private int _polls;

    private void Poll()
    {
        if (Budget != null && (++_polls & (PollInterval - 1)) == 0) Budget.Poll();
    }

    private void Advance() { Poll(); _cur = _lex.Next(); }

    private Token Peek()
    {
        var copy = _lex;
        return copy.Next();
    }

    private string Text(Token t) => _src.Substring(t.Start, t.Length);

    private ReadOnlySpan<char> NameSpan() =>
        _cur.Kind == TokenKind.Name ? _src.AsSpan(_cur.Start, _cur.Length) : default;

    private bool IsKw(string kw) => _cur.Kind == TokenKind.Name && NameSpan().SequenceEqual(kw);

    private static XPathStaticException Fail(string msg, int pos) => new("XPST0003", msg, pos);

    private string Describe(Token t) => t.Kind == TokenKind.Eof ? "end of expression" : $"'{Text(t)}'";

    private void Expect(TokenKind k, string what)
    {
        if (_cur.Kind != k) throw Fail($"expected {what} but found {Describe(_cur)}", _cur.Start);
        Advance();
    }

    private void ExpectKw(string kw)
    {
        if (!IsKw(kw)) throw Fail($"expected '{kw}' but found {Describe(_cur)}", _cur.Start);
        Advance();
    }

    /// <summary>The prefixes XPath 3.x predeclares beyond the 2.0 set: <c>math</c> (3.0), <c>map</c> and <c>array</c> (3.1).</summary>
    private bool TryPredeclared(string prefix, out string uri)
    {
        switch (prefix)
        {
            case "math" when Has(LanguageFeatures.Library30): uri = "http://www.w3.org/2005/xpath-functions/math"; return true;
            case "map" when Has(LanguageFeatures.MapConstructor): uri = "http://www.w3.org/2005/xpath-functions/map"; return true;
            case "array" when Has(LanguageFeatures.ArrayConstructor): uri = "http://www.w3.org/2005/xpath-functions/array"; return true;
            case "err" when Has(LanguageFeatures.XQueryExpressions): uri = XQueryErrorNamespace; return true;
        }
        uri = "";
        return false;
    }

    private QName Resolve(string text, string unprefixedNs, int pos)
    {
        if (text.Length > 2 && text[0] == 'Q' && text[1] == '{')
        {
            var (braced, local) = XPathLexer.SplitBraced(text);
            braced = ResolveReferences(braced, pos);
            if (braced == "http://www.w3.org/2000/xmlns/") throw new XPathStaticException("XQST0070", "The namespace URI http://www.w3.org/2000/xmlns/ cannot be used in an EQName", pos);
            return new QName(braced, local!);
        }
        int i = text.IndexOf(':');
        if (i < 0) return new QName(unprefixedNs, text);
        string prefix = text[..i];
        if (!_ns.TryResolve(prefix, out var uri) && !TryPredeclared(prefix, out uri))
            throw new XPathStaticException("XPST0081", $"namespace prefix '{prefix}' is not declared", pos);
        return new QName(uri, text[(i + 1)..], prefix);
    }

    // ---------- entry ----------

    public Expr ParseTop()
    {
        var e = ParseExpr();
        if (_cur.Kind != TokenKind.Eof) throw Fail($"unexpected {Describe(_cur)}", _cur.Start);
        return e;
    }

    private Expr ParseExpr()
    {
        var first = ParseExprSingle();
        if (_cur.Kind != TokenKind.Comma) return first;
        var items = new List<Expr> { first };
        while (_cur.Kind == TokenKind.Comma)
        {
            Advance();
            items.Add(ParseExprSingle());
        }
        return new Sequence(items.ToArray());
    }

    private Expr ParseExprSingle()
    {
        if (_depth == 0) _chain = 0;   // the chain budget is per top-level expression (each prolog declaration, function body, main expression), not per parse
        EnterDepth();
        var e = ParseExprSingleCore();
        _depth--;
        return e;
    }

    private Expr ParseExprSingleCore()
    {
        // XQuery extension point (package XQ0): FLWOR, typeswitch, try/catch, ... Never taken at the XPath levels (flag off).
        if (Has(LanguageFeatures.XQueryExpressions) && TryParseXQueryExprSingle(out var xq)) return xq;
        if (_cur.Kind == TokenKind.Name)
        {
            var next = Peek();
            if (next.Kind == TokenKind.Dollar)
            {
                if (IsKw("for")) return ParseFor();
                if (IsKw("some")) return ParseQuantified(false);
                if (IsKw("every")) return ParseQuantified(true);
                if (IsKw("let") && Has(LanguageFeatures.LetExpression)) return ParseLet();
            }
            else if (next.Kind == TokenKind.LParen)
            {
                if (IsKw("if")) return ParseIf();
                if (IsKw("switch") && Has(LanguageFeatures.SwitchExpression)) return ParseSwitch();
            }
        }
        return ParseOr();
    }

    private ForBinding[] ParseBindings()
    {
        var list = new List<ForBinding>();
        do
        {
            Advance(); // 'for' / 'some' / 'every' / ','
            Expect(TokenKind.Dollar, "'$'");
            if (_cur.Kind != TokenKind.Name) throw Fail("expected variable name", _cur.Start);
            var name = Resolve(Text(_cur), "", _cur.Start);
            Advance();
            ExpectKw("in");
            list.Add(new ForBinding(name, ParseExprSingle()));
        } while (_cur.Kind == TokenKind.Comma);
        return list.ToArray();
    }

    private Expr ParseFor()
    {
        var b = ParseBindings();
        ExpectKw("return");
        return new For(b, ParseExprSingle());
    }

    /// <summary>XPath 3.0 <c>let $a := e, $b := e return r</c>.</summary>
    private Expr ParseLet()
    {
        var list = new List<ForBinding>();
        do
        {
            Advance(); // 'let' / ','
            Expect(TokenKind.Dollar, "'$'");
            if (_cur.Kind != TokenKind.Name) throw Fail("expected variable name", _cur.Start);
            var name = Resolve(Text(_cur), "", _cur.Start);
            Advance();
            Expect(TokenKind.ColonEq, "':='");
            list.Add(new ForBinding(name, ParseExprSingle()));
        } while (_cur.Kind == TokenKind.Comma);
        ExpectKw("return");
        return new Let(list.ToArray(), ParseExprSingle());
    }

    /// <summary><c>switch (e) (case v+ return r)+ default return r</c>.</summary>
    private Expr ParseSwitch()
    {
        Advance(); // switch
        Expect(TokenKind.LParen, "'('");
        var operand = ParseExpr();
        Expect(TokenKind.RParen, "')'");
        var cases = new List<SwitchCase>();
        if (!IsKw("case")) throw Fail($"expected 'case' but found {Describe(_cur)}", _cur.Start);
        while (IsKw("case"))
        {
            var values = new List<Expr>();
            while (IsKw("case")) { Advance(); values.Add(ParseExprSingle()); }
            ExpectKw("return");
            cases.Add(new SwitchCase(values.ToArray(), ParseExprSingle()));
        }
        ExpectKw("default");
        ExpectKw("return");
        return new Switch(operand, cases.ToArray(), ParseExprSingle());
    }

    private Expr ParseQuantified(bool every)
    {
        var b = ParseBindings();
        ExpectKw("satisfies");
        return new Quantified(every, b, ParseExprSingle());
    }

    private Expr ParseIf()
    {
        Advance();
        Expect(TokenKind.LParen, "'('");
        var cond = ParseExpr();
        Expect(TokenKind.RParen, "')'");
        ExpectKw("then");
        var th = ParseExprSingle();
        ExpectKw("else");
        return new If(cond, th, ParseExprSingle());
    }

    // ---------- operators ----------

    private Expr ParseOr()
    {
        var l = ParseAnd();
        while (IsKw("or")) { ChainLink(); Advance(); l = new Binary(BinaryOp.Or, l, ParseAnd()); }
        return l;
    }

    private Expr ParseAnd()
    {
        var l = ParseComparison();
        while (IsKw("and")) { ChainLink(); Advance(); l = new Binary(BinaryOp.And, l, ParseComparison()); }
        return l;
    }

    private BinaryOp? CompOp()
    {
        switch (_cur.Kind)
        {
            case TokenKind.Eq: return BinaryOp.GenEq;
            case TokenKind.Ne: return BinaryOp.GenNe;
            case TokenKind.Lt: return BinaryOp.GenLt;
            case TokenKind.Le: return BinaryOp.GenLe;
            case TokenKind.Gt: return BinaryOp.GenGt;
            case TokenKind.Ge: return BinaryOp.GenGe;
            case TokenKind.ShiftLt: return BinaryOp.NodeBefore;
            case TokenKind.ShiftGt: return BinaryOp.NodeAfter;
            case TokenKind.Name:
                switch (NameSpan())
                {
                    case "eq": return BinaryOp.ValEq;
                    case "ne": return BinaryOp.ValNe;
                    case "lt": return BinaryOp.ValLt;
                    case "le": return BinaryOp.ValLe;
                    case "gt": return BinaryOp.ValGt;
                    case "ge": return BinaryOp.ValGe;
                    case "is": return BinaryOp.Is;
                }
                return null;
        }
        return null;
    }

    private Expr ParseComparison()
    {
        var l = ParseConcat();
        var op = CompOp();
        if (op is null) return l;
        Advance();
        return new Binary(op.Value, l, ParseConcat());
    }

    private static readonly QName FnConcat = new(Functions.FunctionLibrary.FnNamespace, "concat");

    /// <summary>XPath 3.0 StringConcatExpr: <c>a || b</c> is <c>fn:concat(a, b)</c>.</summary>
    private Expr ParseConcat()
    {
        var l = ParseRange();
        while (_cur.Kind == TokenKind.DoublePipe && (Features & LanguageFeatures.StringConcat) != 0)
        {
            ChainLink();
            Advance();
            l = new FunctionCall(FnConcat, [l, ParseRange()]);
        }
        return l;
    }

    private Expr ParseRange()
    {
        var l = ParseAdditive();
        if (IsKw("to")) { Advance(); return new Range(l, ParseAdditive()); }
        return l;
    }

    private Expr ParseAdditive()
    {
        var l = ParseMultiplicative();
        while (_cur.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            ChainLink();
            var op = _cur.Kind == TokenKind.Plus ? BinaryOp.Add : BinaryOp.Sub;
            Advance();
            l = new Binary(op, l, ParseMultiplicative());
        }
        return l;
    }

    private Expr ParseMultiplicative()
    {
        var l = ParseUnion();
        while (true)
        {
            BinaryOp op;
            if (_cur.Kind == TokenKind.Star) op = BinaryOp.Mul;
            else if (IsKw("div")) op = BinaryOp.Div;
            else if (IsKw("idiv")) op = BinaryOp.IDiv;
            else if (IsKw("mod")) op = BinaryOp.Mod;
            else return l;
            ChainLink();
            Advance();
            l = new Binary(op, l, ParseUnion());
        }
    }

    private Expr ParseUnion()
    {
        var l = ParseIntersectExcept();
        while (_cur.Kind == TokenKind.Pipe || IsKw("union"))
        {
            ChainLink();
            Advance();
            l = new Binary(BinaryOp.Union, l, ParseIntersectExcept());
        }
        return l;
    }

    private Expr ParseIntersectExcept()
    {
        var l = ParseInstanceOf();
        while (true)
        {
            BinaryOp op;
            if (IsKw("intersect")) op = BinaryOp.Intersect;
            else if (IsKw("except")) op = BinaryOp.Except;
            else return l;
            ChainLink();
            Advance();
            l = new Binary(op, l, ParseInstanceOf());
        }
    }

    private Expr ParseInstanceOf()
    {
        var e = ParseTreat();
        if (IsKw("instance"))
        {
            Advance();
            ExpectKw("of");
            return new InstanceOf(e, ParseSequenceType());
        }
        return e;
    }

    private Expr ParseTreat()
    {
        var e = ParseCastable();
        if (IsKw("treat"))
        {
            Advance();
            ExpectKw("as");
            return new Treat(e, ParseSequenceType());
        }
        return e;
    }

    private Expr ParseCastable()
    {
        var e = ParseCast();
        if (IsKw("castable"))
        {
            Advance();
            ExpectKw("as");
            var (t, opt) = ParseSingleType();
            return new Castable(e, t, opt);
        }
        return e;
    }

    private Expr ParseCast()
    {
        var e = ParseArrow();
        if (IsKw("cast"))
        {
            Advance();
            ExpectKw("as");
            var (t, opt) = ParseSingleType();
            return new Cast(e, t, opt);
        }
        return e;
    }

    /// <summary>XPath 3.1 ArrowExpr: <c>e =&gt; f(args)</c> is <c>f(e, args)</c>; <c>e =&gt; $f(args)</c> and <c>e =&gt; (expr)(args)</c> are dynamic calls.</summary>
    private Expr ParseArrow()
    {
        var e = ParseUnary();
        while (_cur.Kind == TokenKind.Arrow && Has(LanguageFeatures.ArrowOperator))
        {
            ChainLink();
            Advance();
            QName? name = null;
            Expr? target = null;
            if (_cur.Kind == TokenKind.Name)
            {
                if (Peek().Kind != TokenKind.LParen) throw Fail($"expected '(' after the arrow function name {Describe(_cur)}", _cur.Start);
                name = Resolve(Text(_cur), _ns.DefaultFunctionNamespace, _cur.Start);
                Advance();
            }
            else if (_cur.Kind == TokenKind.Dollar)
            {
                Advance();
                if (_cur.Kind != TokenKind.Name) throw Fail("expected variable name after '$'", _cur.Start);
                target = new VarRef(Resolve(Text(_cur), "", _cur.Start));
                Advance();
            }
            else if (_cur.Kind == TokenKind.LParen)
            {
                Advance();
                target = ParseExpr();
                Expect(TokenKind.RParen, "')'");
            }
            else throw Fail($"expected an arrow function specifier but found {Describe(_cur)}", _cur.Start);
            Expect(TokenKind.LParen, "'('");
            var args = ParseArguments(out bool partial, e);
            e = name is { } n
                ? (partial ? new PartialCall(new NamedFunctionRef(n, args.Length), args) : new FunctionCall(n, args))
                : (partial ? new PartialCall(target!, args) : new DynamicCall(target!, args));
        }
        return e;
    }

    private Expr ParseUnary()
    {
        if (_cur.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            bool neg = _cur.Kind == TokenKind.Minus;
            Advance();
            EnterDepth();
            var operand = ParseUnary();
            _depth--;
            return new Unary(neg, operand);
        }
        return ParseSimpleMap();
    }

    /// <summary>XPath 3.0 SimpleMapExpr: <c>a ! b ! c</c>, left associative, binding tighter than unary operators.</summary>
    private Expr ParseSimpleMap()
    {
        var l = ParsePath();
        while (_cur.Kind == TokenKind.Bang && (Features & LanguageFeatures.SimpleMap) != 0)
        {
            ChainLink();
            Advance();
            l = new SimpleMap(l, ParsePath());
        }
        return l;
    }

    // ---------- sequence types ----------

    private (QName, bool) ParseSingleType()
    {
        if (_cur.Kind != TokenKind.Name) throw Fail($"expected type name but found {Describe(_cur)}", _cur.Start);
        var q = Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start);
        Advance();
        bool opt = false;
        if (_cur.Kind == TokenKind.Question) { opt = true; Advance(); }
        return (q, opt);
    }

    private SequenceType ParseSequenceType()
    {
        EnterDepth();
        var t = ParseSequenceTypeCore();
        _depth--;
        return t;
    }

    private SequenceType ParseSequenceTypeCore()
    {
        if (_cur.Kind == TokenKind.Percent) SkipTypeAnnotations(); // XQuery 3.0 annotated function tests (the lexer only yields '%' at the XQuery level)
        if (_cur.Kind == TokenKind.LParen && Has(LanguageFeatures.InlineFunction))
        {
            // ParenthesizedItemType (XPath 3.0): '(' ItemType ')' followed by an occurrence indicator.
            Advance();
            int ipos = _cur.Start;
            var inner = ParseSequenceType();
            if (inner.Occurrence != ' ' || inner.IsEmptySequence) throw Fail("an occurrence indicator is not allowed inside a parenthesized item type", ipos);
            Expect(TokenKind.RParen, "')'");
            return inner with { Occurrence = ParseOccurrence() };
        }
        if (_cur.Kind != TokenKind.Name) throw Fail($"expected sequence type but found {Describe(_cur)}", _cur.Start);
        var nextIsParen = Peek().Kind == TokenKind.LParen;
        if (nextIsParen && IsKw("empty-sequence"))
        {
            Advance(); Advance();
            Expect(TokenKind.RParen, "')'");
            return new SequenceType(null, null, ' ', IsEmptySequence: true);
        }
        if (nextIsParen && IsKw("item"))
        {
            Advance(); Advance();
            Expect(TokenKind.RParen, "')'");
            return new SequenceType(null, null, ParseOccurrence(), IsAnyItem: true);
        }
        if (nextIsParen && IsKw("function") && Has(LanguageFeatures.InlineFunction))
            return ParseFunctionTest();
        if (nextIsParen && IsKw("map") && Has(LanguageFeatures.MapConstructor))
            return ParseMapTest();
        if (nextIsParen && IsKw("array") && Has(LanguageFeatures.ArrayConstructor))
            return ParseArrayTest();
        if (nextIsParen && IsKindTestName(NameSpan()))
        {
            var test = ParseKindTest();
            return new SequenceType(null, test.Kind, ParseOccurrence(), KindNodeTest: test);
        }
        var q = Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start);
        Advance();
        return new SequenceType(q, null, ParseOccurrence());
    }

    /// <summary><c>map(*)</c> or <c>map(K, V)</c> (K an atomic type name); the current token is <c>map</c>.</summary>
    private SequenceType ParseMapTest()
    {
        Advance(); Advance(); // map (
        if (_cur.Kind == TokenKind.Star)
        {
            Advance();
            Expect(TokenKind.RParen, "')'");
            return new SequenceType(null, null, ParseOccurrence(), Map: new MapTypeSpec(null, null));
        }
        if (_cur.Kind != TokenKind.Name || Peek().Kind == TokenKind.LParen) throw Fail($"expected an atomic type name as the key type of map(...) but found {Describe(_cur)}", _cur.Start);
        var key = new SequenceType(Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start), null, ' ');
        Advance();
        Expect(TokenKind.Comma, "','");
        var value = ParseSequenceType();
        Expect(TokenKind.RParen, "')'");
        return new SequenceType(null, null, ParseOccurrence(), Map: new MapTypeSpec(key, value));
    }

    /// <summary><c>array(*)</c> or <c>array(T)</c>; the current token is <c>array</c>.</summary>
    private SequenceType ParseArrayTest()
    {
        Advance(); Advance(); // array (
        if (_cur.Kind == TokenKind.Star)
        {
            Advance();
            Expect(TokenKind.RParen, "')'");
            return new SequenceType(null, null, ParseOccurrence(), Array: new ArrayTypeSpec(null));
        }
        var member = ParseSequenceType();
        Expect(TokenKind.RParen, "')'");
        return new SequenceType(null, null, ParseOccurrence(), Array: new ArrayTypeSpec(member));
    }

    /// <summary><c>function(*)</c> or <c>function(T1, ..., Tn) as R</c>; the current token is <c>function</c>.</summary>
    private SequenceType ParseFunctionTest()
    {
        Advance(); Advance(); // function (
        if (_cur.Kind == TokenKind.Star)
        {
            Advance();
            Expect(TokenKind.RParen, "')'");
            return new SequenceType(null, null, ParseOccurrence(), Function: new FunctionTypeSpec(null, null));
        }
        var ps = new List<SequenceType>();
        if (_cur.Kind != TokenKind.RParen)
        {
            ps.Add(ParseSequenceType());
            while (_cur.Kind == TokenKind.Comma) { Advance(); ps.Add(ParseSequenceType()); }
        }
        Expect(TokenKind.RParen, "')'");
        ExpectKw("as");
        var ret = ParseSequenceType();
        // The occurrence indicator after the return type belongs to the return type (SequenceType is greedy).
        return new SequenceType(null, null, ' ', Function: new FunctionTypeSpec(ps.ToArray(), ret));
    }

    private char ParseOccurrence()
    {
        char c;
        switch (_cur.Kind)
        {
            case TokenKind.Question: c = '?'; break;
            case TokenKind.Star: c = '*'; break;
            case TokenKind.Plus: c = '+'; break;
            default: return ' ';
        }
        Advance();
        return c;
    }

    // ---------- paths ----------

    private static PathStep DescendantOrSelfStep() =>
        new(new Step(Axis.DescendantOrSelf, new NodeTest(NodeTestKind.AnyNode), NoPreds), null);

    private static bool IsNcName(string s)
    {
        if (s.Length == 0 || !XPathLexer.IsNameStart(s[0])) return false;
        foreach (var ch in s) if (!XPathLexer.IsNameChar(ch)) return false;
        return true;
    }

    private bool StartsStep() => _cur.Kind is TokenKind.Name or TokenKind.Star or TokenKind.StarColonName
        or TokenKind.NameColonStar or TokenKind.At or TokenKind.DotDot or TokenKind.Dot or TokenKind.Dollar
        or TokenKind.LParen or TokenKind.Integer or TokenKind.Decimal or TokenKind.Double or TokenKind.String or TokenKind.BracedUriStar
        || (_cur.Kind == TokenKind.LBracket && Has(LanguageFeatures.ArrayConstructor))
        || (_cur.Kind == TokenKind.Lt && Has(LanguageFeatures.XQueryLexical)); // xgc:leading-lone-slash: in XQuery '/<' starts a direct constructor step

    private Expr ParsePath()
    {
        if (_cur.Kind == TokenKind.Slash)
        {
            Advance();
            if (!StartsStep()) return new Path(null, true, []);
            var steps = new List<PathStep> { ParseStep() };
            ParseMoreSteps(steps);
            return new Path(null, true, steps.ToArray());
        }
        if (_cur.Kind == TokenKind.SlashSlash)
        {
            Advance();
            var steps = new List<PathStep> { DescendantOrSelfStep(), ParseStep() };
            ParseMoreSteps(steps);
            return new Path(null, true, steps.ToArray());
        }

        var first = ParseStep();
        if (_cur.Kind is not (TokenKind.Slash or TokenKind.SlashSlash))
        {
            return first.AxisStep is { } a ? new Path(null, false, [new PathStep(a, null)]) : first.Expression!;
        }
        var rest = new List<PathStep>();
        ParseMoreSteps(rest);
        if (first.Expression is { } start) return new Path(start, false, rest.ToArray());
        rest.Insert(0, first);
        return new Path(null, false, rest.ToArray());
    }

    private void ParseMoreSteps(List<PathStep> steps)
    {
        while (_cur.Kind is TokenKind.Slash or TokenKind.SlashSlash)
        {
            if (_cur.Kind == TokenKind.SlashSlash) steps.Add(DescendantOrSelfStep());
            Advance();
            steps.Add(ParseStep());
        }
    }

    private Expr[] ParsePredicates()
    {
        if (_cur.Kind != TokenKind.LBracket) return NoPreds;
        var list = new List<Expr>();
        while (_cur.Kind == TokenKind.LBracket)
        {
            Advance();
            list.Add(ParseExpr());
            Expect(TokenKind.RBracket, "']'");
        }
        return list.ToArray();
    }

    private PathStep AxisStep(Axis axis, NodeTest test, bool explicitAxis = false) => new(new Step(axis, test, ParsePredicates(), explicitAxis), null);

    private PathStep ParseStep()
    {
        switch (_cur.Kind)
        {
            case TokenKind.Name:
            {
                if (Has(LanguageFeatures.XQueryExpressions) && LooksLikeComputedConstructor()) return ParsePrimaryWithPredicates();
                var next = Peek();
                if (next.Kind == TokenKind.ColonColon) return ParseExplicitAxisStep();
                if (next.Kind == TokenKind.LParen && !IsKindTestName(NameSpan())) return ParsePrimaryWithPredicates();
                if (next.Kind == TokenKind.Hash && Has(LanguageFeatures.NamedFunctionRef)) return ParsePrimaryWithPredicates();
                if (next.Kind == TokenKind.LBrace && IsCurlyConstructorName()) return ParsePrimaryWithPredicates();
                if (Has(LanguageFeatures.XQueryExpressions) && IsXQueryMiscPrimaryStart(next)) return ParsePrimaryWithPredicates();
                return ParseAbbreviatedStep();
            }
            case TokenKind.Star:
            case TokenKind.StarColonName:
            case TokenKind.NameColonStar:
            case TokenKind.BracedUriStar:
                return ParseAbbreviatedStep();
            case TokenKind.At:
            {
                Advance();
                return AxisStep(Axis.Attribute, ParseNodeTest(true));
            }
            case TokenKind.DotDot:
                Advance();
                return AxisStep(Axis.Parent, new NodeTest(NodeTestKind.AnyNode));
            default:
                return ParsePrimaryWithPredicates();
        }
    }

    private PathStep ParseAbbreviatedStep()
    {
        var test = ParseNodeTest(false);
        // An attribute() kind test on the implicit child axis selects along the attribute axis, namespace-node() along the namespace axis.
        return AxisStep(test.Kind is NodeTestKind.Attribute or NodeTestKind.SchemaAttribute ? Axis.Attribute : test.Kind == NodeTestKind.NamespaceNode ? Axis.Namespace : Axis.Child, test);
    }

    private PathStep ParseExplicitAxisStep()
    {
        var pos = _cur.Start;
        Axis axis;
        switch (NameSpan())
        {
            case "child": axis = Axis.Child; break;
            case "descendant": axis = Axis.Descendant; break;
            case "attribute": axis = Axis.Attribute; break;
            case "self": axis = Axis.Self; break;
            case "descendant-or-self": axis = Axis.DescendantOrSelf; break;
            case "following-sibling": axis = Axis.FollowingSibling; break;
            case "following": axis = Axis.Following; break;
            case "parent": axis = Axis.Parent; break;
            case "ancestor": axis = Axis.Ancestor; break;
            case "preceding-sibling": axis = Axis.PrecedingSibling; break;
            case "preceding": axis = Axis.Preceding; break;
            case "ancestor-or-self": axis = Axis.AncestorOrSelf; break;
            case "namespace": axis = Axis.Namespace; break;
            default: throw Fail($"unknown axis '{Text(_cur)}'", pos);
        }
        Advance(); // axis name
        Advance(); // ::
        // Namespace-axis name tests are prefixes, not element names: no default element namespace applies (same as attributes).
        return AxisStep(axis, ParseNodeTest(axis is Axis.Attribute or Axis.Namespace), explicitAxis: true);
    }

    private PathStep ParsePrimaryWithPredicates()
    {
        var e = ParsePrimary();
        while (true)
        {
            if (_cur.Kind == TokenKind.LBracket)
            {
                ChainLink();
                e = new Filter(e, ParsePredicates());
            }
            else if (_cur.Kind == TokenKind.LParen && Has(LanguageFeatures.DynamicFunctionCall))
            {
                ChainLink();
                Advance();
                var args = ParseArguments(out bool partial);
                e = partial ? new PartialCall(e, args) : new DynamicCall(e, args);
            }
            else if (_cur.Kind == TokenKind.Question && Has(LanguageFeatures.Lookup))
            {
                ChainLink();
                Advance();
                e = new Lookup(e, ParseLookupKey());
            }
            else break;
        }
        return new PathStep(null, e);
    }

    /// <summary>The current name token is <c>map</c> or <c>array</c> and the language level has that constructor (the next token is known to be '{').</summary>
    private bool IsCurlyConstructorName() =>
        (IsKw("map") && Has(LanguageFeatures.MapConstructor)) || (IsKw("array") && Has(LanguageFeatures.ArrayConstructor));

    /// <summary>The key specifier after a '?': NCName, integer literal, parenthesized expression or '*'.</summary>
    private LookupKey ParseLookupKey()
    {
        switch (_cur.Kind)
        {
            case TokenKind.Star:
                Advance();
                return new LookupKey(null);
            case TokenKind.Integer:
            {
                var s = _src.AsSpan(_cur.Start, _cur.Length);
                Advance();
                if (long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var l)) return new LookupKey(new Literal(Literals.Integer(l)));
                return new LookupKey(new Literal(Literals.BigInteger(System.Numerics.BigInteger.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture))));
            }
            case TokenKind.Name:
            {
                var text = Text(_cur);
                if (text.Contains(':') || text.Contains('{')) throw Fail($"a lookup key must be an NCName, an integer, '*' or a parenthesized expression, not '{text}'", _cur.Start);
                Advance();
                return new LookupKey(new Literal(Literals.String(text)));
            }
            case TokenKind.LParen:
            {
                Advance();
                Expr inner;
                if (_cur.Kind == TokenKind.RParen) inner = new Sequence([]);
                else inner = ParseExpr();
                Expect(TokenKind.RParen, "')'");
                return new LookupKey(inner);
            }
        }
        throw Fail($"expected a lookup key specifier but found {Describe(_cur)}", _cur.Start);
    }

    /// <summary><c>map { k : v, ... }</c>; the current token is <c>map</c>.</summary>
    private Expr ParseMapConstructor()
    {
        Advance(); Advance(); // map {
        var entries = new List<MapEntryExpr>();
        if (_cur.Kind != TokenKind.RBrace)
        {
            while (true)
            {
                var key = ParseExprSingle();
                Expect(TokenKind.Colon, "':'");
                entries.Add(new MapEntryExpr(key, ParseExprSingle()));
                if (_cur.Kind != TokenKind.Comma) break;
                Advance();
            }
        }
        Expect(TokenKind.RBrace, "'}'");
        return new MapConstructor(entries.ToArray());
    }

    /// <summary><c>array { e }</c>; the current token is <c>array</c>.</summary>
    private Expr ParseCurlyArray()
    {
        Advance(); Advance(); // array {
        Expr? body = _cur.Kind == TokenKind.RBrace ? null : ParseExpr();
        Expect(TokenKind.RBrace, "'}'");
        return new CurlyArrayConstructor(body);
    }

    /// <summary><c>[ e1, e2 ]</c>; the current token is '['.</summary>
    private Expr ParseSquareArray()
    {
        Advance(); // [
        var members = new List<Expr>();
        if (_cur.Kind != TokenKind.RBracket)
        {
            while (true)
            {
                members.Add(ParseExprSingle());
                if (_cur.Kind != TokenKind.Comma) break;
                Advance();
            }
        }
        Expect(TokenKind.RBracket, "']'");
        return new SquareArrayConstructor(members.ToArray());
    }

    // ---------- node tests ----------

    private bool IsKindTestName(ReadOnlySpan<char> n) => n is
        "node" or "text" or "comment" or "processing-instruction" or "document-node" or "element" or "attribute"
        or "schema-element" or "schema-attribute"
        || (n is "namespace-node" && Has(LanguageFeatures.InlineFunction));

    private NodeTest ParseNodeTest(bool attributeContext)
    {
        var t = _cur;
        switch (t.Kind)
        {
            case TokenKind.Star:
                Advance();
                return new NodeTest(NodeTestKind.Wildcard);
            case TokenKind.StarColonName:
                Advance();
                return new NodeTest(NodeTestKind.NsWildcard, Local: _src.Substring(t.Start + 2, t.Length - 2));
            case TokenKind.NameColonStar:
            {
                Advance();
                var q = Resolve(_src.Substring(t.Start, t.Length - 2) + ":x", "", t.Start);
                return new NodeTest(NodeTestKind.PrefixWildcard, Namespace: q.Namespace);
            }
            case TokenKind.BracedUriStar:
                Advance();
                return new NodeTest(NodeTestKind.PrefixWildcard, Namespace: ResolveReferences(XPathLexer.SplitBraced(_src.AsSpan(t.Start, t.Length)).Uri, t.Start));
            case TokenKind.Name:
            {
                if (Peek().Kind == TokenKind.LParen)
                {
                    if (IsKindTestName(NameSpan())) return ParseKindTest();
                    throw Fail($"unexpected function call '{Text(t)}' where a node test is expected", t.Start);
                }
                Advance();
                var q = Resolve(Text(t), attributeContext ? "" : _ns.DefaultElementNamespace, t.Start);
                return new NodeTest(NodeTestKind.Name, q);
            }
        }
        throw Fail($"expected node test but found {Describe(t)}", t.Start);
    }

    /// <summary>Current token is a kind-test keyword followed by '('.</summary>
    private NodeTest ParseKindTest()
    {
        var kw = Text(_cur);
        int pos = _cur.Start;
        Advance(); // keyword
        Advance(); // (
        NodeTest result;
        switch (kw)
        {
            case "node": result = new NodeTest(NodeTestKind.AnyNode); break;
            case "namespace-node": result = new NodeTest(NodeTestKind.NamespaceNode); break;
            case "text": result = new NodeTest(NodeTestKind.Text); break;
            case "comment": result = new NodeTest(NodeTestKind.Comment); break;
            case "processing-instruction":
                if (_cur.Kind == TokenKind.Name)
                {
                    var piName = Text(_cur);
                    if (piName.IndexOfAny([':', '{']) >= 0) throw Fail("the target of processing-instruction() must be an NCName", _cur.Start);
                    result = new NodeTest(NodeTestKind.PI, new QName("", piName));
                    Advance();
                }
                else if (_cur.Kind == TokenKind.String)
                {
                    var piTarget = StringLiteralValue(_cur).Trim();
                    if (!IsNcName(piTarget)) throw new XPathStaticException("XPTY0004", $"'{piTarget}' is not an NCName", _cur.Start);
                    result = new NodeTest(NodeTestKind.PI, new QName("", piTarget));
                    Advance();
                }
                else result = new NodeTest(NodeTestKind.PI);
                break;
            case "document-node":
                // document-node(element(...)): the inner element test is kept in the AST (schema-element() is rejected by ParseKindTest).
                if (_cur.Kind == TokenKind.Name && Peek().Kind == TokenKind.LParen && NameSpan() is "element" or "schema-element")
                    result = new NodeTest(NodeTestKind.Document, Content: [ParseKindTest()]);
                else
                    result = new NodeTest(NodeTestKind.Document);
                break;
            case "element":
            case "attribute":
            {
                bool attr = kw == "attribute";
                var kind = attr ? NodeTestKind.Attribute : NodeTestKind.Element;
                result = new NodeTest(kind);
                if (_cur.Kind == TokenKind.Star) Advance();
                else if (_cur.Kind == TokenKind.Name)
                {
                    result = new NodeTest(kind, Resolve(Text(_cur), attr ? "" : _ns.DefaultElementNamespace, _cur.Start));
                    Advance();
                }
                if (_cur.Kind == TokenKind.Comma && result.Kind == kind)
                {
                    // optional type annotation, kept in the AST (no schema support: only xs:untyped / xs:anyType style names can match)
                    Advance();
                    if (_cur.Kind != TokenKind.Name) throw Fail("expected type name", _cur.Start);
                    var typeName = Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start);
                    Advance();
                    bool nillable = false;
                    if (!attr && _cur.Kind == TokenKind.Question) { Advance(); nillable = true; }
                    result = result with { TypeName = typeName, TypeNillable = nillable };
                }
                break;
            }
            case "schema-element":
            case "schema-attribute":
            {
                // No schema support: the declaration can never be found. An unbound prefix is still reported first (XPST0081),
                // then the missing element/attribute declaration (XPST0008, XPath 2.0 section 2.5.4).
                if (_cur.Kind != TokenKind.Name) throw Fail("expected a QName", _cur.Start);
                int declPos = _cur.Start;
                var q = Resolve(Text(_cur), kw == "schema-attribute" ? "" : _ns.DefaultElementNamespace, _cur.Start);
                bool isElement = kw == "schema-element";
                if (SchemaContext is { } schemaContext && (isElement ? schemaContext.TryGetElement(q, out _) : schemaContext.TryGetAttribute(q, out _)))
                {
                    Advance();
                    result = new NodeTest(isElement ? NodeTestKind.SchemaElement : NodeTestKind.SchemaAttribute, q);
                    break;
                }
                throw new XPathStaticException("XPST0008", $"No {(isElement ? "element" : "attribute")} declaration for {q} in the in-scope schema" + (SchemaContext == null ? " (no schema is imported)" : ""), declPos);
            }
            default: throw Fail($"unknown kind test '{kw}'", pos);
        }
        Expect(TokenKind.RParen, "')'");
        return result;
    }

    // ---------- primary expressions ----------

    private static readonly string[] ReservedFunctionNames =
        ["if", "item", "empty-sequence", "typeswitch", "schema-element", "schema-attribute"];

    private bool IsReservedFunctionName(string text) =>
        Array.IndexOf(ReservedFunctionNames, text) >= 0
        || (Has(LanguageFeatures.InlineFunction) && text is "function" or "switch" or "map" or "array" or "namespace-node");

    private Expr ParsePrimary()
    {
        var t = _cur;
        if (Has(LanguageFeatures.XQueryExpressions) && TryParseXQueryPrimary(out var xqp)) return xqp;
        switch (t.Kind)
        {
            case TokenKind.Integer:
            {
                Advance();
                var s = _src.AsSpan(t.Start, t.Length);
                if (long.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var l))
                    return new Literal(Literals.Integer(l));
                // Beyond long range: xs:integer is arbitrary precision.
                return new Literal(Literals.BigInteger(System.Numerics.BigInteger.Parse(s, NumberStyles.None, CultureInfo.InvariantCulture)));
            }
            case TokenKind.Decimal:
            {
                Advance();
                var s = _src.AsSpan(t.Start, t.Length);
                return new Literal(DecimalMath.Parse(s.ToString()));
            }
            case TokenKind.Double:
            {
                Advance();
                return new Literal(Literals.Double(
                    double.Parse(_src.AsSpan(t.Start, t.Length), NumberStyles.Float, CultureInfo.InvariantCulture)));
            }
            case TokenKind.String:
                Advance();
                return new Literal(Literals.String(StringLiteralValue(t)));
            case TokenKind.Dollar:
            {
                Advance();
                if (_cur.Kind != TokenKind.Name) throw Fail("expected variable name after '$'", _cur.Start);
                var name = Resolve(Text(_cur), "", _cur.Start);
                Advance();
                return new VarRef(name);
            }
            case TokenKind.LParen:
            {
                Advance();
                if (_cur.Kind == TokenKind.RParen) { Advance(); return new Sequence([]); }
                var e = ParseExpr();
                Expect(TokenKind.RParen, "')'");
                return e;
            }
            case TokenKind.Dot:
                Advance();
                return new ContextItem();
            case TokenKind.LBracket when Has(LanguageFeatures.ArrayConstructor):
                return ParseSquareArray();
            case TokenKind.Question when Has(LanguageFeatures.Lookup):
                Advance();
                return new UnaryLookup(ParseLookupKey());
            case TokenKind.Name:
                if (Peek().Kind == TokenKind.LBrace && IsCurlyConstructorName())
                    return IsKw("map") ? ParseMapConstructor() : ParseCurlyArray();
                if (Peek().Kind == TokenKind.LParen)
                {
                    var text = Text(t);
                    if (text == "function" && Has(LanguageFeatures.InlineFunction)) return ParseInlineFunction();
                    if (IsReservedFunctionName(text))
                        throw Fail($"'{text}' is not a valid function name here", t.Start);
                    return ParseFunctionCall();
                }
                if (Peek().Kind == TokenKind.Hash && Has(LanguageFeatures.NamedFunctionRef)) return ParseNamedFunctionRef();
                break;
        }
        throw Fail($"unexpected {Describe(t)}", t.Start);
    }

    /// <summary><c>name#arity</c>; the current token is the name.</summary>
    private Expr ParseNamedFunctionRef()
    {
        var nameText = Text(_cur);
        if (nameText.IndexOf(':') < 0 && (IsReservedFunctionName(nameText) || IsKindTestName(nameText)))
            throw Fail($"'{nameText}' is a reserved function name and cannot be used in a named function reference", _cur.Start);
        var name = Resolve(Text(_cur), _ns.DefaultFunctionNamespace, _cur.Start);
        Advance(); // name
        Advance(); // #
        if (_cur.Kind != TokenKind.Integer) throw Fail($"expected an integer arity after '#' but found {Describe(_cur)}", _cur.Start);
        if (!int.TryParse(_src.AsSpan(_cur.Start, _cur.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var arity))
            throw new XPathStaticException("FOAR0002", "The arity of a named function reference exceeds the implementation limit", _cur.Start);
        Advance();
        return new NamedFunctionRef(name, arity);
    }

    /// <summary>
    /// Argument list after the opening parenthesis (consumes the closing one). <c>?</c> followed by ',' or ')' is an argument placeholder
    /// (partial application, XPath 3.0). <paramref name="first"/> is an extra leading argument (the left operand of an arrow).
    /// </summary>
    private Expr[] ParseArguments(out bool partial, Expr? first = null)
    {
        partial = false;
        var args = new List<Expr>();
        if (first != null) args.Add(first);
        if (_cur.Kind == TokenKind.RParen) { Advance(); return args.ToArray(); }
        while (true)
        {
            if (_cur.Kind == TokenKind.Question && Has(LanguageFeatures.PartialApplication) && Peek().Kind is TokenKind.Comma or TokenKind.RParen)
            {
                Advance();
                args.Add(new ArgumentPlaceholder());
                partial = true;
            }
            else args.Add(ParseExprSingle());
            if (_cur.Kind != TokenKind.Comma) break;
            Advance();
        }
        Expect(TokenKind.RParen, "')'");
        return args.ToArray();
    }

    /// <summary><c>function($p as T, ...) as R { body }</c>; the current token is <c>function</c>.</summary>
    private Expr ParseInlineFunction()
    {
        Advance(); Advance(); // function (
        var ps = new List<FunctionParam>();
        if (_cur.Kind != TokenKind.RParen)
        {
            while (true)
            {
                Expect(TokenKind.Dollar, "'$'");
                if (_cur.Kind != TokenKind.Name) throw Fail("expected parameter name", _cur.Start);
                int npos = _cur.Start;
                var name = Resolve(Text(_cur), "", _cur.Start);
                Advance();
                foreach (var prev in ps)
                    if (prev.Name == name) throw new XPathStaticException("XQST0039", $"Duplicate parameter name ${name} in an inline function", npos);
                SequenceType? type = null;
                if (IsKw("as")) { Advance(); type = ParseSequenceType(); }
                ps.Add(new FunctionParam(name, type));
                if (_cur.Kind != TokenKind.Comma) break;
                Advance();
            }
        }
        Expect(TokenKind.RParen, "')'");
        SequenceType? ret = null;
        if (IsKw("as")) { Advance(); ret = ParseSequenceType(); }
        Expect(TokenKind.LBrace, "'{'");
        Expr body = _cur.Kind == TokenKind.RBrace ? new Sequence([]) : ParseExpr();
        Expect(TokenKind.RBrace, "'}'");
        return new InlineFunction(ps.ToArray(), ret, body);
    }

    private Expr ParseFunctionCall()
    {
        var name = Resolve(Text(_cur), _ns.DefaultFunctionNamespace, _cur.Start);
        Advance(); // name
        Advance(); // (
        var args = ParseArguments(out bool partial);
        if (partial) return new PartialCall(new NamedFunctionRef(name, args.Length), args);
        if (StrictQNameConstructor && args.Length == 1 && name.Namespace == "http://www.w3.org/2001/XMLSchema" && name.Local == "QName")
            return new Cast(args[0], name, true);
        return new FunctionCall(name, args);
    }
}
