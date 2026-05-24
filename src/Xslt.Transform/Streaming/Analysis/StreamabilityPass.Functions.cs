using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Functions.User;
using Xslt.XPath.Ast;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>A5: stylesheet functions with a streamability category (XSLT 3.0 19.8.5, docs/streaming-analysis.md 1.7).</summary>
internal static partial class StreamabilityPass
{
    /// <summary>
    /// For every function of this package declared with a category other than <c>unclassified</c>: the signature rule, then the body analysed with the
    /// streaming parameter bound per category, its type-adjusted posture and sweep tested against what the category promises. Calls are checked where
    /// they occur, by the call rule installed on the expression walker (<see cref="UserFunctionClassifier.Install"/>).
    /// </summary>
    static partial void AnalyzeFunctionsCore(PassContext ctx)
    {
        var elements = new HashSet<XElement>(ctx.Declarations.Select(d => d.Element));
        foreach (var slot in ctx.Cc.UserFunctions.Values)
        {
            if (slot.Winner is not { Element: { } el } f || !elements.Contains(el)) continue;
            var cat = UserFunctionClassifier.CategoryOf(f);
            if (cat == FunctionCategory.Unclassified) continue;
            AnalyzeFunction(ctx, f, el, cat);
        }
    }

    private static void AnalyzeFunction(PassContext ctx, UserFunction f, XElement el, FunctionCategory cat)
    {
        var rule = UserFunctionClassifier.RuleName(cat);
        var parsedTypes = f.ParameterTypes.Select(t => t?.Parsed).ToArray();
        if (UserFunctionClassifier.SignatureViolation(cat, parsedTypes) is { } sig)
        {
            ctx.Violations.Add(rule, $"function {f.Name.Local}#{parsedTypes.Length}: {sig}", el);
            return;
        }

        UType? firstType = parsedTypes[0] is { } t0 ? CallSupport.UTypeOf(t0) : null;
        int before = ctx.Violations.Items.Count;
        var body = new TemplateRuleAnalyzer(ctx).FunctionBody(el, f.ParameterNames, UserFunctionClassifier.ParameterValue(cat, parsedTypes[0]), firstType);
        if (ctx.Violations.Items.Count > before) return;   // the body already has a more precise violation
        var adjusted = UserFunctionClassifier.TypeAdjust(body, f.ResultType?.Parsed);
        if (UserFunctionClassifier.BodyViolation(cat, adjusted) is { } why)
            ctx.Violations.Add(rule, $"function {f.Name.Local}#{parsedTypes.Length}: {why} (it is {adjusted})", el);
    }
}
