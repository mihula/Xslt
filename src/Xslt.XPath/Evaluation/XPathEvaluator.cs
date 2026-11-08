using System.Collections;
using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;
using Xslt.XPath.Parsing;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Evaluation;

/// <summary>XPath 2.0 expression evaluator (tree walker over the <see cref="Expr"/> AST).</summary>
internal static partial class XPathEvaluator
{
    private static readonly ISequence[] NoArgs = [];

    // ------------------------------------------------------------------ public entry points

    /// <summary>Evaluates a parsed expression. The focus and variable scope of <paramref name="ctx"/> are restored afterwards.</summary>
    internal static ISequence Evaluate(Expr expr, DynamicContext ctx)
    {
        var item = ctx.ContextItem; int pos = ctx.Position, size = ctx.Size; var scope = ctx.Scope;
        using var tz = Atomics.PushTimezone(ctx.ExplicitImplicitTimezone);
        try { return Eval(expr, ctx); }
        finally { ctx.ContextItem = item; ctx.Position = pos; ctx.Size = size; ctx.Scope = scope; }
    }

    /// <summary>Evaluates a parsed expression and returns the result as an <see cref="XdmSequence"/>.</summary>
    internal static XdmSequence EvaluateToXdm(Expr expr, DynamicContext ctx) => Evaluate(expr, ctx).ToXdm();

    /// <summary>
    /// One-shot convenience: parses <paramref name="xpath"/> (no static checks, no caching), then evaluates it with
    /// <paramref name="contextNode"/> as the context item and <paramref name="vars"/> bound as variables. Prefer
    /// <see cref="XPathExpression"/> when an expression is evaluated more than once.
    /// </summary>
    public static ISequence Evaluate(string xpath, INode? contextNode, StaticNamespaces? ns = null,
        IReadOnlyDictionary<QName, ISequence>? vars = null)
    {
        ns ??= new StaticNamespaces();
        var expr = XPathParser.Parse(xpath, ns);
        var ctx = new DynamicContext(contextNode) { Namespaces = ns };
        if (vars != null)
            foreach (var kv in vars) ctx.SetVariable(kv.Key, kv.Value);
        return Evaluate(expr, ctx.ForEntryPoint(true, CancellationToken.None));   // SEC10b: default access rules, one document cache for the call (the expression was not checked, so it is not known to need none)
    }

    // ------------------------------------------------------------------ dispatcher

    internal static ISequence Eval(Expr e, DynamicContext c)
    {
        // SEC3: nesting that the parser limit does not bound (long operator chains, recursive inline functions) ends in XSEC0002, not a stack overflow.
        if (!System.Runtime.CompilerServices.RuntimeHelpers.TryEnsureSufficientExecutionStack()) throw TooDeep();
        switch (e)
        {
            case Literal l: return l.Value;
            case VarRef v: return LookupVar(v.Name, c);
            case ContextItem: return c.ContextItem ?? throw NoContext();
            case Path p: return EvalPath(p, c);
            case Binary b: return EvalBinary(b, c);
            case FunctionCall f: return EvalCall(f, c);
            case Sequence s: return EvalSequence(s, c);
            case Filter f: return EvalFilter(f, c);
            case If i: return EvalEbv(i.Cond, c) ? Eval(i.Then, c) : Eval(i.Else, c);
            case SimpleMap m: return EvalSimpleMap(m, c);
            case Unary u: return EvalUnary(u, c);
            case Range r: return EvalRange(r, c);
            case For f:
                {
                    var b = new Seq.Builder();
                    EvalFor(f, 0, c, ref b, c.Limits?.MaxSequenceLength ?? long.MaxValue);
                    return b.ToSequence();
                }
            case Quantified q: return XsBoolean.Of(EvalQuantified(q, 0, c));
            case InstanceOf io: return XsBoolean.Of(Matches(Eval(io.Operand, c), io.Type, c.Schema));
            case Treat t:
                {
                    var v = Eval(t.Operand, c);
                    if (!Matches(v, t.Type, c.Schema)) throw new XPathDynamicException("XPDY0050", "Value does not match the required type in 'treat as'");
                    return v;
                }
            case Cast cs: return EvalCast(cs, c);
            case Castable ca: return XsBoolean.Of(EvalCastable(ca, c));
            case Let l: return EvalLet(l, c);
            case NamedFunctionRef nf: return EvalNamedRef(nf, c);
            case InlineFunction inl: return new InlineFunctionItem(inl.Params, inl.ReturnType, inl.Body, c.Scope);
            case DynamicCall dc: return EvalDynamicCall(dc, c);
            case PartialCall pc: return EvalPartialCall(pc, c);
            case Switch sw: return EvalSwitch(sw, c);
            case MapConstructor mc: return EvalMapConstructor(mc, c);
            case SquareArrayConstructor sa: return EvalSquareArray(sa, c);
            case CurlyArrayConstructor ca: return EvalCurlyArray(ca, c);
            case Lookup lk: return EvalLookup(lk, c);
            case UnaryLookup ul: return EvalUnaryLookup(ul, c);
            case XQueryExpr xq: return EvalXQuery(xq, c);
            default: throw new XPathDynamicException("XPST0003", $"Unsupported expression node {e.GetType().Name}");
        }
    }

    private static XPathDynamicException TooDeep() => new("XSEC0002", "Evaluation is nested too deeply: the execution stack is exhausted (depth limit exceeded)");

    internal static XPathDynamicException NoContext() => new("XPDY0002", "The context item is absent");

    private static ISequence LookupVar(QName name, DynamicContext c)
    {
        for (var s = c.Scope; s != null; s = s.Parent)
        {
            if (s.Name == name) return s.Value;
            if (s is IndexedVarScope ix) { if (ix.Index.TryGetValue(name, out var iv)) return iv; break; }
        }
        if (c.GlobalVariables is { } g && g(name, c) is { } gv) return gv;
        throw new XPathDynamicException("XPST0008", $"Variable ${name} is not declared");
    }

    private static void AddAll(ref Seq.Builder b, ISequence s)
    {
        int n = s.Count;
        if (n == 1) { b.Add(s[0]); return; }
        for (int i = 0; i < n; i++) b.Add(s[i]);
    }

    private static ISequence EvalSequence(Sequence s, DynamicContext c)
    {
        var items = s.Items;
        if (items.Length == 0) return Seq.Empty;
        if (items.Length == 1) return Eval(items[0], c);
        var b = new Seq.Builder();
        long maxSeq = c.Limits?.MaxSequenceLength ?? long.MaxValue;   // SEC5: read once, outside the loop
        for (int i = 0; i < items.Length; i++)
        {
            AddAll(ref b, Eval(items[i], c));
            if (b.Count > maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(b.Count, maxSeq);
        }
        return b.ToSequence();
    }

    private static ISequence EvalCall(FunctionCall f, DynamicContext c)
    {
        if (!c.Functions.TryGet(f.Name, f.Args.Length, out var fn)
            && !SchemaCasting.TryGetConstructor(f.Name, f.Args.Length, c.Schema, c.Static.LanguageVersion, out fn))   // the constructor function of a user-defined type (schema-aware contexts only)
            throw new XPathDynamicException("XPST0017", $"Unknown function {f.Name}#{f.Args.Length}");
        c.TickBudgetPoll();   // SEC9: an XSLT run with a budget counts function calls made by XPath (one flag test otherwise); RT-08: and polls the clock, a call can be one expensive step
        int n = f.Args.Length;
        if (n == 0) return fn(c, NoArgs);
        if (n == 1 && f.Args[0] is Path && TryFirstNodeCall(f, c, out var early)) return early;   // B3: exists/empty/head of a path stop at the first node
        var args = new ISequence[n];
        for (int i = 0; i < n; i++) args[i] = Eval(f.Args[i], c);
        if (c.XPath10Compatibility) XPath10Compat.ConvertArguments(f.Name, args);
        return fn(c, args);
    }

    // ------------------------------------------------------------------ XPath 3.0: let, function items, switch

    private static ISequence EvalLet(Let l, DynamicContext c)
    {
        var saved = c.Scope;
        try
        {
            foreach (var b in l.Bindings) c.Scope = new VarScope(b.Var, Eval(b.In, c), c.Scope);
            return Eval(l.Return, c);
        }
        finally { c.Scope = saved; }
    }

    private static ISequence EvalNamedRef(NamedFunctionRef nf, DynamicContext c) =>
        FunctionItemFactory.Lookup(nf.Name, nf.Arity, c) as ISequence
        ?? throw new XPathDynamicException("XPST0017", $"Unknown function {nf.Name}#{nf.Arity}");

    private static XdmFunctionItem FunctionOperand(ISequence target)
    {
        if (target.Count == 1 && target[0] is XdmFunctionItem f) return f;
        throw new XPathDynamicException("XPTY0004", target.Count == 0
            ? "The operand of a dynamic function call is the empty sequence"
            : target.Count > 1 ? "The operand of a dynamic function call is a sequence of more than one item" : "The operand of a dynamic function call is not a function item");
    }

    private static ISequence EvalDynamicCall(DynamicCall dc, DynamicContext c)
    {
        var f = FunctionOperand(Eval(dc.Target, c));
        int n = dc.Args.Length;
        if (f.Arity != n) throw new XPathDynamicException("XPTY0004", $"A function of arity {f.Arity} was called with {n} arguments");
        var args = new ISequence[n];
        for (int i = 0; i < n; i++) args[i] = Eval(dc.Args[i], c);
        if (f is not InlineFunctionItem) c.TickBudgetPoll();   // R1: one step per dynamic call (an inline function item counts its own, with the recursion depth)
        return f.Call(args, c);
    }

    private static ISequence EvalPartialCall(PartialCall pc, DynamicContext c)
    {
        var f = FunctionOperand(Eval(pc.Target, c));
        int n = pc.Args.Length;
        if (f.Arity != n) throw new XPathDynamicException("XPTY0004", $"A function of arity {f.Arity} was given {n} arguments in a partial application");
        var bound = new ISequence?[n];
        for (int i = 0; i < n; i++) bound[i] = pc.Args[i] is ArgumentPlaceholder ? null : Eval(pc.Args[i], c);
        return new PartialFunctionItem(f, bound);
    }

    private static ISequence EvalSwitch(Switch sw, DynamicContext c)
    {
        var operand = Atomics.AtomizeToSequence(Eval(sw.Operand, c));
        if (operand.Count > 1) throw new XPathDynamicException("XPTY0004", "The operand of a switch expression must atomize to at most one value");
        foreach (var cs in sw.Cases)
            foreach (var v in cs.Values)
            {
                var cv = Atomics.AtomizeToSequence(Eval(v, c));
                if (cv.Count > 1) throw new XPathDynamicException("XPTY0004", "A switch case operand must atomize to at most one value");
                if (SwitchEqual(operand, cv)) return Eval(cs.Return, c);
            }
        return Eval(sw.Default, c);
    }

    private static bool IsNaN(object x) => x is XsDouble { Value: double d } && double.IsNaN(d) || x is XsFloat { Value: float f } && float.IsNaN(f);

    /// <summary>Case matching of <c>switch</c>: the atomized sequences are deep-equal (NaN equals NaN, values of unrelated types are not equal).</summary>
    private static bool SwitchEqual(ISequence a, ISequence b)
    {
        if (a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            var x = (IAtomicValue)a[i]; var y = (IAtomicValue)b[i];
            if (IsNaN(x) && IsNaN(y)) continue;
            try { if (!Atomics.ValueCompare(BinaryOp.ValEq, x, y, null)) return false; }
            catch (XPathDynamicException) { return false; }
        }
        return true;
    }

    // ------------------------------------------------------------------ ranges / unary

    private static IAtomicValue? AtomizeOpt(ISequence s)
    {
        if (Atomics.ContainsArray(s)) s = Atomics.AtomizeToSequence(s);
        int n = s.Count;
        if (n == 0) return null;
        if (n > 1) throw new XPathDynamicException("XPTY0004", "A sequence of more than one item is not allowed here");
        return Atomics.AtomizeItem(s[0]);
    }

    private static ISequence EvalRange(Range r, DynamicContext c)
    {
        var fs = Eval(r.From, c);
        var ts = Eval(r.To, c);
        if (c.XPath10Compatibility) { fs = XPath10Compat.FirstItem(fs); ts = XPath10Compat.FirstItem(ts); } // function conversion rules: first-item rule (spec bug 7424)
        var f = AtomizeOpt(fs);
        var t = AtomizeOpt(ts);
        if (f == null || t == null) return Seq.Empty;
        if (f is XsBigInteger || t is XsBigInteger) return BigRange(f, t, c);
        long from = RangeBound(f), to = RangeBound(t);
        if (from > to) return Seq.Empty;
        if (from == to) return XsInteger.Of(from);
        long count = to - from + 1;
        if (c.Limits?.MaxSequenceLength is { } maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(count <= 0 ? long.MaxValue : count, maxSeq);   // SEC5: the policy limit comes first (XSEC0002)
        if (count > int.MaxValue || count <= 0) throw new XPathDynamicException("XPDY0130", "Range exceeds the implementation limit on sequence length");
        return new RangeSequence(from, (int)count);
    }

    /// <summary>
    /// General comparison between a single xs:integer and a range expression (<c>v = a to b</c>, <c>v &lt; a to b</c>, ...):
    /// answered from the bounds without materialising the range (so ranges beyond the 32-bit item limit still work).
    /// Returns null when the operands do not have that shape; the caller then takes the generic path.
    /// </summary>
    private static ISequence? TryRangeCompare(Binary b, DynamicContext c)
    {
        bool rangeLeft = b.Left is Range;
        var rng = rangeLeft ? (Range)b.Left : (Range)b.Right;
        var fa = AtomizeOpt(Eval(rng.From, c));
        var ta = AtomizeOpt(Eval(rng.To, c));
        if (fa == null || ta == null || !Atomics.IsIntegerFamily(fa.Type) || !Atomics.IsIntegerFamily(ta.Type)) return null;
        var os = Eval(rangeLeft ? b.Right : b.Left, c);
        if (os.Count == 0) return XsBoolean.False;
        if (os.Count != 1 || os[0] is not IAtomicValue ov || !Atomics.IsIntegerFamily(ov.Type)) return null;
        System.Numerics.BigInteger Big(IAtomicValue a) => a is XsBigInteger bi ? bi.Value : ((XsInteger)a).Value;
        var lo = Big(fa); var hi = Big(ta); var v = Big(ov);
        if (lo > hi) return XsBoolean.False;
        var op = b.Op;
        if (rangeLeft) op = op switch { BinaryOp.GenLt => BinaryOp.GenGt, BinaryOp.GenLe => BinaryOp.GenGe, BinaryOp.GenGt => BinaryOp.GenLt, BinaryOp.GenGe => BinaryOp.GenLe, _ => op };
        // exists x in [lo, hi] such that (v op x)
        bool r = op switch
        {
            BinaryOp.GenEq => lo <= v && v <= hi,
            BinaryOp.GenNe => !(lo == hi && lo == v),
            BinaryOp.GenLt => v < hi,
            BinaryOp.GenLe => v <= hi,
            BinaryOp.GenGt => v > lo,
            _ => v >= lo,
        };
        return XsBoolean.Of(r);
    }

    /// <summary>Range with an operand beyond 64 bits: materialised (the count must stay small).</summary>
    private static ISequence BigRange(IAtomicValue f, IAtomicValue t, DynamicContext c)
    {
        if (!Atomics.IsIntegerFamily(f.Type) || !Atomics.IsIntegerFamily(t.Type))
            throw new XPathDynamicException("XPTY0004", "Range operand must be xs:integer");
        System.Numerics.BigInteger from = f is XsBigInteger fb ? fb.Value : ((XsInteger)f).Value;
        System.Numerics.BigInteger to = t is XsBigInteger tb ? tb.Value : ((XsInteger)t).Value;
        if (from > to) return Seq.Empty;
        var count = to - from + 1;
        if (c.Limits?.MaxSequenceLength is { } maxSeq && count > maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(long.MaxValue, maxSeq);
        if (count > 10_000_000) throw new XPathDynamicException("XPDY0130", "Range exceeds the implementation limit on sequence length");
        var items = new IItem[(int)count];
        for (int i = 0; i < items.Length; i++) items[i] = (IItem)Atomics.MakeInteger(from + i, XsType.Integer);
        return Seq.Of(items);
    }

    private static long RangeBound(IAtomicValue v)
    {
        if (v is XsInteger i) return i.Value;
        if (v is XsUntypedAtomic u && Atomics.Cast(u, XsType.Integer) is XsInteger j) return j.Value;
        throw new XPathDynamicException("XPTY0004", $"Range operand must be xs:integer, found {v.Type}");
    }

    private static ISequence EvalUnary(Unary u, DynamicContext c)
    {
        if (c.XPath10Compatibility)
        {
            var n = XPath10Compat.ArithmeticOperand(Eval(u.Operand, c));
            return u.Negate ? Atomics.Negate(n) : AtomicTypes.IsNumeric(n) ? n : throw new XPathDynamicException("XPTY0004", $"Unary plus is not defined for {n.Type}");
        }
        var a = AtomizeOpt(Eval(u.Operand, c));
        if (a == null) return Seq.Empty;
        if (u.Negate) return Atomics.Negate(a);
        if (a is XsUntypedAtomic) return Atomics.Cast(a, XsType.Double);
        if (!AtomicTypes.IsNumeric(a)) throw new XPathDynamicException("XPTY0004", $"Unary plus is not defined for {a.Type}");
        return a;
    }

    // ------------------------------------------------------------------ binary operators

    private static ISequence EvalBinary(Binary b, DynamicContext c)
    {
        var op = b.Op;
        switch (op)
        {
            case BinaryOp.Or:
                return XsBoolean.Of(EvalEbv(b.Left, c) || EvalEbv(b.Right, c));
            case BinaryOp.And:
                return XsBoolean.Of(EvalEbv(b.Left, c) && EvalEbv(b.Right, c));
            case >= BinaryOp.GenEq and <= BinaryOp.GenGe:
                if (c.XPath10Compatibility) return XsBoolean.Of(XPath10Compat.GeneralCompare(op, Eval(b.Left, c), Eval(b.Right, c), c.Static.NonCodepointDefaultCollation, c.Limits?.Budget));
                if ((b.Left is Range || b.Right is Range) && TryRangeCompare(b, c) is { } shortcut) return shortcut;
                return XsBoolean.Of(Atomics.GeneralCompare(op, Eval(b.Left, c), Eval(b.Right, c), c.Static.NonCodepointDefaultCollation, b.Left is VarRef, b.Right is VarRef, c.Namespaces, c.Static.LanguageVersion >= XPathLanguageVersion.XPath31, c.Limits?.Budget));
            case >= BinaryOp.ValEq and <= BinaryOp.ValGe:
                {
                    var ls = Eval(b.Left, c);
                    var rs = Eval(b.Right, c);
                    var l = AtomizeOpt(ls);
                    var r = AtomizeOpt(rs);
                    if (l == null || r == null) return Seq.Empty;
                    return XsBoolean.Of(Atomics.ValueCompare(op, l, r, c.Static.NonCodepointDefaultCollation, c.Static.LanguageVersion >= XPathLanguageVersion.XPath31));
                }
            case BinaryOp.Is or BinaryOp.NodeBefore or BinaryOp.NodeAfter:
                {
                    var ln = SingleNodeOpt(Eval(b.Left, c));
                    var rn = SingleNodeOpt(Eval(b.Right, c));
                    if (ln == null || rn == null) return Seq.Empty;
                    return XsBoolean.Of(op switch
                    {
                        BinaryOp.Is => ln.IsSameNode(rn),
                        BinaryOp.NodeBefore => ln.CompareDocumentOrder(rn) < 0,
                        _ => ln.CompareDocumentOrder(rn) > 0,
                    });
                }
            case BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except:
                return EvalSetOp(op, Eval(b.Left, c), Eval(b.Right, c));
            default:
                {
                    var ls = Eval(b.Left, c);
                    var rs = Eval(b.Right, c);
                    if (c.XPath10Compatibility)
                        return Atomics.Arithmetic(op, XPath10Compat.ArithmeticOperand(ls), XPath10Compat.ArithmeticOperand(rs));
                    var l = AtomizeOpt(ls);
                    var r = AtomizeOpt(rs);
                    if (l == null || r == null) return Seq.Empty;
                    if (op == BinaryOp.Mul && (l is XsBigInteger || r is XsBigInteger) && c.Limits?.MaxStringLength is { } maxDigits)
                        Xslt.XPath.Security.LimitChecks.IntegerProduct(l, r, maxDigits);   // RT-08: refuse a huge product before computing it
                    return Atomics.Arithmetic(op, l, r);
                }
        }
    }

    private static INode? SingleNodeOpt(ISequence s)
    {
        int n = s.Count;
        if (n == 0) return null;
        if (n > 1) throw new XPathDynamicException("XPTY0004", "A sequence of more than one item is not allowed as a node comparison operand");
        return s[0] as INode ?? throw new XPathDynamicException("XPTY0004", "Node comparison requires node operands");
    }

    // ------------------------------------------------------------------ node sequences / set operations

    private static List<INode> ToNodeList(ISequence s, string code = "XPTY0004")
    {
        int n = s.Count;
        var l = new List<INode>(n);
        for (int i = 0; i < n; i++)
            l.Add(s[i] as INode ?? throw new XPathDynamicException(code, "A node sequence was expected but an atomic value was found"));
        return l;
    }

    private static readonly Comparison<INode> DocOrder = static (a, b) => a.CompareDocumentOrder(b);

    /// <summary>Sorts into document order and removes duplicates (skips the sort when already strictly ordered).</summary>
    internal static void SortDistinct(List<INode> l)
    {
        int n = l.Count;
        if (n < 2) return;
        bool ordered = true;
        for (int i = 1; i < n; i++)
            if (l[i - 1].CompareDocumentOrder(l[i]) >= 0) { ordered = false; break; }
        if (ordered) return;
        l.Sort(DocOrder);
        int w = 1;
        for (int r = 1; r < n; r++)
            if (!l[r].IsSameNode(l[w - 1])) l[w++] = l[r];
        if (w < n) l.RemoveRange(w, n - w);
    }

    internal static ISequence NodesToSequence(List<INode> l)
    {
        switch (l.Count)
        {
            case 0: return Seq.Empty;
            case 1: return l[0];
            default:
                var arr = new IItem[l.Count];
                for (int i = 0; i < arr.Length; i++) arr[i] = l[i];
                return new ArraySequence(arr);
        }
    }

    private static ISequence EvalSetOp(BinaryOp op, ISequence left, ISequence right)
    {
        var a = ToNodeList(left);
        var b = ToNodeList(right);
        if (op == BinaryOp.Union)
        {
            a.AddRange(b);
            SortDistinct(a);
            return NodesToSequence(a);
        }
        SortDistinct(a);
        SortDistinct(b);
        bool intersect = op == BinaryOp.Intersect;
        var res = new List<INode>();
        int j = 0;
        for (int i = 0; i < a.Count; i++)
        {
            while (j < b.Count && b[j].CompareDocumentOrder(a[i]) < 0) j++;
            bool match = j < b.Count && b[j].IsSameNode(a[i]);
            if (match == intersect) res.Add(a[i]);
        }
        return NodesToSequence(res);
    }

    // ------------------------------------------------------------------ for / quantified

    private static void EvalFor(For f, int idx, DynamicContext c, ref Seq.Builder b, long maxSeq)
    {
        if (idx == f.Bindings.Length)
        {
            c.TickBudget();   // SEC9: one step per iteration of a for expression
            AddAll(ref b, Eval(f.Return, c));
            if (b.Count > maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(b.Count, maxSeq);
            return;
        }
        ref readonly var bind = ref f.Bindings[idx];
        var seq = Eval(bind.In, c);
        var saved = c.Scope;
        int n = seq.Count;
        for (int i = 0; i < n; i++)
        {
            c.Scope = new VarScope(bind.Var, seq[i], saved);
            EvalFor(f, idx + 1, c, ref b, maxSeq);
        }
        c.Scope = saved;
    }

    private static bool EvalQuantified(Quantified q, int idx, DynamicContext c)
    {
        if (idx == q.Bindings.Length) return EvalEbv(q.Satisfies, c);
        ref readonly var bind = ref q.Bindings[idx];
        var saved = c.Scope;
        if (bind.In is Path ip && LazyPathNodes(ip, c) is { } lazy)
        {
            // some/every over a descendant path: stop at the first decisive node instead of building the whole sequence (the path is evaluated in the scope of the binding)
            using var en = lazy.GetEnumerator();
            while (true)
            {
                c.Scope = saved;
                if (!en.MoveNext()) break;
                c.TickBudget();   // R1: one step per iteration of a quantified expression
                c.Scope = new VarScope(bind.Var, en.Current, saved);
                bool r = EvalQuantified(q, idx + 1, c);
                if (q.Every ? !r : r) { c.Scope = saved; return !q.Every; }
            }
            c.Scope = saved;
            return q.Every;
        }
        var seq = Eval(bind.In, c);
        int n = seq.Count;
        for (int i = 0; i < n; i++)
        {
            c.TickBudget();   // R1: one step per iteration of a quantified expression
            c.Scope = new VarScope(bind.Var, seq[i], saved);
            bool r = EvalQuantified(q, idx + 1, c);
            if (q.Every ? !r : r) { c.Scope = saved; return !q.Every; }
        }
        c.Scope = saved;
        return q.Every;
    }

    // ------------------------------------------------------------------ predicates / filter

    private static bool IsNumericItem(IItem i, out IAtomicValue a)
    {
        if (i is IAtomicValue v && AtomicTypes.IsNumeric(v)) { a = v; return true; }
        a = null!;
        return false;
    }

    private static bool PositionMatches(IAtomicValue a, int pos) => a switch
    {
        XsInteger i => i.Value == pos,
        XsDecimal d => !d.IsBig && d.Value == pos,
        XsDouble d => d.Value == pos,
        XsFloat f => f.Value == pos,
        Xslt.XPath.Schema.XsAnnotated l => PositionMatches(l.Value, pos),   // a schema type label does not change the position
        _ => false,
    };

    /// <summary>Filters <paramref name="items"/> in place by one predicate. Leaves the focus modified; callers restore it.</summary>
    private static void ApplyPredicate<T>(List<T> items, Expr pred, DynamicContext c) where T : class, IItem
    {
        int size = items.Count;
        if (size == 0) return;
        if (pred is Literal { Value: XsInteger lit })
        {
            long k = lit.Value;
            if (k >= 1 && k <= size) { var keep = items[(int)k - 1]; items.Clear(); items.Add(keep); }
            else items.Clear();
            return;
        }
        int w = 0;
        for (int i = 0; i < size; i++)
        {
            var item = items[i];
            c.TickBudget();   // R1: one step per item a predicate is tested on
            c.ContextItem = item; c.Position = i + 1; c.Size = size;
            var r = Eval(pred, c);
            bool keep;
            if (r.Count == 1 && IsNumericItem(r[0], out var num)) keep = PositionMatches(num, i + 1);
            else keep = Atomics.EffectiveBooleanValue(r);
            if (keep) items[w++] = item;
        }
        if (w < size) items.RemoveRange(w, size - w);
    }

    private static ISequence EvalSimpleMap(SimpleMap m, DynamicContext c)
    {
        var left = Eval(m.Left, c);
        int n = left.Count;
        if (n == 0) return Seq.Empty;
        var item = c.ContextItem; int pos = c.Position, size = c.Size;
        var b = new Seq.Builder();
        long maxSeq = c.Limits?.MaxSequenceLength ?? long.MaxValue;   // SEC5: read once, outside the loop
        try
        {
            for (int i = 0; i < n; i++)
            {
                c.TickBudget();   // R1: one step per item of the left operand of '!'
                c.ContextItem = left[i]; c.Position = i + 1; c.Size = n;
                AddAll(ref b, Eval(m.Right, c));
                if (b.Count > maxSeq) Xslt.XPath.Security.LimitChecks.Sequence(b.Count, maxSeq);
            }
        }
        finally { c.ContextItem = item; c.Position = pos; c.Size = size; }
        return b.ToSequence();
    }

    private static ISequence EvalFilter(Filter f, DynamicContext c)
    {
        if (f.Predicates.Length == 1 && f.Primary is Path && TryFirstFilter(f, c, out var first)) return first;   // B3: (path)[1]
        var seq = Eval(f.Primary, c);
        int n = seq.Count;
        if (n == 0) return seq;
        var list = new List<IItem>(n);
        for (int i = 0; i < n; i++) list.Add(seq[i]);
        var item = c.ContextItem; int pos = c.Position, size = c.Size;
        foreach (var pred in f.Predicates)
        {
            ApplyPredicate(list, pred, c);
            if (list.Count == 0) break;
        }
        c.ContextItem = item; c.Position = pos; c.Size = size;
        return Seq.Of(list);
    }

    // ------------------------------------------------------------------ paths

    private static ISequence EvalPath(Path p, DynamicContext c)
    {
        ISequence cur;
        string firstError = "XPTY0019";
        var steps = p.Steps;
        if (p.Rooted)
        {
            var ci = c.ContextItem ?? throw NoContext();
            if (ci is not INode cn) throw new XPathDynamicException("XPTY0020", "The context item of a rooted path is not a node");
            INode root = cn;
            for (var par = root.Parent; par != null; par = par.Parent) root = par;
            if (root.Kind != NodeKind.Document) throw new XPathDynamicException("XPDY0050", "The root of the context node is not a document node");
            cur = root;
        }
        else if (p.Start != null)
        {
            cur = Eval(p.Start, c);
        }
        else
        {
            cur = c.ContextItem ?? throw NoContext();
            firstError = "XPTY0020";
        }

        var savedItem = c.ContextItem; int savedPos = c.Position, savedSize = c.Size;
        for (int i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            c.TickBudget();   // SEC9: one step per path step
            if (step.AxisStep is { } ax)
            {
                // '//name' (descendant-or-self::node()/child::name without predicates) == descendant::name
                if (IsDescendantFold(steps, i))
                {
                    var next = steps[i + 1].AxisStep!.Value;
                    cur = EvalAxisStep(new Step(Axis.Descendant, next.Test, next.Predicates), cur, c, i == 0 ? firstError : "XPTY0019");
                    i++;
                    continue;
                }
                cur = EvalAxisStep(ax, cur, c, i == 0 ? firstError : "XPTY0019");
            }
            else
            {
                cur = EvalExprStep(step.Expression!, cur, c, i == 0 ? firstError : "XPTY0019", i == steps.Length - 1);
            }
            if (cur.Count == 0 && i + 1 < steps.Length)
            {
                // Remaining steps cannot add anything, but a later non-node step would not raise errors on empty input either.
                c.ContextItem = savedItem; c.Position = savedPos; c.Size = savedSize;
                return Seq.Empty;
            }
        }
        c.ContextItem = savedItem; c.Position = savedPos; c.Size = savedSize;
        return cur;
    }

    private static ISequence EvalAxisStep(in Step st, ISequence input, DynamicContext c, string badInputCode)
    {
        int n = input.Count;
        var output = new List<INode>();
        var axis = st.Axis;
        var preds = st.Predicates;
        var schema = AtomicTypes.UsesSchema(st.Test) ? c.Schema : null;   // read once per step: only typed and schema kind tests need it
        for (int i = 0; i < n; i++)
        {
            var node = input[i] as INode ?? throw new XPathDynamicException(badInputCode, "An axis step was applied to a non-node item");
            // Filter in place when this is the first result list; otherwise collect separately to keep positions per context node.
            var target = preds.Length == 0 || output.Count == 0 ? output : new List<INode>();
            foreach (var m in NodeAxes.Select(node, axis))
                if (AtomicTypes.Matches(m, st.Test, axis, schema)) target.Add(m);
            if (preds.Length > 0)
            {
                var si = c.ContextItem; int sp = c.Position, ss = c.Size;
                foreach (var pred in preds)
                {
                    ApplyPredicate(target, pred, c);
                    if (target.Count == 0) break;
                }
                c.ContextItem = si; c.Position = sp; c.Size = ss;
                if (!ReferenceEquals(target, output)) output.AddRange(target);
            }
        }
        if (n == 1)
        {
            if (NodeAxes.IsReverse(axis)) output.Reverse();
        }
        else SortDistinct(output);
        return NodesToSequence(output);
    }

    private static ISequence EvalExprStep(Expr expr, ISequence input, DynamicContext c, string badInputCode, bool last = true)
    {
        int n = input.Count;
        var b = new Seq.Builder();
        bool anyNode = false, anyAtomic = false;
        for (int i = 0; i < n; i++)
        {
            var item = input[i];
            if (item is not INode) throw new XPathDynamicException(badInputCode, "A path step was applied to a non-node item");
            c.ContextItem = item; c.Position = i + 1; c.Size = n;
            var r = Eval(expr, c);
            int rn = r.Count;
            for (int k = 0; k < rn; k++)
            {
                var x = r[k];
                if (x is INode) anyNode = true; else anyAtomic = true;
                b.Add(x);
            }
        }
        if (anyNode && anyAtomic)
            throw new XPathDynamicException(last ? "XPTY0018" : "XPTY0019", last ? "The result of a path step contains both nodes and atomic values" : "A path step that is not the last yields atomic values mixed with nodes");
        var res = b.ToSequence();
        if (!anyNode || res.Count < 2) return res;
        var nodes = new List<INode>(res.Count);
        for (int i = 0; i < res.Count; i++) nodes.Add((INode)res[i]);
        SortDistinct(nodes);
        return NodesToSequence(nodes);
    }

    // ------------------------------------------------------------------ sequence types

    internal static bool Matches(ISequence v, SequenceType t, Xslt.XPath.Schema.ISchemaContext? schema = null) => SequenceTypeModel.Matches(v, t, schema);

    // ------------------------------------------------------------------ XPath 3.1: maps, arrays, lookup

    private static ISequence EvalMapConstructor(MapConstructor mc, DynamicContext c)
    {
        var b = new XdmMap.Builder();
        foreach (var entry in mc.Entries)
        {
            var k = Atomics.AtomizeToSequence(Eval(entry.Key, c));
            if (k.Count != 1) throw new XPathDynamicException("XPTY0004", $"A map key must be a single atomic value, found a sequence of {k.Count} items");
            var key = (IAtomicValue)k[0];
            if (!b.TryAdd(key, Eval(entry.Value, c)))
                throw new XPathDynamicException("XQDY0137", $"Duplicate key {key.StringValue} in a map constructor");
        }
        return b.ToMap();
    }

    private static ISequence EvalSquareArray(SquareArrayConstructor sa, DynamicContext c)
    {
        if (sa.Members.Length == 0) return XdmArray.Empty;
        var members = new ISequence[sa.Members.Length];
        for (int i = 0; i < members.Length; i++) members[i] = Eval(sa.Members[i], c);
        return XdmArray.Of(members);
    }

    private static ISequence EvalCurlyArray(CurlyArrayConstructor ca, DynamicContext c)
    {
        if (ca.Body == null) return XdmArray.Empty;
        var s = Eval(ca.Body, c);
        var members = new ISequence[s.Count];
        for (int i = 0; i < members.Length; i++) members[i] = s[i];
        return XdmArray.Of(members);
    }

    private static ISequence EvalLookup(Lookup l, DynamicContext c) => ApplyLookup(Eval(l.Input, c), l.Key, c);

    private static ISequence EvalUnaryLookup(UnaryLookup l, DynamicContext c) =>
        ApplyLookup(c.ContextItem ?? throw NoContext(), l.Key, c);

    /// <summary>The lookup operator (XPath 3.1 section 3.11.3): for each map or array in the input, the value or member for each key, concatenated.</summary>
    private static ISequence ApplyLookup(ISequence input, LookupKey key, DynamicContext c)
    {
        IAtomicValue[]? keys = key.Key == null ? null : Atomics.Atomize(Eval(key.Key, c));
        var b = new Seq.Builder();
        for (int i = 0; i < input.Count; i++)
        {
            switch (input[i])
            {
                case XdmMap m:
                    if (keys == null) foreach (var e in m.Entries) AddAll(ref b, e.Value);
                    else foreach (var k in keys) AddAll(ref b, m.Get(k));
                    break;
                case XdmArray a:
                    if (keys == null) foreach (var member in a.Members) AddAll(ref b, member);
                    else foreach (var k in keys) AddAll(ref b, a.Get(ArrayIndex(k)));
                    break;
                default:
                    throw new XPathDynamicException("XPTY0004", "The operand of a lookup is not a map or an array");
            }
        }
        return b.ToSequence();
    }

    private static long ArrayIndex(IAtomicValue k)
    {
        if (k is XsUntypedAtomic) k = Atomics.Cast(k, XsType.Integer);
        if (k is XsInteger i) return i.Value;
        if (k is XsBigInteger) return long.MaxValue; // beyond any array: FOAY0001
        throw new XPathDynamicException("XPTY0004", $"An array lookup key must be an xs:integer, found {k.Type}");
    }

    // ------------------------------------------------------------------ cast / castable

    private static XsType ResolveCastTarget(QName name)
    {
        if (AtomicTypes.TryResolve(name, out var t)) return t;
        var (code, message) = AtomicTypes.CastTargetError(name)!.Value;
        throw new XPathDynamicException(code, message); // normally caught at compile time by XPathExpression.Compile
    }

    private static ISequence EvalCast(Cast cs, DynamicContext c)
    {
        if (AtomicTypes.IsStampType(cs.Target))
        {
            var sa = AtomizeOpt(Eval(cs.Operand, c));
            if (sa == null) return cs.AllowEmpty ? Seq.Empty : throw new XPathDynamicException("XPTY0004", "Cast of an empty sequence to a type that does not allow empty");
            return AtomicTypes.CastToStamp(sa, c);
        }
        if (AtomicTypes.IsErrorType(cs.Target))
        {
            // xs:error has no values: only the empty sequence casts to it (when the type is optional)
            if (AtomizeOpt(Eval(cs.Operand, c)) == null)
                return cs.AllowEmpty ? Seq.Empty : throw new XPathDynamicException("XPTY0004", "Cast of an empty sequence to a type that does not allow empty");
            throw new XPathDynamicException("FORG0001", "No value can be cast to xs:error");
        }
        if (c.Static.LanguageVersion >= XPathLanguageVersion.XPath30 && AtomicTypes.TryResolveList(cs.Target, out var listItem))
        {
            var la = AtomizeOpt(Eval(cs.Operand, c));
            if (la == null) return cs.AllowEmpty ? Seq.Empty : throw new XPathDynamicException("XPTY0004", "Cast of an empty sequence to a type that does not allow empty");
            return AtomicTypes.CastToList(la, listItem, c);
        }
        bool numeric = AtomicTypes.IsNumericUnion(cs.Target);
        XsType target = XsType.Double;
        if (!numeric && !AtomicTypes.TryResolve(cs.Target, out target))
        {
            if (AtomicTypes.TryResolveSchemaType(cs.Target, c.Schema, out var userType))
            {
                var sa = AtomizeOpt(Eval(cs.Operand, c));
                if (sa == null) return cs.AllowEmpty ? Seq.Empty : throw new XPathDynamicException("XPTY0004", "Cast of an empty sequence to a type that does not allow empty");
                return SchemaCasting.Cast(sa, userType, c);
            }
            target = ResolveCastTarget(cs.Target);
        }
        var v = Eval(cs.Operand, c);
        var a = AtomizeOpt(v);
        if (a == null)
        {
            if (cs.AllowEmpty) return Seq.Empty;
            throw new XPathDynamicException("XPTY0004", "Cast of an empty sequence to a type that does not allow empty");
        }
        if (numeric && AtomicTypes.IsNumeric(a)) return a;   // xs:numeric: a member of the union stays as it is, anything else becomes xs:double
        if (c.Static.LanguageVersion < XPathLanguageVersion.XPath30) CheckQNameCastSource(cs.Operand, a, target);
        return CastAtomic(a, target, c);
    }

    private static bool EvalCastable(Castable ca, DynamicContext c)
    {
        if (AtomicTypes.IsErrorType(ca.Target)) { int items = Eval(ca.Operand, c).Count; return ca.AllowEmpty && items == 0; }
        if (AtomicTypes.IsStampType(ca.Target))
        {
            var sv = Eval(ca.Operand, c);
            if (Atomics.ContainsArray(sv)) sv = Atomics.AtomizeToSequence(sv);
            if (sv.Count == 0) return ca.AllowEmpty;
            if (sv.Count > 1) return false;
            try { AtomicTypes.CastToStamp(Atomics.AtomizeItem(sv[0]), c); return true; }
            catch (XPathDynamicException e) when (e is not Security.SecurityPolicyException) { return false; }   // RT-09: a policy limit is not "cannot be cast"
        }
        if (c.Static.LanguageVersion >= XPathLanguageVersion.XPath30 && AtomicTypes.TryResolveList(ca.Target, out var listItem))
        {
            var lv = Eval(ca.Operand, c);
            if (Atomics.ContainsArray(lv)) lv = Atomics.AtomizeToSequence(lv);
            if (lv.Count == 0) return ca.AllowEmpty;
            if (lv.Count > 1) return false;
            try { AtomicTypes.CastToList(Atomics.AtomizeItem(lv[0]), listItem, c); return true; }
            catch (XPathDynamicException e) when (e is not Security.SecurityPolicyException) { return false; }
        }
        bool numeric = AtomicTypes.IsNumericUnion(ca.Target);
        XsType target = XsType.Double;
        ISchemaType? userTarget = null;
        if (!numeric && !AtomicTypes.TryResolve(ca.Target, out target))
        {
            if (!AtomicTypes.TryResolveSchemaType(ca.Target, c.Schema, out userTarget)) target = ResolveCastTarget(ca.Target);
        }
        var v = Eval(ca.Operand, c);
        if (Atomics.ContainsArray(v)) v = Atomics.AtomizeToSequence(v);
        if (v.Count == 0) return ca.AllowEmpty;
        if (v.Count > 1) return false;
        try
        {
            var a = Atomics.AtomizeItem(v[0]);
            if (userTarget != null) { SchemaCasting.Cast(a, userTarget, c); return true; }
            if (numeric && AtomicTypes.IsNumeric(a)) return true;
            if (c.Static.LanguageVersion < XPathLanguageVersion.XPath30) CheckQNameCastSource(ca.Operand, a, target);
            CastAtomic(a, target, c);
            return true;
        }
        catch (XPathDynamicException e) when (e is not Security.SecurityPolicyException) { return false; }
    }

    /// <summary>XPath 2.0 F&amp;O 17.1.1: a cast to xs:QName accepts only an xs:QName or a string literal operand.</summary>
    private static void CheckQNameCastSource(Expr operand, IAtomicValue a, XsType target)
    {
        if (target == XsType.QName && a is not XsQName && operand is not Literal { Value: XsString })
            throw new XPathDynamicException("XPTY0004", "Cast to xs:QName requires a string literal or an xs:QName operand");
    }

    /// <summary>Casts one atomic value; xs:QName from strings resolves prefixes via the context namespaces.</summary>
    internal static IAtomicValue CastAtomic(IAtomicValue a, XsType target, DynamicContext c)
    {
        // XSD 1.1 (the 3.1 engine) accepts "+INF" as xs:double and xs:float; XSD 1.0 does not.
        if (target is XsType.Double or XsType.Float && a is XsString or XsUntypedAtomic && c.Static.LanguageVersion >= XPathLanguageVersion.XPath31 && c.Static.Xsd11
            && a.StringValue.Trim(' ', '\t', '\n', '\r') == "+INF")
            return target == XsType.Double ? XsDouble.Of(double.PositiveInfinity) : new XsFloat(float.PositiveInfinity);
        if (target == XsType.QName && a is XsString or XsUntypedAtomic)
        {
            var s = a.StringValue.Trim(' ', '\t', '\n', '\r');
            int colon = s.IndexOf(':');
            if (colon > 0)
            {
                string prefix = s[..colon], local = s[(colon + 1)..];
                if (!IsNcName(prefix) || !IsNcName(local)) throw new XPathDynamicException("FORG0001", $"Invalid xs:QName \"{s}\"");
                if (c.Namespaces == null || !c.Namespaces.TryResolve(prefix, out var uri))
                    throw new XPathDynamicException("FONS0004", $"No namespace binding for prefix \"{prefix}\"");
                return new XsQName(new QName(uri, local, prefix));
            }
            if (!IsNcName(s)) throw new XPathDynamicException("FORG0001", $"Invalid xs:QName \"{s}\"");
            return new XsQName(new QName(c.Namespaces?.DefaultElementNamespace ?? "", s));
        }
        if (c.Limits is { } lim && a is XsString or XsUntypedAtomic && (target == XsType.Decimal || Atomics.IsIntegerFamily(target)))
            Security.LimitChecks.NumberLexical(a.StringValue.Length, lim.MaxStringLength);   // SECREV2-2: policy only
        return Atomics.Cast(a, target);
    }

    private static bool IsNcName(string s)
    {
        if (s.Length == 0) return false;
        try { System.Xml.XmlConvert.VerifyNCName(s); return true; }
        catch (System.Xml.XmlException) { return false; }
    }
}

/// <summary>Lazy integer range for the 'to' operator: no per-item storage.</summary>
internal sealed class RangeSequence(long start, int count) : ISequence
{
    void ISequence.Seal() { }
    public int Count => count;
    public long Start => start;
    public IItem this[int index]
    {
        get
        {
            if ((uint)index >= (uint)count) throw new ArgumentOutOfRangeException(nameof(index));
            return XsInteger.Of(start + index);
        }
    }
    public IEnumerator<IItem> GetEnumerator()
    {
        for (int i = 0; i < count; i++) yield return XsInteger.Of(start + i);
    }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
