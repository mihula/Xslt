using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Sorting;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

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
        bool v30 = cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30;
        QName? mode = v30 ? Modes.ModeSyntax.DefaultModeOf(el) : ModeNames.Default;
        string? modeAttr = CompileContext.Attr(el, "mode");
        if (modeAttr != null)
        {
            string m = modeAttr.Trim();
            mode = m switch
            {
                "#default" => v30 ? Modes.ModeSyntax.DefaultModeOf(el) : ModeNames.Default,
                "#unnamed" when v30 => ModeNames.Default,
                "#current" => null,
                _ => ModeQName(scope, m, el, v30),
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
        CheckDuplicateParams(ps);
        return new ApplyTemplatesInstruction(select, mode, ps.ToArray(), sorter);
    }

    private static QName ModeQName(Scope scope, string lexical, XElement el, bool v30)
    {
        var q = v30 ? Modes.ModeSyntax.ResolveEQName(lexical, scope, "XTSE0020") : scope.ResolveQName(lexical, false, el);
        ReservedNames.Check(q, "mode name");
        return q;
    }

    /// <summary>Two xsl:with-param children with the same name are XTSE0670.</summary>
    internal static void CheckDuplicateParams(List<WithParam> ps)
    {
        var seen = new HashSet<QName>();
        foreach (var p in ps)
            if (!seen.Add(p.Name)) throw new XsltStaticException("XTSE0670", $"Duplicate xsl:with-param '{p.Name}'");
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
