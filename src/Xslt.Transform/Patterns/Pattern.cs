using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Patterns;

/// <summary>
/// One alternative of a match pattern. WP-A0 implements the common forms through the generic definition of the specification:
/// a node matches when evaluating the pattern as an XPath expression, with some ancestor-or-self of the node as context item,
/// yields the node. Single child/attribute name tests are decided without evaluating anything. Full pattern semantics, indexing
/// by node name and the id()/key() forms belong to WP-B1.
/// </summary>
internal sealed class Pattern
{
    private readonly XPathExpression _expr;
    private readonly Step? _singleStep;
    private readonly Step? _lastStep;
    private readonly bool _rooted;
    private readonly bool _isDocumentTest;

    /// <summary>Default priority from the pattern's shape (XSLT 2.0 section 6.4).</summary>
    public double DefaultPriority { get; }

    private Pattern(XPathExpression expr)
    {
        _expr = expr;
        if (expr.Ast is Path { Start: null } p)
        {
            _rooted = p.Rooted;
            if (p.Steps.Length > 0 && p.Steps[^1].AxisStep is { } last) _lastStep = last;
            if (!p.Rooted && p.Steps.Length == 1 && p.Steps[0].AxisStep is { Axis: Axis.Child or Axis.Attribute } s && s.Predicates.Length == 0)
            {
                if (s.Test.Kind == NodeTestKind.Document) _isDocumentTest = true;
                else _singleStep = s;
            }
        }
        else if (expr.Ast is Path { Rooted: true }) _rooted = true;
        DefaultPriority = ComputePriority(expr.Ast);
    }

    /// <summary>Compiles a (possibly union) pattern into its alternatives.</summary>
    public static Pattern[] Compile(CompileContext cc, string text, Scope scope, XElement el)
    {
        var parts = SplitUnion(text);
        var result = new Pattern[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Trim().Length == 0)
                throw new XsltStaticException("XTSE0340", $"Empty alternative in pattern '{text}'");
            var expr = cc.XPath(parts[i], scope, el);
            if (!IsPatternShape(expr.Ast))
                throw new XsltStaticException("XTSE0340", $"'{parts[i].Trim()}' is not a valid pattern");
            result[i] = new Pattern(expr);
        }
        return result;
    }

    private static bool IsPatternShape(Expr e) => e switch
    {
        Path p => p.Start is null or FunctionCall or VarRef || p.Start is not null && IsPatternShape(p.Start),
        FunctionCall f => f.Name.Local is "id" or "key" or "doc" or "element-with-id",
        VarRef => true,
        _ => false,
    };

    private static List<string> SplitUnion(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0;
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            switch (c)
            {
                case '\'' or '"': quote = c; break;
                case '(' or '[': depth++; break;
                case ')' or ']': depth--; break;
                case '|' when depth == 0:
                    parts.Add(text[start..i]);
                    start = i + 1;
                    break;
            }
        }
        parts.Add(text[start..]);
        return parts;
    }

    private static double ComputePriority(Expr ast)
    {
        if (ast is Path { Start: null, Rooted: false, Steps: [{ AxisStep: { Axis: Axis.Child or Axis.Attribute } st }] })
        {
            if (st.Predicates.Length > 0) return 0.5;
            return st.Test.Kind switch
            {
                NodeTestKind.Name => 0,
                NodeTestKind.PrefixWildcard or NodeTestKind.NsWildcard => -0.25,
                NodeTestKind.PI => !string.IsNullOrEmpty(st.Test.Name.Local) ? 0 : -0.5,
                NodeTestKind.Element or NodeTestKind.Attribute => !string.IsNullOrEmpty(st.Test.Name.Local) ? 0 : -0.5,
                _ => -0.5,
            };
        }
        return 0.5;
    }

    private static bool TestMatches(Axis axis, in NodeTest t, INode n)
    {
        var principal = axis == Axis.Attribute ? NodeKind.Attribute : NodeKind.Element;
        switch (t.Kind)
        {
            case NodeTestKind.Name: return n.Kind == principal && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == principal;
            case NodeTestKind.NsWildcard: return n.Kind == principal && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == principal && n.Name.Namespace == t.Namespace;
            case NodeTestKind.AnyNode: return axis == Axis.Attribute ? n.Kind == NodeKind.Attribute : n.Kind is NodeKind.Element or NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction;
            case NodeTestKind.Text: return n.Kind == NodeKind.Text;
            case NodeTestKind.Comment: return n.Kind == NodeKind.Comment;
            case NodeTestKind.PI: return n.Kind == NodeKind.ProcessingInstruction && (string.IsNullOrEmpty(t.Name.Local) || n.Name.Local == t.Name.Local);
            case NodeTestKind.Element: return n.Kind == NodeKind.Element && (string.IsNullOrEmpty(t.Name.Local) || n.Name == t.Name);
            case NodeTestKind.Attribute: return n.Kind == NodeKind.Attribute && (string.IsNullOrEmpty(t.Name.Local) || n.Name == t.Name);
            default: return false;
        }
    }

    /// <summary>True if <paramref name="node"/> matches. <paramref name="dc"/>'s focus is changed during the call and restored.</summary>
    public bool Matches(INode node, DynamicContext dc)
    {
        if (_isDocumentTest) return node.Kind == NodeKind.Document;
        if (_singleStep is { } s) return TestMatches(s.Axis, s.Test, node) && node.Parent != null;
        if (_lastStep is { } last && last.Axis is Axis.Child or Axis.Attribute && last.Test.Kind != NodeTestKind.Document
            && !TestMatches(last.Axis, last.Test, node)) return false;

        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        try
        {
            if (_rooted) return Contains(node, node, dc);
            for (INode? a = node; a != null; a = a.Parent)
                if (Contains(a, node, dc)) return true;
            return false;
        }
        finally { dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize; }
    }

    private bool Contains(INode context, INode target, DynamicContext dc)
    {
        dc.ContextItem = context; dc.Position = 1; dc.Size = 1;
        foreach (var item in _expr.Evaluate(dc))
            if (item is INode m && m.IsSameNode(target)) return true;
        return false;
    }
}
