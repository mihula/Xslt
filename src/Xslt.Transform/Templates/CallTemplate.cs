using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.Transform.Variables;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Templates;

/// <summary>Namespaces that user-defined names (templates, modes) must not use (XTSE0080).</summary>
internal static class ReservedNames
{
    private static readonly HashSet<string> Namespaces =
    [
        "http://www.w3.org/1999/XSL/Transform", "http://www.w3.org/2005/xpath-functions", "http://www.w3.org/2001/XMLSchema",
        "http://www.w3.org/2001/XMLSchema-instance", "http://www.w3.org/XML/1998/namespace",
    ];

    public static void Check(QName name, string what)
    {
        // xsl:initial-template is the one name in the XSLT namespace a template may have (the default initial template).
        if (what == "template name" && name.Namespace == "http://www.w3.org/1999/XSL/Transform" && name.Local == "initial-template") return;
        if (Namespaces.Contains(name.Namespace))
            throw new XsltStaticException("XTSE0080", $"The {what} '{name}' is in a reserved namespace");
    }
}

/// <summary>A call site recorded at compile time and checked once all templates are known (XTSE0650, XTSE0680).</summary>
internal sealed record CallSite(QName Name, QName[] ParameterNames, bool Lenient = false);

/// <summary><c>xsl:call-template</c>: runs a named template with the current focus.</summary>
internal sealed class CallTemplateInstruction(QName name, WithParam[] parameters) : Instruction
{
    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        ReservedNames.Check(name, "template name");
        var ps = new List<WithParam>();
        foreach (var child in el.Nodes())
        {
            if (child is XElement ce && ce.Name == XsltNs.Xsl + "with-param") ps.Add(WithParam.Compile(cc, ce, scope.Enter(ce)));
            else throw new XsltStaticException("XTSE0010", "Only xsl:with-param is allowed in xsl:call-template");
        }
        var names = ps.Where(p => !p.Tunnel).Select(p => p.Name).ToArray();
        var tunnelNames = ps.Where(p => p.Tunnel).Select(p => p.Name).ToArray();
        if (names.Distinct().Count() != names.Length || tunnelNames.Distinct().Count() != tunnelNames.Length) throw new XsltStaticException("XTSE0670", "Duplicate parameter name in xsl:call-template");
        cc.CallSites.Add(new CallSite(name, names, Variables.Compat.IsBackwardsCompatible(el)));
        return new CallTemplateInstruction(name, ps.ToArray());
    }

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        var rule = ctx.Run.Model.NamedTemplates[name];
        var passed = WithParam.EvaluateAll(parameters, ctx);
        // The current template rule and the current mode are not changed by xsl:call-template.
        rule.Invoke(ctx.Run, ctx.Dc.ContextItem, ctx.Dc.Position, ctx.Dc.Size, ctx.Mode, passed, output, ctx.Matched);
    }
}
