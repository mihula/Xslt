using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>Template rule selection, conflict resolution and the built-in rules.</summary>
internal static class TemplateExecution
{
    /// <summary>Applies the templates of <paramref name="mode"/> to each node of <paramref name="nodes"/> (focus: the node, its position and the count).</summary>
    public static void Apply(ExecContext ctx, ISequence nodes, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        var run = ctx.Run;
        var rules = run.Model.RulesFor(mode);
        var holder = run.Current;
        var saved = holder.Value;
        int n = nodes.Count;
        try
        {
            for (int i = 0; i < n; i++)
            {
                var item = nodes[i];
                if (item is not INode node)
                    throw new XsltDynamicException("XTTE0520", "xsl:apply-templates selected an item that is not a node");
                holder.Value = item;
                var entry = Select(run, rules.Candidates(node), node, null, int.MinValue, int.MaxValue);
                if (entry != null) entry.Rule.Invoke(run, node, i + 1, n, mode, passed, output, entry);
                else BuiltIn(ctx, node, mode, passed, output);
            }
        }
        finally { holder.Value = saved; }
    }

    /// <summary>
    /// <c>xsl:apply-imports</c> (<paramref name="importsOnly"/>) and <c>xsl:next-match</c>: chooses the next template rule for the context node
    /// after the current template rule, or the built-in rule when there is none.
    /// </summary>
    public static void ApplyNext(ExecContext ctx, bool importsOnly, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        var current = ctx.Matched ?? throw new XsltDynamicException("XTDE0560",
            $"xsl:{(importsOnly ? "apply-imports" : "next-match")} was evaluated while no template rule is current");
        var run = ctx.Run;
        if (ctx.Dc.ContextItem is not INode node)
            throw new XsltDynamicException("XTDE0560", "xsl:apply-imports/xsl:next-match requires a node as context item");
        var rules = run.Model.RulesFor(ctx.Mode);
        var entry = importsOnly
            ? Select(run, rules.Candidates(node), node, current, current.ImportFloor, current.Precedence)
            : Select(run, rules.Candidates(node), node, current, int.MinValue, int.MaxValue);
        if (entry != null) entry.Rule.Invoke(run, node, ctx.Dc.Position, ctx.Dc.Size, ctx.Mode, passed, output, entry);
        else BuiltIn(ctx, node, ctx.Mode, passed, output);
    }

    /// <summary>
    /// Conflict resolution (XSLT 2.0 section 6.4): the candidates are sorted best first (import precedence, then priority, then later
    /// declaration), so the first match wins. Two different matching rules of equal precedence and priority are XTRE0540 when the
    /// stylesheet is compiled with <see cref="MultipleMatchPolicy.Fail"/>; otherwise the later one is used (the recovery the
    /// specification allows).
    /// </summary>
    private static RuleEntry? Select(RunState run, RuleEntry[] candidates, INode node, RuleEntry? after, int minPrecedence, int maxPrecedence)
    {
        int start = 0;
        if (after != null)
        {
            // Rules of equal rank (alternatives of one union pattern with the same priority) count as the current rule.
            while (start < candidates.Length && !RankedBelow(candidates[start], after)) start++;
        }
        var gc = run.GlobalContext;
        RuleEntry? best = null;
        for (int i = start; i < candidates.Length; i++)
        {
            var e = candidates[i];
            if (best != null)
            {
                if (e.Precedence != best.Precedence || e.Priority != best.Priority) break;
                if (!ReferenceEquals(e.Rule, best.Rule) && e.Pattern.Matches(node, gc))
                    throw new XsltDynamicException("XTRE0540", "Ambiguous rule match: two template rules of equal import precedence and priority match the same node");
                continue;
            }
            if (e.Precedence < minPrecedence || e.Precedence >= maxPrecedence) continue;
            if (!e.Pattern.Matches(node, gc)) continue;
            best = e;
            if (!run.Model.FailOnMultipleMatch) break;
        }
        return best;
    }

    private static bool RankedBelow(RuleEntry e, RuleEntry than) =>
        e.Precedence != than.Precedence ? e.Precedence < than.Precedence
        : e.Priority != than.Priority ? e.Priority < than.Priority
        : e.Order != than.Order ? e.Order < than.Order
        : e.Alternative < than.Alternative;

    /// <summary>The built-in template rules (XSLT 2.0 section 6.6) of the mode; parameters received are passed on to the children.</summary>
    private static void BuiltIn(ExecContext ctx, INode node, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        switch (node.Kind)
        {
            case NodeKind.Document:
            case NodeKind.Element:
                var b = new Seq.Builder();
                foreach (var c in node.Children) b.Add(c);
                Apply(ctx, b.ToSequence(), mode, passed, output);
                break;
            case NodeKind.Text:
            case NodeKind.Attribute:
            case NodeKind.Namespace:
                output.Text(node.StringValue);
                break;
        }
    }
}
