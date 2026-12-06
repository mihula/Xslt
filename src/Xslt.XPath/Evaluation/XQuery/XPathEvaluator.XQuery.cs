using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

// XQuery evaluator extension. EvalXQuery dispatches to one file per area:
//   XPathEvaluator.Flwor.cs (FLWOR), XPathEvaluator.Typeswitch.cs / TryCatch.cs / Misc.cs (typeswitch, try/catch, other forms), XPathEvaluator.Computed.cs / Constructors.cs (constructors).
internal static partial class XPathEvaluator
{
    internal static ISequence EvalXQuery(XQueryExpr e, DynamicContext c) => e switch
    {
        Flwor f => EvalFlwor(f, c),
        Typeswitch t => EvalTypeswitch(t, c),
        TryCatch t => EvalTryCatch(t, c),
        ExtensionExpr or OrderedExpr or ValidateExpr or StringConstructor => EvalXQueryMisc(e, c),
        DirElem or DirComment or DirPI or ComputedConstructor => EvalConstructor(e, c),
        _ => throw NotImplementedXQuery(e),
    };

    /// <summary>The error raised by every XQuery stub until its package lands.</summary>
    internal static XPathDynamicException NotImplementedXQuery(XQueryExpr e) =>
        new("XPST0003", $"XQuery expression {e.GetType().Name} is not implemented yet");
}
