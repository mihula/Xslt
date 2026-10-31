using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Functions.Formatting;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>
/// A library module compiled on its own (package XQ8, <see cref="XQueryCompiler.CompileLibrary"/>): the compile step of <c>fn:load-xquery-module</c>. Immutable and reusable;
/// every <see cref="Load(DynamicContext, IItem, IReadOnlyDictionary{QName, ISequence})"/> creates an independent instance with its own variable values.
/// </summary>
public sealed class XQueryLibrary
{
    private readonly QueryModule _module;
    private readonly ModuleProgram _program;
    private readonly XQueryModuleHost _host;

    internal XQueryLibrary(QueryModule module, ModuleProgram program, XQueryModuleHost host) { _module = module; _program = program; _host = host; }

    /// <summary>The target namespace of the module.</summary>
    public string TargetNamespace => _module.TargetNamespace!;

    /// <summary>The external variables the module and the modules it imports declare (name and declared type, null when untyped); values for them can be supplied to <c>Load</c>.</summary>
    internal IReadOnlyList<(QName Name, SequenceType? Type, bool HasDefault)> ExternalVariables =>
        _program.Modules.SelectMany(m => m.Variables.Values).Where(v => v.External).Select(v => (v.Name, v.Type, v.Value != null)).ToArray();

    /// <summary>
    /// Instantiates the module (F&amp;O 3.1 section 14.7.2): checks the supplied context item and variable values against the declared types (FOQM0005), initializes every global
    /// variable of the module (a dynamic error of an initializer is returned as is) and returns the map <c>{"variables": map(xs:QName, item()*), "functions": map(xs:QName, map(xs:integer, function(*)))}</c>
    /// of the module's public variables and functions. Private declarations and those of imported modules are not included. The functions keep the instance alive: they see its variable values.
    /// </summary>
    /// <param name="context">The calling context (its resolvers, security state and budget are inherited by the module).</param>
    /// <param name="contextItem">The context item for the initializers of the variables, or null.</param>
    /// <param name="variables">Values of external variables by name; names that are not declared external variables are ignored.</param>
    public XdmMap Load(DynamicContext context, IItem? contextItem = null, IReadOnlyDictionary<QName, ISequence>? variables = null) =>
        Load(context, contextItem, variables, null, null);

    /// <summary>
    /// True when module code running in <paramref name="c"/> must be put under the roots of the load: the context has no state, or only the state of an XSLT run (since LIM4a every copy of a run
    /// sees it, and that state derives the roots of a read from the static base URI, which the module's author controls). A state a host set, or a rooted one, is kept.
    /// </summary>
    private static bool NeedsRoots(DynamicContext c) => c.SecurityState is null or { XsltRun: true } or { Implicit: true };

    /// <param name="context">The dynamic context of the calling expression.</param>
    /// <param name="contextItem">The context item for the module's variable initializers, or null.</param>
    /// <param name="variables">External variable values by name, or null.</param>
    /// <param name="policy">The policy of the load (the caller's, narrowed); a context without a security state gets it.</param>
    /// <param name="roots">The roots of the load (those of the caller); the module's own base URI is not one of them.</param>
    internal XdmMap Load(DynamicContext context, IItem? contextItem, IReadOnlyDictionary<QName, ISequence>? variables, XPath.Security.SecurityPolicy? policy, XPath.Security.AccessScope? roots)
    {
        ArgumentNullException.ThrowIfNull(context);
        var module = _module;

        // FOQM0005: a supplied value that does not match the declared type (function conversion rules apply, as for the external variables of a query).
        var supplied = new DynamicContext();
        if (variables != null)
            foreach (var m in _program.Modules)
                foreach (var v in m.Variables.Values)
                {
                    if (!v.External || !variables.TryGetValue(v.Name, out var value)) continue;
                    supplied.SetVariable(v.Name, value);
                    if (v.Type == null) continue;
                    try
                    {
                        if (!QueryModule.Matches(value, v.Type, v.Static) && !QueryModule.Matches(Coercion.Coerce(value, v.Type, context, $"the external variable ${v.Name}"), v.Type, v.Static))
                            throw new XPathDynamicException("XPTY0004", "no match");
                    }
                    catch (XPathDynamicException e) when (!XPath.Security.SecurityErrorCodes.IsSecurityCode(e.ErrorCode))
                    {
                        throw new XPathDynamicException("FOQM0005", $"fn:load-xquery-module: the value of the variable ${v.Name} does not match its declared type: {e.Message}");
                    }
                }
        if (contextItem != null)
            foreach (var m in _program.Modules)
                if (m.ContextItem?.Type is { } type && !QueryModule.Matches(contextItem, type, m.Static))
                    throw new XPathDynamicException("FOQM0005", $"fn:load-xquery-module: the context item does not match the type of the context item declaration of the module '{m.TargetNamespace}'");

        var run = new QueryRun(_program, supplied);
        run.SetFocus(contextItem);
        var root = context.ForBody(module.Static, [], []);
        root.GlobalVariables = run.Resolve;
        if (policy != null && NeedsRoots(root)) root.SetRootedSecurity(policy, null, roots);

        // Every variable of the module is initialized now: errors surface at load time, and the values are those of this instance.
        var publicVariables = new List<(GlobalVariable Variable, ISequence Value)>();
        IDisposable? formats = module.DecimalFormats.Count > 0 ? DecimalFormatScope.Use(module.DecimalFormats) : null;
        try
        {
            foreach (var v in module.Variables.Values)
            {
                var value = run.ResolveVariable(v, root);
                if (!v.IsPrivate) publicVariables.Add((v, value));
            }
        }
        finally { formats?.Dispose(); }

        var variableMap = XdmMap.Empty;
        foreach (var (v, value) in publicVariables) variableMap = variableMap.Put(XsQName.Of(v.Name), value);

        var byName = new Dictionary<QName, XdmMap>();
        var order = new List<QName>();
        foreach (var f in module.Functions)
        {
            if (f.IsPrivate) continue;
            var fn = f;
            var item = new UserFunctionItem(f.Name, f.Signature, (args, ctx) =>
            {
                var c = ctx.CloneWithStatic(fn.Static);
                c.GlobalVariables = run.Resolve;
                if (policy != null && NeedsRoots(c)) c.SetRootedSecurity(policy, null, roots);
                IDisposable? scope = module.DecimalFormats.Count > 0 ? DecimalFormatScope.Use(module.DecimalFormats) : null;
                try { return fn.Invoke(c, args); }
                finally { scope?.Dispose(); }
            });
            if (!byName.TryGetValue(f.Name, out var arities)) { arities = XdmMap.Empty; order.Add(f.Name); }
            byName[f.Name] = arities.Put(XsInteger.Of(f.Params.Length), item);
        }
        var functionMap = XdmMap.Empty;
        foreach (var name in order) functionMap = functionMap.Put(XsQName.Of(name), byName[name]);

        return XdmMap.Empty.Put(XsString.Of("variables"), variableMap).Put(XsString.Of("functions"), functionMap);
    }
}
