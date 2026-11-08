using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath;
using Path = Xslt.XPath.Ast.Path;
using XRange = Xslt.XPath.Ast.Range;

namespace Xslt.Transform.Patterns;

/// <summary>What a pattern is anchored to on its left end.</summary>
internal enum PatternHead
{
    /// <summary>A relative pattern: the first step may match anywhere (including a parentless node).</summary>
    None,
    /// <summary>A leading <c>/</c> or <c>//</c>: the tree must be rooted in a document node.</summary>
    Root,
    /// <summary>A leading <c>id(...)</c> or <c>key(...)</c> call.</summary>
    IdKey,
}

/// <summary>
/// One alternative of a match pattern (XSLT 2.0 section 5.5), compiled into a chain of steps that is matched from right to left:
/// the last step is tested against the node itself (node test, then predicates with their position among the siblings the
/// axis selects), then the parent (separator <c>/</c>) or some ancestor (separator <c>//</c>) has to match the preceding step,
/// and so on up to the anchor (document root, <c>id()</c>/<c>key()</c> result, or nothing for a relative pattern).
/// This is equivalent to the specification's "evaluate with some ancestor-or-self as context" definition, without evaluating
/// the whole path for every candidate node. Nodes can be pre-selected through <see cref="IndexKinds"/> / <see cref="IndexName"/>.
/// </summary>
internal sealed partial class Pattern
{
    private sealed class PStep(Axis axis, NodeTest test, Expr[] predicates, bool viaDescendant)
    {
        public Axis Axis { get; } = axis;
        public NodeTest Test { get; } = test;
        public Expr[] Predicates { get; } = predicates;
        /// <summary>True when the separator before this step is <c>//</c> (the preceding step matches an ancestor, not the parent).</summary>
        public bool ViaDescendant { get; } = viaDescendant;
        /// <summary>For each predicate: does it (possibly) depend on position() or last()?</summary>
        public bool[] NeedsFocus { get; } = predicates.Select(UsesFocus).ToArray();
        /// <summary>An explicit <c>child::document-node()</c> step: legal, but a document node is never a child, so it matches nothing.</summary>
        public bool NeverMatchesDocument { get; set; }
    }

    private readonly PStep[] _steps;
    private readonly PatternHead _head;
    private readonly Expr? _headExpr;
    private readonly bool _headViaDescendant;
    private readonly StaticContext _static;

    /// <summary>True when matching depends only on the tree structure around the node (no predicates, no id()/key() head, not a general pattern): the result for a node never changes for an immutable document.</summary>
    public bool IsStructural => _general == null && _head != PatternHead.IdKey && _headExpr == null && _steps.All(s => s.Predicates.Length == 0);

    /// <summary>Default priority from the pattern's shape (XSLT 2.0 section 6.4).</summary>
    public double DefaultPriority { get; }

    /// <summary>Bit mask of <see cref="NodeKind"/> values (bit = 1 &lt;&lt; kind) a node must have to match; used to index template rules.</summary>
    public int IndexKinds { get; }

    /// <summary>The exact node name a matching node must have, or null when any name of the kinds is possible.</summary>
    public QName? IndexName { get; }

    private Pattern(PStep[] steps, PatternHead head, Expr? headExpr, bool headViaDescendant, StaticContext sc, double priority, Expr? general = null)
    {
        _general = general;
        _steps = steps; _head = head; _headExpr = headExpr; _headViaDescendant = headViaDescendant; _static = sc; DefaultPriority = priority;
        (IndexKinds, IndexName) = general != null ? (GeneralKinds, null) : ComputeIndex(steps, head);
    }

    // ------------------------------------------------------------------ compilation

    /// <summary>Compiles a (possibly union) pattern into its alternatives. Invalid patterns are XTSE0340.</summary>
    public static Pattern[] Compile(CompileContext cc, string text, Scope scope, XElement el)
    {
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30) return Compile30(cc, text, scope, el);
        var parts = SplitUnion(text);
        var result = new Pattern[parts.Count];
        for (int i = 0; i < parts.Count; i++)
        {
            if (parts[i].Trim().Length == 0)
                throw new XsltStaticException("XTSE0340", $"Empty alternative in pattern '{text}'");
            XPathExpression expr;
            try { expr = cc.XPath(parts[i], scope, el); }
            catch (XsltStaticException e) when (e.ErrorCode == "XPST0003")
            {
                throw new XsltStaticException("XTSE0340", $"'{parts[i].Trim()}' is not a valid pattern: {e.Message}");
            }
            result[i] = FromAst(expr.Ast, expr.StaticContext, parts[i].Trim());
        }
        return result;
    }

    /// <summary>An XSLT 2.0 restriction that XSLT 3.0 lifts: the pattern is invalid in 2.0 mode, but in 3.0 mode it is matched by the general matcher (Pattern.Xslt30.cs).</summary>
    private static XsltStaticException Shape(string text, string why)
    {
        var e = Invalid(text, why);
        e.Data["pattern-shape"] = true;
        return e;
    }

    private static XsltStaticException Invalid(string text, string why) =>
        new("XTSE0340", $"'{text}' is not a valid pattern: {why}");

    private static Pattern FromAst(Expr ast, StaticContext sc, string text)
    {
        PatternHead head = PatternHead.None;
        Expr? headExpr = null;
        PathStep[] raw;
        bool rooted = false;
        switch (ast)
        {
            case FunctionCall f:
                CheckIdKey(f, text);
                head = PatternHead.IdKey; headExpr = f; raw = [];
                break;
            case Path { Start: null } p:
                rooted = p.Rooted; raw = p.Steps;
                if (rooted) head = PatternHead.Root;
                break;
            case Path { Start: FunctionCall f } p when !p.Rooted:
                CheckIdKey(f, text);
                head = PatternHead.IdKey; headExpr = f; raw = p.Steps;
                break;
            default:
                throw Shape(text, "a pattern must be a path of child and attribute steps, optionally starting with id() or key()");
        }

        var steps = new List<PStep>();
        bool viaDescendant = false;       // separator before the next step is '//'
        bool headViaDescendant = false;
        bool first = true;
        for (int i = 0; i < raw.Length; i++)
        {
            if (raw[i].AxisStep is not { } s)
                throw Shape(text, "only axis steps are allowed in a pattern");
            if (s.Axis == Axis.DescendantOrSelf && s.Test.Kind == NodeTestKind.AnyNode && s.Predicates.Length == 0)
            {
                // The parser's expansion of '//'; it must be followed by a step.
                if (i == raw.Length - 1) throw Invalid(text, "a pattern cannot end with '//'");
                viaDescendant = true;
                continue;
            }
            if (s.Test.Kind == NodeTestKind.PI && s.Test.Name.Local != null && s.Test.Name.Local.Contains(':'))
                throw Invalid(text, "the name in processing-instruction() must be an NCName");
            if (s.Axis is not (Axis.Child or Axis.Attribute))
                throw Shape(text, $"the axis {s.Axis} is not allowed in a pattern (only child and attribute)");
            if (first) { headViaDescendant = viaDescendant; first = false; }
            steps.Add(new PStep(s.Axis, s.Test, s.Predicates, viaDescendant)
            {
                // An explicit child::document-node() step is legal but can never match; document-node() alone matches document nodes.
                NeverMatchesDocument = s is { ExplicitAxis: true, Axis: Axis.Child, Test.Kind: NodeTestKind.Document },
            });
            viaDescendant = false;
        }
        if (steps.Count == 0 && head == PatternHead.None) throw Invalid(text, "empty pattern");
        if (steps.Count == 0 && head == PatternHead.Root && viaDescendant) throw Invalid(text, "a pattern cannot end with '//'");

        return new Pattern(steps.ToArray(), head, headExpr, headViaDescendant, sc, ComputePriority(head, steps, text));
    }

    private const string FnNamespace = "http://www.w3.org/2005/xpath-functions";

    private static bool IsFn(QName name) => name.Namespace.Length == 0 || name.Namespace == FnNamespace;

    /// <summary>XSLT 2.0 limits id() to one literal or variable argument and key() to a literal name plus a literal or variable value.</summary>
    private static void CheckIdKey(FunctionCall f, string text)
    {
        static bool LiteralOrVar(Expr e) => e is Literal or VarRef;
        bool ok = IsFn(f.Name) && f.Name.Local switch
        {
            "id" => f.Args.Length == 1 && LiteralOrVar(f.Args[0]),
            "key" => f.Args.Length == 2 && f.Args[0] is Literal && LiteralOrVar(f.Args[1]),
            _ => false,
        };
        if (!ok) throw Shape(text, $"the function call {f.Name}() is not allowed in a pattern");
    }

    /// <summary>Splits at top-level <c>|</c>, ignoring brackets, string literals and comments.</summary>
    private static List<string> SplitUnion(string text)
    {
        var parts = new List<string>();
        int depth = 0, start = 0, comment = 0;
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (comment > 0)
            {
                if (c == ':' && i + 1 < text.Length && text[i + 1] == ')') { comment--; i++; }
                else if (c == '(' && i + 1 < text.Length && text[i + 1] == ':') { comment++; i++; }
                continue;
            }
            if (c == '(' && i + 1 < text.Length && text[i + 1] == ':') { comment++; i++; continue; }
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

    private static double ComputePriority(PatternHead head, List<PStep> steps, string text)
    {
        if (head == PatternHead.Root && steps.Count == 0) return -0.5;     // "/" is document-node()
        if (head != PatternHead.None || steps.Count != 1) return 0.5;
        var st = steps[0];
        if (st.Predicates.Length > 0) return 0.5;
        bool named(QName q) => !string.IsNullOrEmpty(q.Local);
        // element(N, T) / attribute(N, T): priority 0.25 (element(*, T): 0); document-node(element(...)) has the priority of the inner test.
        var test = st.Test.Kind == NodeTestKind.Document && st.Test.ContentTest is { } inner ? inner : st.Test;
        if (test.Kind is NodeTestKind.SchemaElement or NodeTestKind.SchemaAttribute) return 0.25;   // SC8: schema-element(E) and schema-attribute(A) (XSLT 2.0 section 6.4)
        if (test.Kind is NodeTestKind.Element or NodeTestKind.Attribute && test.TypeName != null)
            return named(test.Name) ? 0.25 : 0;
        return test.Kind switch
        {
            NodeTestKind.Name => 0,
            NodeTestKind.PrefixWildcard or NodeTestKind.NsWildcard => -0.25,
            NodeTestKind.PI => named(st.Test.Name) ? 0 : -0.5,
            NodeTestKind.Element or NodeTestKind.Attribute => named(st.Test.Name) ? 0 : -0.5,
            _ => -0.5,
        };
    }

    private static int Bit(NodeKind k) => 1 << (int)k;

    private static (int Kinds, QName? Name) ComputeIndex(PStep[] steps, PatternHead head)
    {
        const int AllKinds = (1 << 7) - 1;
        if (steps.Length == 0) return (head == PatternHead.Root ? Bit(NodeKind.Document) : AllKinds, null);   // "/", or a bare id()/key()
        var last = steps[^1];
        var principal = last.Axis == Axis.Attribute ? NodeKind.Attribute : NodeKind.Element;
        var t = last.Test;
        if (last.Axis == Axis.Attribute && t.Kind is NodeTestKind.Element or NodeTestKind.SchemaElement or NodeTestKind.Text or NodeTestKind.Comment or NodeTestKind.PI or NodeTestKind.Document)
            return (Bit(NodeKind.Attribute), null);   // never matches: TestMatches rejects it
        if (last.Axis != Axis.Attribute && t.Kind is NodeTestKind.Attribute or NodeTestKind.SchemaAttribute) return (Bit(NodeKind.Element), null);   // likewise
        switch (t.Kind)
        {
            case NodeTestKind.Name: return (Bit(principal), t.Name);
            case NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard: return (Bit(principal), null);
            case NodeTestKind.AnyNode:
                return (last.Axis == Axis.Attribute ? Bit(NodeKind.Attribute)
                    : Bit(NodeKind.Element) | Bit(NodeKind.Text) | Bit(NodeKind.Comment) | Bit(NodeKind.ProcessingInstruction), null);
            case NodeTestKind.Text: return (Bit(NodeKind.Text), null);
            case NodeTestKind.Comment: return (Bit(NodeKind.Comment), null);
            case NodeTestKind.Document: return (Bit(NodeKind.Document), null);
            case NodeTestKind.PI:
                return (Bit(NodeKind.ProcessingInstruction), !string.IsNullOrEmpty(t.Name.Local) ? new QName("", t.Name.Local) : null);
            case NodeTestKind.Element:
                return (Bit(NodeKind.Element), !string.IsNullOrEmpty(t.Name.Local) ? t.Name : null);
            case NodeTestKind.Attribute:
                return (Bit(NodeKind.Attribute), !string.IsNullOrEmpty(t.Name.Local) ? t.Name : null);
            case NodeTestKind.SchemaElement: return (Bit(NodeKind.Element), null);     // SC8: substitution group members have other names
            case NodeTestKind.SchemaAttribute: return (Bit(NodeKind.Attribute), null);
            default: return (AllKinds, null);
        }
    }

    // ------------------------------------------------------------------ matching

    /// <summary>Does <paramref name="n"/> satisfy the node test of <paramref name="s"/>? (No predicates, no ancestors.)</summary>
    private static bool TestMatches(PStep s, INode n, Xslt.XPath.Schema.ISchemaContext schema)
    {
        var t = s.Test;
        bool attr = s.Axis == Axis.Attribute;
        var principal = attr ? NodeKind.Attribute : NodeKind.Element;
        // On the attribute axis only attribute nodes are selected: element(), text(), comment(), processing-instruction() and
        // document-node() never match there.
        if (attr && t.Kind is NodeTestKind.Element or NodeTestKind.SchemaElement or NodeTestKind.Text or NodeTestKind.Comment or NodeTestKind.PI or NodeTestKind.Document)
            return false;
        if (!attr && t.Kind is NodeTestKind.Attribute or NodeTestKind.SchemaAttribute) return false;   // attribute() on the child axis selects nothing
        switch (t.Kind)
        {
            case NodeTestKind.Name: return n.Kind == principal && n.Name == t.Name;
            case NodeTestKind.Wildcard: return n.Kind == principal;
            case NodeTestKind.NsWildcard: return n.Kind == principal && n.Name.Local == t.Local;
            case NodeTestKind.PrefixWildcard: return n.Kind == principal && n.Name.Namespace == t.Namespace;
            case NodeTestKind.AnyNode:
                return attr ? n.Kind == NodeKind.Attribute : n.Kind is NodeKind.Element or NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction;
            case NodeTestKind.Text: return n.Kind == NodeKind.Text;
            case NodeTestKind.Comment: return n.Kind == NodeKind.Comment;
            case NodeTestKind.PI: return n.Kind == NodeKind.ProcessingInstruction && (string.IsNullOrEmpty(t.Name.Local) || n.Name.Local == t.Name.Local);
            case NodeTestKind.Document: return !s.NeverMatchesDocument && NodeAxes.MatchesKindTest(n, t, schema);
            case NodeTestKind.Element or NodeTestKind.Attribute or NodeTestKind.SchemaElement or NodeTestKind.SchemaAttribute: return NodeAxes.MatchesKindTest(n, t, schema);
            default: return false;
        }
    }

    /// <summary>
    /// True if <paramref name="node"/> matches. <paramref name="context"/> supplies the global variable bindings and run-wide settings
    /// (predicates are evaluated in a copy of it, with the candidate node as focus; the caller's focus is not touched).
    /// </summary>
    public bool Matches(INode node, DynamicContext context) => Matches((IItem)node, context);

    /// <summary>As <see cref="Matches(INode, DynamicContext)"/> for any item (XSLT 3.0 patterns such as <c>.[. instance of xs:integer]</c> can match atomic values).</summary>
    public bool Matches(IItem item, DynamicContext context)
    {
        if (_general != null) return MatchesGeneral(item, context);
        if (item is not INode node) return false;
        // The current captured substrings (regex-group()) are empty while a pattern is evaluated (XSLT 2.0 section 15.2).
        var groups = Text.RegexGroupHolder.Active;
        var savedMatch = groups?.Match;
        if (groups != null) groups.Match = null;
        try
        {
            if (_steps.Length == 0)
            {
                if (_head == PatternHead.Root) return node.Kind == NodeKind.Document;
                return InIdKeyResult(node, context);        // a bare id()/key(): the node itself is in the result
            }
            var m = new Matcher(this, context);
            return m.Match(_steps.Length - 1, node);
        }
        catch (XPathDynamicException e) when (!global::Xslt.XPath.Security.SecurityErrorCodes.IsSecurityCode(e.ErrorCode))   // XSEC*: a limit violation is not a non-match
        {
            // XSLT 2.0 section 5.5.4: a dynamic or type error while testing a pattern is recoverable; the recovery is "no match".
            return false;
        }
        finally
        {
            if (groups != null) groups.Match = savedMatch;
        }
    }

    private bool InIdKeyResult(INode node, DynamicContext context)
    {
        var d = context.WithFocus(node, 1, 1);
        d.Static = _static;
        foreach (var item in XPathEvaluator.Evaluate(_headExpr!, d))
            if (item is INode r && r.IsSameNode(node)) return true;
        return false;
    }

    private struct Matcher(Pattern p, DynamicContext context)   // a struct: one is made per match test, nothing to allocate
    {
        private DynamicContext? _dc;

        private DynamicContext Dc()
        {
            if (_dc != null) return _dc;
            _dc = context.WithFocus(null, 1, 1);
            _dc.Static = p._static;
            return _dc;
        }

        public bool Match(int i, INode n)
        {
            var s = p._steps[i];
            if (!TestMatches(s, n, p._static.Schema)) return false;
            if (s.Predicates.Length > 0 && !PredicatesHold(s, n)) return false;

            if (i == 0)
            {
                switch (p._head)
                {
                    case PatternHead.None: return true;
                    case PatternHead.Root:
                        if (!p._headViaDescendant) return n.Parent is { Kind: NodeKind.Document };
                        return n.Parent != null && RootOf(n).Kind == NodeKind.Document;
                    default:
                        return IdKeyAnchor(n);
                }
            }
            if (!s.ViaDescendant)
            {
                var par = n.Parent;
                return par != null && Match(i - 1, par);
            }
            for (var a = n.Parent; a != null; a = a.Parent)
                if (Match(i - 1, a)) return true;
            return false;
        }

        private static INode RootOf(INode n)
        {
            while (n.Parent != null) n = n.Parent;
            return n;
        }

        /// <summary>The first step's parent (or some ancestor, after '//') must be a node selected by the leading id()/key().</summary>
        private bool IdKeyAnchor(INode n)
        {
            var d = Dc();
            d.ContextItem = n; d.Position = 1; d.Size = 1;
            var selected = XPathEvaluator.Evaluate(p._headExpr!, d);
            if (selected.Count == 0) return false;
            for (var a = n.Parent; a != null; a = a.Parent)
            {
                foreach (var item in selected)
                    if (item is INode r && r.IsSameNode(a)) return true;
                if (!p._headViaDescendant) return false;
            }
            return false;
        }

        private bool PredicatesHold(PStep s, INode n)
        {
            var d = Dc();
            // Fast path: predicates that cannot see the position and do not produce a number are independent of the siblings.
            bool fast = true;
            for (int k = 0; k < s.Predicates.Length && fast; k++)
            {
                if (s.NeedsFocus[k]) { fast = false; break; }
                d.ContextItem = n; d.Position = 1; d.Size = 1;
                var r = XPathEvaluator.Evaluate(s.Predicates[k], d);
                if (IsNumber(r)) { fast = false; break; }
                if (!Atomics.EffectiveBooleanValue(r)) return false;
            }
            if (fast) return true;
            return SlowPredicates(s, n, d);
        }

        private static bool IsNumber(ISequence r) =>
            r.Count == 1 && r[0] is IAtomicValue { Type: XsType.Integer or XsType.Decimal or XsType.Double or XsType.Float
                or XsType.Long or XsType.Int or XsType.Short or XsType.Byte or XsType.NonNegativeInteger or XsType.PositiveInteger
                or XsType.NonPositiveInteger or XsType.NegativeInteger or XsType.UnsignedLong or XsType.UnsignedInt
                or XsType.UnsignedShort or XsType.UnsignedByte };

        /// <summary>The exact definition: filter the siblings the axis selects through each predicate in turn and see whether the node survives.</summary>
        private bool SlowPredicates(PStep s, INode n, DynamicContext d)
        {
            List<INode> current = [];
            var parent = n.Parent;
            if (parent == null) current.Add(n);
            else
                foreach (var sib in s.Axis == Axis.Attribute ? parent.Attributes : parent.Children)
                    if (TestMatches(s, sib, p._static.Schema)) current.Add(sib);

            foreach (var pred in s.Predicates)
            {
                var next = new List<INode>();
                int size = current.Count;
                for (int pos = 1; pos <= size; pos++)
                {
                    var item = current[pos - 1];
                    d.ContextItem = item; d.Position = pos; d.Size = size;
                    var r = XPathEvaluator.Evaluate(pred, d);
                    bool keep = IsNumber(r)
                        ? Atomics.ValueCompare(BinaryOp.ValEq, (IAtomicValue)r[0], XsInteger.Of(pos))
                        : Atomics.EffectiveBooleanValue(r);
                    if (keep) next.Add(item);
                }
                current = next;
                if (current.Count == 0) return false;
            }
            foreach (var c in current) if (c.IsSameNode(n)) return true;
            return false;
        }
    }

    // ------------------------------------------------------------------ static analysis

    /// <summary>Conservative: true if the expression contains a call of position() or last() anywhere.</summary>
    internal static bool UsesFocus(Expr e)
    {
        CompileGuard.Check();
        return (e is FunctionCall f && IsFn(f.Name) && f.Name.Local is "position" or "last")
            || Streaming.Analysis.PathExprInfo.Children(e).Any(UsesFocus);
    }
}
