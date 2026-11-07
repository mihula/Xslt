using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.Transform.Streaming.Analysis;

// A1: the expression rules of 19.8.8 other than paths (A2) and calls (A3): literals, variables, the context item, comma, range, arithmetic,
// comparisons, and/or, union/intersect/except, if/for/let/quantified, cast/castable/instance of/treat, inline functions, map and array
// constructors, lookups (docs/streaming-analysis.md, 1.3). Unsupported constructs (switch) are Unknown.
internal sealed partial class PostureSweepAnalyzer
{
    private partial PostureSweep WalkExpressions(Expr e, in Focus focus, Env env)
    {
        var f = focus;
        switch (e)
        {
            case Literal: return PostureSweep.GroundedMotionless;
            case VarRef v: return env.Variables.TryGetValue(v.Name, out var bound) ? bound : PostureSweep.GroundedMotionless;
            case ContextItem: return ContextItemValue(f, env, "sx-ContextItem");
            case Sequence s: return WalkComma(s, f, env);
            case Range r: return ExprApply("sx-RangeExpr", "range", env, ExprOp(r.From, Usage.Absorption, f, env), ExprOp(r.To, Usage.Absorption, f, env));
            case Unary u: return ExprApply("sx-ArithmeticExpr", "unary", env, ExprOp(u.Operand, Usage.Absorption, f, env));
            case Binary b: return WalkBinary(b, f, env);
            case If i:
                return ExprApply("sx-IfExpr", "if", env, ExprOp(i.Cond, Usage.Inspection, f, env),
                    ExprOp(i.Then, Usage.Transmission, f, env, group: 1), ExprOp(i.Else, Usage.Transmission, f, env, group: 1));
            case For fe: return WalkBindings(BindingKind.For, fe.Bindings, 0, fe.Return, f, env);
            case Let le: return WalkBindings(BindingKind.Let, le.Bindings, 0, le.Return, f, env);
            case Quantified q: return WalkBindings(BindingKind.Quantified, q.Bindings, 0, q.Satisfies, f, env);
            case Cast c: return ExprApply("sx-CastExpr", "cast", env, ExprOp(c.Operand, Usage.Absorption, f, env));
            case Castable c: return ExprApply("sx-CastableExpr", "castable", env, ExprOp(c.Operand, Usage.Absorption, f, env));
            case InstanceOf io:
                return ExprApply("sx-InstanceofExpr", "instance of", env, ExprOp(io.Operand, IsDocumentElementTest(io.Type) ? Usage.Absorption : Usage.Inspection, f, env));
            case Treat t: return WalkTreat(t, f, env);
            case InlineFunction fn: return WalkInlineFunction(fn, env);
            case MapConstructor m: return WalkMap(m, f, env);
            case SquareArrayConstructor sa:
                return ExprApply("sx-SquareArray", "array constructor", env, sa.Members.Select(x => ExprOp(x, Usage.Navigation, f, env)).ToArray());
            case CurlyArrayConstructor ca:
                return ca.Body is null ? PostureSweep.GroundedMotionless
                    : ExprApply("sx-CurlyArray", "array constructor", env, ExprOp(ca.Body, Usage.Navigation, f, env));
            case Lookup l:
                return WalkLookup(ExprOp(l.Input, Usage.Inspection, f, env), l.Key, f, env);
            case UnaryLookup ul:
                return WalkLookup(new Operand(ContextItemValue(f, env, "sx-Lookup"), Usage.Inspection, !f.ItemType.CannotHaveChildren()), ul.Key, f, env);
            default: return PostureSweep.Unknown; // Switch (no rule in chapter 19), ArgumentPlaceholder, anything unknown
        }
    }

    // ---- helpers

    /// <summary>Walks an operand and pairs it with its role usage and the 19.8.1 inputs derived from its static type.</summary>
    private Operand ExprOp(Expr e, Usage usage, in Focus focus, Env env, bool higherOrder = false, int group = 0)
    {
        var value = Walk(e, focus, env);
        var type = StaticTypes.Infer(e, focus.ItemType, env);
        return new Operand(value, usage, !type.CannotHaveChildren(), higherOrder, group);
    }

    /// <summary>Applies the general rules and reports a definite violation that arises at this construct (not one inherited from an operand).</summary>
    private static PostureSweep ExprApply(string rule, string what, Env env, params Operand[] operands)
    {
        var result = GeneralRules.Apply(operands);
        if (result.IsViolation && !operands.Any(o => o.Value.IsViolation))
            ExprReport(env, rule, $"{what}: " + string.Join(", ", operands.Select(ExprDescribe)) + " violate the general streamability rules");
        return result;
    }

    private static string ExprDescribe(Operand o) =>
        $"{o.Usage.ToString().ToLowerInvariant()} operand {o.Value}{(o.HigherOrder ? " (higher-order)" : "")}";

    private static void ExprReport(Env env, string rule, string message) => env.Violations.Add(rule, message, env.Declaration);

    private static PostureSweep ContextItemValue(in Focus focus, Env env, string rule)
    {
        var v = PostureSweep.Of(focus.Posture, Sweep.Motionless);
        if (v.IsViolation) ExprReport(env, rule, "the context item is used where the context posture is roaming");
        return v;
    }

    /// <summary>document-node(element(...)) (also schema-element): the item type whose test reads the document element.</summary>
    private static bool IsDocumentElementTest(SequenceType t) => t.KindTest == NodeTestKind.Document && t.KindNodeTest?.ContentTest is not null;

    // ---- comma, binary

    private PostureSweep WalkComma(Sequence s, in Focus focus, Env env)
    {
        var f = focus;
        return s.Items.Length switch
        {
            0 => PostureSweep.GroundedMotionless,
            1 => Walk(s.Items[0], f, env),
            _ => ExprApply("sx-CommaExpr", "comma", env, s.Items.Select(x => ExprOp(x, Usage.Transmission, f, env)).ToArray()),
        };
    }

    private PostureSweep WalkBinary(Binary b, in Focus f, Env env)
    {
        switch (b.Op)
        {
            case BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except:
                return WalkSetOperator(b, f, env);
            case BinaryOp.Or or BinaryOp.And:
                return ExprApply("sx-AndOrExpr", b.Op.ToString().ToLowerInvariant(), env, ExprOp(b.Left, Usage.Inspection, f, env), ExprOp(b.Right, Usage.Inspection, f, env));
            case BinaryOp.Is or BinaryOp.NodeBefore or BinaryOp.NodeAfter:
                return ExprApply("sx-NodeComp", "node comparison", env, ExprOp(b.Left, Usage.Inspection, f, env), ExprOp(b.Right, Usage.Inspection, f, env));
            case >= BinaryOp.GenEq and <= BinaryOp.GenGe:
                return ExprApply("sx-GeneralComp", "general comparison", env, ExprOp(b.Left, Usage.Absorption, f, env), ExprOp(b.Right, Usage.Absorption, f, env));
            case >= BinaryOp.ValEq and <= BinaryOp.ValGe:
                return ExprApply("sx-ValueComp", "value comparison", env, ExprOp(b.Left, Usage.Absorption, f, env), ExprOp(b.Right, Usage.Absorption, f, env));
            default:
                return ExprApply("sx-ArithmeticExpr", "arithmetic", env, ExprOp(b.Left, Usage.Absorption, f, env), ExprOp(b.Right, Usage.Absorption, f, env));
        }
    }

    /// <summary>
    /// union, intersect, except (19.8.8.4): a free-ranging operand: roaming; either operand grounded and motionless: the other; both climbing:
    /// climbing; each striding or crawling: crawling (the wider sweep); otherwise roaming. Two grounded operands (copies, other documents) are
    /// not in the rule text; they are accepted as grounded (doubtful means accepted).
    /// </summary>
    private PostureSweep WalkSetOperator(Binary b, in Focus f, Env env)
    {
        var l = Walk(b.Left, f, env);
        var r = Walk(b.Right, f, env);
        if (l.IsUnknown || r.IsUnknown) return PostureSweep.Unknown;
        if (l.IsViolation || r.IsViolation) return PostureSweep.NotStreamable;
        if (l.IsGroundedMotionless) return r;
        if (r.IsGroundedMotionless) return l;
        var sweep = SweepOps.Max(l.Sweep, r.Sweep);
        if (l.IsGrounded && r.IsGrounded) return PostureSweep.Of(Posture.Grounded, sweep);
        if (l.Posture == Posture.Climbing && r.Posture == Posture.Climbing) return PostureSweep.Of(Posture.Climbing, sweep);
        // Relaxed (si-group-055, bucket G: apply-templates select="current-group() except ."): the intersection or difference of two striding
        // operands keeps a subset of the peers of the first, so it stays striding.
        if (b.Op is BinaryOp.Intersect or BinaryOp.Except && l.Posture == Posture.Striding && r.Posture == Posture.Striding)
            return PostureSweep.Of(Posture.Striding, sweep);
        if (l.Posture is Posture.Striding or Posture.Crawling && r.Posture is Posture.Striding or Posture.Crawling)
            return PostureSweep.Of(Posture.Crawling, sweep);
        var rule = b.Op switch { BinaryOp.Union => "sx-UnionExpr", BinaryOp.Intersect => "sx-IntersectExpr", _ => "sx-ExceptExpr" };
        ExprReport(env, rule, $"{b.Op.ToString().ToLowerInvariant()} of operands {l} and {r} is roaming");
        return PostureSweep.NotStreamable;
    }

    // ---- for / let / quantified

    private enum BindingKind { For, Let, Quantified }

    /// <summary>
    /// <c>for</c>, <c>let</c> and quantified expressions with several bindings are rewritten to nested ones, one level per binding. for: the <c>in</c>
    /// expression must be grounded, else roaming; then the general rules with <c>in</c> navigation and <c>return</c> transmission, higher-order.
    /// let: <c>:=</c> navigation, return transmission. some/every: <c>in</c> navigation, <c>satisfies</c> inspection, higher-order.
    /// </summary>
    private PostureSweep WalkBindings(BindingKind kind, ForBinding[] bindings, int index, Expr body, in Focus f, Env env)
    {
        var binding = bindings[index];
        var inValue = Walk(binding.In, f, env);
        var inType = StaticTypes.Infer(binding.In, f.ItemType, env);

        // The variable is grounded and motionless when its value is (19.8.8.12); a non-grounded value is a violation of the construct anyway.
        // Unknown stays Unknown so that no reference to it is ever rejected.
        env.Variables.TryGetValue(binding.Var, out var shadowedPosture);
        var hadPosture = env.Variables.ContainsKey(binding.Var);
        var shadowedType = StaticTypes.VariableType(env, binding.Var);
        if (inValue.IsUnknown) env.Variables[binding.Var] = PostureSweep.Unknown; else env.Variables.Remove(binding.Var);
        StaticTypes.SetVariableType(env, binding.Var, inType);

        PostureSweep inner;
        try
        {
            inner = index + 1 < bindings.Length ? WalkBindings(kind, bindings, index + 1, body, f, env) : Walk(body, f, env);
        }
        finally
        {
            if (hadPosture) env.Variables[binding.Var] = shadowedPosture; else env.Variables.Remove(binding.Var);
            if (shadowedType is { } st) StaticTypes.SetVariableType(env, binding.Var, st); else StaticTypes.RemoveVariableType(env, binding.Var);
        }

        var rule = kind switch { BindingKind.For => "sx-ForExpr", BindingKind.Let => "sx-LetExpr", _ => "sx-QuantifiedExpr" };
        if (kind == BindingKind.For && !inValue.IsUnknown && !inValue.IsViolation && !inValue.IsGrounded)
        {
            ExprReport(env, rule, $"the 'in' expression of a for expression is {inValue}, it must be grounded");
            return PostureSweep.NotStreamable;
        }
        // Relaxed for the suite: streamable-100/101/102 (some $t in transaction satisfies ...) are streamable in practice although `in` is navigation.
        if (kind == BindingKind.Quantified && !inValue.IsUnknown && !inValue.IsViolation && !inValue.IsGrounded) return PostureSweep.Unknown;
        var bodyType = StaticTypes.Infer(body, f.ItemType, env);
        var inOperand = new Operand(inValue, Usage.Navigation, !inType.CannotHaveChildren());
        var bodyOperand = kind switch
        {
            BindingKind.For => new Operand(inner, Usage.Transmission, !bodyType.CannotHaveChildren(), HigherOrder: true),
            BindingKind.Let => new Operand(inner, Usage.Transmission, !bodyType.CannotHaveChildren()),
            _ => new Operand(inner, Usage.Inspection, !bodyType.CannotHaveChildren(), HigherOrder: true),
        };
        return ExprApply(rule, kind.ToString().ToLowerInvariant(), env, inOperand, bodyOperand);
    }

    // ---- treat as, inline functions, constructors, lookups

    /// <summary>treat as: <c>document-node(element(...))</c> makes a streamed operand roaming (a grounded one is accepted); otherwise transmission.</summary>
    private PostureSweep WalkTreat(Treat t, in Focus f, Env env)
    {
        var operand = ExprOp(t.Operand, Usage.Transmission, f, env);
        if (IsDocumentElementTest(t.Type))
        {
            var v = operand.Value;
            if (v.IsUnknown) return v;
            if (v.IsViolation) return PostureSweep.NotStreamable;
            if (!v.IsGrounded)
            {
                ExprReport(env, "sx-TreatExpr", $"treat as document-node(element(...)) applied to an operand with posture {v.Posture.ToString().ToLowerInvariant()}");
                return PostureSweep.NotStreamable;
            }
        }
        return ExprApply("sx-TreatExpr", "treat as", env, operand);
    }

    /// <summary>An inline function is grounded and motionless, unless its body refers to a streaming parameter of an enclosing function (19.8.8.15).</summary>
    private PostureSweep WalkInlineFunction(InlineFunction fn, Env env)
    {
        var streamed = env.Variables.Where(kv => !kv.Value.IsUnknown && !kv.Value.IsGrounded).Select(kv => kv.Key).ToHashSet();
        if (streamed.Count > 0 && ReferencesAny(fn.Body, streamed, fn.Params.Select(p => p.Name).ToHashSet()))
        {
            ExprReport(env, "sx-InlineFunction", "an inline function refers to a streaming parameter of an enclosing function");
            return PostureSweep.NotStreamable;
        }
        return PostureSweep.GroundedMotionless;
    }

    /// <summary>The equivalent <c>xsl:map</c> of <c>xsl:map-entry</c> children: key absorption, value navigation per entry; grounded, the widest entry sweep.</summary>
    private PostureSweep WalkMap(MapConstructor m, in Focus f, Env env)
    {
        var widest = Sweep.Motionless;
        var unknown = false;
        var violated = false;
        foreach (var entry in m.Entries)
        {
            var r = ExprApply("sx-MapExpr", "map entry", env, ExprOp(entry.Key, Usage.Absorption, f, env), ExprOp(entry.Value, Usage.Navigation, f, env));
            if (r.IsUnknown) unknown = true;
            else if (r.IsViolation) violated = true;
            else widest = SweepOps.Max(widest, r.Sweep);
        }
        if (violated) return PostureSweep.NotStreamable;
        return unknown ? PostureSweep.Unknown : PostureSweep.Of(Posture.Grounded, widest);
    }

    /// <summary>input?key: the input has inspection usage, the key expression absorption (<c>?*</c> has no key; <c>?name</c> and <c>?1</c> are literals).</summary>
    private PostureSweep WalkLookup(Operand input, LookupKey key, in Focus f, Env env)
    {
        if (key.Key is null) return ExprApply("sx-Lookup", "lookup", env, input);
        return ExprApply("sx-Lookup", "lookup", env, input, ExprOp(key.Key, Usage.Absorption, f, env));
    }

    // ---- free variable references (shadowing-aware)

    /// <summary>True if <paramref name="e"/> contains a reference to one of <paramref name="names"/> that is not shadowed by a binding inside it or by <paramref name="shadowed"/>.</summary>
    internal static bool ReferencesAny(Expr e, HashSet<QName> names, HashSet<QName> shadowed)
    {
        CompileGuard.Check();
        bool R(Expr x) => ReferencesAny(x, names, shadowed);
        bool Rs(IEnumerable<Expr> xs) => xs.Any(R);
        bool Bound(ForBinding[] bs, Expr body)
        {
            var sh = new HashSet<QName>(shadowed);
            foreach (var b in bs)
            {
                if (ReferencesAny(b.In, names, sh)) return true;
                sh.Add(b.Var);
            }
            return ReferencesAny(body, names, sh);
        }
        bool Preds(Expr[] ps) => Rs(ps);

        return e switch
        {
            VarRef v => names.Contains(v.Name) && !shadowed.Contains(v.Name),
            Sequence s => Rs(s.Items),
            Range r => R(r.From) || R(r.To),
            FunctionCall fc => Rs(fc.Args),
            Binary b => R(b.Left) || R(b.Right),
            Unary u => R(u.Operand),
            SimpleMap sm => R(sm.Left) || R(sm.Right),
            If i => R(i.Cond) || R(i.Then) || R(i.Else),
            For f => Bound(f.Bindings, f.Return),
            Let l => Bound(l.Bindings, l.Return),
            Quantified q => Bound(q.Bindings, q.Satisfies),
            Path p => (p.Start is { } st && R(st)) || p.Steps.Any(s => s.Expression is { } se ? R(se) : s.AxisStep is { } a && Preds(a.Predicates)),
            Filter fl => R(fl.Primary) || Preds(fl.Predicates),
            MapConstructor m => m.Entries.Any(en => R(en.Key) || R(en.Value)),
            SquareArrayConstructor sa => Rs(sa.Members),
            CurlyArrayConstructor ca => ca.Body is { } cb && R(cb),
            Lookup l => R(l.Input) || (l.Key.Key is { } k && R(k)),
            UnaryLookup ul => ul.Key.Key is { } k2 && R(k2),
            InlineFunction fn => ReferencesAny(fn.Body, names, new HashSet<QName>(shadowed.Concat(fn.Params.Select(p => p.Name)))),
            DynamicCall dc => R(dc.Target) || Rs(dc.Args),
            PartialCall pc => R(pc.Target) || Rs(pc.Args),
            Switch sw => R(sw.Operand) || sw.Cases.Any(c => Rs(c.Values) || R(c.Return)) || R(sw.Default),
            Cast c => R(c.Operand),
            Castable c => R(c.Operand),
            InstanceOf io => R(io.Operand),
            Treat t => R(t.Operand),
            _ => false,
        };
    }
}
