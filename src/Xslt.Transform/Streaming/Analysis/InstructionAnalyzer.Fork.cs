using System.Xml.Linq;
using Xslt.Transform.Compilation;

namespace Xslt.Transform.Streaming.Analysis;

// C1: xsl:fork (19.8.4, docs/streaming-analysis.md 1.6).
internal sealed partial class InstructionAnalyzer
{
    private InstructionResult Fork(XElement e, in Focus focus, Scope scope)
    {
        var kids = e.Elements().Where(k => k.Name != XsltNs.Xsl + "fallback").ToList();
        if (kids.FirstOrDefault(k => k.Name == XsltNs.Xsl + "for-each-group") is { } group)
            return ForEachGroup(group, focus, scope.Enter(group), inFork: true);

        var widest = Sweep.Motionless;
        bool unknown = false, violation = false;
        foreach (var s in kids.Where(k => k.Name == XsltNs.Xsl + "sequence"))
        {
            var r = Instruction(s, focus, scope.Enter(s));
            if (r.Value.IsUnknown) { unknown = true; continue; }
            if (r.Value.IsViolation) { violation = true; continue; }
            if (!r.Value.IsGrounded)
            {
                Report("si-fork", s, $"an xsl:sequence branch of xsl:fork must be grounded, but is {r.Value}");
                violation = true;
                continue;
            }
            widest = SweepOps.Max(widest, r.Value.Sweep);
        }
        if (violation) return InstructionResult.Of(PostureSweep.NotStreamable);
        if (unknown) return InstructionResult.Unknown;
        return InstructionResult.Of(PostureSweep.Of(Posture.Grounded, widest));
    }
}
