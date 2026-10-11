using Xslt.XPath.Evaluation;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Functions;

/// <summary>An XPath function implementation. Arguments are already evaluated (not yet converted to the declared parameter types).</summary>
internal delegate ISequence XPathFunction(DynamicContext context, ISequence[] args);

/// <summary>Function registry keyed by (expanded QName, arity).</summary>
internal sealed class FunctionLibrary
{
    public const string FnNamespace = StaticNamespaces.XPathFunctionsNamespace;
    public const string XsNamespace = AtomicTypes.XsNamespace;

    private readonly Dictionary<(QName, int), XPathFunction> _fixed = [];
    private readonly Dictionary<QName, (int Min, XPathFunction Fn)> _variadic = [];
    private Dictionary<(QName, int), FunctionSignature>? _signatures;
    private Dictionary<(QName, int), Func<DynamicContext, XPathFunction?>>? _lookupOverrides;

    // Registrations made on a clone of a standard library (host functions such as XSLT's key()). They are replayed on top of
    // another version's standard library by WithVersion. Null on the standard libraries and on libraries built from scratch.
    private List<(QName Name, int Min, int Max, XPathFunction Fn)>? _custom;
    private bool _derivedFromStandard;
    private XPathLanguageVersion _baseVersion;

    private static readonly Lazy<FunctionLibrary> Lib20 = new(() => Build(XPathLanguageVersion.XPath20));
    private static readonly Lazy<FunctionLibrary> Lib30 = new(() => Build(XPathLanguageVersion.XPath30));
    private static readonly Lazy<FunctionLibrary> Lib31 = new(() => Build(XPathLanguageVersion.XPath31));

    /// <summary>The XPath 2.0 core functions and xs: constructors, byte for byte the pre-3.x table. Treat as read-only.</summary>
    public static FunctionLibrary Default20 => Lib20.Value;

    /// <summary>The XPath 3.1 library: the 2.0 table plus the modules of the later work packages. Treat as read-only.</summary>
    public static FunctionLibrary Default31 => Lib31.Value;

    /// <summary>Shared library with the XPath 2.0 core functions and xs: constructors (same as <see cref="Default20"/>). Treat as read-only.</summary>
    public static FunctionLibrary Default => Default20;

    /// <summary>The shared standard library of a language version (read-only; <see cref="Default20"/>, a 3.0 view, <see cref="Default31"/>).</summary>
    public static FunctionLibrary ForVersion(XPathLanguageVersion version) => version switch
    {
        XPathLanguageVersion.XPath20 => Lib20.Value,
        XPathLanguageVersion.XPath30 => Lib30.Value,
        XPathLanguageVersion.XPath31 or XPathLanguageVersion.XQuery31 => Lib31.Value,
        _ => throw new ArgumentOutOfRangeException(nameof(version), version, "unknown XPath language version"),
    };

    private XPathLanguageVersion? _standardVersion;

    private static FunctionLibrary Build(XPathLanguageVersion version)
    {
        var l = new FunctionLibrary();
        var registry = new FunctionRegistry(l, version);
        foreach (var m in version == XPathLanguageVersion.XPath20 ? FunctionModules.Core20 : FunctionModules.All) m.Register(registry);
        l._standardVersion = version;
        return l;
    }

    /// <summary>A fresh, modifiable copy of the XPath 2.0 library.</summary>
    public static FunctionLibrary CreateDefault() => Default20.Clone();

    /// <summary>
    /// This library for another language version: a standard library maps to the other version's standard library; a clone of one
    /// (plus host functions registered on it) is rebuilt on the other version's library with the host functions replayed.
    /// Any other library is returned unchanged.
    /// </summary>
    public FunctionLibrary WithVersion(XPathLanguageVersion version)
    {
        if (_standardVersion is { } sv) return sv == version ? this : ForVersion(version);
        if (!_derivedFromStandard || _baseVersion == version) return this;
        var c = ForVersion(version).Clone();
        if (_custom != null)
            foreach (var (name, min, max, fn) in _custom) c.Register(name, min, max, fn);
        return c;
    }

    /// <summary>Registers a function for exactly one arity.</summary>
    public FunctionLibrary Register(QName name, int arity, XPathFunction fn)
    {
        _fixed[(name, arity)] = fn;
        _custom?.Add((name, arity, arity, fn));
        return this;
    }

    /// <summary>Registers a function for arities minArgs..maxArgs (maxArgs &lt; 0 = unbounded).</summary>
    public FunctionLibrary Register(QName name, int minArgs, int maxArgs, XPathFunction fn)
    {
        _custom?.Add((name, minArgs, maxArgs, fn));
        if (maxArgs < 0) _variadic[name] = (minArgs, fn);
        else for (int a = minArgs; a <= maxArgs; a++) _fixed[(name, a)] = fn;
        return this;
    }

    /// <summary>Registers an fn: function.</summary>
    public FunctionLibrary RegisterFn(string local, int minArgs, int maxArgs, XPathFunction fn) =>
        Register(new QName(FnNamespace, local), minArgs, maxArgs, fn);

    /// <summary>
    /// Declares the parameter and result types of a registered function so that a function item made from it (<c>f#n</c>, <c>function-lookup</c>)
    /// answers type tests and coerces its arguments (work package X4 registers the F&amp;O signature table here).
    /// </summary>
    internal FunctionLibrary RegisterSignature(QName name, int arity, FunctionSignature signature)
    {
        (_signatures ??= [])[(name, arity)] = signature;
        return this;
    }

    /// <summary>The declared signature of a function, or false when none was registered (the function item is then untyped).</summary>
    internal bool TryGetSignature(QName name, int arity, out FunctionSignature signature)
    {
        if (_signatures != null && _signatures.TryGetValue((name, arity), out signature!)) return true;
        signature = null!;
        return false;
    }

    /// <summary>
    /// Replaces what <c>fn:function-lookup</c> (not a static call) finds for a name and arity: the chooser runs at lookup time and returns the
    /// function to use, or null when the lookup must find nothing (XSLT: a dynamic lookup does not see the overrides of a using package, nor <c>xsl:original</c>).
    /// </summary>
    public FunctionLibrary RegisterLookupOverride(QName name, int arity, Func<DynamicContext, XPathFunction?> chooser)
    {
        (_lookupOverrides ??= [])[(name, arity)] = chooser;
        return this;
    }

    /// <summary>The lookup override of a name and arity, if one was registered.</summary>
    public bool TryGetLookupOverride(QName name, int arity, out Func<DynamicContext, XPathFunction?> chooser)
    {
        if (_lookupOverrides != null && _lookupOverrides.TryGetValue((name, arity), out chooser!)) return true;
        chooser = null!;
        return false;
    }

    /// <summary>Independent copy of this registry (registrations on the copy do not affect the original).</summary>
    public FunctionLibrary Clone()
    {
        var c = new FunctionLibrary();
        if (_standardVersion is { } sv) { c._derivedFromStandard = true; c._baseVersion = sv; c._custom = []; }
        else if (_derivedFromStandard) { c._derivedFromStandard = true; c._baseVersion = _baseVersion; c._custom = [.. _custom!]; }
        foreach (var kv in _fixed) c._fixed[kv.Key] = kv.Value;
        foreach (var kv in _variadic) c._variadic[kv.Key] = kv.Value;
        if (_signatures != null) c._signatures = new(_signatures);
        if (_lookupOverrides != null) c._lookupOverrides = new(_lookupOverrides);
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
