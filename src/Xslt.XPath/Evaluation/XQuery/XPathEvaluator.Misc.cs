using System.Text;
using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

internal static partial class XPathEvaluator
{
    /// <summary>XQ4: extension expressions, ordered/unordered, validate and string constructors.</summary>
    private static ISequence EvalXQueryMisc(XQueryExpr e, DynamicContext c) => e switch
    {
        // No pragma is recognised, so an extension expression is its body; ordering modes do not change the result of this engine.
        ExtensionExpr x => x.Body is { } b ? Eval(b, c) : throw new XPathDynamicException("XQST0079", "An extension expression with no recognised pragma has no enclosed expression"),
        OrderedExpr o => Eval(o.Body, c),
        ValidateExpr v => EvalValidate(v, c),
        StringConstructor s => EvalStringConstructor(s, c),
        _ => throw NotImplementedXQuery(e),
    };

    /// <summary><c>validate</c> (SC11c): the operand must be exactly one document or element node (XQTY0030); the validated copy is the result.</summary>
    private static ISequence EvalValidate(ValidateExpr v, DynamicContext c)
    {
        if (c.Schema is not Xslt.XPath.Schema.ISchemaNodeValidator validator) throw new XPathDynamicException("XQST0075", "The Schema Validation Feature is not supported");
        var operand = Eval(v.Body, c);
        if (operand.Count != 1 || operand[0] is not INode node || node.Kind is not (NodeKind.Document or NodeKind.Element))
            throw new XPathDynamicException("XQTY0030", "The operand of validate must be exactly one document or element node");
        Xslt.XPath.Schema.ISchemaType? type = null;
        if (v.TypeName is { } tn && !c.Schema.TryGetType(tn, out type))
            throw new XPathDynamicException("XQST0104", $"The type {tn} is not in the in-scope schema types");
        return (ISequence)validator.Validate(node, v.Mode, type);
    }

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
