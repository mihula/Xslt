using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Output;
using Xslt.Transform.Runtime;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Variables;

/// <summary>
/// The compiled name/select/content/as quadruple shared by xsl:variable, xsl:param and xsl:with-param. Its value is the result of
/// <c>select</c>, else (without <c>as</c>) a temporary tree built from the content or the empty string, else (with <c>as</c>) the
/// content evaluated as a sequence or the empty sequence; with <c>as</c> the value is converted to the declared type
/// (function conversion rules).
/// </summary>
internal sealed class VarDef(QName name, XPathExpression? select, SequenceConstructor? body, SeqType? type)
{
    public QName Name { get; } = name;
    public XPathExpression? Select { get; } = select;
    public SequenceConstructor? Body { get; } = body;
    public SeqType? Type { get; } = type;

    public ISequence Evaluate(ExecContext ctx, string errorCode)
    {
        ISequence value;
        if (Select != null) value = Select.Evaluate(ctx.Dc);
        else if (Body == null || Body.IsEmpty) value = Type != null ? Seq.Empty : XsString.Of("");
        else value = Type != null ? Body.Evaluate(ctx) : Body.BuildTree(ctx, preserve: true).Root;
        return Type == null ? value : Type.Convert(value, errorCode, $"The value of ${Name}");
    }

    /// <summary>
    /// The default value of a parameter that was not supplied. A default that cannot be converted to the declared type is XTTE0600; an
    /// absent default (no select, empty content) with a declared type that rejects the empty sequence makes the parameter required (XTDE0610).
    /// </summary>
    public ISequence EvaluateParamDefault(ExecContext ctx)
    {
        bool absent = Select == null && (Body == null || Body.IsEmpty);
        try { return Evaluate(ctx, VariableValue.ParameterDefaultError); }
        catch (XsltDynamicException e) when (absent && Type != null && e.ErrorCode == VariableValue.ParameterDefaultError)
        {
            throw new XsltDynamicException(ctx.Run.Model.ProcessorVersion == XsltProcessorVersion.Xslt20 ? "XTDE0610" : "XTDE0700", $"No value was supplied for the parameter ${Name}, and the empty sequence is not a valid default for its type");
        }
    }
}

/// <summary>Computes the value of a variable, parameter default or with-param.</summary>
internal static class VariableValue
{
    public const string VariableTypeError = "XTTE0570";
    public const string ParameterTypeError = "XTTE0590";
    public const string ParameterDefaultError = "XTTE0600";

    public static ISequence Evaluate(ExecContext ctx, XPathExpression? select, SequenceConstructor? body)
    {
        if (select != null) return select.Evaluate(ctx.Dc);
        if (body == null || body.IsEmpty) return XsString.Of("");
        return body.BuildTree(ctx, preserve: true).Root;
    }

    /// <summary>Reads the name/select/content/as quadruple shared by xsl:variable, xsl:param and xsl:with-param.</summary>
    public static VarDef Compile(CompileContext cc, XElement el, Scope scope)
    {
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        var select = cc.OptionalXPath(el, "select", scope);
        SequenceConstructor? body = null;
        if (select != null)
        {
            if (el.Nodes().Any()) throw new XsltStaticException("XTSE0620", $"${name} has both a select attribute and content");
        }
        else if (el.Nodes().Any()) body = cc.Body(el, scope);
        return new VarDef(name, select, body, CompileType(cc, el, scope));
    }

    /// <summary>The <c>as</c> attribute of <paramref name="el"/>, or null.</summary>
    public static SeqType? CompileType(CompileContext cc, XElement el, Scope scope)
    {
        var a = el.Attribute("as");
        return a == null ? null : SeqType.Compile(cc, a.Value, scope, Compat.IsBackwardsCompatible(el));
    }
}

/// <summary>A local <c>xsl:variable</c>: binds in the execution context for the following siblings.</summary>
internal sealed class VariableInstruction(VarDef def) : Instruction, IVariableBinding
{
    public QName VariableName { get; } = def.Name;

    public static Instruction Compile(CompileContext cc, XElement el, Scope scope) => new VariableInstruction(VariableValue.Compile(cc, el, scope));

    public override void Execute(ExecContext ctx, IResultSink output)
    {
        ISequence value;
        // A circular reference through a global variable only matters when the local variable is used: defer the error to the first use.
        try { value = def.Evaluate(ctx, VariableValue.VariableTypeError); }
        catch (XsltDynamicException e) when (e.ErrorCode == "XTDE0640") { value = new FailedValue(e); }
        ctx.Bind(VariableName, value);
    }
}

/// <summary>A variable value whose evaluation failed; the error is raised when the variable is used.</summary>
internal sealed class FailedValue(Exception error) : ISequence
{
    void ISequence.Seal() { }
    public int Count => throw error;
    public IItem this[int index] => throw error;
    public IEnumerator<IItem> GetEnumerator() => throw error;
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>A template parameter declaration (<c>xsl:param</c> inside xsl:template).</summary>
internal sealed class ParamDeclaration(VarDef def, bool required, bool tunnel)
{
    public QName Name { get; } = def.Name;
    public XPathExpression? Select { get; } = def.Select;
    public SequenceConstructor? Body { get; } = def.Body;
    public SeqType? Type { get; } = def.Type;
    public bool Required { get; } = required;
    public bool Tunnel { get; } = tunnel;

    public static ParamDeclaration Compile(CompileContext cc, XElement el, Scope scope)
    {
        var def = VariableValue.Compile(cc, el, scope);
        bool required = CompileContext.YesNo(el, "required", false);
        if (required && (def.Select != null || def.Body != null))
            throw new XsltStaticException("XTSE0010", $"The required parameter ${def.Name} must not have a default value");
        bool tunnel = CompileContext.YesNo(el, "tunnel", false);
        return new ParamDeclaration(def, required, tunnel);
    }

    /// <summary>The value of the parameter: the supplied one (converted to the declared type), else the default; a missing required one is XTDE0700.</summary>
    public ISequence Value(ExecContext ctx, ISequence? supplied)
    {
        if (supplied != null) return Type == null ? supplied : Type.Convert(supplied, VariableValue.ParameterTypeError, $"The value supplied for parameter ${Name}");
        if (Required) throw new XsltDynamicException("XTDE0700", $"No value supplied for the required parameter ${Name}");
        return def.EvaluateParamDefault(ctx);
    }
}

/// <summary>The parameters passed to a template: the ordinary ones as the dictionary itself, the tunnel ones in <see cref="Tunnel"/>.</summary>
internal sealed class PassedParams : Dictionary<QName, ISequence>
{
    public Dictionary<QName, ISequence>? Tunnel { get; set; }
}

/// <summary>
/// Parameter passing for template invocation. Tunnel parameters are a dynamically scoped set kept on <see cref="RunState.Tunnel"/>:
/// a template starts with the set of its caller plus the tunnel with-params of the invocation, and restores the caller's set when it
/// ends; stylesheet functions and global variables start with an empty set.
/// </summary>
internal static class ParamBinding
{
    /// <summary>Enters a template invocation and returns the caller's tunnel set, to be restored with <see cref="Leave"/>.</summary>
    public static Dictionary<QName, ISequence>? Enter(RunState run, Dictionary<QName, ISequence>? passed)
    {
        var saved = run.Tunnel;
        if (passed is PassedParams { Tunnel: { } added })
        {
            var merged = saved == null ? new Dictionary<QName, ISequence>() : new Dictionary<QName, ISequence>(saved);
            foreach (var (k, v) in added) merged[k] = v;
            run.Tunnel = merged;
        }
        return saved;
    }

    public static void Leave(RunState run, Dictionary<QName, ISequence>? saved) => run.Tunnel = saved;

    /// <summary>Binds the declared parameters of a template (after <see cref="Enter"/>) in <paramref name="ctx"/>.</summary>
    public static void Bind(ExecContext ctx, ParamDeclaration[] parameters, Dictionary<QName, ISequence>? passed)
    {
        foreach (var p in parameters)
        {
            ISequence? supplied = null;
            if (p.Tunnel) { if (ctx.Run.Tunnel != null && ctx.Run.Tunnel.TryGetValue(p.Name, out var tv)) supplied = tv; }
            else if (passed != null && passed.TryGetValue(p.Name, out var v)) supplied = v;
            ctx.Bind(p.Name, p.Value(ctx, supplied));
        }
    }
}

/// <summary>A supplied parameter (<c>xsl:with-param</c>).</summary>
internal sealed class WithParam
{
    private readonly VarDef _def;

    private WithParam(VarDef def, bool tunnel) { _def = def; Tunnel = tunnel; }

    public QName Name => _def.Name;
    public bool Tunnel { get; }

    public static WithParam Compile(CompileContext cc, XElement el, Scope scope) =>
        new(VariableValue.Compile(cc, el, scope), CompileContext.YesNo(el, "tunnel", false));

    public ISequence Evaluate(ExecContext ctx) => _def.Evaluate(ctx, VariableValue.ParameterTypeError);

    /// <summary>Evaluates all parameters into a dictionary (tunnel ones separately, see <see cref="PassedParams"/>), or null when there are none.</summary>
    public static Dictionary<QName, ISequence>? EvaluateAll(WithParam[] parameters, ExecContext ctx)
    {
        if (parameters.Length == 0) return null;
        var d = new PassedParams();
        foreach (var p in parameters)
        {
            var value = p.Evaluate(ctx);
            if (p.Tunnel) (d.Tunnel ??= [])[p.Name] = value;
            else d[p.Name] = value;
        }
        return d;
    }
}

/// <summary>A global variable or parameter.</summary>
internal sealed class GlobalVariable(VarDef def, bool isParam, bool required, int precedence)
{
    public QName Name { get; } = def.Name;
    public bool IsParam { get; } = isParam;
    public bool Required { get; } = required;
    public XPathExpression? Select { get; } = def.Select;
    public SequenceConstructor? Body { get; } = def.Body;
    public SeqType? Type { get; } = def.Type;
    public int Precedence { get; } = precedence;

    /// <summary>S6: the package that contains the declaration (null: the stylesheet has one package).</summary>
    public Packages.PackageHandle? Owner { get; set; }

    /// <summary>S6: the component that this declaration overrides (<c>$xsl:original</c> in its select refers to the value of that one).</summary>
    public GlobalVariable? Original { get; set; }

    /// <summary>S6: an abstract variable that no using package overrode; using its value is the dynamic error XTDE3052.</summary>
    public bool IsAbstract { get; set; }

    /// <summary>The value of a static variable or parameter (XSLT 3.0), computed when the stylesheet was loaded; null for an ordinary global.</summary>
    public ISequence? StaticValue { get; init; }

    /// <summary>The value of the variable (or of a parameter without a supplied value).</summary>
    public ISequence Evaluate(ExecContext ctx) => IsAbstract ? throw new XsltDynamicException("XTDE3052", $"The abstract variable ${Name} was used, but no package overrides it") : StaticValue ?? (IsParam ? def.EvaluateParamDefault(ctx) : def.Evaluate(ctx, VariableValue.VariableTypeError));

    /// <summary>A value supplied by the host for a global parameter, converted to the declared type.</summary>
    public ISequence Supplied(ISequence value) =>
        Type == null ? value : Type.Convert(value, VariableValue.ParameterTypeError, $"The value supplied for parameter ${Name}");

    /// <summary>Handler for the top-level xsl:variable and xsl:param declarations.</summary>
    public static void CompileDeclaration(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        bool isParam = el.Name.LocalName == "param";
        if (cc.StaticDecls.ByElement.TryGetValue(el, out var staticValue))
        {
            // XSLT 3.0 static declaration: its value was computed while the module loaded; it is an ordinary (constant) global at run time.
            cc.Globals.Add(new GlobalVariable(new VarDef(scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el), null, null, null), false, false, d.Precedence) { StaticValue = staticValue });
            return;
        }
        VarDef def;
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30)
        {
            // A global variable is out of scope within its own declaration, even where that could be evaluated without circularity.
            cc.GlobalUnderDeclaration = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
            try { def = VariableValue.Compile(cc, el, new Scope(cc, scope.Ns, scope.Vars)); }
            finally { cc.GlobalUnderDeclaration = null; }
        }
        else def = VariableValue.Compile(cc, el, scope);
        if (isParam && CompileContext.YesNo(el, "tunnel", false))
            throw new XsltStaticException("XTSE0020", "Tunnel parameters are not allowed on global parameters");
        bool required = isParam && CompileContext.YesNo(el, "required", false);
        if (required && (def.Select != null || def.Body != null))
            throw new XsltStaticException("XTSE0010", $"The required parameter ${def.Name} must not have a default value");
        cc.Globals.Add(new GlobalVariable(def, isParam, required, d.Precedence));
    }
}
