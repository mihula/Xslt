using Xslt.XPath.Ast;
using Path = Xslt.XPath.Ast.Path;
using Range = Xslt.XPath.Ast.Range;

namespace Xslt.Transform.Streaming.Analysis;

/// <summary>What a stylesheet function looks like to a call site: the declared types, used for the type-determined operand usages (19.3). Supplied by the function classifier through <see cref="PostureSweepAnalyzer.FindStylesheetFunction"/>.</summary>
/// <param name="ParameterTypes">The declared parameter types; null entries mean no <c>as</c> attribute (item()*).</param>
/// <param name="ResultType">The declared result type; null when there is no <c>as</c> attribute.</param>
internal sealed record UserFunctionInfo(SequenceType?[] ParameterTypes, SequenceType? ResultType);

/// <summary>Where the call being analysed sits, for the rules that depend on more than the call (current-group, accumulator-after); supplied by the instruction analyzer.</summary>
/// <param name="Select">The posture and sweep of the select expression of the innermost enclosing xsl:for-each-group, or null when there is none or it is not known.</param>
/// <param name="GroupBodyDirect">No construct between the call and the body of that xsl:for-each-group is a higher-order operand and the focus-setting container of the call is the instruction.</param>
/// <param name="AccumulatorAfter">The input of the sweep rule of accumulator-after, or null when not known.</param>
internal sealed record CallSiteContext(PostureSweep? Select = null, bool GroupBodyDirect = false, AccumulatorAfterPosition? AccumulatorAfter = null);

internal enum AccumulatorRulePhase { None, Start, End }

/// <summary>The facts of the 19.8.9 sweep rule of <c>accumulator-after</c> (after "name motionless", "grounded context" and "context item cannot have children", which the call analysis checks itself).</summary>
/// <param name="Rule">Inside the select or body of an xsl:accumulator-rule, with its phase.</param>
/// <param name="InSequenceConstructor">Some enclosing node is part of a sequence constructor (false: use in xsl:sort, xsl:param, xsl:key).</param>
/// <param name="SameFocusContainer">The focus-setting container of the call is that of the innermost containing instruction (false inside a predicate or the right of /).</param>
/// <param name="PrecedingSiblingConsuming">An enclosing node has a preceding sibling in the same sequence constructor whose sweep is consuming.</param>
internal sealed record AccumulatorAfterPosition(AccumulatorRulePhase Rule, bool InSequenceConstructor, bool SameFocusContainer, bool PrecedingSiblingConsuming);

/// <summary>The outermost XPath expression being walked (19.8.9 current()): its root, focus and whether it is a pattern.</summary>
internal sealed class OutermostScope(Expr root, Focus focus, bool isPattern, CallSiteContext? site)
{
    public Expr Root { get; } = root;
    public Focus Focus { get; } = focus;
    public bool IsPattern { get; } = isPattern;
    public CallSiteContext? Site { get; } = site;
}

internal static class CallSupport
{
    /// <summary>The direct subexpressions of an expression, each with whether it is a higher-order operand (may be evaluated more than once per evaluation of its parent).</summary>
    public static IEnumerable<(Expr Child, bool HigherOrder)> Children(Expr e)
    {
        switch (e)
        {
            case Sequence s: foreach (var x in s.Items) yield return (x, false); break;
            case Range r: yield return (r.From, false); yield return (r.To, false); break;
            case FunctionCall f: foreach (var x in f.Args) yield return (x, false); break;
            case Binary b: yield return (b.Left, false); yield return (b.Right, false); break;
            case Unary u: yield return (u.Operand, false); break;
            case SimpleMap m: yield return (m.Left, false); yield return (m.Right, true); break;
            case If i: yield return (i.Cond, false); yield return (i.Then, false); yield return (i.Else, false); break;
            case For f:
                for (int k = 0; k < f.Bindings.Length; k++) yield return (f.Bindings[k].In, k > 0);
                yield return (f.Return, true); break;
            case Quantified q:
                for (int k = 0; k < q.Bindings.Length; k++) yield return (q.Bindings[k].In, k > 0);
                yield return (q.Satisfies, true); break;
            case Let l:
                foreach (var b in l.Bindings) yield return (b.In, false);
                yield return (l.Return, false); break;
            case Path p:
                if (p.Start != null) yield return (p.Start, false);
                foreach (var st in p.Steps)
                {
                    if (st.Expression != null) yield return (st.Expression, true);
                    if (st.AxisStep is { } a) foreach (var pr in a.Predicates) yield return (pr, true);
                }
                break;
            case Filter f: yield return (f.Primary, false); foreach (var pr in f.Predicates) yield return (pr, true); break;
            case InstanceOf io: yield return (io.Operand, false); break;
            case Treat t: yield return (t.Operand, false); break;
            case Cast c: yield return (c.Operand, false); break;
            case Castable c: yield return (c.Operand, false); break;
            case MapConstructor mc: foreach (var en in mc.Entries) { yield return (en.Key, false); yield return (en.Value, false); } break;
            case SquareArrayConstructor sa: foreach (var x in sa.Members) yield return (x, false); break;
            case CurlyArrayConstructor ca: if (ca.Body != null) yield return (ca.Body, false); break;
            case Lookup lk: yield return (lk.Input, false); if (lk.Key.Key != null) yield return (lk.Key.Key, false); break;
            case UnaryLookup ul: if (ul.Key.Key != null) yield return (ul.Key.Key, false); break;
            case InlineFunction inf: yield return (inf.Body, true); break;
            case DynamicCall dc: yield return (dc.Target, false); foreach (var x in dc.Args) yield return (x, false); break;
            case PartialCall pc: yield return (pc.Target, false); foreach (var x in pc.Args) yield return (x, false); break;
            case Switch sw:
                yield return (sw.Operand, false);
                foreach (var c in sw.Cases) { foreach (var v in c.Values) yield return (v, false); yield return (c.Return, false); }
                yield return (sw.Default, false); break;
        }
    }

    /// <summary>
    /// Searches <paramref name="root"/> for <paramref name="target"/> (by reference: records compare structurally) and reports whether a
    /// higher-order operand lies on the path from the root to the target. Returns null when the target is not inside the root.
    /// </summary>
    public static bool? HigherOrderOnPath(Expr root, Expr target, bool seen = false)
    {
        CompileGuard.Check();
        if (ReferenceEquals(root, target)) return seen;
        foreach (var (child, ho) in Children(root))
            if (HigherOrderOnPath(child, target, seen || ho) is { } r) return r;
        return null;
    }

    /// <summary>The usage that the declared type of a parameter determines (19.3): function(*) gives inspection, an atomic type absorption, a type that excludes nodes inspection, anything else (item()*, node kinds) navigation.</summary>
    public static Usage UsageFromType(SequenceType? t)
    {
        if (t == null || t.IsAnyItem) return Usage.Navigation;
        if (t.IsEmptySequence) return Usage.Inspection;
        if (t.Function != null || t.Map != null || t.Array != null) return Usage.Inspection;
        if (t.AtomicType != null) return Usage.Absorption;
        return Usage.Navigation;
    }

    /// <summary>The U-type of an item type of a declared sequence type (null: not determinable, use <see cref="UType.Any"/>).</summary>
    public static UType UTypeOf(SequenceType? t)
    {
        if (t == null || t.IsAnyItem) return UType.Any;
        if (t.IsEmptySequence) return UType.None;
        if (t.Function != null || t.Map != null || t.Array != null) return UType.Function;
        if (t.AtomicType != null) return UType.Atomic;
        return t.KindTest switch
        {
            NodeTestKind.Text => UType.Text,
            NodeTestKind.Comment => UType.Comment,
            NodeTestKind.PI => UType.ProcessingInstruction,
            NodeTestKind.Document => UType.Document,
            NodeTestKind.Element or NodeTestKind.SchemaElement => UType.Element,   // The schema kind tests have the kind of element() and attribute() (the analysis is not schema-aware)
            NodeTestKind.Attribute or NodeTestKind.SchemaAttribute => UType.Attribute,
            NodeTestKind.NamespaceNode => UType.Namespace,
            _ => UType.Node,
        };
    }

    /// <summary>
    /// A best-effort static type of an expression (19.1), used only to decide whether an absorbed operand can have children. It errs towards
    /// the smaller type, which makes the analysis accept more (an absorbed attribute or text node is an inspection). A full type inference may replace it.
    /// </summary>
    public static UType EstimateType(Expr e, UType contextType) => Guarded(e) switch
    {
        Literal or Range or Binary { Op: not (BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except) } or Unary or Cast or Castable or InstanceOf or Quantified
            or MapConstructor or SquareArrayConstructor or CurlyArrayConstructor or InlineFunction or NamedFunctionRef => e switch
            {
                MapConstructor or SquareArrayConstructor or CurlyArrayConstructor or InlineFunction or NamedFunctionRef => UType.Function,
                _ => UType.Atomic,
            },
        ContextItem => contextType,
        Sequence s => s.Items.Aggregate(UType.None, (a, x) => a | EstimateType(x, contextType)),
        If i => EstimateType(i.Then, contextType) | EstimateType(i.Else, contextType),
        For f => EstimateType(f.Return, contextType),
        Let l => EstimateType(l.Return, contextType),
        Filter f => EstimateType(f.Primary, contextType),
        Treat t => UTypeOf(t.Type),
        Binary { Op: BinaryOp.Union or BinaryOp.Intersect or BinaryOp.Except } b => EstimateType(b.Left, contextType) | EstimateType(b.Right, contextType),
        Path p => EstimatePath(p, contextType),
        FunctionCall f => EstimateCall(f, contextType),
        _ => UType.Any,
    };

    private static Expr Guarded(Expr e) { CompileGuard.Check(); return e; }

    private static UType EstimatePath(Path p, UType contextType)
    {
        if (p.Steps.Length == 0) return UType.Any;
        var last = p.Steps[^1];
        if (last.AxisStep is not { } s) return UType.Any;
        var kinds = s.Axis switch
        {
            Axis.Attribute => UType.Attribute,
            Axis.Namespace => UType.Namespace,
            Axis.Self => contextType,
            Axis.Parent or Axis.Ancestor => UType.Element | UType.Document,
            Axis.AncestorOrSelf => UType.Element | UType.Document | contextType,
            _ => UType.Element | UType.Text | UType.Comment | UType.ProcessingInstruction,
        };
        var test = s.Test.Kind switch
        {
            NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard or NodeTestKind.AnyNode when s.Axis is Axis.Attribute => UType.Attribute,
            NodeTestKind.Name or NodeTestKind.Wildcard or NodeTestKind.NsWildcard or NodeTestKind.PrefixWildcard => UType.Element | UType.Attribute | UType.Namespace,
            NodeTestKind.AnyNode => UType.Node,
            NodeTestKind.Text => UType.Text,
            NodeTestKind.Comment => UType.Comment,
            NodeTestKind.PI => UType.ProcessingInstruction,
            NodeTestKind.Document => UType.Document,
            NodeTestKind.Element or NodeTestKind.SchemaElement => UType.Element,   // The schema kind tests have the kind of element() and attribute() (the analysis is not schema-aware)
            NodeTestKind.Attribute or NodeTestKind.SchemaAttribute => UType.Attribute,
            NodeTestKind.NamespaceNode => UType.Namespace,
            _ => UType.Node,
        };
        return kinds & test;
    }

    private static UType EstimateCall(FunctionCall f, UType contextType)
    {
        var ns = f.Name.Namespace;
        var local = f.Name.Local;
        if (ns == FunctionStreamabilityTable.Fn)
        {
            if (FunctionStreamabilityTable.Transmitting.Contains(local))
                return f.Args.Length == 0 ? UType.None : f.Args.Select((a, i) => (a, i)).Where(t => t.i == 0 || local == "insert-before" && t.i == 2)
                    .Aggregate(UType.None, (acc, t) => acc | EstimateType(t.a, contextType));
            return local switch
            {
                "reverse" or "innermost" or "sort" or "filter" or "fold-left" or "fold-right" or "for-each" or "for-each-pair" or "apply" or "function-lookup"
                    or "id" or "idref" or "element-with-id" or "key" or "doc" or "document" or "collection" or "root" or "current" or "current-group" or "error"
                    or "snapshot" or "copy-of" or "parse-xml" or "parse-xml-fragment" or "accumulator-before" or "accumulator-after" or "head" => UType.Any,
                _ => UType.Atomic,
            };
        }
        return ns == FunctionStreamabilityTable.Xs ? UType.Atomic : UType.Any;
    }
}
