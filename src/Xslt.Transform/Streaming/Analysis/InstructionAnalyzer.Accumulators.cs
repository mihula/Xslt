using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C2: the select or body of an xsl:accumulator-rule of a streamable accumulator (19.8.9 sweep rule of accumulator-after: the phase of the enclosing rule).
internal sealed partial class InstructionAnalyzer
{
    /// <summary>The phase of the xsl:accumulator-rule being analysed (None outside one); read by the accumulator-after call site facts.</summary>
    private AccumulatorRulePhase _accumulatorRulePhase = AccumulatorRulePhase.None;

    /// <summary>
    /// The posture and sweep of the select or content of an accumulator rule (context posture striding, <paramref name="focus"/>), type-adjusted for the
    /// accumulator's <c>as</c> type when that makes it grounded. Unknown when it cannot be decided; a violation is only returned, not reported.
    /// </summary>
    public PostureSweep AccumulatorRuleValue(XElement rule, in Focus focus, Scope scope, SequenceType? asType, AccumulatorRulePhase phase)
    {
        var saved = _accumulatorRulePhase;
        _accumulatorRulePhase = phase;
        try
        {
            PostureSweep value;
            UType type;
            if (rule.Attribute("select") is { } sel)
            {
                var ast = ParseExpr(sel.Value, rule, scope);
                if (ast == null) return PostureSweep.Unknown;
                value = Exp(ast, rule, Usage.Absorption, focus).Value;
                var env = EnvAt(rule);
                StaticTypes.SetVariableType(env, Xslt.Transform.Accumulators.AccumulatorDefinition.ValueName, asType == null ? UType.Any : StaticTypes.OfSequenceType(asType));
                type = StaticTypes.Infer(ast, focus.ItemType, env);
            }
            else if (rule.Nodes().Any(n => n is XElement || n is XText t && t.Value.Trim().Length > 0))
            {
                var r = Constructor(rule.Nodes(), focus, scope, rule);
                value = r.Value;
                type = r.Type;
            }
            else return PostureSweep.GroundedMotionless;
            if (value.IsUnknown || value.IsViolation || value.IsGroundedMotionless) return value;
            if (asType == null) return value;
            var adjusted = TypeAdjust(value, asType, type);
            return adjusted.IsUnknown ? PostureSweep.Unknown : adjusted;
        }
        finally { _accumulatorRulePhase = saved; }
    }

    /// <summary>The value of an <c>initial-value</c> expression: evaluated with the document node as context (striding, document-node()).</summary>
    public PostureSweep AccumulatorInitialValue(XElement accumulator, Scope scope)
    {
        var ast = accumulator.Attribute("initial-value") is { } a ? ParseExpr(a.Value, accumulator, scope) : null;
        if (ast == null) return PostureSweep.Unknown;
        var saved = _accumulatorRulePhase;
        _accumulatorRulePhase = AccumulatorRulePhase.None;
        try { return Exp(ast, accumulator, Usage.Absorption, Focus.Striding(UType.Document), inSequenceConstructor: false).Value; }
        finally { _accumulatorRulePhase = saved; }
    }

    /// <summary>The <c>as</c> type of an element, or null.</summary>
    public SequenceType? DeclaredType(XElement el, Scope scope) => ParseType(el, "as", scope);
}
