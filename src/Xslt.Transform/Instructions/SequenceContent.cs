using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;

namespace Xslt.Transform.Instructions;

/// <summary>
/// <c>xsl:sequence</c> without <c>select</c> (XSLT 3.0): the items produced by its sequence constructor, returned as they are.
/// With <c>select</c> the instruction is <see cref="SequenceInstruction"/>; the static rules (select or content, not both) are in the validator.
/// </summary>
internal sealed class SequenceContentInstruction(SequenceConstructor body) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        if (el.Attribute("select") != null) return SequenceInstruction.Compile(cc, el, scope);
        return new SequenceContentInstruction(cc.Body(el.Nodes().Where(n => !(n is XElement e && e.Name == XsltNs.Xsl + "fallback")), scope));
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        foreach (var item in body.Evaluate(ctx)) output.Item(item);
    }
}
