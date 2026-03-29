using System.Globalization;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.XPath.Parsing;

public static class XPathParser
{
    /// <summary>
    /// Parses an expression at the given language level (default XPath 2.0, which rejects every 3.x construct with XPST0003).
    /// Throws <see cref="XPathStaticException"/> on static errors.
    /// </summary>
    public static Expr Parse(string expression, StaticNamespaces? ns = null, bool strictQNameConstructor = false,
        XPathLanguageVersion version = XPathLanguageVersion.XPath20)
    {
        ArgumentNullException.ThrowIfNull(expression);
        return new ParserCore(expression, ns ?? new StaticNamespaces())
        {
            StrictQNameConstructor = strictQNameConstructor,
            Features = LanguageFeatureTable.For(version),
        }.ParseTop();
    }
}

internal sealed class ParserCore
{
    private readonly string _src;
    private readonly StaticNamespaces _ns;
    private XPathLexer _lex;
    private Token _cur;

    private static readonly Expr[] NoPreds = [];

    /// <summary>XPath 2.0: <c>xs:QName(x)</c> is <c>x cast as xs:QName?</c> (a string operand must be a literal).</summary>
    public bool StrictQNameConstructor { get; init; }

    /// <summary>The syntax switches of the language level; read from the caller's static context, never from ambient state.</summary>
    public LanguageFeatures Features { get; init; }

    public ParserCore(string src, StaticNamespaces ns)
    {
        _src = src;
        _ns = ns;
        _lex = new XPathLexer(src);
        _cur = _lex.Next();
    }

    // ---------- helpers ----------

    private void Advance() => _cur = _lex.Next();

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

    private QName Resolve(string text, string unprefixedNs, int pos)
    {
        int i = text.IndexOf(':');
        if (i < 0) return new QName(unprefixedNs, text);
        string prefix = text[..i];
        if (!_ns.TryResolve(prefix, out var uri))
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
        if (_cur.Kind == TokenKind.Name)
        {
            var next = Peek();
            if (next.Kind == TokenKind.Dollar)
            {
                if (IsKw("for")) return ParseFor();
                if (IsKw("some")) return ParseQuantified(false);
                if (IsKw("every")) return ParseQuantified(true);
            }
            else if (next.Kind == TokenKind.LParen && IsKw("if")) return ParseIf();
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
        while (IsKw("or")) { Advance(); l = new Binary(BinaryOp.Or, l, ParseAnd()); }
        return l;
    }

    private Expr ParseAnd()
    {
        var l = ParseComparison();
        while (IsKw("and")) { Advance(); l = new Binary(BinaryOp.And, l, ParseComparison()); }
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
            Advance();
            l = new Binary(op, l, ParseUnion());
        }
    }

    private Expr ParseUnion()
    {
        var l = ParseIntersectExcept();
        while (_cur.Kind == TokenKind.Pipe || IsKw("union"))
        {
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
        var e = ParseUnary();
        if (IsKw("cast"))
        {
            Advance();
            ExpectKw("as");
            var (t, opt) = ParseSingleType();
            return new Cast(e, t, opt);
        }
        return e;
    }

    private Expr ParseUnary()
    {
        if (_cur.Kind is TokenKind.Plus or TokenKind.Minus)
        {
            bool neg = _cur.Kind == TokenKind.Minus;
            Advance();
            return new Unary(neg, ParseUnary());
        }
        return ParseSimpleMap();
    }

    /// <summary>XPath 3.0 SimpleMapExpr: <c>a ! b ! c</c>, left associative, binding tighter than unary operators.</summary>
    private Expr ParseSimpleMap()
    {
        var l = ParsePath();
        while (_cur.Kind == TokenKind.Bang && (Features & LanguageFeatures.SimpleMap) != 0)
        {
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
        if (nextIsParen && IsKindTestName(NameSpan()))
        {
            var test = ParseKindTest();
            return new SequenceType(null, test.Kind, ParseOccurrence(), KindNodeTest: test);
        }
        var q = Resolve(Text(_cur), _ns.DefaultElementNamespace, _cur.Start);
        Advance();
        return new SequenceType(q, null, ParseOccurrence());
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

    private bool StartsStep() => _cur.Kind is TokenKind.Name or TokenKind.Star or TokenKind.StarColonName
        or TokenKind.NameColonStar or TokenKind.At or TokenKind.DotDot or TokenKind.Dot or TokenKind.Dollar
        or TokenKind.LParen or TokenKind.Integer or TokenKind.Decimal or TokenKind.Double or TokenKind.String;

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
                var next = Peek();
                if (next.Kind == TokenKind.ColonColon) return ParseExplicitAxisStep();
                if (next.Kind == TokenKind.LParen && !IsKindTestName(NameSpan())) return ParsePrimaryWithPredicates();
                return ParseAbbreviatedStep();
            }
            case TokenKind.Star:
            case TokenKind.StarColonName:
            case TokenKind.NameColonStar:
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
        // An attribute() kind test on the implicit child axis selects along the attribute axis.
        return AxisStep(test.Kind == NodeTestKind.Attribute ? Axis.Attribute : Axis.Child, test);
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
        var primary = ParsePrimary();
        var preds = ParsePredicates();
        return new PathStep(null, preds.Length == 0 ? primary : new Filter(primary, preds));
    }

    // ---------- node tests ----------

    private static bool IsKindTestName(ReadOnlySpan<char> n) => n is
        "node" or "text" or "comment" or "processing-instruction" or "document-node" or "element" or "attribute"
        or "schema-element" or "schema-attribute";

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
            case "text": result = new NodeTest(NodeTestKind.Text); break;
            case "comment": result = new NodeTest(NodeTestKind.Comment); break;
            case "processing-instruction":
                if (_cur.Kind == TokenKind.Name)
                {
                    result = new NodeTest(NodeTestKind.PI, new QName("", Text(_cur)));
                    Advance();
                }
                else if (_cur.Kind == TokenKind.String)
                {
                    result = new NodeTest(NodeTestKind.PI, new QName("", XPathLexer.UnescapeString(_src, _cur).Trim()));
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
                var q = Resolve(Text(_cur), kw == "schema-attribute" ? "" : _ns.DefaultElementNamespace, _cur.Start);
                throw new XPathStaticException("XPST0008", $"No {(kw == "schema-element" ? "element" : "attribute")} declaration for {q} in the in-scope schema (no schema is imported)", _cur.Start);
            }
            default: throw Fail($"unknown kind test '{kw}'", pos);
        }
        Expect(TokenKind.RParen, "')'");
        return result;
    }

    // ---------- primary expressions ----------

    private static readonly string[] ReservedFunctionNames =
        ["if", "item", "empty-sequence", "typeswitch", "schema-element", "schema-attribute"];

    private Expr ParsePrimary()
    {
        var t = _cur;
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
                return new Literal(Literals.String(XPathLexer.UnescapeString(_src, t)));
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
            case TokenKind.Name:
                if (Peek().Kind == TokenKind.LParen)
                {
                    var text = Text(t);
                    if (Array.IndexOf(ReservedFunctionNames, text) >= 0)
                        throw Fail($"'{text}' is not a valid function name here", t.Start);
                    return ParseFunctionCall();
                }
                break;
        }
        throw Fail($"unexpected {Describe(t)}", t.Start);
    }

    private Expr ParseFunctionCall()
    {
        var name = Resolve(Text(_cur), _ns.DefaultFunctionNamespace, _cur.Start);
        Advance(); // name
        Advance(); // (
        if (_cur.Kind == TokenKind.RParen) { Advance(); return new FunctionCall(name, []); }
        var args = new List<Expr> { ParseExprSingle() };
        while (_cur.Kind == TokenKind.Comma)
        {
            Advance();
            args.Add(ParseExprSingle());
        }
        Expect(TokenKind.RParen, "')'");
        if (StrictQNameConstructor && args.Count == 1 && name.Namespace == "http://www.w3.org/2001/XMLSchema" && name.Local == "QName")
            return new Cast(args[0], name, true);
        return new FunctionCall(name, args.ToArray());
    }
}
