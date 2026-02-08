using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>Template rule selection and the built-in rules.</summary>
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
                var entry = FindRule(rules, node, ctx.Dc);
                if (entry != null) entry.Rule.Invoke(run, node, i + 1, n, mode, passed, output);
                else BuiltIn(ctx, node, mode, passed, output);
            }
        }
        finally { holder.Value = saved; }
    }

    private static RuleEntry? FindRule(RuleEntry[] rules, INode node, DynamicContext dc)
    {
        // Rules are sorted: higher precedence, then higher priority, then later in the stylesheet first.
        foreach (var r in rules)
            if (r.Pattern.Matches(node, dc)) return r;
        return null;
    }

    /// <summary>The built-in template rules (XSLT 2.0 section 6.6).</summary>
    private static void BuiltIn(ExecContext ctx, INode node, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output)
    {
        switch (node.Kind)
        {
            case NodeKind.Document:
            case NodeKind.Element:
                var b = new Seq.Builder();
                foreach (var c in node.Children) b.Add(c);
                Apply(ctx, b.ToSequence(), mode, passed, output); // the built-in rules pass their parameters on
                break;
            case NodeKind.Text:
            case NodeKind.Attribute:
            case NodeKind.Namespace:
                output.Text(node.StringValue);
                break;
        }
    }
}

/// <summary><c>xsl:apply-templates</c>.</summary>
internal sealed class ApplyTemplatesInstruction : Instruction
{
    private readonly XPathExpression? _select;
    private readonly QName? _mode;          // null = #current
    private readonly WithParam[] _params;
    private readonly Sorter? _sorter;

    private ApplyTemplatesInstruction(XPathExpression? select, QName? mode, WithParam[] parameters, Sorter? sorter)
    {
        _select = select; _mode = mode; _params = parameters; _sorter = sorter;
    }

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var select = cc.OptionalXPath(el, "select", scope);
        QName? mode = ModeNames.Default;
        string? modeAttr = CompileContext.Attr(el, "mode");
        if (modeAttr != null)
        {
            string m = modeAttr.Trim();
            mode = m switch
            {
                "#default" => ModeNames.Default,
                "#current" => null,
                _ => scope.ResolveQName(m, false, el, "XTSE0550"),
            };
        }
        var sorter = Sorter.Compile(cc, el, scope);
        var ps = new List<WithParam>();
        foreach (var child in el.Nodes())
        {
            if (child is XElement ce && ce.Name == XsltNs.Xsl + "with-param") ps.Add(WithParam.Compile(cc, ce, scope.Enter(ce)));
            else if (Sorter.IsSort(child)) { }
            else throw new XsltStaticException("XTSE0010", "Only xsl:sort and xsl:with-param are allowed in xsl:apply-templates");
        }
        return new ApplyTemplatesInstruction(select, mode, ps.ToArray(), sorter);
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        ISequence items;
        if (_select != null) items = _select.Evaluate(ctx.Dc);
        else
        {
            var item = ctx.Dc.ContextItem ?? throw new XsltDynamicException("XPDY0002", "xsl:apply-templates without select requires a context item");
            if (item is not INode node) throw new XsltDynamicException("XTTE0510", "xsl:apply-templates without select requires the context item to be a node");
            var b = new Seq.Builder();
            foreach (var c in node.Children) b.Add(c);
            items = b.ToSequence();
        }
        if (_sorter != null) items = _sorter.Sort(ctx, items);
        var passed = WithParam.EvaluateAll(_params, ctx);
        TemplateExecution.Apply(ctx, items, _mode ?? ctx.Mode, passed, output);
    }
}
