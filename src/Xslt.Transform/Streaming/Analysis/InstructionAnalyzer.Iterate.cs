using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C1: xsl:iterate, xsl:on-completion, xsl:next-iteration, xsl:break (19.8.4, docs/streaming-analysis.md 1.6).
internal sealed partial class InstructionAnalyzer
{
    private readonly Stack<XElement> _iterates = new();

    private static bool IsXsl(XNode n, string local) => n is XElement e && e.Name == XsltNs.Xsl + local;

    /// <summary>xsl:next-iteration: with-params of the type-determined usage of the more restrictive of with-param/@as and the iterate's xsl:param/@as.</summary>
    private InstructionResult NextIteration(XElement e, in Focus focus, Scope scope)
    {
        var ops = new List<Operand>();
        AddWithParams(ops, e, focus, scope, _iterates.Count > 0 ? _iterates.Peek() : null);
        return InstructionResult.Of(Apply("si-next-iteration", e, ops));
    }

    private bool ParamInitializerOk(XElement iterate, in Focus focus, Scope scope)
    {
        bool ok = true;
        foreach (var p in iterate.Elements(XsltNs.Xsl + "param"))
        {
            var inner = scope.Enter(p);
            int before = ViolationCount;
            var init = Attr(p, "select", Usage.Navigation, focus, inner) ?? Content(p, Usage.Navigation, focus, inner);
            if (init is not { } o || o.Value.IsUnknown) continue;
            var v = GeneralRules.Apply([o]);
            if (v.IsUnknown || (v.IsStreamable && v.IsGroundedMotionless)) continue;
            if (ViolationCount == before) Report("si-iterate", p, "the initial value of an xsl:iterate parameter must be grounded and motionless");
            ok = false;
        }
        return ok;
    }

    private bool OnCompletionOk(XElement iterate, Scope scope)
    {
        foreach (var oc in iterate.Elements(XsltNs.Xsl + "on-completion"))
        {
            var inner = scope.Enter(oc);
            int before = ViolationCount;
            var ops = new List<Operand>();
            AddAttr(ops, oc, "select", Usage.Transmission, Focus.Grounded, inner);
            if (Content(oc, Usage.Transmission, Focus.Grounded, inner) is { } c) ops.Add(c);
            var v = GeneralRules.Apply(ops);
            if (v.IsUnknown || (v.IsStreamable && v.IsGroundedMotionless)) continue;
            if (ViolationCount == before) Report("si-iterate", oc, "xsl:on-completion of xsl:iterate must be grounded and motionless");
            return false;
        }
        return true;
    }

    private InstructionResult Iterate(XElement e, in Focus focus, Scope scope)
    {
        if (e.Attribute("select") is not { } sel) return InstructionResult.Unknown;
        var selectAst = ParseExpr(sel.Value, e, scope);
        var select = Exp(selectAst, e, Usage.Inspection, focus);
        bool initsOk = ParamInitializerOk(e, focus, scope);

        var bodyScope = scope;
        foreach (var p in e.Elements(XsltNs.Xsl + "param"))
            if (p.Attribute("name") is { } n && ResolveName(n.Value, p, scope) is { } q) bodyScope = bodyScope.WithVariable(q);
        bool completionOk = OnCompletionOk(e, bodyScope);
        var bodyNodes = e.Nodes().Where(n => !IsXsl(n, "param") && !IsXsl(n, "on-completion")).ToList();

        _iterates.Push(e);
        try
        {
            if (selectAst == null || select.Value.IsUnknown)
            {
                Constructor(bodyNodes, Focus.Grounded, bodyScope, e);
                return InstructionResult.Unknown;
            }
            if (select.Value.IsViolation || !initsOk || !completionOk) return InstructionResult.Of(PostureSweep.NotStreamable);
            var selectType = StaticTypes.Infer(selectAst, focus.ItemType, EnvAt(e));
            if (select.Value.IsGrounded)
            {
                var body = Constructor(bodyNodes, new Focus(Posture.Grounded, selectType), bodyScope, e);
                var ops = new List<Operand> { select, new(body.Value, Usage.Transmission, !body.Type.CannotHaveChildren()) };
                return new InstructionResult(Apply("si-iterate", e, ops), body.Type);
            }
            var b = Constructor(bodyNodes, new Focus(select.Value.Posture, selectType), bodyScope, e);
            if (b.Value.IsUnknown) return new InstructionResult(PostureSweep.Unknown, b.Type);
            if (b.Value.IsViolation) return new InstructionResult(PostureSweep.NotStreamable, b.Type);
            if (select.Value.Posture == Posture.Crawling && b.Value.Sweep == Sweep.Consuming)
            {
                Report("si-iterate", e, "xsl:iterate over a crawling select with a consuming body is roaming and free-ranging");
                return InstructionResult.Of(PostureSweep.NotStreamable);
            }
            return new InstructionResult(b.Value.WithSweep(select.Value.Sweep), b.Type);
        }
        finally { _iterates.Pop(); }
    }
}
