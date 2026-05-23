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

        var env = new Env(ctx.Cc, ctx.Violations, el);
        env.Variables[f.ParameterNames[0]] = UserFunctionClassifier.ParameterValue(cat, parsedTypes[0]);
        if (parsedTypes[0] is { } t0) StaticTypes.SetVariableType(env, f.ParameterNames[0], CallSupport.UTypeOf(t0));

        int before = ctx.Violations.Items.Count;
        var body = BodyValue(ctx, f, el, env);
        if (ctx.Violations.Items.Count > before) return;   // the body already has a more precise violation
        var adjusted = UserFunctionClassifier.TypeAdjust(body, f.ResultType?.Parsed);
        if (UserFunctionClassifier.BodyViolation(cat, adjusted) is { } why)
            ctx.Violations.Add(rule, $"function {f.Name.Local}#{parsedTypes.Length}: {why} (it is {adjusted})", el);
    }

    /// <summary>
    /// The posture and sweep of the body of a function. Only the instructions that carry a function body in practice are understood
    /// (<c>xsl:sequence</c>, <c>xsl:value-of</c>, <c>xsl:copy-of</c> with <c>select</c>); a body with anything else is Unknown, hence accepted. The
    /// general instruction walker of A4 replaces this when it lands.
    /// </summary>
    private static PostureSweep BodyValue(PassContext ctx, UserFunction f, XElement fn, Env env)
    {
        var operands = new List<Operand>();
        foreach (var node in fn.Nodes())
        {
            if (node is XText tx) { if (string.IsNullOrWhiteSpace(tx.Value)) continue; return PostureSweep.Unknown; }
            if (node is not XElement child) continue;
            if (child.Name == XsltNs.Xsl + "param") continue;
            Usage usage;
            if (child.Name == XsltNs.Xsl + "sequence") usage = Usage.Transmission;
            else if (child.Name == XsltNs.Xsl + "value-of" || child.Name == XsltNs.Xsl + "copy-of") usage = Usage.Absorption;
            else return PostureSweep.Unknown;
            if (child.Attribute("select") is not { } sel || child.Elements().Any(e => e.Name != XsltNs.Xsl + "fallback")) return PostureSweep.Unknown;
            if (child.Name == XsltNs.Xsl + "value-of" && (child.Attribute("separator") != null)) return PostureSweep.Unknown;

            var scope = ctx.Cc.RootScopeFor(child);
            foreach (var p in f.ParameterNames) scope = scope.WithVariable(p);
            var expr = ctx.Cc.XPath(sel.Value, scope, child).Ast;
            var value = ctx.Expressions.WalkOutermost(expr, Focus.Roaming, env);
            if (value.IsUnknown) return PostureSweep.Unknown;
            operands.Add(new Operand(value, usage, StaticTypes.Infer(expr, Focus.Roaming.ItemType, env).Intersects(UType.CanHaveChildren)));
        }
        return GeneralRules.Apply(operands);
    }
}
