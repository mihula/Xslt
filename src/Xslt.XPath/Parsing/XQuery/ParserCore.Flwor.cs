using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Parsing;

internal sealed partial class ParserCore
{
    /// <summary>FLWOR expression (XQuery 3.1 section 3.12): <c>(for|let) clause+ (where|group by|order by|count|for|let)* return e</c>.</summary>
    private bool TryParseFlwor(out Expr expr)
    {
        expr = null!;
        if (_cur.Kind != TokenKind.Name) return false;
        if (TryParseQuantifiedXQuery(out expr)) return true;
        if (!(IsKw("for") || IsKw("let"))) return false;
        var next = Peek();
        bool isWindow = IsKw("for") && next.Kind == TokenKind.Name
            && (_src.AsSpan(next.Start, next.Length).SequenceEqual("tumbling") || _src.AsSpan(next.Start, next.Length).SequenceEqual("sliding"));
        if (next.Kind != TokenKind.Dollar && !isWindow) return false;

        var clauses = new List<FlworClause>();
        var bound = new HashSet<QName>();
        while (true)
        {
            if (IsKw("for")) ParseForClauses(clauses, bound);
            else if (IsKw("let") && IsFollowedBy(TokenKind.Dollar)) ParseLetClauses(clauses, bound);
            else if (IsKw("where"))
            {
                Advance();
                clauses.Add(new WhereClause(ParseExprSingle()));
            }
            else if (IsKw("group") && IsFollowedByKw("by")) ParseGroupBy(clauses, bound);
            else if (IsKw("order") && IsFollowedByKw("by")) { Advance(); Advance(); ParseOrderBy(clauses, false); }
            else if (IsKw("stable") && IsFollowedByKw("order"))
            {
                Advance(); Advance();
                ExpectKw("by");
                ParseOrderBy(clauses, true);
            }
            else if (IsKw("count") && IsFollowedBy(TokenKind.Dollar))
            {
                Advance();
                var v = ParseVarName();
                bound.Add(v);
                clauses.Add(new CountClause(v));
            }
            else break;
        }
        ExpectKw("return");
        expr = new Flwor(clauses.ToArray(), ParseExprSingle());
        return true;
    }

    /// <summary>XQuery quantified expression with optional <c>as SequenceType</c> per binding (XQ9a). Untyped bindings produce the plain
    /// <see cref="Quantified"/> node; typed ones are rewritten to a FLWOR (type checked per bound item, XPTY0004) wrapped in a quantification.</summary>
    private bool TryParseQuantifiedXQuery(out Expr expr)
    {
        expr = null!;
        if (_cur.Kind != TokenKind.Name || !(IsKw("some") || IsKw("every")) || !IsFollowedBy(TokenKind.Dollar)) return false;
        bool every = IsKw("every");
        var bindings = new List<ForBinding>();
        var clauses = new List<FlworClause>();
        bool typed = false;
        do
        {
            Advance(); // 'some' / 'every' / ','
            var v = ParseVarName();
            var type = ParseOptionalTypeDecl();
            ExpectKw("in");
            var inExpr = ParseExprSingle();
            bindings.Add(new ForBinding(v, inExpr));
            clauses.Add(new ForClause(v, type, false, null, inExpr));
            typed |= type != null;
        } while (_cur.Kind == TokenKind.Comma);
        ExpectKw("satisfies");
        var satisfies = ParseExprSingle();
        if (!typed) { expr = new Quantified(every, bindings.ToArray(), satisfies); return true; }
        var cond = every ? (Expr)new If(satisfies, new Literal(XsBoolean.Of(false)), new Literal(XsBoolean.Of(true))) : satisfies;
        clauses.Add(new WhereClause(cond));
        var flwor = new Flwor(clauses.ToArray(), new Literal(XsBoolean.Of(true)));
        var tmp = new QName("urn:xslt-lib:quantified", "q");
        expr = new Quantified(every, new[] { new ForBinding(tmp, flwor) }, new Literal(XsBoolean.Of(every ? false : true)));
        return true;
    }

    private bool IsFollowedBy(TokenKind kind) => Peek().Kind == kind;

    private bool IsFollowedByKw(string kw)
    {
        var t = Peek();
        return t.Kind == TokenKind.Name && _src.AsSpan(t.Start, t.Length).SequenceEqual(kw);
    }

    private QName ParseVarName()
    {
        Expect(TokenKind.Dollar, "'$'");
        if (_cur.Kind != TokenKind.Name) throw Fail("expected variable name", _cur.Start);
        var name = Resolve(Text(_cur), "", _cur.Start);
        Advance();
        return name;
    }

    private SequenceType? ParseOptionalTypeDecl()
    {
        if (!IsKw("as")) return null;
        Advance();
        return ParseSequenceType();
    }

    private void ParseForClauses(List<FlworClause> clauses, HashSet<QName> bound)
    {
        Advance(); // 'for'
        if (IsKw("tumbling") || IsKw("sliding"))
        {
            clauses.Add(ParseWindow(bound));
            return;
        }
        while (true)
        {
            int pos = _cur.Start;
            var v = ParseVarName();
            var type = ParseOptionalTypeDecl();
            bool allowingEmpty = false;
            if (IsKw("allowing"))
            {
                Advance();
                ExpectKw("empty");
                allowingEmpty = true;
            }
            QName? at = null;
            if (IsKw("at"))
            {
                Advance();
                at = ParseVarName();
                if (at.Value == v) throw new XPathStaticException("XQST0089", "the variable and its positional variable have the same name", pos);
            }
            ExpectKw("in");
            clauses.Add(new ForClause(v, type, allowingEmpty, at, ParseExprSingle()));
            bound.Add(v);
            if (at != null) bound.Add(at.Value);
            if (_cur.Kind != TokenKind.Comma) break;
            Advance();
        }
    }

    private void ParseLetClauses(List<FlworClause> clauses, HashSet<QName> bound)
    {
        Advance(); // 'let'
        while (true)
        {
            var v = ParseVarName();
            var type = ParseOptionalTypeDecl();
            Expect(TokenKind.ColonEq, "':='");
            clauses.Add(new LetClause(v, type, ParseExprSingle()));
            bound.Add(v);
            if (_cur.Kind != TokenKind.Comma) break;
            Advance();
        }
    }

    private string ParseUriLiteral()
    {
        if (_cur.Kind != TokenKind.String) throw Fail($"expected a string literal but found {Describe(_cur)}", _cur.Start);
        var s = XPathLexer.UnescapeString(_src, _cur);
        Advance();
        return s;
    }

    private void ParseGroupBy(List<FlworClause> clauses, HashSet<QName> bound)
    {
        Advance(); Advance(); // group by
        var specs = new List<GroupingSpec>();
        while (true)
        {
            int pos = _cur.Start;
            var v = ParseVarName();
            SequenceType? type = null;
            Expr? value = null;
            if (IsKw("as") || _cur.Kind == TokenKind.ColonEq)
            {
                type = ParseOptionalTypeDecl();
                Expect(TokenKind.ColonEq, "':='");
                value = ParseExprSingle();
            }
            else if (!bound.Contains(v))
                throw new XPathStaticException("XQST0094", "the grouping variable is not bound by a preceding clause of the FLWOR expression", pos);
            string? collation = null;
            if (IsKw("collation")) { Advance(); collation = ParseUriLiteral(); }
            specs.Add(new GroupingSpec(v, type, value, collation));
            if (_cur.Kind != TokenKind.Comma) break;
            Advance();
        }
        foreach (var s in specs) bound.Add(s.Var);
        clauses.Add(new GroupByClause(specs.ToArray()));
    }

    private void ParseOrderBy(List<FlworClause> clauses, bool stable)
    {
        var specs = new List<OrderSpec>();
        while (true)
        {
            var key = ParseExprSingle();
            bool desc = false;
            if (IsKw("ascending")) Advance();
            else if (IsKw("descending")) { desc = true; Advance(); }
            bool? emptyGreatest = null;
            if (IsKw("empty"))
            {
                Advance();
                if (IsKw("greatest")) emptyGreatest = true;
                else if (IsKw("least")) emptyGreatest = false;
                else throw Fail($"expected 'greatest' or 'least' but found {Describe(_cur)}", _cur.Start);
                Advance();
            }
            string? collation = null;
            if (IsKw("collation")) { Advance(); collation = ParseUriLiteral(); }
            specs.Add(new OrderSpec(key, desc, emptyGreatest ?? (_settings.EmptyGreatest ? true : null), collation));   // the prolog's "declare default order empty greatest" of this module (null = least)
            if (_cur.Kind != TokenKind.Comma) break;
            Advance();
        }
        clauses.Add(new OrderByClause(stable, specs.ToArray()));
    }

    private WindowClause ParseWindow(HashSet<QName> bound)
    {
        bool sliding = IsKw("sliding");
        Advance();
        ExpectKw("window");
        var v = ParseVarName();
        var type = ParseOptionalTypeDecl();
        ExpectKw("in");
        var input = ParseExprSingle();
        var all = new HashSet<QName> { v };
        ExpectKw("start");
        var start = ParseWindowCondition(all);
        bool only = false;
        WindowCondition? end = null;
        if (IsKw("only") && IsFollowedByKw("end")) { only = true; Advance(); }
        if (IsKw("end"))
        {
            Advance();
            end = ParseWindowCondition(all);
        }
        else if (only || sliding) throw Fail($"expected 'end' but found {Describe(_cur)}", _cur.Start);
        foreach (var n in all) bound.Add(n);
        return new WindowClause(sliding, v, type, input, start, only, end);
    }

    private WindowCondition ParseWindowCondition(HashSet<QName> all)
    {
        QName? cur = null, position = null, prev = null, next = null;
        int pos = _cur.Start;
        void Reg(QName q)
        {
            if (!all.Add(q)) throw new XPathStaticException("XQST0103", "duplicate variable name in a window clause", pos);
        }
        if (_cur.Kind == TokenKind.Dollar) { cur = ParseVarName(); Reg(cur.Value); }
        if (IsKw("at")) { Advance(); position = ParseVarName(); Reg(position.Value); }
        if (IsKw("previous")) { Advance(); prev = ParseVarName(); Reg(prev.Value); }
        if (IsKw("next")) { Advance(); next = ParseVarName(); Reg(next.Value); }
        ExpectKw("when");
        return new WindowCondition(cur, position, prev, next, ParseExprSingle());
    }
}
