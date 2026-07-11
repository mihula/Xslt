using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

public static partial class XPathEvaluator
{
    /// <summary>XQ4: extension expressions, ordered/unordered, validate and string constructors.</summary>
    private static ISequence EvalXQueryMisc(XQueryExpr e, DynamicContext c) => e switch
    {
        // No pragma is recognised, so an extension expression is its body; ordering modes do not change the result of this engine.
        ExtensionExpr x => x.Body is { } b ? Eval(b, c) : throw new XPathException("XQST0079", "An extension expression with no recognised pragma has no enclosed expression"),
        OrderedExpr o => Eval(o.Body, c),
        ValidateExpr => throw new XPathException("XQST0075", "The Schema Validation Feature is not supported"),
        StringConstructor s => EvalStringConstructor(s, c),
        _ => throw NotImplementedXQuery(e),
    };

    /// <summary>Enclosed expressions are atomized and joined with a single space; literal parts are copied.</summary>
    private static ISequence EvalStringConstructor(StringConstructor s, DynamicContext c)
    {
        var sb = new StringBuilder();
        foreach (var part in s.Parts)
        {
            bool first = true;
            foreach (var a in Atomics.Atomize(Eval(part, c)))
            {
                if (!first) sb.Append(' ');
                first = false;
                sb.Append(a.StringValue);
            }
        }
        return new XsString(sb.ToString());
    }
}
