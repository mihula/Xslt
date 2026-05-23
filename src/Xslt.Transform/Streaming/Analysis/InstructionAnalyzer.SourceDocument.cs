using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// xsl:source-document (19.8.4, 18.1): the minimal rule that the instruction rules need to be reached from the named templates and functions the
// bucket H tests put it in. Streamable: the body is analysed with context posture striding and item type document-node(), and must be grounded.
// The result is grounded with the sweep of the href value template. (C3 owns the rest: current-group/current-merge-group rules, accumulators.)
internal sealed partial class InstructionAnalyzer
{
    private readonly HashSet<XElement> _sourceDocuments = [];

    private InstructionResult SourceDocument(XElement e, in Focus focus, Scope scope)
    {
        _sourceDocuments.Add(e);
        bool streamable = e.Attribute("streamable")?.Value.Trim() is "yes" or "true" or "1";
        var ops = new List<Operand>();
        if (e.Attribute("href") is { } href) ops.AddRange(AvtOps(href.Value, e, focus, scope));

        var bodyFocus = streamable ? Focus.Striding(UType.Document) : new Focus(Posture.Grounded, UType.Document);
        int before = ViolationCount;
        var body = Body(e, bodyFocus, scope);
        if (streamable && !body.Value.IsUnknown && ViolationCount == before && !body.Value.IsGrounded)
            Report("si-source-document", e, $"the body of a streamable xsl:source-document must be grounded, but is {body.Value}");

        var href2 = Apply("si-source-document", e, ops);
        return InstructionResult.Of(href2.IsUnknown ? href2 : PostureSweep.Of(Posture.Grounded, href2.Sweep));
    }

    /// <summary>Analyses the xsl:source-document instructions that no template rule of a streamable mode contains (those in named templates, functions, variables, other modes), each independent of the context it sits in.</summary>
    public void AnalyzeStandaloneSourceDocuments(IEnumerable<XElement> declarations, Func<XElement, Scope> scopeAt)
    {
        foreach (var decl in declarations)
        {
            foreach (var sd in decl.Descendants(XsltNs.Xsl + "source-document").ToList())
            {
                if (_sourceDocuments.Contains(sd)) continue;
                try { Instruction(sd, Focus.Grounded, scopeAt(sd)); }
                catch (Exception) { /* accepted */ }
            }
        }
    }
}
