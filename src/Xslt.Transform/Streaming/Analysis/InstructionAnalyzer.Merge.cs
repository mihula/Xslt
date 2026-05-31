using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C3: xsl:merge (19.8.4, docs/streaming-analysis.md 1.6) and the guarantee of a streamable xsl:merge-source (15.4, 1.9).
internal sealed partial class InstructionAnalyzer
{
    private readonly HashSet<XElement> _merges = [];

    private static bool IsYes(XElement e, string attribute) => e.Attribute(attribute)?.Value.Trim() is "yes" or "true" or "1";

    /// <summary>
    /// xsl:merge: grounded, motionless iff every xsl:merge-source has for-each-item and for-each-source absent or grounded and motionless, and (one of them present
    /// or select grounded and motionless); otherwise roaming/free-ranging. A streamable merge source must in addition have no <c>sort-before-merge="yes"</c>
    /// and a select (evaluated per source document, streamed) that is striding or grounded, not crawling or climbing, and not free-ranging.
    /// The keys (snapshot) and the merge action are not constrained here.
    /// </summary>
    private InstructionResult Merge(XElement e, in Focus focus, Scope scope)
    {
        _merges.Add(e);
        bool notStreamable = false, unknown = false;
        foreach (var source in e.Elements(XsltNs.Xsl + "merge-source"))
        {
            var inner = scope.Enter(source);
            bool streamable = IsYes(source, "streamable");
            if (streamable && IsYes(source, "sort-before-merge"))
                Report("si-merge-source", source, "a streamable xsl:merge-source must not have sort-before-merge=\"yes\"");

            bool hasFor = false;
            foreach (var name in new[] { "for-each-item", "for-each-source" })
            {
                if (source.Attribute(name) == null) continue;
                hasFor = true;
                var v = Attr(source, name, Usage.Absorption, focus, inner)?.Value ?? PostureSweep.Unknown;
                if (v.IsUnknown) unknown = true;
                else if (!v.IsGroundedMotionless) notStreamable = true;
            }
            if (source.Attribute("select") == null) continue;
            if (!hasFor)
            {
                var v = Attr(source, "select", Usage.Absorption, focus, inner)?.Value ?? PostureSweep.Unknown;
                if (v.IsUnknown) unknown = true;
                else if (!v.IsGroundedMotionless) notStreamable = true;
                continue;
            }
            // With for-each-source the select is evaluated with a document node as the context item: streamed when the source is streamable.
            var selectFocus = streamable ? Focus.Striding(UType.Document) : new Focus(Posture.Grounded, UType.Document);
            int before = ViolationCount;
            var select = Attr(source, "select", Usage.Absorption, selectFocus, inner)?.Value ?? PostureSweep.Unknown;
            if (streamable && ViolationCount == before && !select.IsUnknown && (select.IsViolation || select.Posture is Posture.Crawling or Posture.Climbing))
                Report("si-merge-source", source, $"the select of a streamable xsl:merge-source must be striding or grounded, but is {select}");
        }
        if (notStreamable) return InstructionResult.Of(PostureSweep.NotStreamable);
        return unknown ? InstructionResult.Unknown : InstructionResult.Of(PostureSweep.GroundedMotionless);
    }
}
