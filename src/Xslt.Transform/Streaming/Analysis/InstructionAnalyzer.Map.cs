using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Streaming.Analysis;

// C1: xsl:map and xsl:map-entry (19.8.4, docs/streaming-analysis.md 1.6).
internal sealed partial class InstructionAnalyzer
{
    /// <summary>xsl:map-entry: key absorption, select navigation, content navigation.</summary>
    private InstructionResult MapEntry(XElement e, in Focus focus, Scope scope)
    {
        var ops = new List<Operand>();
        AddAttr(ops, e, "key", Usage.Absorption, focus, scope);
        AddAttr(ops, e, "select", Usage.Navigation, focus, scope);
        if (Content(e, Usage.Navigation, focus, scope) is { } c) ops.Add(c);
        return InstructionResult.Of(Apply("si-map-entry", e, ops));
    }

    /// <summary>xsl:map: when the content is only xsl:map-entry (and xsl:fallback) the entries are evaluated independently (an implicit fork), otherwise the sequence constructor rules apply.</summary>
    private InstructionResult Map(XElement e, in Focus focus, Scope scope)
    {
        var kids = e.Elements().Where(k => k.Name != XsltNs.Xsl + "fallback").ToList();
        bool onlyEntries = !e.Nodes().OfType<XText>().Any(t => t.Value.Trim().Length > 0) && kids.All(k => k.Name == XsltNs.Xsl + "map-entry");
        if (!onlyEntries) return Body(e, focus, scope);
        var widest = Sweep.Motionless;
        bool unknown = false, violation = false;
        foreach (var k in kids)
        {
            var r = MapEntry(k, focus, scope.Enter(k));
            if (r.Value.IsUnknown) unknown = true;
            else if (r.Value.IsViolation) violation = true;
            else widest = SweepOps.Max(widest, r.Value.Sweep);
        }
        if (violation) return InstructionResult.Of(PostureSweep.NotStreamable);
        if (unknown) return InstructionResult.Unknown;
        return InstructionResult.Of(PostureSweep.Of(Posture.Grounded, widest));
    }
}
