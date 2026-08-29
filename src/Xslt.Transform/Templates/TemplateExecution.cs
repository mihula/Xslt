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
        RecursionGuard.Check();
        var run = ctx.Run;
        var rules = run.Model.RulesFor(mode);
        bool v30 = run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30;
        var info = run.Model.ModeTable.Get(mode);
        bool failOnMultiple = run.Model.FailOnMultipleMatch || info.FailOnMultipleMatch;
        var holder = run.Current;
        var saved = holder.Value;
        int n = nodes.Count;
        var budget = run.Budget;
        bool typedCheck = info.TypedCheck;
        try
        {
            for (int i = 0; i < n; i++)
            {
                budget?.Tick();
                var item = nodes[i];
                if (item is not INode && !v30)
                    throw new XsltDynamicException("XTTE0520", "xsl:apply-templates selected an item that is not a node");
                holder.Value = item;
                if (info.TypedStrict && item is INode typedNode && !(run.Model.SchemaSet != null && (Atomics.IsTyped(typedNode) || typedNode.Kind is not (NodeKind.Element or NodeKind.Attribute))))   // SC8: with schemas an annotated element or attribute is typed
                    throw new XsltDynamicException("XTTE3100", "The mode is typed=\"strict\" but the node has no type annotation (this processor is not schema-aware)");
                if (typedCheck && item is INode checkedNode) CheckTypedMode(run, info, checkedNode);
                var entry = Select(run, rules.Candidates(item), item, null, int.MinValue, int.MaxValue, failOnMultiple, info.WarnOnMultipleMatch);
                if (entry != null) entry.Rule.Invoke(run, item, i + 1, n, mode, passed, output, entry);
                else BuiltIn(ctx, item, i + 1, n, mode, passed, output);
            }
        }
        finally { holder.Value = saved; }
    }

    /// <summary>SC11a: <c>typed="no"</c> rejects an annotated element or attribute (XTTE3110); <c>typed="lax"</c> of a schema-aware stylesheet rejects an unannotated one (XTTE3100).</summary>
    private static void CheckTypedMode(RunState run, Modes.ModeInfo info, INode node)
    {
        bool typed = Atomics.IsTyped(node);
        if (info.TypedNo && typed)
            throw new XsltDynamicException("XTTE3110", "The mode is typed=\"no\" but xsl:apply-templates selected an element or attribute with a type annotation");
        if (info.TypedLax && !typed && run.Model.SchemaAware && node.Kind is NodeKind.Element or NodeKind.Attribute)
            throw new XsltDynamicException("XTTE3100", "The mode is typed=\"lax\" but xsl:apply-templates selected an element or attribute without a type annotation");
    }

    /// <summary>
    /// T4: applies the templates of <paramref name="mode"/> to one node of a streamed selection, the root of a window: the focus is the node at
    /// <paramref name="position"/> with an unknown size (the plan builder refuses rules that ask for <c>last()</c>).
    /// </summary>
    internal static void ApplyToWindowRoot(ExecContext ctx, IItem item, int position, QName mode, IResultSink output)
    {
        RecursionGuard.Check();
        var run = ctx.Run;
        run.Budget?.Tick();
        var info = run.Model.ModeTable.Get(mode);
        bool failOnMultiple = run.Model.FailOnMultipleMatch || info.FailOnMultipleMatch;
        var holder = run.Current;
        var saved = holder.Value;
        try
        {
            holder.Value = item;
            var entry = Select(run, run.Model.RulesFor(mode).Candidates(item), item, null, int.MinValue, int.MaxValue, failOnMultiple, info.WarnOnMultipleMatch);
            if (entry != null) entry.Rule.Invoke(run, item, position, 0, mode, null, output, entry);
            else BuiltIn(ctx, item, position, 0, mode, null, output);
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
        var item = ctx.Dc.ContextItem;
        if (item is not INode && !(item != null && run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30))
            throw new XsltDynamicException("XTDE0560", "xsl:apply-imports/xsl:next-match requires a node as context item");
        var rules = run.Model.RulesFor(ctx.Mode);
        bool failOnMultiple = run.Model.FailOnMultipleMatch || run.Model.ModeTable.Get(ctx.Mode).FailOnMultipleMatch;
        bool warn = run.Model.ModeTable.Get(ctx.Mode).WarnOnMultipleMatch;
        var entry = importsOnly
            ? Select(run, rules.Candidates(item!), item!, current, current.ImportFloor, current.Precedence, failOnMultiple, warn)
            : Select(run, rules.Candidates(item!), item!, current, int.MinValue, int.MaxValue, failOnMultiple, warn);
        if (entry != null) entry.Rule.Invoke(run, item, ctx.Dc.Position, ctx.Dc.Size, ctx.Mode, passed, output, entry);
        else BuiltIn(ctx, item!, ctx.Dc.Position, ctx.Dc.Size, ctx.Mode, passed, output);
    }

    /// <summary>
    /// Conflict resolution (XSLT 2.0 section 6.4): the candidates are sorted best first (import precedence, then priority, then later
    /// declaration), so the first match wins. Two different matching rules of equal precedence and priority are XTRE0540 when the
    /// stylesheet is compiled with <see cref="MultipleMatchPolicy.Fail"/>; otherwise the later one is used (the recovery the
    /// specification allows).
    /// </summary>
    private static RuleEntry? Select(RunState run, RuleEntry[] candidates, IItem node, RuleEntry? after, int minPrecedence, int maxPrecedence, bool failOnMultiple, bool warnOnMultiple = false)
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
                {
                    if (!failOnMultiple) { run.Transformation.WarningHandler?.Invoke("Ambiguous rule match: several template rules of equal import precedence and priority match the same node"); break; }
                    throw new XsltDynamicException(run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? "XTDE0540" : "XTRE0540", "Ambiguous rule match: two template rules of equal import precedence and priority match the same node");
                }
                continue;
            }
            if (e.Precedence < minPrecedence || e.Precedence >= maxPrecedence) continue;
            if (!e.Pattern.Matches(node, gc)) continue;
            best = e;
            if (!failOnMultiple && !(warnOnMultiple && run.Transformation.WarningHandler != null)) break;
        }
        return best;
    }

    private static bool RankedBelow(RuleEntry e, RuleEntry than) =>
        e.Precedence != than.Precedence ? e.Precedence < than.Precedence
        : e.Priority != than.Priority ? e.Priority < than.Priority
        : e.Order != than.Order ? e.Order < than.Order
        : e.Alternative < than.Alternative;

    /// <summary>
    /// The built-in template rules of the mode (XSLT 2.0 section 6.6; XSLT 3.0 section 6.7, where <c>xsl:mode on-no-match</c> chooses the rule family);
    /// parameters received are passed on to the children. See <c>BuiltInRules.S2.cs</c> for the families other than text-only-copy.
    /// </summary>
    private static void BuiltIn(ExecContext ctx, IItem item, int position, int size, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        var info = ctx.Run.Model.ModeTable.Get(mode);
        if (info.WarnOnNoMatch) ctx.Run.Transformation.WarningHandler?.Invoke("No template rule matches the item (the mode has warning-on-no-match=\"yes\")");
        if (info.OnNoMatch != Modes.OnNoMatch.TextOnlyCopy || item is not INode)
        {
            BuiltInRules.Apply(ctx, item, position, size, mode, info, passed, output);
            return;
        }
        var node = (INode)item;
        switch (node.Kind)
        {
            case NodeKind.Document:
            case NodeKind.Element:
                var b = new Seq.Builder();
                foreach (var c in node.Children) b.Add(c);
                Apply(ctx, b.ToSequence(), mode, passed, output);
                break;
            case NodeKind.Namespace when ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30:
                break;   // XSLT 3.0 (6.7): the built-in rules of text-only-copy do not copy namespace nodes
            case NodeKind.Text:
            case NodeKind.Attribute:
            case NodeKind.Namespace:
                output.Text(node.StringValue);
                break;
        }
    }

    internal static void ApplyTo(ExecContext ctx, ISequence nodes, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output) =>
        Apply(ctx, nodes, mode, passed, output);
}
