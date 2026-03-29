using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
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
        var alternatives = new List<Expr>();
        // A parenthesized union is one pattern with the priority of a general pattern, not several rules.
        if (IsParenthesized(text)) alternatives.Add(expr.Ast);
        else FlattenUnion(expr.Ast, alternatives);
        var result = new Pattern[alternatives.Count];
        for (int i = 0; i < result.Length; i++) result[i] = FromAst30(alternatives[i], expr.StaticContext, text.Trim());
        return result;
    }

    private static void FlattenUnion(Expr e, List<Expr> into)
    {
        if (e is Binary { Op: BinaryOp.Union } b) { FlattenUnion(b.Left, into); FlattenUnion(b.Right, into); }
        else into.Add(e);
    }

    /// <summary>True when the whole text is one parenthesized expression, as in <c>( a | b )</c>.</summary>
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
            else if (c == ')')
            {
                depth--;
                if (depth == 0 && i < t.Length - 1) return false;
            }
        }
        return depth == 0;
    }

    private static Pattern FromAst30(Expr ast, StaticContext sc, string text)
    {
        if (!IsPattern30(ast)) throw Invalid(text, "this expression is not a pattern");
        try { return FromAst(ast, sc, text); }
        catch (XsltStaticException e) when (e.ErrorCode == "XTSE0340") { /* a 3.0-only pattern shape: matched by its definition */ }
        bool selfOnly = ast is ContextItem or Filter { Primary: ContextItem };
        return new Pattern([], PatternHead.None, null, false, sc, 0.5, ast) { _selfOnly = selfOnly };
    }

    private static readonly HashSet<string> PatternFunctions = ["id", "element-with-id", "doc", "key", "root"];

    private static bool IsPatternFunction(FunctionCall f) => IsFn(f.Name) && PatternFunctions.Contains(f.Name.Local);

    /// <summary>The grammar of XSLT 3.0 patterns (section 5.5.1), a little more liberal where an expression has no other meaning.</summary>
    private static bool IsPattern30(Expr e) => e switch
    {
        Binary { Op: BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except } b => IsPattern30(b.Left) && IsPattern30(b.Right),
        Path p => (p.Start == null || IsPatternRoot(p.Start)) && p.Steps.All(IsPatternStep),
        Filter f => (f.Primary is ContextItem || IsPatternRoot(f.Primary)),
        ContextItem or VarRef => true,
        FunctionCall f => IsPatternFunction(f),
        Sequence { Items.Length: 1 } s => IsPattern30(s.Items[0]),
        _ => false,
    };

    private static bool IsPatternRoot(Expr e) => e switch
    {
        VarRef => true,
        FunctionCall f => IsPatternFunction(f),
        Filter f => IsPatternRoot(f.Primary),
        Binary { Op: BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except } => IsPattern30(e),
        Sequence { Items.Length: 1 } s => IsPatternRoot(s.Items[0]),
        _ => false,
    };

    private static bool IsPatternStep(PathStep s)
    {
        if (s.AxisStep is not { } a) return s.Expression != null && IsPatternRoot(s.Expression);
        return a.Axis is Axis.Child or Axis.Attribute or Axis.Descendant or Axis.DescendantOrSelf or Axis.Self or Axis.Namespace;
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
            if (_selfOnly || item is not INode node)
                return ContainsItem(XPathEvaluator.Evaluate(_general!, d), item);
            for (INode? a = node; a != null; a = a.Parent)
            {
                d.ContextItem = a; d.Position = 1; d.Size = 1;
                foreach (var r in XPathEvaluator.Evaluate(_general!, d))
                    if (r is INode rn && rn.IsSameNode(node)) return true;
            }
            return false;
        }
        catch (XPathException)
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
