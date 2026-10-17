using Xslt.XPath.Ast;
using Xslt.XPath.Schema;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Evaluation;

/// <summary>
/// The XPath 3.x coercion rules (XPath 3.1 section 3.1.5.2) for the arguments and result of a function item and for item-type tests on
/// function items: atomization, <c>xs:untypedAtomic</c> to the expected atomic type, numeric and URI promotion, function coercion.
/// A host (XSLT <c>as</c> attributes) may reuse <see cref="Coerce"/>. Only reached from 3.x constructs; the 2.0 function conversion rules stay with the built-ins.
/// </summary>
internal static class Coercion
{
    /// <summary>True for <c>item()*</c>: nothing to convert or check.</summary>
    internal static bool IsTrivial(SequenceType t) => t is { IsAnyItem: true, Occurrence: '*' };

    /// <summary>Coerces <paramref name="v"/> to <paramref name="t"/>; throws XPTY0004 when that is impossible.</summary>
    internal static ISequence Coerce(ISequence v, SequenceType t, DynamicContext ctx, string what)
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
        else if (t.Map != null || t.Array != null)
        {
            // map(K, V) and array(T) are matched as they are: the members are not coerced (XPath 3.1 section 3.4.3).
            for (int i = 0; i < n; i++)
                if (!SequenceTypeModel.ItemMatches(v[i], t, ctx.Schema)) throw TypeError(what, "the value does not match the required map or array type");
        }
        else if (t.AtomicType is { } name)
        {
            result = AtomicTypes.IsAnyAtomic(name) ? Atomics.AtomizeToSequence(v)
                : AtomicTypes.IsNumericUnion(name) ? CoerceNumeric(v, what)
                : CoerceAtomic(v, name, ctx, what);
        }
        else if (t.KindTest != null)
        {
            var test = t.KindNodeTest ?? new NodeTest(t.KindTest.Value);
            for (int i = 0; i < n; i++)
                if (v[i] is not INode node || !AtomicTypes.MatchesKind(node, test, ctx.Schema)) throw TypeError(what, "an item of the required node kind is required");
        }
        CheckOccurrence(result.Count, t.Occurrence, what);
        return result;
    }

    private static void CheckOccurrence(int n, char occurrence, string what)
    {
        bool ok = occurrence switch { '?' => n <= 1, '+' => n >= 1, '*' => true, _ => n == 1 };
        if (!ok) throw TypeError(what, $"the cardinality of the value ({n} items) does not match the required type");
    }

    private static XPathDynamicException TypeError(string what, string msg) => new("XPTY0004", $"Type error in {what}: {msg}");

    private static IItem[] ToArray(ISequence v)
    {
        var r = new IItem[v.Count];
        for (int i = 0; i < r.Length; i++) r[i] = v[i];
        return r;
    }

    // ---------------------------------------------------------------- atomic types

    /// <summary>The union type <c>xs:numeric</c>: numeric values are kept, <c>xs:untypedAtomic</c> becomes <c>xs:double</c>, anything else is a type error.</summary>
    private static ISequence CoerceNumeric(ISequence v, string what)
    {
        var atoms = Atomics.AtomizeToSequence(v);
        int n = atoms.Count;
        IItem[]? converted = null;
        for (int i = 0; i < n; i++)
        {
            var a = (IAtomicValue)atoms[i];
            IAtomicValue c = a;
            if (a is XsUntypedAtomic)
            {
                try { c = Atomics.Cast(a, XsType.Double); }
                catch (XPathDynamicException e) { throw TypeError(what, e.Message); }
            }
            else if (!AtomicTypes.IsNumeric(a)) throw TypeError(what, $"{a.Type} is not an instance of xs:numeric");
            if (!ReferenceEquals(c, a)) converted ??= ToArray(atoms);
            if (converted != null) converted[i] = c;
        }
        return converted != null ? Seq.Of(converted) : atoms;
    }

    private static ISequence CoerceAtomic(ISequence v, QName typeName, DynamicContext ctx, string what)
    {
        if (AtomicTypes.IsStampType(typeName))
        {
            var stamps = Atomics.AtomizeToSequence(v);
            var stampOut = new IItem[stamps.Count];
            for (int i = 0; i < stampOut.Length; i++)
            {
                var a = (IAtomicValue)stamps[i];
                if (a is XsDateTime { HasTimezone: true }) { stampOut[i] = a; continue; }
                if (a is not (XsUntypedAtomic or XsDateTime)) throw TypeError(what, $"{a.Type} is not an instance of xs:dateTimeStamp");
                try { stampOut[i] = AtomicTypes.CastToStamp(a, ctx); }
                catch (XPathDynamicException e) { throw TypeError(what, e.Message); }
            }
            return Seq.Of(stampOut);
        }
        if (!AtomicTypes.TryResolve(typeName, out var target))
        {
            if (AtomicTypes.TryResolveSchemaType(typeName, ctx.Schema, out var userType) && AtomicTypes.IsAtomicOrUnionType(userType))
                return CoerceSchemaAtomic(v, typeName, userType, ctx, what);
            if (v.Count == 0) return v; // xs:error? and xs:NOTATION? accept the empty sequence
            if (AtomicTypes.IsNotation(typeName))
            {
                // only values labelled with a type derived from xs:NOTATION are instances (SC11b)
                var notations = Atomics.AtomizeToSequenceTyped(v);
                foreach (var x in notations)
                    if (x is not XsAnnotated l || !AtomicTypes.DerivesFromNotation(l.Annotation)) throw TypeError(what, "xs:NOTATION has no instances");
                return notations;
            }
            if (AtomicTypes.IsErrorType(typeName)) throw TypeError(what, "xs:error has no instances");
            throw new XPathDynamicException("XPST0051", $"Unknown atomic type {typeName}");
        }
        int n = v.Count;
        var atoms = Atomics.AtomizeToSequenceTyped(v);
        IItem[]? converted = null;
        for (int i = 0; i < n; i++)
        {
            var a = (IAtomicValue)atoms[i];
            var c = ConvertAtomic(a, target, ctx, what);
            if (!AtomicTypes.IsInstance(c, target) && !(c is XsAnnotated labelled && AtomicTypes.AnnotatedIsInstance(labelled, target))) throw TypeError(what, $"{a.Type} is not an instance of {typeName}");
            if (!ReferenceEquals(c, a)) converted ??= ToArray(atoms);
            if (converted != null) converted[i] = c;
        }
        return converted != null ? Seq.Of(converted) : atoms;
    }

    /// <summary>
    /// Function conversion to a user-defined atomic or union type: atomization, then every value must be an instance of the type; an
    /// <c>xs:untypedAtomic</c> value is cast to it (a failing cast is a type error).
    /// </summary>
    private static ISequence CoerceSchemaAtomic(ISequence v, QName typeName, ISchemaType type, DynamicContext ctx, string what)
    {
        var atoms = Atomics.AtomizeToSequenceTyped(v);
        int n = atoms.Count;
        IItem[]? converted = null;
        for (int i = 0; i < n; i++)
        {
            var a = (IAtomicValue)atoms[i];
            IItem c = a;
            if (!AtomicTypes.IsInstanceOfSchemaType(a, type, ctx.Schema))
            {
                if (a is not XsUntypedAtomic) throw TypeError(what, $"{a.Type} is not an instance of {typeName}");
                try { c = SchemaCasting.Cast(a, type, ctx) is { Count: 1 } one ? one[0] : throw TypeError(what, $"the value cannot be converted to {typeName}"); }
                catch (XPathDynamicException e) when (e.ErrorCode != "XPTY0004") { throw TypeError(what, e.Message); }
            }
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
            if (a is XsUntypedAtomic && target == XsType.QName && ctx.Static.LanguageVersion >= XPathLanguageVersion.XPath30)
                throw new XPathDynamicException("XPTY0117", $"An untyped value cannot be converted to the namespace-sensitive type xs:QName {what}");
            if (a is XsUntypedAtomic) return XPathEvaluator.CastAtomic(a, target, ctx);
            var u = XsAnnotated.Unwrap(a);   // a labelled value is promoted like its underlying value (SC11b)
            if (a.Type == XsType.AnyUri && target == XsType.String) return Atomics.Cast(u, XsType.String);
            if (target == XsType.Double && (AtomicTypes.IsNumeric(a))) return Atomics.Cast(u, XsType.Double);
            if (target == XsType.Float && AtomicTypes.IsNumeric(a) && a.Type != XsType.Double) return Atomics.Cast(u, XsType.Float);
        }
        catch (XPathDynamicException e) when (a is XsUntypedAtomic && e.ErrorCode == "FORG0001" && ctx.Static.Features.HasFlag(LanguageFeatures.XQueryExpressions))
        {
            throw;   // XQuery: a failed cast of an untyped value in function conversion keeps its dynamic error code (QT3 K2-FunctionProlog-24)
        }
        catch (XPathDynamicException e)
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

    internal static bool FunctionMatches(XdmFunctionItem f, FunctionTypeSpec spec) => SequenceTypeModel.FunctionMatches(f, spec);

    internal static bool IsSubtype(SequenceType a, SequenceType b) => SequenceTypeModel.IsSubtype(a, b);
}
