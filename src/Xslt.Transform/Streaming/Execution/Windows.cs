using System.Text;
using Xslt.Transform.Compilation;
using Xslt.Transform.Instructions;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;
using Xslt.XPath.Xdm.Streaming;

namespace Xslt.Transform.Streaming.Execution;

/// <summary>Shape 1: grounded-consuming instructions run directly on the cursor; no node reaches the evaluator, only strings and atomic values.</summary>
internal static class Consuming
{
    /// <summary><c>xsl:value-of select="P"</c>: the string values of the selected peers joined with a space, as the evaluator does for untyped nodes.</summary>
    public static void ValueOfPath(StreamScope scope, ValueOfInstruction instruction, PlanItem item, IResultSink output)
    {
        var sb = new StringBuilder();
        using (var cursor = scope.OpenCursor(windows: false))
        {
            var select = StreamSelect.FromPath(cursor, item.Path);
            bool first = true;
            while (select.MoveNext())
            {
                if (!first) sb.Append(item.Separator ?? " ");
                first = false;
                ReadValue(cursor, select, sb);
            }
        }
        if (instruction.DisableEscaping) output.RawText(sb.ToString()); else output.Text(sb.ToString());
    }

    /// <summary><c>xsl:value-of select="f(P)"</c>: counts nodes, or folds the values one at a time (memory does not grow with the document).</summary>
    public static void ValueOfAggregate(StreamScope scope, ValueOfInstruction instruction, PlanItem item, ExecContext ctx, IResultSink output)
    {
        string s = Util.JoinAtomized(Aggregate(scope, item, ctx), " ");
        if (instruction.DisableEscaping) output.RawText(s); else output.Text(s);
    }

    /// <summary><c>xsl:sequence select="f(P)"</c>: the aggregate value is the one item returned.</summary>
    public static void SequenceAggregate(StreamScope scope, PlanItem item, ExecContext ctx, IResultSink output)
    {
        foreach (var value in Aggregate(scope, item, ctx)) output.Item(value);
    }

    /// <summary>The aggregate over the cursor, then its wrapper functions (inner to outer) through the library.</summary>
    private static ISequence Aggregate(StreamScope scope, PlanItem item, ExecContext ctx)
    {
        var result = Fold(scope, item, ctx);
        if (item.Wrappers != null)
            foreach (var w in item.Wrappers)
                result = Functions.Defined.XsltFunctionSet.CallLibrary(ctx.Dc, w.Function, [result, .. w.ExtraArgs]);
        return result;
    }

    private static ISequence Fold(StreamScope scope, PlanItem item, ExecContext ctx)
    {
        var dc = ctx.Dc;
        ISequence result;
        using (var cursor = scope.OpenCursor(windows: false))
        {
            var select = StreamSelect.FromPath(cursor, item.Path);
            switch (item.Function)
            {
                case "count":
                {
                    long n = 0;
                    while (select.MoveNext()) n++;
                    result = XsInteger.Of(n);
                    break;
                }
                case "exists": result = XsBoolean.Of(select.MoveNext()); break;
                case "empty": result = XsBoolean.Of(!select.MoveNext()); break;
                default:
                {
                    // sum, avg, min, max: the values are untyped (xs:untypedAtomic) so the library function converts each to xs:double; folding pairwise
                    // with the same function gives the same sequential result without keeping the values.
                    string fold = item.Function == "avg" ? "sum" : item.Function!;
                    ISequence? acc = null;
                    long n = 0;
                    var sb = new StringBuilder();
                    while (select.MoveNext())
                    {
                        sb.Clear();
                        ReadValue(cursor, select, sb);
                        var value = XsUntypedAtomic.Of(sb.ToString());
                        acc = acc == null ? Functions.Defined.XsltFunctionSet.CallLibrary(dc, fold, value) : Functions.Defined.XsltFunctionSet.CallLibrary(dc, fold, Seq.Concat(acc, value));
                        n++;
                    }
                    if (n == 0) result = Functions.Defined.XsltFunctionSet.CallLibrary(dc, item.Function!, Seq.Empty);
                    else if (item.Function == "avg") result = XsDouble.Of(((XsDouble)acc![0]).Value / n);
                    else result = acc!;
                    break;
                }
            }
        }
        return result;
    }

    private static void ReadValue(StreamingCursor cursor, StreamSelect select, StringBuilder into)
    {
        var node = select.Current;
        if (node.Kind == NodeKind.Attribute) into.Append(node.StringValue);
        else cursor.ConsumeStringValueTo(into);
    }
}

/// <summary>Shapes 1 (copy-of) and 2 (for-each): each selected element becomes a bounded window, an ordinary tree the evaluator runs on; memory is the largest window.</summary>
internal static class Windows
{
    public static void CopyOf(StreamScope scope, CopyOfInstruction instruction, PlanItem item, ExecContext ctx, IResultSink output)
    {
        using var cursor = scope.OpenCursor(windows: true);
        var select = StreamSelect.FromPath(cursor, item.Path);
        while (select.MoveNext())
        {
            var window = cursor.MaterializeWindow(new StreamWindowOptions { WithAncestors = true });
            instruction.CopyItem(ctx, output, window.Element);
        }
    }

    /// <summary><c>xsl:sequence select="P"</c>: every selected child element (a window root) is returned as an item.</summary>
    public static void SequenceElements(StreamScope scope, PlanItem item, IResultSink output)
    {
        using var cursor = scope.OpenCursor(windows: true);
        var select = StreamSelect.FromPath(cursor, item.Path);
        while (select.MoveNext())
        {
            var window = cursor.MaterializeWindow(new StreamWindowOptions { WithAncestors = true });
            output.Item(window.Element);
        }
    }

    /// <summary>Shape 3: <c>xsl:apply-templates</c> over the selected child elements; each window root is handed to the rule selection of the mode (position counts the selected nodes, the size is unavailable).</summary>
    public static void ApplyTemplates(StreamScope scope, PlanItem item, ExecContext ctx, IResultSink output)
    {
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        var inner = ctx.WithoutCurrentRule();
        try
        {
            using var cursor = scope.OpenCursor(windows: true);
            var select = StreamSelect.FromPath(cursor, item.Path);
            int position = 0;
            while (select.MoveNext())
            {
                var window = cursor.MaterializeWindow(new StreamWindowOptions { WithAncestors = true });
                var element = window.Element;
                dc.ContextItem = element; dc.Position = ++position; dc.Size = 0;
                Templates.TemplateExecution.ApplyToWindowRoot(inner, element, position, item.Mode!.Value, output);
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
    }

    /// <summary>The loop of <see cref="ForEachInstruction.Execute"/> with the window element as the context item (position counts the selected nodes; the size is unavailable and the body is checked not to ask for it).</summary>
    public static void ForEach(StreamScope scope, ForEachInstruction instruction, PlanItem item, ExecContext ctx, IResultSink output)
    {
        var dc = ctx.Dc;
        var holder = ctx.Run.Current;
        var savedItem = dc.ContextItem; int savedPos = dc.Position, savedSize = dc.Size;
        var savedCurrent = holder.Value;
        var inner = ctx.WithoutCurrentRule();
        try
        {
            using var cursor = scope.OpenCursor(windows: true);
            var select = StreamSelect.FromPath(cursor, item.Path);
            int position = 0;
            while (select.MoveNext())
            {
                var window = cursor.MaterializeWindow(new StreamWindowOptions { WithAncestors = true });
                var element = window.Element;
                dc.ContextItem = element; dc.Position = ++position; dc.Size = 0;
                holder.Value = element;
                instruction.Body.Execute(inner, output);
            }
        }
        finally
        {
            dc.ContextItem = savedItem; dc.Position = savedPos; dc.Size = savedSize;
            holder.Value = savedCurrent;
        }
    }
}
