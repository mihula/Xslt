using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>An XPath function implementation. Arguments are already evaluated (not yet converted to the declared parameter types).</summary>
public delegate ISequence XPathFunction(DynamicContext context, ISequence[] args);

/// <summary>Function registry keyed by (expanded QName, arity).</summary>
public sealed class FunctionLibrary
{
    public const string FnNamespace = StaticNamespaces.XPathFunctionsNamespace;
    public const string XsNamespace = AtomicTypes.XsNamespace;

    private readonly Dictionary<(QName, int), XPathFunction> _fixed = [];
    private readonly Dictionary<QName, (int Min, XPathFunction Fn)> _variadic = [];

    private static readonly Lazy<FunctionLibrary> DefaultInstance = new(CreateDefault);

    /// <summary>Shared library with the XPath 2.0 core functions and xs: constructors. Treat as read-only.</summary>
    public static FunctionLibrary Default => DefaultInstance.Value;

    public static FunctionLibrary CreateDefault()
    {
        var l = new FunctionLibrary();
        CoreFunctions.Register(l);
        StringFunctions.Register(l);
        ConstructorFunctions.Register(l);
        DateTimeFunctions.Register(l);
        QNameUriFunctions.Register(l);
        return l;
    }

    /// <summary>Registers a function for exactly one arity.</summary>
    public FunctionLibrary Register(QName name, int arity, XPathFunction fn)
    {
        _fixed[(name, arity)] = fn;
        return this;
    }

    /// <summary>Registers a function for arities minArgs..maxArgs (maxArgs &lt; 0 = unbounded).</summary>
    public FunctionLibrary Register(QName name, int minArgs, int maxArgs, XPathFunction fn)
    {
        if (maxArgs < 0) _variadic[name] = (minArgs, fn);
        else for (int a = minArgs; a <= maxArgs; a++) _fixed[(name, a)] = fn;
        return this;
    }

    /// <summary>Registers an fn: function.</summary>
    public FunctionLibrary RegisterFn(string local, int minArgs, int maxArgs, XPathFunction fn) =>
        Register(new QName(FnNamespace, local), minArgs, maxArgs, fn);

    /// <summary>Independent copy of this registry (registrations on the copy do not affect the original).</summary>
    public FunctionLibrary Clone()
    {
        var c = new FunctionLibrary();
        foreach (var kv in _fixed) c._fixed[kv.Key] = kv.Value;
        foreach (var kv in _variadic) c._variadic[kv.Key] = kv.Value;
        return c;
    }

    public bool TryGet(QName name, int arity, out XPathFunction fn)
    {
        if (_fixed.TryGetValue((name, arity), out fn!)) return true;
        if (_variadic.TryGetValue(name, out var v) && arity >= v.Min) { fn = v.Fn; return true; }
        fn = null!;
        return false;
    }
}
