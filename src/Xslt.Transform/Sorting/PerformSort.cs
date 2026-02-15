using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Sorting;

/// <summary><c>xsl:perform-sort</c>: sorts the items of <c>select</c> (or of its sequence constructor) and returns them.</summary>
internal sealed class PerformSortInstruction(XPathExpression? select, SequenceConstructor? body, Sorter sorter) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        var sorter = Sorter.Compile(cc, el, scope) ?? throw new XsltStaticException("XTSE0010", "xsl:perform-sort requires at least one xsl:sort");
        var content = el.Nodes().Where(n => !Sorter.IsSort(n) && !IsFallback(n)).ToList();
        if (select != null && content.Count > 0)
            throw new XsltStaticException("XTSE1040", "xsl:perform-sort has both a select attribute and content other than xsl:sort");
        return new PerformSortInstruction(select, select == null ? cc.Body(content, scope) : null, sorter);
    }

    private static bool IsFallback(XNode n) => n is XElement e && e.Name == XsltNs.Xsl + "fallback";

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        ISequence items = select != null ? select.Evaluate(ctx.Dc) : body!.Evaluate(ctx);
        foreach (var item in sorter.Sort(ctx, items)) output.Item(item);
    }
}

/// <summary>An <c>xsl:sort</c> that reached the instruction compiler is not a child of an instruction that accepts sort keys.</summary>
internal static class SortInstruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) =>
        throw new XsltStaticException("XTSE0010", "xsl:sort is only allowed as a child of xsl:for-each, xsl:apply-templates, xsl:for-each-group and xsl:perform-sort");
}
