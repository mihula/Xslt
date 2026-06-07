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
        if (body.Value.IsUnknown) ctx.Log.Undecided(e); else ctx.Log.Analysed(e);
        if (streamable && !body.Value.IsUnknown && ViolationCount == before && !body.Value.IsGrounded)
            Report("si-source-document", e, $"the body of a streamable xsl:source-document must be grounded, but is {body.Value}");

        var href2 = Apply("si-source-document", e, ops);
        if (href2.IsUnknown) ctx.Log.Undecided(e);
        // 19.8.4 (1) and (2): current-group()/current-merge-group() in the body for a group/merge that encloses the instruction: roaming and free-ranging.
        // P6.4c: over a grounded group select (e.g. Order/copy-of()) the group holds no streamed node, so reading it inside the other document is fine (si-group-051, 062).
        if ((_groupSelect is not { IsGrounded: true } && UsesEnclosingGroup(e, "for-each-group", "current-group")) || UsesEnclosingGroup(e, "merge-action", "current-merge-group"))
            return InstructionResult.Of(PostureSweep.NotStreamable);
        return InstructionResult.Of(href2.IsUnknown ? href2 : PostureSweep.Of(Posture.Grounded, href2.Sweep));
    }

    /// <summary>True when the body of <paramref name="sd"/> calls <paramref name="function"/> outside of any nested <paramref name="container"/> while the instruction itself sits inside one (the nearest container of the call is then an ancestor of the instruction).</summary>
    private static bool UsesEnclosingGroup(XElement sd, string container, string function)
    {
        var containerName = XsltNs.Xsl + container;
        if (!sd.Ancestors().Any(a => a.Name == containerName)) return false;
        var call = new System.Text.RegularExpressions.Regex(@"(?<![\w.:-])" + function + @"\s*\(");
        bool Walk(XElement el)
        {
            foreach (var a in el.Attributes())
                if (!a.IsNamespaceDeclaration && call.IsMatch(a.Value)) return true;
            foreach (var n in el.Nodes())
            {
                if (n is XText t && call.IsMatch(t.Value)) return true;
                if (n is XElement c && c.Name != containerName && Walk(c)) return true;
            }
            return false;
        }
        foreach (var n in sd.Nodes())
        {
            if (n is XText t && call.IsMatch(t.Value)) return true;
            if (n is XElement c && c.Name != containerName && Walk(c)) return true;
        }
        return sd.Attributes().Any(a => !a.IsNamespaceDeclaration && a.Name.LocalName != "href" && call.IsMatch(a.Value));
    }

    /// <summary>Analyses the xsl:source-document instructions that no template rule of a streamable mode contains (those in named templates, functions, variables, other modes), each independent of the context it sits in.</summary>
    public void AnalyzeStandaloneSourceDocuments(IEnumerable<XElement> declarations, Func<XElement, Scope> scopeAt)
    {
        foreach (var decl in declarations)
        {
            foreach (var sd in decl.Descendants().Where(d => d.Name == XsltNs.Xsl + "source-document" || d.Name == XsltNs.Xsl + "merge").ToList())
            {
                if (_sourceDocuments.Contains(sd) || _merges.Contains(sd)) continue;
                try { Instruction(sd, Focus.Grounded, scopeAt(sd)); }
                catch (Exception) { ctx.Log.Undecided(sd); /* accepted at compile time */ }
            }
        }
    }
}
