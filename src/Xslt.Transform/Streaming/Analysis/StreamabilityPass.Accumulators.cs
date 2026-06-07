using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C2: xsl:accumulator streamable="yes" (18.2.9, 19.10, docs/streaming-analysis.md 1.9).
internal static partial class StreamabilityPass
{
    static partial void AnalyzeAccumulatorsCore(PassContext ctx) => new AccumulatorAnalyzer(ctx).Analyze();
}

/// <summary>
/// An accumulator declared <c>streamable="yes"</c> is guaranteed-streamable iff every <c>xsl:accumulator-rule</c> has a motionless <c>match</c> pattern,
/// the <c>initial-value</c> is grounded and motionless and the select (or content) of every rule is grounded and motionless. The context of a rule is the
/// matched node (striding, the match type); inside a rule with <c>phase="start"</c> a call of <c>accumulator-after</c> is free-ranging, with
/// <c>phase="end"</c> motionless (<see cref="PostureSweepAnalyzer"/>). Only definite violations are reported: anything undecidable is accepted.
/// </summary>
internal sealed class AccumulatorAnalyzer
{
    private readonly PassContext _ctx;
    private readonly InstructionAnalyzer _instructions;

    public AccumulatorAnalyzer(PassContext ctx)
    {
        _ctx = ctx;
        UserFunctionClassifier.Install(ctx.Cc, ctx.Expressions);
        _instructions = new InstructionAnalyzer(ctx, _ => null, _ => false, _ => null, _ => null);
    }

    public void Analyze()
    {
        foreach (var d in _ctx.Declarations)
        {
            var el = d.Element;
            if (el.Name != XsltNs.Xsl + "accumulator" || el.Attribute("streamable")?.Value.Trim() is not ("yes" or "true" or "1")) continue;
            try { _ctx.Log.Analysed(el); AnalyzeAccumulator(el); }
            catch (Exception) { _ctx.Log.Undecided(el); /* an analysis failure accepts the accumulator (compile time); execution does not */ }
        }
    }

    private void Report(XElement el, string message) => _ctx.Violations.Add("st-accumulator", message, el);

    private void AnalyzeAccumulator(XElement acc)
    {
        var cc = _ctx.Cc;
        var scope = cc.RootScopeFor(acc);
        string name = acc.Attribute("name")?.Value.Trim() ?? "?";
        var asType = _instructions.DeclaredType(acc, scope);

        int before = _ctx.Violations.Items.Count;
        var initial = _instructions.AccumulatorInitialValue(acc, scope);
        if (initial.IsUnknown) _ctx.Log.Undecided(acc);
        if (_ctx.Violations.Items.Count == before && !initial.IsUnknown && (initial.IsViolation || !initial.IsGroundedMotionless))
            Report(acc, $"the initial-value of the streamable accumulator '{name}' is not grounded and motionless");

        foreach (var rule in acc.Elements(XsltNs.Xsl + "accumulator-rule"))
        {
            try { AnalyzeRule(acc, rule, name, asType); }
            catch (Exception) { _ctx.Log.Undecided(acc); /* accepted at compile time */ }
        }
    }

    private void AnalyzeRule(XElement acc, XElement rule, string name, SequenceType? asType)
    {
        var cc = _ctx.Cc;
        var scope = cc.RootScopeFor(rule);
        var matchType = UType.Node;
        if (rule.Attribute("match") is { } m && _instructions.ParseExpr(m.Value, rule, scope) is { } pattern)
        {
            matchType = PatternAnalyzer.MatchType(pattern);
            if (PatternAnalyzer.Analyze(pattern, _ctx.Expressions, new Env(cc, _ctx.Violations, rule)).IsViolation)
                Report(rule, $"the match pattern '{m.Value.Trim()}' of a rule of the streamable accumulator '{name}' is not a motionless pattern");
        }

        var phase = rule.Attribute("phase")?.Value.Trim() == "end" ? AccumulatorRulePhase.End : AccumulatorRulePhase.Start;
        int before = _ctx.Violations.Items.Count;
        var value = _instructions.AccumulatorRuleValue(rule, Focus.Striding(matchType), scope.WithVariable(Xslt.Transform.Accumulators.AccumulatorDefinition.ValueName), asType, phase);
        if (value.IsUnknown) _ctx.Log.Undecided(acc);
        if (_ctx.Violations.Items.Count == before && !value.IsUnknown && (value.IsViolation || !value.IsGroundedMotionless))
            Report(rule, $"the select or content of a rule of the streamable accumulator '{name}' is not grounded and motionless ({value})");
    }
}
