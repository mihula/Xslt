using System.Globalization;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Functions.Formatting;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.XQuery;

/// <summary>A function declared in a module prolog; callable through the function library of its module's static context.</summary>
internal sealed class UserFunction(FunctionDeclaration decl)
{
    public QName Name => decl.Name;
    public FunctionParam[] Params => decl.Params;
    public SequenceType? ReturnType => decl.ReturnType;
    public Expr Body => decl.Body!;
    public bool IsPrivate => decl.Annotations.Any(a => a.Name.Namespace == "http://www.w3.org/2012/xquery" && a.Name.Local == "private");

    /// <summary>The static context of the declaring module (set once the module's function library is complete).</summary>
    public StaticContext Static { get; set; } = null!;

    /// <summary>The decimal formats declared by the declaring module (they apply only within it); null when it declares none, which costs nothing per call.</summary>
    public IReadOnlyDictionary<string, DecimalFormat>? DecimalFormats { get; set; }

    /// <summary>EX6: the host function an <c>external</c> declaration is bound to (null for a function with a body).</summary>
    public XPathFunction? Bound { get; init; }

    private QName[]? _names;
    private QName[] ParamNames => _names ??= decl.Params.Select(p => p.Name).ToArray();

    public FunctionSignature Signature => new(
        decl.Params.Select(p => p.Type ?? FunctionSignature.Any).ToArray(), decl.ReturnType ?? FunctionSignature.Any);

    /// <summary>Applies the function conversion rules to the arguments, runs the body in a fresh local scope and converts the result.</summary>
    public ISequence Invoke(DynamicContext ctx, ISequence[] args)
    {
        // Engine limit: runaway recursion becomes a dynamic error instead of a process-killing stack overflow (as in Xslt.Transform).
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack())
            throw new XPathDynamicException("XQDY9001", $"Recursion is too deep in the function {decl.Name}: the execution stack is exhausted (probable infinite recursion)");
        var values = new ISequence[args.Length];
        for (int i = 0; i < args.Length; i++)
        {
            var t = decl.Params[i].Type;
            if (t?.AtomicType is { } an && an.Namespace == "http://www.w3.org/2001/XMLSchema" && an.Local is "QName" or "NOTATION")
                for (int k = 0; k < args[i].Count; k++)
                    if (args[i][k] is XsUntypedAtomic or INode)
                        throw new XPathDynamicException("XPTY0117", $"An untyped value cannot be converted to the namespace-sensitive type {an} in argument {i + 1} of {decl.Name}");
            values[i] = t == null ? args[i] : Coercion.Coerce(args[i], t, ctx, $"argument {i + 1} of the function {decl.Name}");
        }
        if (Bound != null)
        {
            var hostResult = Bound(ctx, values);
            return decl.ReturnType == null ? hostResult : Coercion.Coerce(hostResult, decl.ReturnType, ctx, $"the result of the function {decl.Name}");
        }
        var inner = ctx.ForBody(Static, ParamNames, values);
        using var formats = DecimalFormats is { } df ? DecimalFormatScope.Use(df) : null;
        var result = XPathEvaluator.Evaluate(decl.Body!, inner);
        return decl.ReturnType == null ? result : Coercion.Coerce(result, decl.ReturnType, inner, $"the result of the function {decl.Name}");
    }
}

/// <summary>A variable declared in a module prolog (internal, or external with an optional default).</summary>
internal sealed class GlobalVariable(VariableDeclaration decl)
{
    public QName Name => decl.Name;
    public SequenceType? Type => decl.Type;
    public Expr? Value => decl.Value;
    public bool External => decl.External;
    public bool IsPrivate => decl.Annotations.Any(a => a.Name.Namespace == "http://www.w3.org/2012/xquery" && a.Name.Local == "private");
    public StaticContext Static { get; set; } = null!;
}

/// <summary>
/// A compiled main module: the static context after the prolog, the function library, the global variable and context item declarations
/// and the checked query body. Immutable; every evaluation gets its own <see cref="QueryRun"/>.
/// </summary>
internal sealed class QueryModule
{
    public StaticContext Static { get; private set; } = null!;
    public required ModuleAst Ast { get; init; }
    public required string Source { get; init; }
    public required IReadOnlyList<UserFunction> Functions { get; init; }
    public required IReadOnlyDictionary<QName, GlobalVariable> Variables { get; init; }
    public ContextItemDeclaration? ContextItem { get; init; }
    internal IReadOnlyList<OptionDeclaration> Options { get; init; } = [];
    public IReadOnlyDictionary<string, DecimalFormat> DecimalFormats { get; init; } = new Dictionary<string, DecimalFormat>();

    /// <summary>Where the module text came from (null for a main module compiled from a string).</summary>
    public string? Location { get; init; }
    public string? TargetNamespace => Ast.ModuleNamespace;

    /// <summary>The modules this module imports directly (the edges of the import graph, used for cycle detection).</summary>
    public List<QueryModule> DirectImports { get; } = [];

    /// <summary>The variables visible in this module: its own and the public ones of all loaded modules of the namespaces it imports.</summary>
    public IReadOnlyDictionary<QName, GlobalVariable> VisibleVariables { get; private set; } = new Dictionary<QName, GlobalVariable>();

    private StaticContext _prolog = null!;   // the static context after the prolog, before the function library is added

    private static readonly QName VarQName = new("urn:xslt-xquery:internal", "value");

    private static XPathStaticException Err(string code, string message) => new(code, message);

    /// <summary>EX6: binds <c>declare function ns:f($x) external;</c> by expanded name and arity to the host extension functions; XPST0017 when no set has one.</summary>
    private static UserFunction BindExternal(FunctionDeclaration f, StaticContext sc)
    {
        foreach (var set in sc.ExtensionFunctions)
            if (set.TryGetDescriptor(f.Name, f.Params.Length, out var d)) return new UserFunction(f) { Bound = d.Function };
        throw Err("XPST0017", $"The external function {f.Name}#{f.Params.Length} has no binding: the host registered no extension function of that name and arity");
    }

    /// <summary>
    /// First phase: applies the prolog's settings and collects the declared functions and variables (no body is compiled, no import resolved), so that the
    /// modules of a program, cyclic imports included, can reference each other's declarations before any of them is checked.
    /// </summary>
    public static QueryModule Prepare(string source, ModuleAst ast, StaticContext host, StaticNamespaces ns, string? location = null)
    {
        if (location != null && !ast.Declarations.OfType<BaseUriDeclaration>().Any()) host = host.WithBaseUri(location);
        var sc = host.WithLanguageVersion(XPathLanguageVersion.XQuery31).WithNamespaces(ns);
        var settings = XQueryStaticSettings.Default;
        var formats = new Dictionary<string, DecimalFormat>(StringComparer.Ordinal);
        var options = new List<OptionDeclaration>();
        ContextItemDeclaration? contextItem = null;
        var functions = new List<UserFunction>();
        var variables = new Dictionary<QName, GlobalVariable>();

        foreach (var d in ast.Declarations)
        {
            switch (d)
            {
                case BaseUriDeclaration b: sc = sc.WithBaseUri(ResolveBaseUri(b.Uri, sc.BaseUri)); break;
                case DefaultCollationDeclaration c:
                    try { sc = sc.WithDefaultCollation(c.Uri); }
                    catch (ArgumentException) { throw Err("XQST0038", $"The default collation '{c.Uri}' is not supported"); }
                    break;
                case BoundarySpaceDeclaration b: settings = settings with { BoundarySpacePreserve = b.Preserve }; break;
                case OrderingDeclaration o: settings = settings with { OrderingOrdered = o.Ordered }; break;
                case EmptyOrderDeclaration e: settings = settings with { EmptyGreatest = e.Greatest }; break;
                case ConstructionDeclaration c: settings = settings with { ConstructionPreserve = c.Preserve }; break;
                case CopyNamespacesDeclaration c: settings = settings with { CopyNamespacesPreserve = c.PreserveNamespaces, CopyNamespacesInherit = c.InheritNamespaces }; break;
                case DecimalFormatDeclaration f:
                    formats[f.Name is { } n ? $"Q{{{n.Namespace}}}{n.Local}" : ""] = BuildDecimalFormat(f.Properties);
                    break;
                case OptionDeclaration o: options.Add(o); break;
                case ContextItemDeclaration ci:
                    if (ast.IsLibrary && ci.Value != null) throw Err("XQST0113", "A context item declaration with a value is not allowed in a library module");
                    contextItem = ci;
                    break;
                case VariableDeclaration v:
                    if (ast.IsLibrary && v.Name.Namespace != ast.ModuleNamespace)
                        throw Err("XQST0048", $"The variable ${v.Name} is not in the target namespace '{ast.ModuleNamespace}' of the library module");
                    variables[v.Name] = new GlobalVariable(v);
                    break;
                case FunctionDeclaration f:
                    if (ast.IsLibrary && f.Name.Namespace != ast.ModuleNamespace)
                        throw Err("XQST0048", $"The function {f.Name} is not in the target namespace '{ast.ModuleNamespace}' of the library module");
                    if (f.Body != null) functions.Add(new UserFunction(f));
                    else if (f.External) functions.Add(BindExternal(f, sc));
                    break;
            }
        }
        XQueryOutput.ValidateDeclarations(options, ast.IsLibrary);   // XQST0108/0109/0110
        sc = sc.WithXQuerySettings(settings);
        sc = sc.WithConstruction(new Xslt.XPath.Xdm.Nodes.ConstructionOptions(settings.CopyNamespacesPreserve, settings.CopyNamespacesInherit, !settings.ConstructionPreserve));

        var module = new QueryModule
        {
            Ast = ast, Source = source, Functions = functions, Variables = variables, ContextItem = contextItem,
            Options = options, DecimalFormats = formats, Location = location,
        };
        module._prolog = sc;
        module.Static = sc;
        return module;
    }

    /// <summary>
    /// Second phase: builds the function library and the variable table of this module from its own declarations and the public declarations of
    /// <paramref name="imported"/> (every loaded module of every namespace this module imports: XQuery 3.1 section 4.12.2). All function signatures are registered
    /// before any body is compiled: forward references and recursion work.
    /// </summary>
    public void Link(IReadOnlyList<QueryModule> imported)
    {
        var sc = _prolog;
        var lib = sc.Functions.Clone();
        var seen = new HashSet<(QName, int)>();
        var visible = new Dictionary<QName, GlobalVariable>(Variables);
        foreach (var f in Functions)
        {
            var fn = f;
            seen.Add((f.Name, f.Params.Length));
            lib.Register(f.Name, f.Params.Length, (ctx, args) => fn.Invoke(ctx, args));
            lib.RegisterSignature(f.Name, f.Params.Length, f.Signature);
        }
        foreach (var m in imported)
        {
            if (ReferenceEquals(m, this)) continue;
            foreach (var f in m.Functions)
            {
                if (f.IsPrivate) continue;
                if (!seen.Add((f.Name, f.Params.Length))) throw Err("XQST0034", $"The function {f.Name}#{f.Params.Length} is declared or imported more than once");
                var fn = f;
                lib.Register(f.Name, f.Params.Length, (ctx, args) => fn.Invoke(ctx, args));
                lib.RegisterSignature(f.Name, f.Params.Length, f.Signature);
            }
            foreach (var v in m.Variables.Values)
            {
                if (v.IsPrivate) continue;
                if (!visible.TryAdd(v.Name, v)) throw Err("XQST0049", $"The variable ${v.Name} is declared or imported more than once");
            }
        }
        sc = sc.WithFunctions(lib);
        foreach (var f in Functions) { f.Static = sc; f.DecimalFormats = DecimalFormats.Count > 0 ? DecimalFormats : null; }
        foreach (var v in Variables.Values) v.Static = sc;
        Static = sc;
        VisibleVariables = visible;
    }

    /// <summary>Third phase: the static checks of all declarations and the body (after every module of the program is linked).</summary>
    public void Check()
    {
        var sc = Static;
        var ast = Ast;
        // Static checks of the declarations and bodies.
        // Every global variable is in scope everywhere (forward references are allowed) except in its own initializer (XPST0008); cycles
        // through other variables or functions are found at run time (XQDY0054).
        var globalNames = new HashSet<QName>(VisibleVariables.Keys);
        if (sc.VariableNames != null) globalNames.UnionWith(sc.VariableNames);
        foreach (var d in ast.Declarations)
        {
            switch (d)
            {
                case VariableDeclaration v:
                    if (v.Type != null) CheckType(v.Type, sc);
                    if (v.Value != null) XPathExpression.CompileParsed("", v.Value, sc, globalNames.Where(n => n != v.Name).ToHashSet());
                    break;
                case ContextItemDeclaration ci:
                    if (ci.Type != null) CheckType(ci.Type, sc);
                    if (ci.Value != null) XPathExpression.CompileParsed("", ci.Value, sc, globalNames);
                    break;
                case FunctionDeclaration f:
                    foreach (var p in f.Params) if (p.Type != null) CheckType(p.Type, sc);
                    if (f.ReturnType != null) CheckType(f.ReturnType, sc);
                    if (f.Body != null)
                    {
                        var scope = new HashSet<QName>(globalNames);
                        foreach (var p in f.Params) scope.Add(p.Name);
                        XPathExpression.CompileParsed("", f.Body, sc, scope);
                    }
                    break;
            }
        }
        if (ast.Body != null) XPathExpression.CompileParsed(Source, ast.Body, sc, globalNames);
    }

    /// <summary>An unknown atomic type in a declared type is XPST0051 (the same check an <c>instance of</c> expression gets).</summary>
    private static void CheckType(SequenceType t, StaticContext sc) =>
        XPathExpression.CompileParsed("", new InstanceOf(new Sequence([]), t), sc);

    private static string ResolveBaseUri(string uri, string? current)
    {
        if (current != null && Uri.TryCreate(current, UriKind.Absolute, out var b) && Uri.TryCreate(b, uri, out var r)) return r.OriginalString;
        return uri;
    }

    private static readonly string[] CharProperties =
        ["decimal-separator", "grouping-separator", "exponent-separator", "minus-sign", "percent", "per-mille", "zero-digit", "digit", "pattern-separator"];

    private static DecimalFormat BuildDecimalFormat(IReadOnlyDictionary<string, string> props)
    {
        var d = DecimalFormat.Default;
        int Cp(string key, int dflt)
        {
            if (!props.TryGetValue(key, out var s)) return dflt;
            if (s.Length == 0 || s.Length != (char.IsHighSurrogate(s[0]) ? 2 : 1) || (char.IsSurrogate(s[0]) && !char.IsHighSurrogate(s[0])))
                throw Err("XQST0097", $"The decimal format property '{key}' must be a single character");
            return char.ConvertToUtf32(s, 0);
        }
        string Str(string key, string dflt) => props.TryGetValue(key, out var s) ? s : dflt;
        var f = new DecimalFormat(
            Cp("decimal-separator", d.DecimalSeparator), Cp("grouping-separator", d.GroupingSeparator), Str("infinity", d.Infinity),
            Cp("minus-sign", d.MinusSign), Str("NaN", d.NaN), Cp("percent", d.Percent), Cp("per-mille", d.PerMille),
            Cp("zero-digit", d.ZeroDigit), Cp("digit", d.Digit), Cp("pattern-separator", d.PatternSeparator), Cp("exponent-separator", d.ExponentSeparator));
        string zd = DecimalFormat.Str(f.ZeroDigit);
        if (CharUnicodeInfo.GetUnicodeCategory(f.ZeroDigit) != UnicodeCategory.DecimalDigitNumber || CharUnicodeInfo.GetDecimalDigitValue(zd, 0) != 0)
            throw Err("XQST0097", $"The zero-digit '{zd}' is not a digit with the value zero");
        var signs = new[] { f.DecimalSeparator, f.GroupingSeparator, f.ExponentSeparator, f.Percent, f.PerMille, f.ZeroDigit, f.Digit, f.PatternSeparator };
        if (signs.Distinct().Count() != signs.Length) throw Err("XQST0098", "The characters of the decimal format are not distinct");
        foreach (var sign in signs)
            if (sign != f.ZeroDigit && sign >= f.ZeroDigit && sign <= f.ZeroDigit + 9) throw Err("XQST0098", "A decimal format character is a digit of the zero-digit family");
        return f;
    }

    /// <summary>True when <paramref name="value"/> matches <paramref name="type"/> (sequence type matching, no conversion).</summary>
    internal static bool Matches(ISequence value, SequenceType type, StaticContext? schemaContext = null)
    {
        if (type is { IsAnyItem: true, Occurrence: '*' }) return true;
        var c = schemaContext is { Schema.IsSchemaAware: true } ? new DynamicContext().CloneWithStatic(schemaContext) : new DynamicContext();
        c.SetVariable(VarQName, value);
        var r = XPathEvaluator.Evaluate(new InstanceOf(new VarRef(VarQName), type), c);
        return r.Count == 1 && r[0].StringValue == "true";
    }
}

/// <summary>The state of one evaluation of a program: external values, lazily initialised globals of all its modules, the initial focus.</summary>
internal sealed class QueryRun
{
    private readonly QueryModule _module;
    private readonly Dictionary<StaticContext, QueryModule>? _byStatic;
    private readonly DynamicContext _supplied;
    private readonly Dictionary<QName, ISequence> _externals = [];
    private readonly Dictionary<GlobalVariable, ISequence> _values = [];
    private readonly HashSet<GlobalVariable> _computing = [];
    private IItem? _focus;

    public QueryRun(ModuleProgram program, DynamicContext supplied)
    {
        _module = program.Main;
        _supplied = supplied;
        if (program.Modules.Count > 1)
            _byStatic = program.Modules.ToDictionary(m => m.Static, ReferenceEqualityComparer.Instance as IEqualityComparer<StaticContext>);
        foreach (var m in program.Modules)
            foreach (var v in m.Variables.Values)
                if (v.External && supplied.TryGetVariable(v.Name, out var value)) _externals.TryAdd(v.Name, value);
    }

    /// <summary>True when the host supplied a value for the declared external variable <paramref name="name"/>.</summary>
    public bool IsSupplied(QName name) => _externals.ContainsKey(name);

    /// <summary>Sets the initial focus (the context item all global variable initializers see).</summary>
    public void SetFocus(IItem? item) => _focus = item;

    /// <summary>The <see cref="DynamicContext.GlobalVariables"/> hook: the value of a declared variable visible in the running module, null when the name is not a global variable.</summary>
    public ISequence? Resolve(QName name, DynamicContext c)
    {
        var module = _byStatic != null && _byStatic.TryGetValue(c.Static, out var m) ? m : _module;
        if (!module.VisibleVariables.TryGetValue(name, out var gv))
        {
            // A variable the host declared (StaticContext.VariableNames) and bound is visible in function bodies and initializers too.
            return module.Static.VariableNames?.Contains(name) == true && _supplied.TryGetVariable(name, out var hostValue) ? hostValue : null;
        }
        return ResolveVariable(gv, c);
    }

    /// <summary>The value of the global variable <paramref name="gv"/>, initialised on first use (XQDY0054 when its initializer depends on it).</summary>
    public ISequence ResolveVariable(GlobalVariable gv, DynamicContext c)
    {
        if (_values.TryGetValue(gv, out var done)) return done;
        var name = gv.Name;
        if (!_computing.Add(gv)) throw new XPathDynamicException("XQDY0054", $"The variable ${name} depends on itself");
        try
        {
            ISequence value;
            if (gv.External && _externals.TryGetValue(name, out var supplied)) value = supplied;
            else if (gv.Value != null) value = Initialize(gv.Value, gv.Static, c);
            else throw new XPathDynamicException("XPDY0002", $"No value was supplied for the external variable ${name}");
            if (gv.Type != null && !QueryModule.Matches(value, gv.Type, gv.Static))
            {
                if (!gv.External) throw new XPathDynamicException("XPTY0004", $"The value of the variable ${name} does not match its declared type");
                value = Coercion.Coerce(value, gv.Type, c, $"the external variable ${name}");
                if (!QueryModule.Matches(value, gv.Type, gv.Static)) throw new XPathDynamicException("XPTY0004", $"The value of the external variable ${name} does not match its declared type");
            }
            _values[gv] = value;
            return value;
        }
        catch (XPathErrorException ex)
        {
            // The initializer is lazy but its error belongs to the start of the query: a try/catch around the first use does not catch it (QT3 try-006).
            ex.Data[XPathEvaluator.GlobalInitializationErrorKey] = true;
            throw;
        }
        finally { _computing.Remove(gv); }
    }

    /// <summary>Evaluates an initializer or default value with the initial focus and no local variables.</summary>
    public ISequence Initialize(Expr expr, StaticContext sc, DynamicContext c)
    {
        var inner = c.ForBody(sc, [], []);
        inner.ContextItem = _focus;
        return XPathEvaluator.Evaluate(expr, inner);
    }
}
