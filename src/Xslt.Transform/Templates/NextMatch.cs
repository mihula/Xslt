using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;

namespace Xslt.Transform.Templates;

/// <summary>
/// <c>xsl:apply-imports</c> and <c>xsl:next-match</c>: both re-process the context node with the next template rule after the
/// current one. <c>apply-imports</c> only looks at rules imported by the stylesheet level of the current rule,
/// <c>next-match</c> at every rule ranked lower than the current one. Without a current template rule (inside xsl:for-each,
/// a global variable, or a template called as the initial template) both are XTDE0560.
/// </summary>
internal sealed class NextRuleInstruction(bool importsOnly, WithParam[] parameters) : Instruction
{
    public static Instruction CompileApplyImports(CompileContext cc, XElement el, Scope scope) => Compile(cc, el, scope, true);

    public static Instruction CompileNextMatch(CompileContext cc, XElement el, Scope scope) => Compile(cc, el, scope, false);

    private static Instruction Compile(CompileContext cc, XElement el, Scope scope, bool importsOnly)
    {
        var ps = new List<WithParam>();
        foreach (var child in el.Nodes())
        {
            if (child is XElement ce && ce.Name == XsltNs.Xsl + "with-param") ps.Add(WithParam.Compile(cc, ce, scope.Enter(ce)));
            else if (!importsOnly && child is XElement fe && fe.Name == XsltNs.Xsl + "fallback") { }   // allowed in xsl:next-match only
            else throw new XsltStaticException("XTSE0010", $"Only xsl:with-param is allowed in xsl:{el.Name.LocalName}");
        }
        ApplyTemplatesInstruction.CheckDuplicateParams(ps);
        return new NextRuleInstruction(importsOnly, ps.ToArray());
    }

    public override void Execute(ExecContext ctx, IResultSink output) =>
        TemplateExecution.ApplyNext(ctx, importsOnly, WithParam.EvaluateAll(parameters, ctx), output);
}
