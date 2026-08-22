using System.Xml.Linq;
using Xslt.Transform.Compilation;
using Xslt.Transform.Runtime;
using Xslt.Transform.Templates;
using Xslt.Transform.Variables;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;

namespace Xslt.Transform.Functions.User;

/// <summary>A compiled <c>xsl:function</c>.</summary>
internal sealed class UserFunction(QName name, QName[] parameterNames, SeqType?[] parameterTypes, SeqType? resultType, int precedence)
{
    public QName Name { get; } = name;
    public int Precedence { get; } = precedence;

    /// <summary>P6.2-A5: the declared parameter names, types (null: no <c>as</c>) and result type, for the streamability analysis.</summary>
    public QName[] ParameterNames { get; } = parameterNames;
    public SeqType?[] ParameterTypes { get; } = parameterTypes;
    public SeqType? ResultType { get; } = resultType;

    /// <summary>P6.2-A5: the <c>streamability</c> attribute as written (trimmed); "unclassified" when absent.</summary>
    public string Streamability { get; init; } = "unclassified";

    /// <summary>P6.2-A5: the <c>xsl:function</c> element (the streamability pass analyses its body).</summary>
    public XElement? Element { get; init; }
    public SequenceConstructor Body { get; set; } = SequenceConstructor.Empty;

    /// <summary>XSLT 3.0 (S1, declaration side): the function is <c>public</c> or <c>final</c> and so may be the initial function of a transformation.</summary>
    public bool IsPublic { get; set; }

    /// <summary>S6: the package that contains the declaration (null: the stylesheet has one package).</summary>
    public Packages.PackageHandle? Owner { get; set; }

    /// <summary>S6: an abstract function that no using package overrode; calling it is the dynamic error XTDE3052.</summary>
    public bool IsAbstract { get; set; }

    /// <summary>S9b: the declaration has visibility="abstract" (whether or not a using package overrode it).</summary>
    public bool DeclaredAbstract { get; init; }

    /// <summary>
    /// Calls the function: the arguments are converted to the declared parameter types (function conversion rules, XTTE0790), the body
    /// runs without a focus and without tunnel parameters, and the result is converted to the declared result type (XTTE0780).
    /// <paramref name="argumentError"/> replaces XTTE0790 for the initial function, whose arguments come from the host (XPTY0004).
    /// </summary>
    public ISequence Call(RunState run, ISequence[] args, string argumentError = "XTTE0790") =>
        Memoize ? Maps.FunctionMemo.Call(this, run, args, () => Invoke(run, args, argumentError)) : Invoke(run, args, argumentError);

    /// <summary>XSLT 3.0 (S4): cache="yes" or new-each-time="no": equal arguments give the same result within one transformation.</summary>
    public bool Memoize { get; init; }

    private ISequence Invoke(RunState run, ISequence[] args, string argumentError)
    {
        RecursionGuard.Check();
        run.Budget?.Tick();
        if (IsAbstract) throw new XsltDynamicException("XTDE3052", $"The abstract function {Name} was called, but no package overrides it");
        using var inPackage = run.EnterPackage(Owner);
        var dc = run.GlobalContext.WithFocus(null, 0, 0);
        var ctx = new ExecContext(run, dc, ModeNames.Default, null);
        for (int i = 0; i < ParameterNames.Length; i++)
        {
            var t = ParameterTypes[i];
            dc.SetVariable(ParameterNames[i], t == null ? args[i] : t.Convert(args[i], argumentError == "XTTE0790" && run.Model.ProcessorVersion == XsltProcessorVersion.Xslt30 ? "XPTY0004" : argumentError, $"Argument {i + 1} of {Name}()"));
        }
        run.Budget?.Enter();   // SEC12: MaxRecursionDepth; after the parameter conversions (which can throw), right before the try that leaves again
        var holder = run.Current;
        var savedCurrent = holder.Value;
        var savedTunnel = run.Tunnel;
        var savedGroups = run.RegexGroups.Match; // the captured substrings are empty inside a stylesheet function (XSLT 2.0 15.2)
        run.RegexGroups.Match = null;
        holder.Value = null;
        run.Tunnel = null;
        try
        {
            var result = Body.Evaluate(ctx);
            return ResultType == null ? result : ResultType.Convert(result, "XTTE0780", $"The result of {Name}()");
        }
        finally { run.Budget?.Leave(); holder.Value = savedCurrent; run.Tunnel = savedTunnel; run.RegexGroups.Match = savedGroups; }
    }
}

/// <summary>The winner among the declarations of one function name and arity (the one with the highest import precedence).</summary>
internal sealed class FunctionSlot
{
    public UserFunction? Winner { get; set; }

    /// <summary>S9b: the function that the current winner replaced through <c>xsl:override</c> (what a dynamic <c>function-lookup</c> in the overridden package finds).</summary>
    public UserFunction? Overridden { get; set; }

    /// <summary>EX3: every declaration said <c>override-extension-function="no"</c> and a host function has this name and arity, so the host function is what a call finds.</summary>
    public bool HostWins { get; set; }
}

/// <summary>Handling of the top-level <c>xsl:function</c> declaration.</summary>
internal static partial class UserFunctions
{
    private static readonly HashSet<string> ReservedNamespaces =
    [
        XsltNs.Uri, "http://www.w3.org/2005/xpath-functions", "http://www.w3.org/2001/XMLSchema", "http://www.w3.org/2001/XMLSchema-instance",
        "http://www.w3.org/2005/xpath-functions/math", "http://www.w3.org/XML/1998/namespace",
    ];

    private static (QName Name, XElement[] Params) Header(Scope scope, XElement el)
    {
        var name = scope.ResolveQName(CompileContext.RequiredAttr(el, "name"), false, el);
        if (name.Namespace.Length == 0) throw new XsltStaticException("XTSE0740", $"The name of a stylesheet function must have a prefix: '{name}'");
        if (ReservedNamespaces.Contains(name.Namespace)) throw new XsltStaticException("XTSE0080", $"The function name '{name}' is in a reserved namespace");
        var ps = new List<XElement>();
        foreach (var child in el.Nodes())
        {
            if (child is XElement pe && pe.Name == XsltNs.Xsl + "param") ps.Add(pe);
            else break;
        }
        return (name, ps.ToArray());
    }

    /// <summary>Pass 1: makes the function known to every expression of the stylesheet (name and arity), before any expression is compiled.</summary>
    public static void Predeclare(CompileContext cc, XElement el)
    {
        bool overrideLibrary = CompileContext.YesNo(el, "override", true); // validated (XTSE0020); stylesheet functions always override library functions of other namespaces
        if (el.Attribute("override-extension-function") != null) overrideLibrary = CompileContext.YesNo(el, "override-extension-function", true);
        var (name, ps) = Header(cc.RootScopeFor(el), el);
        var key = (name, ps.Length);
        if (cc.UserFunctions.TryGetValue(key, out var known))
        {
            // Declarations of one name and arity share a slot; the host function stays in force only when every one of them asks for that.
            if (overrideLibrary && known.HostWins) { known.HostWins = false; RegisterSlot(cc, name, ps.Length, known); }
            return;
        }
        var slot = new FunctionSlot();
        // EX3: override-extension-function="no" (or override="no"): a host extension function of the same name and arity wins and the declaration is not callable.
        if (!overrideLibrary && cc.Options.ActiveExtensionFunctions is { } ext && ext.Contains(name, ps.Length)) slot.HostWins = true;
        cc.UserFunctions[key] = slot;
        RegisterSlot(cc, name, ps.Length, slot);
    }

    /// <summary>Makes the function that <paramref name="slot"/> holds callable from the expressions of <paramref name="cc"/> (S6 also does this for the functions that a package acquires from a used package).</summary>
    internal static void RegisterSlot(CompileContext cc, QName name, int arity, FunctionSlot slot)
    {
        if (slot.HostWins) return;   // EX3: the host function keeps the name
        cc.Functions.Register(name, arity, (dc, args) =>
        {
            var fn = slot.Winner!;
            if (!dc.TryGetVariable(RunHolder.VariableName, out var h) || h is not RunHolder holder)
                throw new XsltDynamicException("XTDE0000", "A stylesheet function was called outside a transformation");
            return fn.Call(holder.Run, args);
        });
        RegisterLookup(cc, name, arity, slot);
    }

    /// <summary>Pass 2: compiles the declaration and registers it as the candidate for its name and arity.</summary>
    public static void Compile(CompileContext cc, Declaration d, Scope scope)
    {
        var el = d.Element;
        var (name, paramElements) = Header(scope, el);
        var names = new QName[paramElements.Length];
        var types = new SeqType?[paramElements.Length];
        var bodyScope = scope;
        for (int i = 0; i < paramElements.Length; i++)
        {
            var pe = paramElements[i];
            var inner = bodyScope.Enter(pe);
            if (pe.Attribute("select") != null || pe.Nodes().Any())
                throw new XsltStaticException("XTSE0760", "A parameter of a stylesheet function must not have a default value");
            names[i] = scope.ResolveQName(CompileContext.RequiredAttr(pe, "name"), false, pe);
            if (Array.IndexOf(names, names[i], 0, i) >= 0) throw new XsltStaticException("XTSE0580", $"Duplicate parameter name ${names[i]}");
            types[i] = VariableValue.CompileType(cc, pe, inner);
            bodyScope = bodyScope.WithVariable(names[i]);
        }
        var resultType = VariableValue.CompileType(cc, el, bodyScope);
        bool isPublic = el.Attribute("visibility")?.Value.Trim() is "public" or "final";   // S1: the declaration side; S6 gives it its package meaning
        var function = new UserFunction(name, names, types, resultType, d.Precedence) { IsPublic = isPublic, DeclaredAbstract = el.Attribute("visibility")?.Value.Trim() == "abstract", Memoize = Maps.FunctionMemo.IsRequested(cc, el), Element = el, Streamability = el.Attribute("streamability")?.Value.Trim() is { Length: > 0 } sa ? sa : "unclassified" };
        function.Body = cc.Body(el.Nodes().Skip(paramElements.Length), bodyScope);

        var slot = cc.UserFunctions[(name, names.Length)];
        if (slot.Winner is { } existing)
        {
            if (existing.Precedence == d.Precedence)
                throw new XsltStaticException("XTSE0770", $"Duplicate stylesheet function {name}#{names.Length}");
            if (existing.Precedence > d.Precedence) return;
        }
        slot.Winner = function;
        if (cc.Options.ProcessorVersion == XsltProcessorVersion.Xslt30 && !slot.HostWins) Maps.FunctionSignatures.Register(cc, name, types, resultType);
    }
}
