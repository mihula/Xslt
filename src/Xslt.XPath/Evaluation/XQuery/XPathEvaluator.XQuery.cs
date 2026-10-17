using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

// XQuery evaluator extension (package XQ0). EvalXQuery dispatches to one stub per area; each package replaces only its own stub file:
//   XPathEvaluator.Flwor.cs XQ2, XPathEvaluator.Typeswitch.cs / TryCatch.cs / Misc.cs XQ4, XPathEvaluator.Constructors.cs XQ3 and XQ5.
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
