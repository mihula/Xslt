using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Maps;

/// <summary>
/// <c>xsl:copy select="expr"</c> (XSLT 3.0 section 11.9.1): the selected item is copied instead of the context item, and the sequence constructor
/// runs with that item as the context item. An empty selection copies nothing; more than one item is XTTE3180. Without <c>select</c> the
/// instruction is the unchanged <see cref="CopyInstruction"/>.
/// </summary>
internal sealed class CopySelectInstruction(XPathExpression select, Instruction copy) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var copy = CopyInstruction.Compile(cc, el, scope);
        var select = cc.OptionalXPath(el, "select", scope);
        return select == null ? copy : new CopySelectInstruction(select, copy);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var items = select.Evaluate(ctx.Dc);
        if (items.Count == 0) return;
        if (items.Count > 1) throw new XsltDynamicException("XTTE3180", $"The select attribute of xsl:copy selected {items.Count} items; at most one is allowed");
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        try
        {
            dc.ContextItem = items[0]; dc.Position = 1; dc.Size = 1;
            holder.Value = items[0];
            // XSLT 3.0 11.9.1: the select changes the focus, so there is no current template rule inside (xsl:next-match is XTDE0560).
            copy.Execute(ctx.WithoutCurrentRule(), output);
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
    }
}
