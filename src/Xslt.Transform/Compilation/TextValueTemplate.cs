using System.Text;
using System.Xml.Linq;
using Xslt.Transform.Runtime;
using Xslt.Transform.Output;
using Xslt.XPath.Evaluation;

namespace Xslt.Transform.Compilation;

/// <summary>
/// A text node under <c>expand-text="yes"</c> (XSLT 3.0 section 5.7.2): literal text with <c>{expression}</c> parts. Every expression is
/// evaluated like <c>xsl:value-of</c> with a single space as separator; <c>{{</c> and <c>}}</c> stand for the brackets, an empty
/// expression (also one made of comments only) is the empty string. Work package S1.
/// </summary>
internal sealed class TextValueTemplate(object[] parts, bool disableEscaping) : Instruction
{
    /// <summary>Compiles the text of a text node or of an <c>xsl:text</c> element that is in the scope of <c>expand-text="yes"</c>.</summary>
    public static Instruction Compile(CompileContext cc, string text, Scope scope, XElement el, bool disableEscaping)
    {
        var parts = new List<object>();
        var lit = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '{')
            {
                if (i + 1 < text.Length && text[i + 1] == '{') { lit.Append('{'); i += 2; continue; }
                int end = Avt.FindClose(text, i + 1, nested: true);
                if (end < 0) throw new XsltStaticException("XTSE0350", $"Unclosed '{{' in the text value template '{text}'");
                string expr = text[(i + 1)..end];
                if (!Avt.IsBlank(expr))
                {
                    if (lit.Length > 0) { parts.Add(lit.ToString()); lit.Clear(); }
                    parts.Add(cc.XPath(expr, scope, el));
                }
                i = end + 1;
            }
            else if (c == '}')
            {
                if (i + 1 < text.Length && text[i + 1] == '}') { lit.Append('}'); i += 2; continue; }
                throw new XsltStaticException("XTSE0370", $"Unmatched '}}' in the text value template '{text}'");
            }
            else { lit.Append(c); i++; }
        }
        if (lit.Length > 0) parts.Add(lit.ToString());
        if (parts.All(p => p is string)) return new Instructions.TextInstruction(string.Concat(parts), disableEscaping);
        return new TextValueTemplate(parts.ToArray(), disableEscaping);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        // One text node for the whole template: adjacent text nodes of a sequence constructor are merged.
        var sb = new StringBuilder();
        foreach (var p in parts)
            sb.Append(p is string lit ? lit : Util.JoinAtomized(((XPathExpression)p).Evaluate(ctx.Dc), " "));
        if (sb.Length == 0) return;
        if (disableEscaping) output.RawText(sb.ToString()); else output.Text(sb.ToString());
    }
}
