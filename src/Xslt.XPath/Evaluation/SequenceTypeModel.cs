using Xslt.XPath.Ast;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The one place that decides whether a value matches a sequence type and whether one sequence type is a subtype of another
/// (XPath 3.1 sections 2.5.5 and 2.5.6): atomic types (including the union <c>xs:numeric</c>), kind tests, <c>function(...)</c>,
/// <c>map(K, V)</c> and <c>array(T)</c> tests. Used by <c>instance of</c>, <c>treat as</c>, and the coercion rules (<see cref="Coercion"/>).
/// </summary>
internal static class SequenceTypeModel
{
    private static readonly QName XsAnyAtomic = new(AtomicTypes.XsNamespace, "anyAtomicType");
    private static readonly QName XsInteger = new(AtomicTypes.XsNamespace, "integer");

    private static readonly SequenceType AnyAtomicType = new(XsAnyAtomic, null, ' ');
    private static readonly SequenceType IntegerType = new(XsInteger, null, ' ');

    // ---------------------------------------------------------------- matching values

    /// <summary>Does the value match the sequence type (cardinality and every item)?</summary>
    public static bool Matches(ISequence v, SequenceType t)
    {
        int n = v.Count;
        if (t.IsEmptySequence) return n == 0;
        switch (t.Occurrence)
        {
            case ' ': if (n != 1) return false; break;
            case '?': if (n > 1) return false; break;
            case '+': if (n < 1) return false; break;
        }
        for (int i = 0; i < n; i++)
            if (!ItemMatches(v[i], t)) return false;
        return true;
    }

    /// <summary>Does the item match the item type of <paramref name="t"/> (its occurrence indicator is ignored)?</summary>
    public static bool ItemMatches(IItem item, SequenceType t)
    {
        if (t.IsAnyItem) return true;
        if (t.Function is { } fn) return item is XdmFunctionItem f && FunctionMatches(f, fn);
        if (t.Map is { } mt) return item is XdmMap m && MapMatches(m, mt);
        if (t.Array is { } at) return item is XdmArray a && ArrayMatches(a, at);
        if (t.KindTest != null)
        {
            if (item is not INode node) return false;
            return AtomicTypes.MatchesKind(node, t.KindNodeTest ?? new NodeTest(t.KindTest.Value));
        }
        if (item is not IAtomicValue av) return false;
        var name = t.AtomicType!.Value;
        if (AtomicTypes.IsAnyAtomic(name)) return true;
        if (AtomicTypes.IsNumericUnion(name)) return AtomicTypes.IsNumeric(av);
        if (AtomicTypes.TryResolve(name, out var xt)) return AtomicTypes.IsInstance(av, xt);
        if (AtomicTypes.IsStampType(name)) return av is XsDateTime { HasTimezone: true };
        if (AtomicTypes.IsNotation(name) || AtomicTypes.IsErrorType(name)) return false; // abstract / empty value space: no value is an instance
        throw new XPathException("XPST0051", $"Unknown atomic type {name}");
    }

    private static bool MapMatches(XdmMap m, MapTypeSpec spec)
    {
        if (spec.Key == null) return true;
        foreach (var e in m.Entries)
        {
            if (!ItemMatches(e.Key, spec.Key)) return false;
            if (spec.Value != null && !Matches(e.Value, spec.Value)) return false;
        }
        return true;
    }

    private static bool ArrayMatches(XdmArray a, ArrayTypeSpec spec)
    {
        if (spec.Member == null) return true;
        foreach (var member in a.Members)
            if (!Matches(member, spec.Member)) return false;
        return true;
    }

    /// <summary>The item-type test <c>function(*)</c> / <c>function(P...) as R</c> (function subtyping, XPath 3.1 section 2.5.6.2).</summary>
    public static bool FunctionMatches(XdmFunctionItem f, FunctionTypeSpec spec)
    {
        if (spec.Params == null) return true;
        if (f.Arity != spec.Params.Length) return false;
        var ret = spec.Return ?? FunctionSignature.Any;
        if (f is XdmMap m)
        {
            // map(K, V) is a subtype of function(xs:anyAtomicType) as V? : the parameter must be an atomic type, and every value (or none) must fit the result.
            if (!IsSubtype(spec.Params[0], AnyAtomicType)) return false;
            if (!(ret.IsEmptySequence || ret.Occurrence is '?' or '*')) return false;
            foreach (var e in m.Entries)
                if (!Matches(e.Value, ret with { Occurrence = ret.Occurrence is '+' ? '*' : ret.Occurrence is ' ' ? '?' : ret.Occurrence })) return false;
            return true;
        }
        if (f is XdmArray a)
        {
            if (!IsSubtype(spec.Params[0], IntegerType)) return false;
            foreach (var member in a.Members)
                if (!Matches(member, ret)) return false;
            return true;
        }
        var sig = f.Signature;
        for (int i = 0; i < spec.Params.Length; i++)
            if (!IsSubtype(spec.Params[i], sig.ParamTypes[i])) return false;
        return IsSubtype(sig.ReturnType, ret);
    }

    // ---------------------------------------------------------------- subtyping of types

    /// <summary>Is every value of type <paramref name="a"/> also a value of type <paramref name="b"/>?</summary>
    public static bool IsSubtype(SequenceType a, SequenceType b)
    {
        if (a.IsEmptySequence) return b.IsEmptySequence || b.Occurrence is '?' or '*';
        if (b.IsEmptySequence) return false;
        if (!OccurrenceSubsumed(a.Occurrence, b.Occurrence)) return false;
        return ItemSubtype(a, b);
    }

    private static bool OccurrenceSubsumed(char a, char b) => b == '*' || a == b || (b == '?' && a == ' ') || (b == '+' && a == ' ');

    /// <summary>
    /// S9b: the type annotation part of the subtype relation between <c>element(N)</c> / <c>element(N, T)</c> / <c>attribute(N, T)</c> (XPath 3.1 section 2.5.6.1).
    /// <c>element(N)</c> means any type and is nillable, so it is not a subtype of <c>element(N, xs:anyType)</c> (not nillable); <c>element(N, T?)</c> is.
    /// </summary>
    private static bool TypeAnnotationSubsumed(NodeTest ta, NodeTest tb)
    {
        if (tb.TypeName is not { } tbt || ta.Kind is not (NodeTestKind.Element or NodeTestKind.Attribute)) return true;
        const string xs = "http://www.w3.org/2001/XMLSchema";
        bool IsAnyType(QName q) => q.Namespace == xs && (q.Local == "anyType" || (ta.Kind == NodeTestKind.Attribute && q.Local == "anySimpleType"));
        if (ta.TypeName is not { } tat)
            return IsAnyType(tbt) && (ta.Kind == NodeTestKind.Attribute || tb.TypeNillable);
        if (ta.Kind == NodeTestKind.Element && ta.TypeNillable && !tb.TypeNillable) return false;
        return tat == tbt || IsAnyType(tbt);
    }

    private static SequenceType KeyOf(MapTypeSpec s) => s.Key ?? AnyAtomicType;
    private static SequenceType ValueOf(MapTypeSpec s) => s.Value ?? FunctionSignature.Any;
    private static SequenceType MemberOf(ArrayTypeSpec s) => s.Member ?? FunctionSignature.Any;

    private static SequenceType Optional(SequenceType t) =>
        t.IsEmptySequence || t.Occurrence is '?' or '*' ? t : t with { Occurrence = t.Occurrence == '+' ? '*' : '?' };

    private static bool ItemSubtype(SequenceType a, SequenceType b)
    {
        if (b.IsAnyItem) return true;
        if (a.IsAnyItem) return false;
        if (b.Function is { } bf)
        {
            if (bf.Params == null) return a.Function != null || a.Map != null || a.Array != null;
            var ret = bf.Return ?? FunctionSignature.Any;
            if (a.Function is { } af)
            {
                if (af.Params == null || af.Params.Length != bf.Params.Length) return false;
                for (int i = 0; i < bf.Params.Length; i++)
                    if (!IsSubtype(bf.Params[i], af.Params[i])) return false;
                return IsSubtype(af.Return ?? FunctionSignature.Any, ret);
            }
            if (a.Map is { } am)
                return bf.Params.Length == 1 && IsSubtype(bf.Params[0], AnyAtomicType) && IsSubtype(Optional(ValueOf(am)), ret);
            if (a.Array is { } aa)
                return bf.Params.Length == 1 && IsSubtype(bf.Params[0], IntegerType) && IsSubtype(MemberOf(aa), ret);
            return false;
        }
        if (b.Map is { } bm)
        {
            if (a.Map is not { } am) return false;
            return IsSubtype(KeyOf(am), KeyOf(bm)) && IsSubtype(ValueOf(am), ValueOf(bm));
        }
        if (b.Array is { } ba)
        {
            if (a.Array is not { } aa) return false;
            return IsSubtype(MemberOf(aa), MemberOf(ba));
        }
        if (a.Function != null || a.Map != null || a.Array != null) return false;
        if (b.KindTest != null)
        {
            if (a.KindTest == null) return false;
            var ta = a.KindNodeTest ?? new NodeTest(a.KindTest.Value);
            var tb = b.KindNodeTest ?? new NodeTest(b.KindTest.Value);
            if (tb.Kind == NodeTestKind.AnyNode) return true;
            if (ta.Kind != tb.Kind) return false;
            if (!TypeAnnotationSubsumed(ta, tb)) return false;
            if (tb.Name.Local == null) return true;
            return ta.Name == tb.Name;
        }
        if (a.KindTest != null) return false;
        var an = a.AtomicType!.Value; var bn = b.AtomicType!.Value;
        if (an == bn || AtomicTypes.IsAnyAtomic(bn)) return true;
        if (AtomicTypes.IsAnyAtomic(an)) return false;
        if (AtomicTypes.IsNumericUnion(bn))
            return AtomicTypes.TryResolve(an, out var na) && (Atomics.IsIntegerFamily(na) || na is XsType.Decimal or XsType.Float or XsType.Double);
        if (AtomicTypes.IsNumericUnion(an)) return false;
        return AtomicTypes.TryResolve(an, out var ta2) && AtomicTypes.TryResolve(bn, out var tb2)
            && (ta2 == tb2 || (tb2 == XsType.Decimal && Atomics.IsIntegerFamily(ta2)) || Atomics.IsDerivedFrom(ta2, tb2)
                || (tb2 == XsType.Duration && ta2 is XsType.YearMonthDuration or XsType.DayTimeDuration));
    }
}
