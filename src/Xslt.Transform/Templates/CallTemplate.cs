using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>A call site recorded at compile time and checked once all templates are known (XTSE0650, XTSE0680).</summary>
internal sealed record CallSite(QName Name, QName[] ParameterNames);

/// <summary><c>xsl:call-template</c>: runs a named template with the current focus.</summary>
internal sealed class CallTemplateInstruction(QName name, WithParam[] parameters) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var ps = new List<WithParam>();
        foreach (var child in el.Nodes())
        {
            if (child is XElement ce && ce.Name == XsltNs.Xsl + "with-param") ps.Add(WithParam.Compile(cc, ce, scope.Enter(ce)));
            else throw new XsltStaticException("XTSE0010", "Only xsl:with-param is allowed in xsl:call-template");
        }
        var names = ps.Where(p => !p.Tunnel).Select(p => p.Name).ToArray();
        var tunnelNames = ps.Where(p => p.Tunnel).Select(p => p.Name).ToArray();
        if (names.Distinct().Count() != names.Length || tunnelNames.Distinct().Count() != tunnelNames.Length) throw new XsltStaticException("XTSE0670", "Duplicate parameter name in xsl:call-template");
        cc.CallSites.Add(new CallSite(name, Variables.Compat.IsBackwardsCompatible(el) ? [] : names));
        return new CallTemplateInstruction(name, ps.ToArray());
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var rule = ctx.Run.Model.NamedTemplates[name];
        var passed = WithParam.EvaluateAll(parameters, ctx);
        rule.Invoke(ctx.Run, ctx.Dc.ContextItem, ctx.Dc.Position, ctx.Dc.Size, ctx.Mode, passed, output);
    }
}
