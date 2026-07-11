using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

public static partial class XPathEvaluator
{
    /// <summary>Computed constructors are package XQ3 (XPathEvaluator.Computed.cs); package XQ5 replaces the fallback for the direct constructors.</summary>
    private static ISequence EvalConstructor(XQueryExpr e, DynamicContext c) => e switch
    {
        ComputedConstructor cc => EvalComputed(cc, c),
        _ => throw NotImplementedXQuery(e),
    };
}
