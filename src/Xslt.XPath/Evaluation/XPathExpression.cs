using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

using Xslt.XPath.Evaluation;
using Xslt.XPath;
namespace Xslt;

/// <summary>
/// An XPath expression parsed and statically checked once. The instance is immutable and may be evaluated
/// concurrently, provided each thread uses its own <see cref="DynamicContext"/>.
/// </summary>
public sealed class XPathExpression
{
    private XPathExpression(string source, Expr ast, StaticContext sc, bool usesResources) { Source = source; Ast = ast; StaticContext = sc; _usesResources = usesResources; }

    /// <summary>True when the expression names a function that reads a resource (<c>fn:doc</c>, <c>fn:unparsed-text*</c>, <c>fn:json-doc</c>, ...) or can look one up by name: only then does an evaluation get a state of its own.</summary>
    private readonly bool _usesResources;

    /// <summary>The XPath text this expression was compiled from.</summary>
    public string Source { get; }
    /// <summary>The parsed, immutable syntax tree.</summary>
    internal Expr Ast { get; }
    /// <summary>The static context the expression was compiled under (namespaces, functions, declared variables).</summary>
    public StaticContext StaticContext { get; }

    /// <summary>
    /// Parses and statically checks <paramref name="xpath"/> against <paramref name="sc"/> (default: <c>StaticContext.Default</c>).
    /// Throws <see cref="XPathStaticException"/> with XPST0003 (syntax), XPST0017 (unknown function or arity),
    /// XPST0081 (undeclared namespace prefix) or XPST0008 (undeclared variable; only checked when the static context
    /// declares its variables via <c>WithVariables</c>/<c>AddVariable</c>). Note that <see cref="XPathStaticException"/>
    /// does not derive from <see cref="XPathDynamicException"/>.
    /// </summary>
    /// <param name="xpath">The XPath expression text.</param>
    /// <param name="sc">The static context, or <c>null</c> for <c>StaticContext.Default</c>.</param>
    /// <returns>The compiled expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xpath"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The expression has a syntax or static error.</exception>
    public static XPathExpression Compile(string xpath, StaticContext? sc = null) => Compile(xpath, sc, CancellationToken.None);

    /// <summary>
    /// As <see cref="Compile(string, StaticContext?)"/>, with a cancellation token: a cancelled <paramref name="token"/> stops the compilation with <see cref="SecurityPolicyException"/>
    /// (<c>XSEC0004</c>), checked before parsing, every 256 tokens while parsing, and before the static check. Parsing is also bounded by the expression depth limit of the static context.
    /// </summary>
    /// <param name="xpath">The XPath expression text.</param>
    /// <param name="sc">The static context, or <c>null</c> for <c>StaticContext.Default</c>.</param>
    /// <param name="token">Cancels the compilation.</param>
    /// <returns>The compiled expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="xpath"/> is <c>null</c>.</exception>
    /// <exception cref="XPathStaticException">The expression has a syntax or static error.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>).</exception>
    public static XPathExpression Compile(string xpath, StaticContext? sc, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(xpath);
        sc ??= StaticContext.Default;
        XPath.Security.LimitChecks.ThrowIfCancelled(token);
        var ast = XPathParser.Parse(xpath, sc.Namespaces, sc.StrictQNameConstructor, sc.LanguageVersion, sc.MaxExpressionDepth, sc.Schema, token);
        XPath.Security.LimitChecks.ThrowIfCancelled(token);
        var checker = new Checker(sc);
        checker.Check(ast, sc.VariableNames);
        return new XPathExpression(xpath, ast, sc, checker.UsesResources);
    }

    /// <summary>
    /// As the token overload, polling an execution budget, which carries a token and a wall-clock deadline (<c>XSEC0004</c> / <c>XSEC0003</c>); null polls nothing.
    /// The stylesheet compiler (with the budget of the compilation) and <c>xsl:evaluate</c> (with the budget of the run) parse through it.
    /// </summary>
    internal static XPathExpression Compile(string xpath, StaticContext? sc, XPath.Security.ExecutionBudget? budget)
    {
        ArgumentNullException.ThrowIfNull(xpath);
        sc ??= StaticContext.Default;
        budget?.Poll();
        var ast = XPathParser.Parse(xpath, sc.Namespaces, sc.StrictQNameConstructor, sc.LanguageVersion, sc.MaxExpressionDepth, sc.Schema, default, budget);
        budget?.Poll();
        var checker = new Checker(sc);
        checker.Check(ast, sc.VariableNames);
        return new XPathExpression(xpath, ast, sc, checker.UsesResources);
    }

    /// <summary>
    /// Statically checks an already parsed tree (an XQuery module body, function body or variable initializer) with the same checks as
    /// <c>Compile</c>: unknown functions (XPST0017), unknown types (XPST0051) and, when <paramref name="variables"/> or the static context
    /// declare their variables, undeclared variables (XPST0008).
    /// </summary>
    internal static XPathExpression CompileParsed(string source, Expr ast, StaticContext sc, IReadOnlySet<QName>? variables = null)
    {
        ArgumentNullException.ThrowIfNull(ast);
        ArgumentNullException.ThrowIfNull(sc);
        var checker = new Checker(sc);
        checker.Check(ast, variables ?? sc.VariableNames);
        return new XPathExpression(source, ast, sc, checker.UsesResources);
    }

    /// <summary>Evaluates against <paramref name="ctx"/>. A context without its own static settings runs under this expression's static context.</summary>
    /// <param name="ctx">The dynamic context: focus, variables, resolvers and policy.</param>
    /// <returns>The value of the expression.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(DynamicContext ctx) => Evaluate(ctx, CancellationToken.None);

    /// <summary>
    /// As <see cref="Evaluate(DynamicContext)"/>, with an execution budget <paramref name="token"/> cancels the evaluation (<c>XSEC0004</c>), and a policy on the context that sets
    /// <c>MaxSteps</c>, <c>WallClockTimeout</c> or <c>MaxRecursionDepth</c> bounds it (<c>XSEC0003</c>); a context that already has a budget (it belongs to a run) keeps it. Each call gets its own budget.
    /// An expression that reads resources (<c>fn:doc</c> and the like) runs under the context's policy, or without one under the default access rules (files below the directory of the static base URI, no network),
    /// with one document cache for the evaluation. The context itself is not changed.
    /// </summary>
    /// <param name="ctx">The dynamic context: focus, variables, resolvers and policy.</param>
    /// <param name="token">Cancels the evaluation.</param>
    /// <returns>The value of the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="ctx"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>) or a limit of the policy was exceeded (<c>XSEC0003</c>).</exception>
    public XdmSequence Evaluate(DynamicContext ctx, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (ctx.UsesImplicitStatic && !ReferenceEquals(StaticContext, StaticContext.Default))
            ctx = ctx.CloneWithStatic(StaticContext);
        if (_usesResources || ctx.Host != null || token.CanBeCanceled) ctx = ctx.ForEntryPoint(_usesResources, token);
        return XPathEvaluator.EvaluateToXdm(Ast, ctx);
    }

    /// <summary>
    /// Convenience: evaluates with <paramref name="contextItem"/> as focus under <paramref name="policy"/> (limits such as <c>MaxSteps</c> and the access rules of resource functions) and, optionally, a
    /// cancellation <paramref name="token"/>; the same as <c>Evaluate(new DynamicContext(contextItem) { Security = policy }, token)</c>.
    /// </summary>
    /// <param name="contextItem">The context item, or <c>null</c> for none.</param>
    /// <param name="policy">The security policy of this evaluation.</param>
    /// <param name="token">Cancels the evaluation.</param>
    /// <returns>The value of the expression.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="policy"/> is <c>null</c>.</exception>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>) or a limit of the policy was exceeded (<c>XSEC0003</c>).</exception>
    public XdmSequence Evaluate(IItem? contextItem, SecurityPolicy policy, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        return Evaluate(new DynamicContext(contextItem) { Security = policy }, token);
    }

    /// <summary>Convenience: evaluates with <paramref name="contextItem"/> as focus and a cancellation <paramref name="token"/>.</summary>
    /// <param name="contextItem">The context item, or <c>null</c> for none.</param>
    /// <param name="token">Cancels the evaluation.</param>
    /// <returns>The value of the expression.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    /// <exception cref="SecurityPolicyException">The token was cancelled (<c>XSEC0004</c>) or a limit of the policy was exceeded (<c>XSEC0003</c>).</exception>
    public XdmSequence Evaluate(IItem? contextItem, CancellationToken token) => Evaluate(new DynamicContext(contextItem), token);

    /// <summary>Convenience: evaluates with <paramref name="contextItem"/> as focus.</summary>
    /// <param name="contextItem">The context item, or <c>null</c> for none.</param>
    /// <returns>The value of the expression.</returns>
    /// <exception cref="XPathDynamicException">A dynamic error occurred.</exception>
    public XdmSequence Evaluate(IItem? contextItem) => Evaluate(new DynamicContext(contextItem));

    /// <summary>The source text of the expression.</summary>
    public override string ToString() => Source;

    private sealed class Checker(StaticContext sc)
    {
        /// <summary>Set when the tree calls or references a function of <see cref="ResourceFunctionNames"/>.</summary>
        public bool UsesResources { get; private set; }

        private static readonly HashSet<string> ResourceFunctionNames = ["doc", "doc-available", "unparsed-text", "unparsed-text-lines", "unparsed-text-available", "json-doc", "function-lookup", "load-xquery-module", "transform"];

        private void NoteFunction(QName name) { if (name.Namespace == XPath.Functions.FunctionLibrary.FnNamespace && ResourceFunctionNames.Contains(name.Local)) UsesResources = true; }

        // vars == null: variable check disabled. Extending creates a new set.
        public void Check(Expr e, IReadOnlySet<QName>? vars)
        {
            // a residual deep tree ends in XSEC0002, not a stack overflow; a long left-deep chain (1+1+1+... within the parser's chain budget) is walked iteratively.
            XPath.Xdm.StackGuard.CheckExpression();
            if (SpineNext(e) != null && SpineLength(e) > SpineRecursionLimit) { CheckSpine(e, vars); return; }
            switch (e)
            {
                case VarRef v:
                    if (vars != null && !vars.Contains(v.Name))
                        throw new XPathStaticException("XPST0008", $"Variable ${v.Name} is not declared");
                    break;
                case FunctionCall f:
                    CheckCallHead(f);
                    foreach (var a in f.Args) Check(a, vars);
                    break;
                case Sequence s: foreach (var i in s.Items) Check(i, vars); break;
                case XPath.Ast.Range r: Check(r.From, vars); Check(r.To, vars); break;
                case Binary b: Check(b.Left, vars); Check(b.Right, vars); break;
                case SimpleMap m: Check(m.Left, vars); Check(m.Right, vars); break;
                case Unary u: Check(u.Operand, vars); break;
                case If i: Check(i.Cond, vars); Check(i.Then, vars); Check(i.Else, vars); break;
                case For f: CheckBindings(f.Bindings, f.Return, vars); break;
                case Quantified q: CheckBindings(q.Bindings, q.Satisfies, vars); break;
                case Let l: CheckBindings(l.Bindings, l.Return, vars); break;
                case NamedFunctionRef nf:
                    NoteFunction(nf.Name);
                    if (!sc.Functions.TryGet(nf.Name, nf.Arity, out _) && !SchemaCasting.TryGetConstructor(nf.Name, nf.Arity, sc.Schema, sc.LanguageVersion, out _))
                        throw new XPathStaticException("XPST0017", $"Unknown function {nf.Name}#{nf.Arity}");
                    break;
                case InlineFunction inl:
                {
                    var inner = vars;
                    foreach (var p in inl.Params)
                    {
                        if (p.Type != null) CheckItemType(p.Type);
                        if (inner != null) inner = new ExtendedNameSet(inner, p.Name);
                    }
                    if (inl.ReturnType != null) CheckItemType(inl.ReturnType);
                    Check(inl.Body, inner);
                    break;
                }
                case DynamicCall dc:
                    Check(dc.Target, vars);
                    foreach (var a in dc.Args) Check(a, vars);
                    break;
                case PartialCall pc:
                    Check(pc.Target, vars);
                    foreach (var a in pc.Args) Check(a, vars);
                    break;
                case Switch sw:
                    Check(sw.Operand, vars);
                    foreach (var cs in sw.Cases)
                    {
                        foreach (var v in cs.Values) Check(v, vars);
                        Check(cs.Return, vars);
                    }
                    Check(sw.Default, vars);
                    break;
                case Filter f:
                    Check(f.Primary, vars);
                    foreach (var p in f.Predicates) Check(p, vars);
                    break;
                case XPath.Ast.Path p:
                    if (p.Start != null) Check(p.Start, vars);
                    foreach (var st in p.Steps)
                    {
                        if (st.Expression != null) Check(st.Expression, vars);
                        if (st.AxisStep is { } ax)
                        {
                            CheckNodeTestType(ax.Test);
                            foreach (var pr in ax.Predicates) Check(pr, vars);
                        }
                    }
                    break;
                case MapConstructor mc:
                    foreach (var en in mc.Entries) { Check(en.Key, vars); Check(en.Value, vars); }
                    break;
                case SquareArrayConstructor sa: foreach (var m in sa.Members) Check(m, vars); break;
                case CurlyArrayConstructor ca2: if (ca2.Body != null) Check(ca2.Body, vars); break;
                case Lookup lk:
                    Check(lk.Input, vars);
                    if (lk.Key.Key != null) Check(lk.Key.Key, vars);
                    break;
                case UnaryLookup ul: if (ul.Key.Key != null) Check(ul.Key.Key, vars); break;
                case InstanceOf io: CheckItemType(io.Type); Check(io.Operand, vars); break;
                case Treat t: CheckItemType(t.Type); Check(t.Operand, vars); break;
                case Cast c: CheckCastTarget(c.Target); Check(c.Operand, vars); break;
                case Castable ca: CheckCastTarget(ca.Target); Check(ca.Operand, vars); break;
                case XQueryExpr xq: CheckXQuery(xq, vars); break;
            }
        }

        private void CheckCallHead(FunctionCall f)
        {
            NoteFunction(f.Name);
            if (!sc.Functions.TryGet(f.Name, f.Args.Length, out _) && !SchemaCasting.TryGetConstructor(f.Name, f.Args.Length, sc.Schema, sc.LanguageVersion, out _))
                throw new XPathStaticException("XPST0017", $"Unknown function {f.Name}#{f.Args.Length}");
        }

        private const int SpineRecursionLimit = 16;

        /// <summary>The operand a left-deep chain continues through (binary operators, <c>!</c>, filters, dynamic calls, lookups, casts, path starts), or null for any other node.</summary>
        private static Expr? SpineNext(Expr e) => e switch
        {
            Binary b => b.Left,
            SimpleMap m => m.Left,
            Filter f => f.Primary,
            DynamicCall dc => dc.Target,
            PartialCall pc => pc.Target,
            Lookup lk => lk.Input,
            InstanceOf io => io.Operand,
            Treat t => t.Operand,
            Cast c => c.Operand,
            Castable ca => ca.Operand,
            XPath.Ast.Path { Start: { } start } => start,
            FunctionCall { Args: [var first, _], Name: { Local: "concat" } n } when n.Namespace == XPath.Functions.FunctionLibrary.FnNamespace => first,   // a || b || c is concat(concat(a, b), c)
            _ => null,
        };

        private static int SpineLength(Expr e)
        {
            int n = 0;
            for (var cur = e; n <= SpineRecursionLimit && SpineNext(cur) is { } next; cur = next) n++;
            return n;
        }

        /// <summary>Checks a long chain from its innermost operand outwards (the order the recursive walk uses), in one stack frame for the whole chain.</summary>
        private void CheckSpine(Expr top, IReadOnlySet<QName>? vars)
        {
            var spine = new List<Expr>();
            var leaf = top;
            while (SpineNext(leaf) is { } next) { spine.Add(leaf); leaf = next; }
            Check(leaf, vars);
            for (int i = spine.Count - 1; i >= 0; i--)
            {
                switch (spine[i])
                {
                    case Binary b: Check(b.Right, vars); break;
                    case SimpleMap m: Check(m.Right, vars); break;
                    case FunctionCall fc: CheckCallHead(fc); Check(fc.Args[1], vars); break;
                    case Filter f: foreach (var p in f.Predicates) Check(p, vars); break;
                    case DynamicCall dc: foreach (var a in dc.Args) Check(a, vars); break;
                    case PartialCall pc: foreach (var a in pc.Args) Check(a, vars); break;
                    case Lookup lk: if (lk.Key.Key != null) Check(lk.Key.Key, vars); break;
                    case InstanceOf io: CheckItemType(io.Type); break;
                    case Treat t: CheckItemType(t.Type); break;
                    case Cast c: CheckCastTarget(c.Target); break;
                    case Castable ca: CheckCastTarget(ca.Target); break;
                    case XPath.Ast.Path p:
                        foreach (var st in p.Steps)
                        {
                            if (st.Expression != null) Check(st.Expression, vars);
                            if (st.AxisStep is { } ax)
                            {
                                CheckNodeTestType(ax.Test);
                                foreach (var pr in ax.Predicates) Check(pr, vars);
                            }
                        }
                        break;
                }
            }
        }

        private static IReadOnlySet<QName>? Ext(IReadOnlySet<QName>? vars, QName? name) =>
            vars != null && name is { } n ? new ExtendedNameSet(vars, n) : vars;

        private void CheckOptionalType(SequenceType? t) { if (t != null) CheckItemType(t); }

        /// <summary>XQuery expression forms: the same static checks as the XPath forms (undeclared variables, unknown functions and types), with the XQuery scoping rules.</summary>
        private void CheckXQuery(XQueryExpr e, IReadOnlySet<QName>? vars)
        {
            switch (e)
            {
                case Flwor f:
                {
                    var cur = vars;
                    foreach (var cl in f.Clauses)
                    {
                        switch (cl)
                        {
                            case ForClause fc:
                                Check(fc.In, cur); CheckOptionalType(fc.Type);
                                cur = Ext(Ext(cur, fc.Var), fc.PositionVar);
                                break;
                            case LetClause lc:
                                Check(lc.Value, cur); CheckOptionalType(lc.Type);
                                cur = Ext(cur, lc.Var);
                                break;
                            case WhereClause wc: Check(wc.Condition, cur); break;
                            case CountClause cc: cur = Ext(cur, cc.Var); break;
                            case GroupByClause gb:
                            {
                                var after = cur;
                                foreach (var sp in gb.Specs)
                                {
                                    if (sp.Value != null) Check(sp.Value, cur);
                                    CheckOptionalType(sp.Type);
                                    after = Ext(after, sp.Var);
                                }
                                cur = after;
                                break;
                            }
                            case OrderByClause ob: foreach (var sp in ob.Specs) Check(sp.Key, cur); break;
                            case WindowClause w:
                            {
                                Check(w.In, cur); CheckOptionalType(w.Type);
                                var inner = cur;
                                inner = Ext(Ext(Ext(Ext(inner, w.Start.Current), w.Start.Position), w.Start.Previous), w.Start.Next);
                                Check(w.Start.When, inner);
                                if (w.End is { } end)
                                {
                                    inner = Ext(Ext(Ext(Ext(inner, end.Current), end.Position), end.Previous), end.Next);
                                    Check(end.When, inner);
                                }
                                cur = Ext(inner, w.Var);
                                break;
                            }
                        }
                    }
                    Check(f.Return, cur);
                    break;
                }
                case Typeswitch ts:
                    Check(ts.Operand, vars);
                    foreach (var cs in ts.Cases)
                    {
                        foreach (var t in cs.Types) CheckItemType(t);
                        Check(cs.Return, Ext(vars, cs.Var));
                    }
                    Check(ts.Default, Ext(vars, ts.DefaultVar));
                    break;
                case TryCatch tc:
                {
                    Check(tc.Try, vars);
                    var catchVars = vars;
                    if (catchVars != null)
                        foreach (var n in ErrVariables) catchVars = new ExtendedNameSet(catchVars, new QName(ErrNamespace, n, "err"));
                    foreach (var cc in tc.Catches) Check(cc.Body, catchVars);
                    break;
                }
                case ExtensionExpr ex: if (ex.Body != null) Check(ex.Body, vars); break;
                case OrderedExpr oe: Check(oe.Body, vars); break;
                case ValidateExpr ve: Check(ve.Body, vars); break;
                case DirElem de:
                    foreach (var a in de.Attributes) foreach (var p in a.Parts) Check(p, vars);
                    foreach (var c in de.Content) Check(c, vars);
                    break;
                case ComputedConstructor cc2:
                    if (cc2.NameExpr != null) Check(cc2.NameExpr, vars);
                    if (cc2.Content != null) Check(cc2.Content, vars);
                    break;
                case StringConstructor sc2: foreach (var p in sc2.Parts) Check(p, vars); break;
            }
        }

        private const string ErrNamespace = "http://www.w3.org/2005/xqt-errors";
        private static readonly string[] ErrVariables = ["code", "description", "value", "module", "line-number", "column-number", "additional"];

        // Type names are always statically known: an unknown atomic type is XPST0051 (XPST0080 for a cast to an abstract type).
        private void CheckItemType(SequenceType t)
        {
            if (t.AtomicType is { } name && !AtomicTypes.IsKnownItemType(name, sc.LanguageVersion >= XPathLanguageVersion.XPath31)
                && !(AtomicTypes.TryResolveSchemaType(name, sc.Schema, out var userType) && AtomicTypes.IsAtomicOrUnionType(userType)))   // an atomic or union type of the in-scope schema
                throw new XPathStaticException("XPST0051", $"Unknown atomic type {name}");
            // a union type that restricts another union or has a list type among its members is not a usable item type.
            if (t.AtomicType is { } un && sc.LanguageVersion == XPathLanguageVersion.XQuery31 && sc.Schema.IsSchemaAware && AtomicTypes.TryResolveSchemaType(un, sc.Schema, out var union) && AtomicTypes.IsUnsupportedUnion(union))
                throw new XPathStaticException("XPST0051", $"The union type {un} restricts another union type or has a list type among its members");
            if (t.KindNodeTest is { } nodeTest) CheckNodeTestType(nodeTest);
            if (t.Function is { } fn)
            {
                if (fn.Params != null) foreach (var p in fn.Params) CheckItemType(p);
                if (fn.Return != null) CheckItemType(fn.Return);
            }
            if (t.Map is { } mt)
            {
                if (mt.Key != null) CheckItemType(mt.Key);
                if (mt.Value != null) CheckItemType(mt.Value);
            }
            if (t.Array is { Member: { } member }) CheckItemType(member);
        }

        /// <summary>XPST0008 for a type name in <c>element(N, T)</c> / <c>attribute(N, T)</c> (also inside <c>document-node(...)</c>) that the in-scope schema does not know; only with a schema-aware context (without one such a test never matches).</summary>
        private void CheckNodeTestType(in NodeTest test)
        {
            if (!sc.Schema.IsSchemaAware)
            {
                // XQuery: without an imported schema only the built-in types are in scope; any other type name is XPST0008.
                if (sc.LanguageVersion == XPathLanguageVersion.XQuery31)
                {
                    if (test.TypeName is { } builtin && !IsBuiltInSchemaType(builtin))
                        throw new XPathStaticException("XPST0008", $"The type {builtin} of the element or attribute test is not in the in-scope schema types");
                    if (test.ContentTest is { } inner0) CheckNodeTestType(inner0);
                }
                return;
            }
            if (test.TypeName is { } typeName && !AtomicTypes.IsNumericUnion(typeName) && !sc.Schema.TryGetType(typeName, out _))
                throw new XPathStaticException("XPST0008", $"The type {typeName} of the element or attribute test is not in the in-scope schema types");
            if (test.ContentTest is { } inner) CheckNodeTestType(inner);
        }

        private static bool IsBuiltInSchemaType(QName t) =>
            t.Namespace == AtomicTypes.XsNamespace
            && (t.Local is "anyType" or "untyped" or "anySimpleType" or "NMTOKENS" or "IDREFS" or "ENTITIES" || AtomicTypes.IsKnownItemType(t, true));

        private void CheckCastTarget(QName target)
        {
            if ((AtomicTypes.IsNumericUnion(target) || AtomicTypes.IsErrorType(target) || AtomicTypes.IsStampType(target)) && sc.LanguageVersion < XPathLanguageVersion.XPath31)
                throw new XPathStaticException("XPST0051", $"Unknown atomic type {target}");
            if (sc.LanguageVersion >= XPathLanguageVersion.XPath30 && AtomicTypes.TryResolveList(target, out _)) return;
            if (AtomicTypes.TryResolveSchemaType(target, sc.Schema, out var userType))
            {
                if (SchemaCasting.TargetError(userType, sc.LanguageVersion) is var (userCode, userMessage))
                    throw new XPathStaticException(sc.LanguageVersion == XPathLanguageVersion.XQuery31 && userCode == "XPST0051" ? "XQST0052" : userCode, userMessage);
                return;
            }
            if (AtomicTypes.CastTargetError(target) is var (code, message))
            {
                // XQuery reports an unknown cast target as XQST0052 and xs:anySimpleType as unsupported (XPST0080), as the XQuery test suite expects.
                if (sc.LanguageVersion == XPathLanguageVersion.XQuery31)
                {
                    if (target.Namespace == AtomicTypes.XsNamespace && target.Local == "anySimpleType") code = "XPST0080";
                    else if (code == "XPST0051") code = "XQST0052";
                }
                throw new XPathStaticException(code, message);
            }
        }

        private void CheckBindings(ForBinding[] bindings, Expr body, IReadOnlySet<QName>? vars)
        {
            var cur = vars;
            foreach (var b in bindings)
            {
                Check(b.In, cur);
                if (cur != null) cur = new ExtendedNameSet(cur, b.Var);
            }
            Check(body, cur);
        }
    }
}
