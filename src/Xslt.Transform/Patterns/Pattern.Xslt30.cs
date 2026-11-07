using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath;
using Path = Xslt.XPath.Ast.Path;

namespace Xslt.Transform.Patterns;

/// <summary>
/// Work package S2: the XSLT 3.0 pattern grammar (only used in XSLT 3.0 mode; XSLT 2.0 patterns are compiled by the code in Pattern.cs).
/// The patterns of 3.0 that the step-chain matcher cannot do (predicate patterns <c>.[...]</c>, <c>$var</c>, any <c>doc()</c> or <c>root()</c> call,
/// <c>except</c> and <c>intersect</c>, parenthesized unions, the <c>self</c> and <c>descendant</c> axes, ...) are matched by their definition (XSLT 3.0
/// section 5.5.2): the node matches if it is in the result of evaluating the pattern as an expression with some ancestor-or-self as context item.
/// </summary>
internal sealed partial class Pattern
{
    /// <summary>The kinds a general pattern can match: every node kind and (bit 7) items that are not nodes.</summary>
    internal const int GeneralKinds = (1 << 8) - 1;

    /// <summary>The index bit of items that are not nodes (atomic values, function items); only general patterns can match them.</summary>
    internal const int NonNodeBit = 1 << 7;

    private readonly Expr? _general;

    /// <summary>The name test of the first step when that step uses an axis with principal node kind element (XTSE3105), else null.</summary>
    internal QName? FirstElementNameTest() =>
        _general == null && _steps.Length > 0 && _steps[0].Axis is not (Axis.Attribute or Axis.Namespace) && _steps[0].Test.Kind == NodeTestKind.Name ? _steps[0].Test.Name : null;

    /// <summary>True when only the item itself (not an ancestor) can be in the result: <c>.</c> and <c>.[predicate]</c> patterns.</summary>
    private bool _selfOnly;


    private static Pattern[] Compile30(CompileContext cc, string text, Scope scope, XElement el)
    {
        XPathExpression expr;
        try { expr = cc.XPath(text, scope, el); }
        catch (XsltStaticException e) when (e.ErrorCode == "XPST0003")
        {
            throw new XsltStaticException("XTSE0340", $"'{text.Trim()}' is not a valid pattern: {e.Message}");
        }
        if (!IsPattern30(expr.Ast, top: !IsParenthesized(text))) throw Invalid(text.Trim(), "this expression is not a pattern");
        // A union (also a parenthesized one) is one rule per alternative, each with its own default priority.
        var alternatives = new List<Expr>();
        FlattenUnion(expr.Ast, alternatives);
        var result = new Pattern[alternatives.Count];
        for (int i = 0; i < result.Length; i++) result[i] = FromAst30(alternatives[i], expr.StaticContext, text.Trim());
        return result;
    }

    private static void FlattenUnion(Expr e, List<Expr> into)
    {
        CompileGuard.Check();
        if (e is Binary { Op: BinaryOp.Union } b) { FlattenUnion(b.Left, into); FlattenUnion(b.Right, into); }
        else into.Add(e);
    }

    /// <summary>True when the whole text is one parenthesized expression, as in <c>( a | b )</c> or <c>(.[. gt 1])</c>.</summary>
    private static bool IsParenthesized(string text)
    {
        string t = text.Trim();
        if (t.Length < 2 || t[0] != '(' || t[^1] != ')') return false;
        int depth = 0;
        char quote = '\0';
        for (int i = 0; i < t.Length; i++)
        {
            char c = t[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '\'' or '"') quote = c;
            else if (c == '(' && !(i + 1 < t.Length && t[i + 1] == ':')) depth++;
            else if (c == ')' && --depth == 0 && i < t.Length - 1) return false;
        }
        return depth == 0;
    }

    private static Pattern FromAst30(Expr ast, StaticContext sc, string text)
    {
        try { return FromAst(ast, sc, text); }
        catch (XsltStaticException e) when (e.Data.Contains("pattern-shape")) { /* a 3.0-only pattern shape: matched by its definition */ }
        bool selfOnly = ast is ContextItem or Filter { Primary: ContextItem };
        // Default priority (section 6.5): a predicate pattern .[P] is 1, the pattern . alone is -0.5 like node(), the others are 0.5.
        double priority = ast is ContextItem ? -0.5 : selfOnly ? 1 : 0.5;
        return new Pattern([], PatternHead.None, null, false, sc, priority, selfOnly ? ast : ChildOrTop(ast)) { _selfOnly = selfOnly };
    }

    private static readonly HashSet<string> PatternFunctions = ["id", "element-with-id", "doc", "key", "root"];

    /// <summary>A call of id, element-with-id, doc, key or root whose arguments are literals or variable references (root also takes <c>.</c>).</summary>
    private static bool IsPatternFunction(FunctionCall f) =>
        IsFn(f.Name) && PatternFunctions.Contains(f.Name.Local) && f.Args.All(a => a is Literal or VarRef || (f.Name.Local == "root" && a is ContextItem));

    /// <summary>
    /// The grammar of XSLT 3.0 patterns (section 5.5.1). A predicate pattern (<c>.</c> or <c>.[...]</c>) stands alone: it is neither an operand of
    /// <c>|</c>, <c>intersect</c> or <c>except</c> nor parenthesized (<paramref name="top"/> is false inside those).
    /// </summary>
    private static bool IsPattern30(Expr e, bool top = true) => GuardedExpr(e) switch
    {
        Binary { Op: BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except } b => IsPattern30(b.Left, false) && IsPattern30(b.Right, false),
        Path p => (p.Start == null || IsPatternRoot(p.Start)) && p.Steps.All(IsPatternStep),
        Filter f => (top && f.Primary is ContextItem) || IsPatternRoot(f.Primary),
        ContextItem => top,
        VarRef => true,
        FunctionCall f => IsPatternFunction(f),
        Sequence { Items.Length: 1 } s => IsPattern30(s.Items[0], top),
        _ => false,
    };

    /// <summary>What may start a path or carry predicates: a variable, a pattern function call or a parenthesized pattern.</summary>
    private static bool IsPatternRoot(Expr e) => e switch
    {
        VarRef => true,
        FunctionCall f => IsPatternFunction(f),
        Filter f => IsPatternRoot(f.Primary),
        Sequence { Items.Length: 1 } s => IsPatternRoot(s.Items[0]),
        _ => IsPattern30(e, false),
    };

    /// <summary>An axis step (child, attribute, descendant, self, namespace) or a parenthesized pattern, as in <c>x/(a|b)</c>; a function call or variable cannot follow a <c>/</c>.</summary>
    private static bool IsPatternStep(PathStep s) =>
        s.AxisStep is { } a
            ? a.Axis is Axis.Child or Axis.Attribute or Axis.Descendant or Axis.DescendantOrSelf or Axis.Self or Axis.Namespace
            : s.Expression is Binary or Sequence or Path or Filter && IsPattern30(s.Expression, false);

    private const string FnNs = "http://www.w3.org/2005/xpath-functions";

    private static Path RelativeStep(Step step) => new(null, false, [new PathStep(step, null)]);

    /// <summary>
    /// A leading <c>child::T</c> step of a relative pattern is the "child-or-top" axis of the specification: the children of the context node, and the context
    /// node itself when it is the parentless root of a tree that is not a document (so <c>x/a</c> matches an <c>a</c> in a tree whose root is an <c>x</c>).
    /// The step becomes <c>(child::T | self::T[not(parent::node())][not(self::document-node())])</c> with its predicates applied to the union.
    /// </summary>
    private static Expr GuardedExpr(Expr e) { CompileGuard.Check(); return e; }

    private static Expr ChildOrTop(Expr e)
    {
        CompileGuard.Check();
        switch (e)
        {
            case Binary { Op: BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except } b:
                return b with { Left = ChildOrTop(b.Left), Right = ChildOrTop(b.Right) };
            case Sequence { Items.Length: 1 } sq:
                return ChildOrTop(sq.Items[0]);
            case Filter f:
                return f with { Primary = ChildOrTop(f.Primary) };
            case Path { Start: null, Rooted: false, Steps.Length: > 0 } p:
                var steps = (PathStep[])p.Steps.Clone();
                if (steps[0].AxisStep is { Axis: Axis.Child } first)
                {
                    var parentless = new FunctionCall(new QName(FnNs, "not"), [RelativeStep(new Step(Axis.Parent, new NodeTest(NodeTestKind.AnyNode), []))]);
                    var notDocument = new FunctionCall(new QName(FnNs, "not"), [RelativeStep(new Step(Axis.Self, new NodeTest(NodeTestKind.Document), []))]);
                    var top = RelativeStep(new Step(Axis.Self, first.Test, [parentless, notDocument]));
                    var children = RelativeStep(new Step(Axis.Child, first.Test, []));
                    Expr union = new Binary(BinaryOp.Union, children, top);
                    steps[0] = new PathStep(null, first.Predicates.Length == 0 ? union : new Filter(union, first.Predicates));
                }
                else if (steps[0].Expression is { } lead) steps[0] = new PathStep(null, ChildOrTop(lead));
                return p with { Steps = steps };
            default:
                return e;
        }
    }

    private bool MatchesGeneral(IItem item, DynamicContext context)
    {
        var groups = Text.RegexGroupHolder.Active;
        var savedMatch = groups?.Match;
        if (groups != null) groups.Match = null;
        try
        {
            var d = context.WithFocus(item, 1, 1);
            d.Static = _static;
            if (item is not INode node)
                return _selfOnly && ContainsItem(XPathEvaluator.Evaluate(_general!, d), item);   // only a predicate pattern can match a non-node
            if (_selfOnly) return ContainsItem(XPathEvaluator.Evaluate(_general!, d), item);
            for (INode? a = node; a != null; a = a.Parent)
            {
                d.ContextItem = a; d.Position = 1; d.Size = 1;
                foreach (var r in XPathEvaluator.Evaluate(_general!, d))
                    if (r is INode rn && rn.IsSameNode(node)) return true;
            }
            return false;
        }
        catch (XPathDynamicException e) when (!global::Xslt.XPath.Security.SecurityErrorCodes.IsSecurityCode(e.ErrorCode))   /* XSEC*: a limit violation is not a non-match */
        {
            return false;
        }
        finally
        {
            if (groups != null) groups.Match = savedMatch;
        }
    }

    private static bool ContainsItem(ISequence result, IItem item)
    {
        foreach (var r in result)
        {
            if (ReferenceEquals(r, item)) return true;
            if (r is INode rn && item is INode n) { if (rn.IsSameNode(n)) return true; }
            else if (r is IAtomicValue && item is IAtomicValue) return true;   // the focus item itself came back from `.[predicate]`
        }
        return false;
    }
}
