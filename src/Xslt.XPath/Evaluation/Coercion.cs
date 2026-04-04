using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XPath 3.x coercion rules (XPath 3.1 section 3.1.5.2) for the arguments and result of a function item and for item-type tests on
/// function items: atomization, <c>xs:untypedAtomic</c> to the expected atomic type, numeric and URI promotion, function coercion.
/// A host (XSLT <c>as</c> attributes) may reuse <see cref="Coerce"/>. Only reached from 3.x constructs; the 2.0 function conversion rules stay with the built-ins.
/// </summary>
public static class Coercion
{
    /// <summary>True for <c>item()*</c>: nothing to convert or check.</summary>
    internal static bool IsTrivial(SequenceType t) => t is { IsAnyItem: true, Occurrence: '*' };

    /// <summary>Coerces <paramref name="v"/> to <paramref name="t"/>; throws XPTY0004 when that is impossible.</summary>
    public static ISequence Coerce(ISequence v, SequenceType t, DynamicContext ctx, string what)
    {
        if (IsTrivial(t)) return v;
        int n = v.Count;
        if (t.IsEmptySequence)
        {
            if (n != 0) throw TypeError(what, "an empty sequence is required");
            return v;
        }
        ISequence result = v;
        if (t.Function is { } fn)
        {
            IItem[]? replaced = null;
            for (int i = 0; i < n; i++)
            {
                if (v[i] is not XdmFunctionItem f) throw TypeError(what, "a function item is required");
                var c = CoerceFunction(f, fn, what);
                if (!ReferenceEquals(c, f)) { replaced ??= ToArray(v); replaced[i] = c; }
            }
            if (replaced != null) result = Seq.Of(replaced);
        }
        else if (t.AtomicType is { } name)
        {
            result = AtomicTypes.IsAnyAtomic(name) ? Atomics.AtomizeToSequence(v) : CoerceAtomic(v, name, ctx, what);
        }
        else if (t.KindTest != null)
        {
            var test = t.KindNodeTest ?? new NodeTest(t.KindTest.Value);
            for (int i = 0; i < n; i++)
                if (v[i] is not INode node || !AtomicTypes.MatchesKind(node, test)) throw TypeError(what, "an item of the required node kind is required");
        }
        CheckOccurrence(result.Count, t.Occurrence, what);
        return result;
    }

    private static void CheckOccurrence(int n, char occurrence, string what)
    {
        bool ok = occurrence switch { '?' => n <= 1, '+' => n >= 1, '*' => true, _ => n == 1 };
        if (!ok) throw TypeError(what, $"the cardinality of the value ({n} items) does not match the required type");
    }

    private static XPathException TypeError(string what, string msg) => new("XPTY0004", $"Type error in {what}: {msg}");

    private static IItem[] ToArray(ISequence v)
    {
        var r = new IItem[v.Count];
        for (int i = 0; i < r.Length; i++) r[i] = v[i];
        return r;
    }

    // ---------------------------------------------------------------- atomic types

    private static ISequence CoerceAtomic(ISequence v, QName typeName, DynamicContext ctx, string what)
    {
        if (!AtomicTypes.TryResolve(typeName, out var target))
        {
            if (AtomicTypes.IsNotation(typeName)) throw TypeError(what, "xs:NOTATION has no instances");
            throw new XPathException("XPST0051", $"Unknown atomic type {typeName}");
        }
        int n = v.Count;
        var atoms = Atomics.AtomizeToSequence(v);
        IItem[]? converted = null;
        for (int i = 0; i < n; i++)
        {
            var a = (IAtomicValue)atoms[i];
            var c = ConvertAtomic(a, target, ctx, what);
            if (!AtomicTypes.IsInstance(c, target)) throw TypeError(what, $"{a.Type} is not an instance of {typeName}");
            if (!ReferenceEquals(c, a)) converted ??= ToArray(atoms);
            if (converted != null) converted[i] = c;
        }
        return converted != null ? Seq.Of(converted) : atoms;
    }

    private static IAtomicValue ConvertAtomic(IAtomicValue a, XsType target, DynamicContext ctx, string what)
    {
        if (AtomicTypes.IsInstance(a, target)) return a;
        try
        {
            if (a is XsUntypedAtomic) return XPathEvaluator.CastAtomic(a, target, ctx);
            if (a.Type == XsType.AnyUri && target == XsType.String) return Atomics.Cast(a, XsType.String);
            if (target == XsType.Double && (AtomicTypes.IsNumeric(a))) return Atomics.Cast(a, XsType.Double);
            if (target == XsType.Float && AtomicTypes.IsNumeric(a) && a.Type != XsType.Double) return Atomics.Cast(a, XsType.Float);
        }
        catch (XPathException e)
        {
            throw TypeError(what, e.Message);
        }
        return a; // not an instance: the caller reports the type error
    }

    // ---------------------------------------------------------------- function types

    private static XdmFunctionItem CoerceFunction(XdmFunctionItem f, FunctionTypeSpec spec, string what)
    {
        if (spec.Params == null) return f;
        if (f.Arity != spec.Params.Length)
            throw TypeError(what, $"a function of arity {spec.Params.Length} is required, found arity {f.Arity}");
        if (FunctionMatches(f, spec)) return f;
        return new CoercedFunctionItem(f, new FunctionSignature(spec.Params, spec.Return ?? FunctionSignature.Any));
    }

    /// <summary>The item-type test <c>function(*)</c> / <c>function(P...) as R</c> (function subtyping, XPath 3.1 section 2.5.6.2).</summary>
    internal static bool FunctionMatches(XdmFunctionItem f, FunctionTypeSpec spec)
    {
        if (spec.Params == null) return true;
        if (f.Arity != spec.Params.Length) return false;
        var sig = f.Signature;
        for (int i = 0; i < spec.Params.Length; i++)
            if (!IsSubtype(spec.Params[i], sig.ParamTypes[i])) return false;
        return IsSubtype(sig.ReturnType, spec.Return ?? FunctionSignature.Any);
    }

    /// <summary>Is every value of type <paramref name="a"/> also a value of type <paramref name="b"/>?</summary>
    internal static bool IsSubtype(SequenceType a, SequenceType b)
    {
        if (a.IsEmptySequence) return b.IsEmptySequence || b.Occurrence is '?' or '*';
        if (b.IsEmptySequence) return false;
        if (!OccurrenceSubsumed(a.Occurrence, b.Occurrence)) return false;
        return ItemSubtype(a, b);
    }

    private static bool OccurrenceSubsumed(char a, char b) => b == '*' || a == b || (b == '?' && a == ' ') || (b == '+' && a == ' ');

    private static bool ItemSubtype(SequenceType a, SequenceType b)
    {
        if (b.IsAnyItem) return true;
        if (a.IsAnyItem) return false;
        if (b.Function is { } bf)
        {
            if (a.Function is not { } af) return false;
            if (bf.Params == null) return true;
            if (af.Params == null || af.Params.Length != bf.Params.Length) return false;
            for (int i = 0; i < bf.Params.Length; i++)
                if (!IsSubtype(bf.Params[i], af.Params[i])) return false;
            return IsSubtype(af.Return ?? FunctionSignature.Any, bf.Return ?? FunctionSignature.Any);
        }
        if (a.Function != null) return false;
        if (b.KindTest != null)
        {
            if (a.KindTest == null) return false;
            var ta = a.KindNodeTest ?? new NodeTest(a.KindTest.Value);
            var tb = b.KindNodeTest ?? new NodeTest(b.KindTest.Value);
            if (tb.Kind == NodeTestKind.AnyNode) return true;
            if (ta.Kind != tb.Kind) return false;
            if (tb.Name.Local == null) return true;
            return ta.Name == tb.Name;
        }
        if (a.KindTest != null) return false;
        var an = a.AtomicType!.Value; var bn = b.AtomicType!.Value;
        if (an == bn || AtomicTypes.IsAnyAtomic(bn)) return true;
        if (AtomicTypes.IsAnyAtomic(an)) return false;
        return AtomicTypes.TryResolve(an, out var ta2) && AtomicTypes.TryResolve(bn, out var tb2)
            && (ta2 == tb2 || (tb2 == XsType.Decimal && Atomics.IsIntegerFamily(ta2)) || Atomics.IsDerivedFrom(ta2, tb2)
                || (tb2 == XsType.Duration && ta2 is XsType.YearMonthDuration or XsType.DayTimeDuration));
    }
}
