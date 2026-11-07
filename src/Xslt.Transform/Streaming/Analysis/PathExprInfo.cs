using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>
/// Syntactic helpers of the path rules (A2): traversal of the AST (it has no visitor), the focus-dependent function list, and a deliberately small
/// static type inference (<see cref="TypeOf"/>) covering what the path, step and filter rules need. <see cref="UType.Any"/> means "not known":
/// callers treat it as undecidable (accepted), never as a violation. A1's full inference (19.1) may replace <see cref="TypeOf"/>.
/// </summary>
internal static class PathExprInfo
{
    private const string FnNs = "http://www.w3.org/2005/xpath-functions";
    private const string XsNs = "http://www.w3.org/2001/XMLSchema";

    public static bool IsFnCall(FunctionCall f, string local) => f.Name.Local == local && (f.Name.Namespace.Length == 0 || f.Name.Namespace == FnNs);

    /// <summary>The direct sub-expressions of an expression.</summary>
    public static IEnumerable<Expr> Children(Expr e)
    {
        switch (e)
        {
            case Sequence s: return s.Items;
            case Range r: return [r.From, r.To];
            case FunctionCall f: return f.Args;
            case Binary b: return [b.Left, b.Right];
            case Unary u: return [u.Operand];
            case SimpleMap m: return [m.Left, m.Right];
            case If i: return [i.Cond, i.Then, i.Else];
            case For f: return f.Bindings.Select(x => x.In).Append(f.Return);
            case Let l: return l.Bindings.Select(x => x.In).Append(l.Return);
            case Quantified q: return q.Bindings.Select(x => x.In).Append(q.Satisfies);
            case Path p:
                {
                    var list = new List<Expr>();
                    if (p.Start != null) list.Add(p.Start);
                    foreach (var st in p.Steps)
                    {
                        if (st.AxisStep is { } a) list.AddRange(a.Predicates);
                        if (st.Expression != null) list.Add(st.Expression);
                    }
                    return list;
                }
            case Filter f: return f.Predicates.Prepend(f.Primary);
            case MapConstructor mc: return mc.Entries.SelectMany(x => new[] { x.Key, x.Value });
            case SquareArrayConstructor sa: return sa.Members;
            case CurlyArrayConstructor ca: return ca.Body is null ? [] : [ca.Body];
            case Lookup lk: return lk.Key.Key is null ? [lk.Input] : [lk.Input, lk.Key.Key];
            case UnaryLookup ul: return ul.Key.Key is null ? [] : [ul.Key.Key];
            case InlineFunction inl: return [inl.Body];
            case DynamicCall d: return d.Args.Prepend(d.Target);
            case PartialCall pc: return pc.Args.Prepend(pc.Target);
            case Switch sw: return sw.Cases.SelectMany(c => c.Values.Append(c.Return)).Prepend(sw.Operand).Append(sw.Default);
            case InstanceOf io: return [io.Operand];
            case Cast c: return [c.Operand];
            case Castable ca2: return [ca2.Operand];
            case Treat t: return [t.Operand];
            default: return [];
        }
    }

    /// <summary>
    /// True if <paramref name="match"/> holds for the expression or any sub-expression. With <paramref name="sameFocusOnly"/> the walk does not enter
    /// operands that have a focus of their own (predicates of steps and filters, the steps of a path after its start, the right side of <c>!</c>,
    /// inline function bodies): what "with this filter as focus-setting container" means in 19.8.8.9/10.
    /// </summary>
    public static bool Any(Expr e, Func<Expr, bool> match, bool sameFocusOnly)
    {
        CompileGuard.Check();
        if (match(e)) return true;
        if (!sameFocusOnly) return Children(e).Any(c => Any(c, match, false));
        switch (e)
        {
            case Path p: return p.Start != null && Any(p.Start, match, true);
            case Filter f: return Any(f.Primary, match, true);
            case SimpleMap m: return Any(m.Left, match, true);
            case InlineFunction: return false;
            default: return Children(e).Any(c => Any(c, match, true));
        }
    }

    /// <summary>A call of a built-in function whose result depends on the focus: <c>position</c>, <c>last</c>, and the functions that default an omitted argument to the context item.</summary>
    public static bool IsFocusDependentCall(FunctionCall f)
    {
        if (f.Name.Namespace.Length != 0 && f.Name.Namespace != FnNs) return false;
        var n = f.Args.Length;
        return f.Name.Local switch
        {
            "position" or "last" => true,
            "string" or "name" or "local-name" or "namespace-uri" or "number" or "string-length" or "normalize-space" or "root"
                or "base-uri" or "document-uri" or "data" or "nilled" or "node-name" or "has-children" or "generate-id" or "path" => n == 0,
            "id" or "idref" or "element-with-id" or "lang" or "unparsed-entity-uri" or "unparsed-entity-public-id" => n == 1,
            "key" => n == 2,
            _ => false,
        };
    }

    /// <summary>The "context item expression, axis expression or focus-dependent function call" test of the positional rules (rule 4 of 1.4 and filter rule 1).</summary>
    public static bool IsFocusDependent(Expr e) =>
        e is ContextItem or UnaryLookup || (e is Path { Start: null }) || (e is FunctionCall f && IsFocusDependentCall(f));

    /// <summary>True if the expression contains a reference to one of the variables in <paramref name="streamingVariables"/> (variables bound to streaming parameters).</summary>
    public static bool ReferencesAny(Expr e, IReadOnlyDictionary<QName, PostureSweep> streamingVariables) =>
        streamingVariables.Count > 0 && Any(e, x => x is VarRef v && streamingVariables.ContainsKey(v.Name), false);

    // ---- a small static type inference

    /// <summary>
    /// The static type (19.1) of an expression in a context item of type <paramref name="contextType"/>, for the cases the path rules need;
    /// <see cref="UType.Any"/> when not known. <paramref name="asPredicate"/>: the expression is a predicate, so arithmetic has a numeric type
    /// (19.1: "U{A}, or numeric when it is a predicate").
    /// </summary>
    public static UType TypeOf(Expr e, UType contextType, bool asPredicate = false)
    {
        CompileGuard.Check();
        switch (e)
        {
            case Literal l:
                return l.Value.Type switch
                {
                    XsType.Double => UType.Double,
                    XsType.Float => UType.Float,
                    XsType.Decimal => UType.Decimal,
                    XsType.String => UType.String,
                    XsType.Boolean => UType.Boolean,
                    XsType.UntypedAtomic => UType.UntypedAtomic,
                    var t when IsInteger(t) => UType.Decimal,
                    _ => UType.Atomic,
                };
            case ContextItem: return contextType;
            case Sequence s:
                {
                    var t = UType.None;
                    foreach (var x in s.Items) t |= TypeOf(x, contextType);
                    return t;
                }
            case Range: return UType.Decimal;
            case Binary b:
                return b.Op switch
                {
                    BinaryOp.Or or BinaryOp.And or BinaryOp.GenEq or BinaryOp.GenNe or BinaryOp.GenLt or BinaryOp.GenLe or BinaryOp.GenGt or BinaryOp.GenGe
                        or BinaryOp.ValEq or BinaryOp.ValNe or BinaryOp.ValLt or BinaryOp.ValLe or BinaryOp.ValGt or BinaryOp.ValGe
                        or BinaryOp.Is or BinaryOp.NodeBefore or BinaryOp.NodeAfter => UType.Boolean,
                    BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except => UType.Node,
                    _ => asPredicate ? UType.Numeric : UType.Atomic,
                };
            case Unary: return asPredicate ? UType.Numeric : UType.Atomic;
            case InstanceOf or Castable or Quantified: return UType.Boolean;
            case Cast c: return CastType(c.Target);
            case If i: return TypeOf(i.Then, contextType, asPredicate) | TypeOf(i.Else, contextType, asPredicate);
            case For f: return TypeOf(f.Return, contextType, asPredicate);
            case Let l: return TypeOf(l.Return, contextType, asPredicate);
            case Filter f: return TypeOf(f.Primary, contextType);
            case Path p: return PathType(p, contextType);
            case FunctionCall f: return FunctionResultType(f);
            case MapConstructor or SquareArrayConstructor or CurlyArrayConstructor or InlineFunction or NamedFunctionRef: return UType.Function;
            default: return UType.Any;
        }
    }

    private static bool IsInteger(XsType t) => t is XsType.Integer or XsType.Long or XsType.Int or XsType.Short or XsType.Byte
        or XsType.NonNegativeInteger or XsType.PositiveInteger or XsType.NonPositiveInteger or XsType.NegativeInteger;

    private static UType CastType(QName target) => target.Namespace != XsNs ? UType.Atomic : target.Local switch
    {
        "string" => UType.String,
        "boolean" => UType.Boolean,
        "double" => UType.Double,
        "float" => UType.Float,
        "decimal" or "integer" or "long" or "int" or "short" or "byte" or "nonNegativeInteger" or "positiveInteger" or "nonPositiveInteger" or "negativeInteger" => UType.Decimal,
        _ => UType.Atomic,
    };

    private static UType FunctionResultType(FunctionCall f)
    {
        if (f.Name.Namespace == XsNs) return CastType(f.Name);
        if (f.Name.Namespace.Length != 0 && f.Name.Namespace != FnNs) return UType.Any;
        return f.Name.Local switch
        {
            "count" or "string-length" or "position" or "last" or "index-of" or "string-to-codepoints" => UType.Decimal,
            "number" => UType.Double,
            "boolean" or "not" or "exists" or "empty" or "contains" or "starts-with" or "ends-with" or "matches" or "true" or "false" or "deep-equal"
                or "lang" or "nilled" or "has-children" => UType.Boolean,
            "string" or "name" or "local-name" or "namespace-uri" or "concat" or "string-join" or "normalize-space" or "upper-case" or "lower-case"
                or "substring" or "translate" or "generate-id" => UType.String,
            "data" => UType.Atomic,
            _ => UType.Any,
        };
    }

    private static UType PathType(Path p, UType contextType)
    {
        var t = p.Rooted ? UType.Document : p.Start != null ? TypeOf(p.Start, contextType) : contextType;
        foreach (var st in p.Steps)
            t = st.AxisStep is { } a ? AxisPostures.StepType(a.Axis, a.Test, t) : st.Expression != null ? TypeOf(st.Expression, t) : t;
        return t;
    }
}
