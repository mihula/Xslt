using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Variables;

/// <summary>Computes the value of a variable, parameter default or with-param: select, else a temporary tree, else the empty string.</summary>
internal static class VariableValue
{
    public static ISequence Evaluate(ExecContext ctx, XPathExpression? select, SequenceConstructor? body)
    {
        if (select != null) return select.Evaluate(ctx.Dc);
        if (body == null || body.IsEmpty) return XsString.Of("");
        return body.BuildTree(ctx).Root;
    }

    /// <summary>Reads the name/select/content triple shared by xsl:variable, xsl:param and xsl:with-param. The <c>as</c> attribute is accepted but not enforced yet (WP-B2).</summary>
    public static (QName Name, XPathExpression? Select, SequenceConstructor? Body) Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var select = cc.OptionalXPath(el, "select", scope);
        SequenceConstructor? body = null;
        if (select != null)
        {
            if (el.Nodes().Any()) throw new XsltStaticException("XTSE0620", $"${name} has both a select attribute and content");
        }
        else if (el.Nodes().Any()) body = cc.Body(el, scope);
        return (name, select, body);
    }
}

/// <summary>A local <c>xsl:variable</c>: binds in the execution context for the following siblings.</summary>
internal sealed class VariableInstruction(QName name, XPathExpression? select, SequenceConstructor? body) : Instruction, IVariableBinding
{
    public QName VariableName { get; } = name;

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope)
    {
        var (name, select, body) = VariableValue.Compile(cc, el, scope);
        return new VariableInstruction(name, select, body);
    }

    public override void Execute(ExecContext ctx, IResultSink output) =>
        ctx.Bind(VariableName, VariableValue.Evaluate(ctx, select, body));
}

/// <summary>A template parameter declaration (<c>xsl:param</c> inside xsl:template).</summary>
internal sealed class ParamDeclaration(QName name, XPathExpression? select, SequenceConstructor? body, bool required)
{
    public QName Name { get; } = name;
    public XPathExpression? Select { get; } = select;
    public SequenceConstructor? Body { get; } = body;
    public bool Required { get; } = required;

    public static ParamDeclaration Compile(CompileContext cc, XElement el, Scope scope)
    {
        var (name, select, body) = VariableValue.Compile(cc, el, scope);
        if (CompileContext.YesNo(el, "tunnel", false))
            throw new XsltStaticException("XTSE0010", "Tunnel parameters are not implemented yet (WP-B2)");
        return new ParamDeclaration(name, select, body, CompileContext.YesNo(el, "required", false));
    }
}

/// <summary>A supplied parameter (<c>xsl:with-param</c>).</summary>
internal sealed class WithParam(QName name, XPathExpression? select, SequenceConstructor? body)
{
    public QName Name { get; } = name;

    public static WithParam Compile(CompileContext cc, XElement el, Scope scope)
    {
        var (name, select, body) = VariableValue.Compile(cc, el, scope);
        if (CompileContext.YesNo(el, "tunnel", false))
            throw new XsltStaticException("XTSE0010", "Tunnel parameters are not implemented yet (WP-B2)");
        return new WithParam(name, select, body);
    }

    private readonly XPathExpression? _select = select;
    private readonly SequenceConstructor? _body = body;

    public ISequence Evaluate(ExecContext ctx) => VariableValue.Evaluate(ctx, _select, _body);

    /// <summary>Evaluates all parameters into a dictionary, or null when there are none.</summary>
    public static Dictionary<QName, ISequence>? EvaluateAll(WithParam[] parameters, ExecContext ctx)
    {
        if (parameters.Length == 0) return null;
        var d = new Dictionary<QName, ISequence>();
        foreach (var p in parameters) d[p.Name] = p.Evaluate(ctx);
        return d;
    }
}

/// <summary>A global variable or parameter.</summary>
internal sealed class GlobalVariable(QName name, bool isParam, bool required, XPathExpression? select, SequenceConstructor? body, int precedence)
{
    public QName Name { get; } = name;
    public bool IsParam { get; } = isParam;
    public bool Required { get; } = required;
    public XPathExpression? Select { get; } = select;
    public SequenceConstructor? Body { get; } = body;
    public int Precedence { get; } = precedence;

    /// <summary>Handler for the top-level xsl:variable and xsl:param declarations.</summary>
    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        bool isParam = el.Name.LocalName == "param";
        var (name, select, body) = VariableValue.Compile(cc, el, scope);
        if (isParam && CompileContext.YesNo(el, "tunnel", false))
            throw new XsltStaticException("XTSE0010", "Tunnel parameters are not allowed on global parameters");
        bool required = isParam && CompileContext.YesNo(el, "required", false);
        cc.Globals.Add(new GlobalVariable(name, isParam, required, select, body, d.Precedence));
    }
}
