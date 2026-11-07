using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C1: xsl:for-each-group (19.8.4, docs/streaming-analysis.md 1.6) and the call-site facts that current-group() needs.
internal sealed partial class InstructionAnalyzer
{
    /// <summary>The posture and sweep of the select of the innermost enclosing xsl:for-each-group (grounded motionless when that select is grounded), or null when there is none or it is not known.</summary>
    private PostureSweep? _groupSelect;

    /// <summary>No higher-order construct or focus-changing instruction lies between the current position and the body of that group.</summary>
    private bool _groupDirect;

    /// <summary>Over a grounded select current-group() is grounded whatever the nesting (nothing streamed is read), so its rule is left to Unknown there.</summary>
    private CallSiteContext GroupSite(AccumulatorAfterPosition acc) => new(_groupSelect is { IsGrounded: true } ? null : _groupSelect, _groupDirect, acc);

    /// <summary>True for the instructions whose body has a focus of its own, so that a current-group() call in it has not the group as focus-setting container (19.8.9).</summary>
    private static bool ChangesFocus(XElement owner) =>
        owner.Name.Namespace == XsltNs.Xsl && owner.Name.LocalName switch
        {
            "for-each" or "iterate" or "matching-substring" or "non-matching-substring" or "source-document" or "sort" => true,
            "copy" => owner.Attribute("select") != null,
            _ => false,
        };

    private static readonly XNamespace Err = "http://www.w3.org/2005/xqt-errors";

    private static bool ContainsCurrentGroup(Expr e)
    {
        CompileGuard.Check();
        if (e is FunctionCall { Args.Length: 0 } fc && fc.Name.Namespace == FunctionStreamabilityTable.Fn && fc.Name.Local == "current-group") return true;
        foreach (var (child, _) in CallSupport.Children(e)) if (ContainsCurrentGroup(child)) return true;
        return false;
    }

    /// <summary>A current-group() call in a construct that no xsl:for-each-group contains: the rule of 19.8.9 gives roaming and free-ranging (si-fork-116). Reported once; true when it applies.</summary>
    private bool CurrentGroupOutsideGroup(Expr ast, XElement el)
    {
        if (_groupSelect != null || !ContainsCurrentGroup(ast)) return false;
        if (el.Ancestors(XsltNs.Xsl + "for-each-group").Any()) return false;
        Report("sf-current-group", el, "current-group() is called outside the body of an xsl:for-each-group");
        return true;
    }

    private bool KeyIsMotionless(string attribute, XElement e, in Focus keyFocus, Scope scope)
    {
        if (e.Attribute(attribute) is not { } a) return true;
        var ast = ParseExpr(a.Value, e, scope);
        // A composite key (a comma expression) is judged item by item: the static type of the whole is too coarse to know that an item cannot have children.
        var items = ast is Sequence s ? s.Items : ast == null ? [] : new[] { ast };
        foreach (var item in items)
        {
            int before = ViolationCount;
            var op = Exp(item, e, Usage.Absorption, keyFocus);
            if (op.Value.IsUnknown) continue;
            var r = GeneralRules.Apply([op]);
            if (r.IsUnknown) continue;
            if (r.IsViolation || r.Sweep != Sweep.Motionless)
            {
                if (ViolationCount == before) Report("si-for-each-group", e, $"the {attribute} expression of a streamed xsl:for-each-group is not motionless");
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Deliberately narrow (19.8.4.19 itself accepts xsl:sort under xsl:fork): the select of an xsl:sort child of the group calls position() or last()
    /// in its own focus. The sort keys of a group are evaluated once all groups are known, so a focus-position-dependent key has nothing left to refer to
    /// in a streamed run. Only a plain <c>select</c> key is judged; anything else is accepted.
    /// </summary>
    private bool SortKeyUsesPosition(XElement group, Scope scope)
    {
        foreach (var sort in group.Elements(XsltNs.Xsl + "sort"))
        {
            if (sort.Attribute("select") is not { } sa) continue;
            var ast = ParseExpr(sa.Value, sort, scope.Enter(sort));
            if (ast != null && PathExprInfo.Any(ast, x => x is FunctionCall f && (PathExprInfo.IsFnCall(f, "position") || PathExprInfo.IsFnCall(f, "last")) && f.Args.Length == 0, true))
                return true;
        }
        return false;
    }

    private InstructionResult ForEachGroup(XElement e, in Focus focus, Scope scope, bool inFork = false)
    {
        if (e.Attribute("select") is not { } sel) return InstructionResult.Unknown;
        var selectAst = ParseExpr(sel.Value, e, scope);
        var select = Exp(selectAst, e, Usage.Inspection, focus);
        var savedSelect = _groupSelect;
        var savedDirect = _groupDirect;
        try
        {
            if (selectAst == null || select.Value.IsUnknown)
            {
                _groupSelect = null;
                _groupDirect = false;
                Body(e, Focus.Grounded, scope);
                return InstructionResult.Unknown;
            }
            if (select.Value.IsViolation) return InstructionResult.Of(PostureSweep.NotStreamable);
            var selectType = StaticTypes.Infer(selectAst, focus.ItemType, EnvAt(e));

            if (select.Value.IsGrounded)
            {
                var groundedFocus = new Focus(Posture.Grounded, selectType);
                _groupSelect = PostureSweep.GroundedMotionless;
                _groupDirect = true;
                var ops = new List<Operand> { select };
                AddAvts(ops, e, focus, scope, false, "select", "group-by", "group-adjacent", "group-starting-with", "group-ending-with", "composite");
                AddAttr(ops, e, "group-by", Usage.Absorption, groundedFocus, scope);
                AddAttr(ops, e, "group-adjacent", Usage.Absorption, groundedFocus, scope);
                var body = Constructor(e.Nodes(), groundedFocus, scope, e);
                ops.Add(new Operand(body.Value, Usage.Transmission, !body.Type.CannotHaveChildren(), true));
                AddSorts(ops, e, groundedFocus, scope);
                return new InstructionResult(Apply("si-for-each-group", e, ops), body.Type);
            }

            if (!inFork && e.Attribute("group-by") != null)
            {
                Report("si-for-each-group", e, "xsl:for-each-group group-by over a streamed select outside xsl:fork is roaming and free-ranging");
                return InstructionResult.Of(PostureSweep.NotStreamable);
            }
            if (!inFork && HasSort(e))
            {
                Report("si-for-each-group", e, "xsl:for-each-group with xsl:sort over a streamed select outside xsl:fork is roaming and free-ranging");
                return InstructionResult.Of(PostureSweep.NotStreamable);
            }
            if (SortKeyUsesPosition(e, scope))
            {
                Report("si-for-each-group", e, "a sort key of a streamed xsl:for-each-group calls position() or last(): the keys are evaluated after the group's initial item has been consumed (si-fork-953)");
                return InstructionResult.Of(PostureSweep.NotStreamable);
            }
            var itemFocus = new Focus(select.Value.Posture, selectType);
            if (!KeyIsMotionless("group-by", e, itemFocus, scope) || !KeyIsMotionless("group-adjacent", e, itemFocus, scope))
                return InstructionResult.Of(PostureSweep.NotStreamable);
            foreach (var p in new[] { "group-starting-with", "group-ending-with" })
                if (e.Attribute(p) is { } pa && PatternOperand(pa.Value, e, scope, itemFocus).Value.IsViolation)
                    return InstructionResult.Of(PostureSweep.NotStreamable);

            _groupSelect = select.Value;
            _groupDirect = true;
            var b = Constructor(e.Nodes(), itemFocus, scope, e);
            if (b.Value.IsUnknown) return new InstructionResult(PostureSweep.Unknown, b.Type);
            if (b.Value.IsViolation) return new InstructionResult(PostureSweep.NotStreamable, b.Type);
            if (select.Value.Posture == Posture.Crawling && b.Value.Sweep == Sweep.Consuming)
            {
                Report("si-for-each-group", e, "xsl:for-each-group over a crawling select with a consuming body is roaming and free-ranging");
                return InstructionResult.Of(PostureSweep.NotStreamable);
            }
            return new InstructionResult(b.Value.WithSweep(select.Value.Sweep), b.Type);
        }
        finally
        {
            _groupSelect = savedSelect;
            _groupDirect = savedDirect;
        }
    }
}
