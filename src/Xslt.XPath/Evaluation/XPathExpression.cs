using Xslt.XPath.Ast;
using Xslt.XPath.Parsing;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// An XPath expression parsed and statically checked once. The instance is immutable and may be evaluated
/// concurrently, provided each thread uses its own <see cref="DynamicContext"/>.
/// </summary>
public sealed class XPathExpression
{
    private XPathExpression(string source, Expr ast, StaticContext sc) { Source = source; Ast = ast; StaticContext = sc; }

    /// <summary>The XPath text this expression was compiled from.</summary>
    public string Source { get; }
    /// <summary>The parsed, immutable syntax tree.</summary>
    public Expr Ast { get; }
    /// <summary>The static context the expression was compiled under (namespaces, functions, declared variables).</summary>
    public StaticContext StaticContext { get; }

    /// <summary>
    /// Parses and statically checks <paramref name="xpath"/> against <paramref name="sc"/> (default: <c>StaticContext.Default</c>).
    /// Throws <see cref="XPathStaticException"/> with XPST0003 (syntax), XPST0017 (unknown function or arity),
    /// XPST0081 (undeclared namespace prefix) or XPST0008 (undeclared variable; only checked when the static context
    /// declares its variables via <c>WithVariables</c>/<c>AddVariable</c>). Note that <see cref="XPathStaticException"/>
    /// does not derive from <see cref="XPathException"/>.
    /// </summary>
    public static XPathExpression Compile(string xpath, StaticContext? sc = null)
    {
        ArgumentNullException.ThrowIfNull(xpath);
        sc ??= StaticContext.Default;
        var ast = XPathParser.Parse(xpath, sc.Namespaces, sc.StrictQNameConstructor, sc.LanguageVersion, sc.MaxExpressionDepth, sc.Schema);
        new Checker(sc).Check(ast, sc.VariableNames);
        return new XPathExpression(xpath, ast, sc);
    }

    /// <summary>
    /// Statically checks an already parsed tree (an XQuery module body, function body or variable initializer) with the same checks as
    /// <see cref="Compile"/>: unknown functions (XPST0017), unknown types (XPST0051) and, when <paramref name="variables"/> or the static context
    /// declare their variables, undeclared variables (XPST0008).
    /// </summary>
    public static XPathExpression CompileParsed(string source, Expr ast, StaticContext sc, IReadOnlySet<QName>? variables = null)
    {
        ArgumentNullException.ThrowIfNull(ast);
        ArgumentNullException.ThrowIfNull(sc);
        new Checker(sc).Check(ast, variables ?? sc.VariableNames);
        return new XPathExpression(source, ast, sc);
    }

    /// <summary>Evaluates against <paramref name="ctx"/>. A context without its own static settings runs under this expression's static context.</summary>
    public XdmSequence Evaluate(DynamicContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        if (ctx.UsesImplicitStatic && !ReferenceEquals(StaticContext, StaticContext.Default))
            ctx = ctx.CloneWithStatic(StaticContext);
        return XPathEvaluator.EvaluateToXdm(Ast, ctx);
    }

    /// <summary>Convenience: evaluates with <paramref name="contextItem"/> as focus.</summary>
    public XdmSequence Evaluate(IItem? contextItem) => Evaluate(new DynamicContext(contextItem));

    public override string ToString() => Source;

    private sealed class Checker(StaticContext sc)
    {
        // vars == null: variable check disabled. Extending creates a new set.
        public void Check(Expr e, IReadOnlySet<QName>? vars)
        {
            switch (e)
            {
                case VarRef v:
                    if (vars != null && !vars.Contains(v.Name))
                        throw new XPathStaticException("XPST0008", $"Variable ${v.Name} is not declared");
                    break;
                case FunctionCall f:
                    if (!sc.Functions.TryGet(f.Name, f.Args.Length, out _) && !SchemaCasting.TryGetConstructor(f.Name, f.Args.Length, sc.Schema, sc.LanguageVersion, out _))
                        throw new XPathStaticException("XPST0017", $"Unknown function {f.Name}#{f.Args.Length}");
                    foreach (var a in f.Args) Check(a, vars);
                    break;
                case Sequence s: foreach (var i in s.Items) Check(i, vars); break;
                case Ast.Range r: Check(r.From, vars); Check(r.To, vars); break;
                case Binary b: Check(b.Left, vars); Check(b.Right, vars); break;
                case SimpleMap m: Check(m.Left, vars); Check(m.Right, vars); break;
                case Unary u: Check(u.Operand, vars); break;
                case If i: Check(i.Cond, vars); Check(i.Then, vars); Check(i.Else, vars); break;
                case For f: CheckBindings(f.Bindings, f.Return, vars); break;
                case Quantified q: CheckBindings(q.Bindings, q.Satisfies, vars); break;
                case Let l: CheckBindings(l.Bindings, l.Return, vars); break;
                case NamedFunctionRef nf:
                    if (!sc.Functions.TryGet(nf.Name, nf.Arity, out _) && !SchemaCasting.TryGetConstructor(nf.Name, nf.Arity, sc.Schema, sc.LanguageVersion, out _))
                        throw new XPathStaticException("XPST0017", $"Unknown function {nf.Name}#{nf.Arity}");
                    break;
                case InlineFunction inl:
                {
                    var inner = vars;
                    foreach (var p in inl.Params)
                    {
                        if (p.Type != null) CheckItemType(p.Type);
                        if (inner != null) inner = new HashSet<QName>(inner) { p.Name };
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
                case Ast.Path p:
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
            }
        }

        // Type names are always statically known: an unknown atomic type is XPST0051 (XPST0080 for a cast to an abstract type).
        private void CheckItemType(SequenceType t)
        {
            if (t.AtomicType is { } name && !AtomicTypes.IsKnownItemType(name, sc.LanguageVersion >= XPathLanguageVersion.XPath31)
                && !(AtomicTypes.TryResolveSchemaType(name, sc.Schema, out var userType) && AtomicTypes.IsAtomicOrUnionType(userType)))   // an atomic or union type of the in-scope schema
                throw new XPathStaticException("XPST0051", $"Unknown atomic type {name}");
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
            if (!sc.Schema.IsSchemaAware) return;
            if (test.TypeName is { } typeName && !sc.Schema.TryGetType(typeName, out _))
                throw new XPathStaticException("XPST0008", $"The type {typeName} of the element or attribute test is not in the in-scope schema types");
            if (test.ContentTest is { } inner) CheckNodeTestType(inner);
        }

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
                if (cur != null) cur = new HashSet<QName>(cur) { b.Var };
            }
            Check(body, cur);
        }
    }
}
