using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Streaming.Analysis;

// C1: xsl:try / xsl:catch (19.8.4, docs/streaming-analysis.md 1.6): select/content transmission, the catch children one choice group.
internal sealed partial class InstructionAnalyzer
{
    private static readonly string[] ErrVariables = ["code", "description", "value", "module", "line-number", "column-number", "additional"];

    private InstructionResult Try(XElement e, in Focus focus, Scope scope)
    {
        var ops = new List<Operand>();
        var type = UType.None;
        if (Attr(e, "select", Usage.Transmission, focus, scope) is { } s) { ops.Add(s); type = UType.Any; }
        var content = e.Nodes().Where(n => n is not XElement c || c.Name != XsltNs.Xsl + "catch").ToList();
        if (content.OfType<XElement>().Any())
        {
            var r = Constructor(content, focus, scope, e);
            ops.Add(new Operand(r.Value, Usage.Transmission, !r.Type.CannotHaveChildren()));
            type |= r.Type;
        }
        foreach (var c in e.Elements(XsltNs.Xsl + "catch"))
        {
            var inner = scope.Enter(c);
            foreach (var v in ErrVariables) inner = inner.WithVariable(new QName(Err.NamespaceName, v, "err"));
            if (Attr(c, "select", Usage.Transmission, focus, inner, false, 1) is { } cs) { ops.Add(cs); type = UType.Any; }
            if (HasContent(c))
            {
                var r = Constructor(c.Nodes(), focus, inner, c);
                ops.Add(new Operand(r.Value, Usage.Transmission, !r.Type.CannotHaveChildren(), false, 1));
                type |= r.Type;
            }
        }
        return new InstructionResult(Apply("si-try", e, ops), ops.Count == 0 ? UType.None : type);
    }
}
