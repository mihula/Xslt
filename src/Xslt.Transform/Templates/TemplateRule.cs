using Xslt.Transform.Output;
using Xslt.Transform.Patterns;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>The names of the special modes.</summary>
internal static class ModeNames
{
    /// <summary>The unnamed (default) mode. '#' cannot occur in an NCName, so it never clashes with a user mode.</summary>
    public static readonly QName Default = new("", "#default");

    /// <summary>Maps the host's spelling of the unnamed mode (<c>#unnamed</c>, <c>#default</c>) to <see cref="Default"/>.</summary>
    public static QName Normalize(QName mode) => mode.Namespace.Length == 0 && mode.Local is "#unnamed" or "#default" ? Default : mode;
}

/// <summary>A compiled xsl:template: optional name, parameters and body. A rule with a match pattern is entered in the mode tables as one <see cref="RuleEntry"/> per pattern alternative.</summary>
internal sealed class TemplateRule(QName? name, ParamDeclaration[] parameters, SequenceConstructor body)
{
    public QName? Name { get; } = name;
    public ParamDeclaration[] Params { get; } = parameters;
    public SequenceConstructor Body { get; } = body;

    /// <summary>The declared result type (<c>as</c> on xsl:template), or null.</summary>
    public SeqType? ResultType { get; init; }

    /// <summary>XSLT 3.0 packages (S6): the named template is public or final, so it may be the initial template; set when the package's visibilities are resolved.</summary>
    public bool IsPublic { get; set; } = true;

    /// <summary>S6: the package that contains the declaration; its model and global variables are in force while the body runs (null: the stylesheet has one package).</summary>
    public Packages.PackageHandle? Owner { get; set; }

    /// <summary>S6: an abstract template that no using package overrode; calling it is the dynamic error XTDE3052.</summary>
    public bool IsAbstract { get; set; }

    /// <summary>XSLT 3.0 <c>xsl:context-item</c> (S1): the required type of the context item and whether one is required; null when absent.</summary>
    public Static.ContextItemDeclaration? ContextItem { get; init; }

    /// <summary>Runs the body with the given focus. Parameters not passed take their defaults; a missing required parameter is XTDE0700.</summary>
    public void Invoke(RunState run, IItem? focus, int position, int size, QName mode, Dictionary<QName, ISequence>? passed, IResultSink output, RuleEntry? matched = null)
    {
        RecursionGuard.Check();
        run.Budget?.Tick();
        if (IsAbstract) throw new XsltDynamicException("XTDE3052", $"The abstract template {Name} was called, but no package overrides it");
        using var inPackage = run.EnterPackage(Owner);
        if (ContextItem != null) focus = ContextItem.Apply(focus, "the template");
        var dc = run.RentFocusContext(focus, position, size);
        var ctx = new ExecContext(run, dc, mode, this, matched);
        var savedTunnel = ParamBinding.Enter(run, passed);
        // S9a: a template that declares xsl:context-item use="absent" runs without a focus, and with it without a current group and grouping key (si-fork-113).
        var groups = ContextItem is { Use: Static.ContextItemUse.Absent } ? Grouping.DynamicState.For(run) : null;
        var (savedGroup, savedKey) = groups == null ? default : (groups.CurrentGroup, groups.CurrentGroupingKey);
        if (groups != null) { groups.CurrentGroup = null; groups.CurrentGroupingKey = null; }
        run.Budget?.Enter();   // SEC12: MaxRecursionDepth (XSEC0002); left in the finally below
        try
        {
            ParamBinding.Bind(ctx, Params, passed);
            if (ResultType == null) { Body.Execute(ctx, output); return; }
            bool finalState = output is Serialization.IFinalResultSink or Output.BufferingSink { FinalOutputState: true } or Output.SequenceSink { FinalOutputState: true };
            var result = ResultType.Convert(finalState ? Body.EvaluateInFinalState(ctx) : Body.Evaluate(ctx), "XTTE0505", "The result of the template");
            foreach (var item in result) output.Item(item);
        }
        finally
        {
            run.Budget?.Leave();
            run.ReturnFocusContext(dc);
            ParamBinding.Leave(run, savedTunnel);
            if (groups != null) { groups.CurrentGroup = savedGroup; groups.CurrentGroupingKey = savedKey; }
        }
    }
}

/// <summary>
/// One match alternative of a template. <paramref name="importFloor"/> is the lowest import precedence of the modules imported by the
/// stylesheet level the template was declared in; <c>xsl:apply-imports</c> only considers rules in <c>[ImportFloor, Precedence)</c>.
/// </summary>
internal sealed class RuleEntry(Pattern pattern, double priority, int precedence, int order, TemplateRule rule, int importFloor = 0, int alternative = 0)
{
    public int ImportFloor { get; } = importFloor;
    /// <summary>Position of the union alternative among the alternatives of one template that have their own default priority (later ranks higher); 0 when the template has an explicit priority.</summary>
    public int Alternative { get; } = alternative;
    public Pattern Pattern { get; } = pattern;
    public double Priority { get; } = priority;
    public int Precedence { get; } = precedence;
    public int Order { get; } = order;
    public TemplateRule Rule { get; } = rule;
}
