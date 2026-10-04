using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

internal static partial class XPathEvaluator
{
    /// <summary>XQuery <c>typeswitch</c>: the operand is evaluated once; the first case with a matching sequence type is taken.</summary>
    private static ISequence EvalTypeswitch(Typeswitch e, DynamicContext c)
    {
        var operand = Eval(e.Operand, c);
        foreach (var cs in e.Cases)
        {
            foreach (var t in cs.Types)
            {
                if (!Matches(operand, t, c.Schema)) continue;
                return EvalWithOptionalVar(cs.Var, operand, cs.Return, c);
            }
        }
        return EvalWithOptionalVar(e.DefaultVar, operand, e.Default, c);
    }

    private static ISequence EvalWithOptionalVar(QName? v, ISequence value, Expr body, DynamicContext c)
    {
        if (v is not { } name) return Eval(body, c);
        var saved = c.Scope;
        try
        {
            c.Scope = new VarScope(name, value, saved);
            return Eval(body, c);
        }
        finally { c.Scope = saved; }
    }
}
