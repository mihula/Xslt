using System.Collections.Immutable;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Extensions.Mapping;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Invoker;

/// <summary>
/// The conversion helpers the generated invokers call (and the reflection invoker calls through <c>MethodInfo</c>). Arguments follow the
/// function conversion rules through <see cref="Coercion.Coerce"/>; an argument that already has the declared item type skips it (the fast path:
/// an item is its own singleton sequence, so a scalar argument costs a type test and no allocation). The last parameter of every helper is the
/// converter struct of the .NET type (specialised by the JIT for the built-in ones).
/// </summary>
internal static class ExtConv
{
    // ---- arguments

    public static T One<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T>
    {
        if (a.Count == 1 && conv.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return conv.FromItem(r[0], c, what);
    }

    public static T? OneNullable<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where T : struct where TC : struct, IScalar<T>
    {
        int n = a.Count;
        if (n == 0) return null;
        if (n == 1 && conv.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return conv.FromItem(r[0], c, what);
    }

    public static T? OneRef<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where T : class where TC : struct, IScalar<T>
    {
        int n = a.Count;
        if (n == 0) return null;
        if (n == 1 && conv.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return conv.FromItem(r[0], c, what);
    }

    public static T[] Many<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T>
    {
        int n = a.Count;
        if (n > 0 || t.Occurrence != '+')
        {
            // fast path: every item already has the declared type
            var arr = n == 0 ? Array.Empty<T>() : new T[n];
            int i = 0;
            for (; i < arr.Length; i++)
            {
                if (!conv.TryFast(a[i], out var v)) break;
                arr[i] = v;
            }
            if (i == arr.Length) return arr;
        }
        var r = Coercion.Coerce(a, t, c, what);
        n = r.Count;
        if (n == 0) return [];
        var res = new T[n];
        for (int i = 0; i < n; i++) res[i] = conv.FromItem(r[i], c, what);
        return res;
    }

    public static List<T> ManyList<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T> =>
        new(Many<T, TC>(a, c, t, what, conv));

    public static ImmutableArray<T> ManyImmutable<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T> =>
        System.Runtime.InteropServices.ImmutableCollectionsMarshal.AsImmutableArray(Many<T, TC>(a, c, t, what, conv));

    /// <summary>The members of an <c>array(...)</c> argument (each member exactly one item) converted by the element converter.</summary>
    public static T[] ArrayMembers<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T>
    {
        var r = Coercion.Coerce(a, t, c, what);
        var array = (XdmArray)r[0];
        var members = array.Members;
        var res = new T[members.Count];
        for (int i = 0; i < res.Length; i++)
        {
            var m = members[i];
            if (m.Count != 1) throw Conv.TypeError(what, $"array member {i + 1} must be exactly one item, found {m.Count}");
            res[i] = conv.TryFast(m[0], out var v) ? v : conv.FromItem(m[0], c, what);
        }
        return res;
    }

    public static List<T> ArrayMembersList<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T> =>
        new(ArrayMembers<T, TC>(a, c, t, what, conv));

    /// <summary>The trailing arguments <c>args[start..]</c> of a <c>params</c> parameter, each exactly one item of the declared item type.</summary>
    public static T[] ParamsArray<T, TC>(ISequence[] args, int start, DynamicContext c, SequenceType t, string what, TC conv) where TC : struct, IScalar<T>
    {
        int n = args.Length - start;
        if (n <= 0) return [];
        var res = new T[n];
        for (int i = 0; i < n; i++) res[i] = One<T, TC>(args[start + i], c, t, what, conv);
        return res;
    }

    public static ISequence RawSequence(ISequence a, DynamicContext c, SequenceType t, string what) =>
        Coercion.IsTrivial(t) ? a : Coercion.Coerce(a, t, c, what);

    public static XdmSequence RawXdm(ISequence a, DynamicContext c, SequenceType t, string what) =>
        RawSequence(a, c, t, what).ToXdm();

    // ---- results

    public static ISequence Ret<T, TC>(T value, string what, TC conv) where TC : struct, IScalar<T> =>
        value == null ? throw Conv.NotConvertible(what, "the function returned null for a mandatory result") : conv.ToItem(value);

    public static ISequence RetValue<T, TC>(T value, string what, TC conv) where T : struct where TC : struct, IScalar<T> => conv.ToItem(value);

    public static ISequence RetNullable<T, TC>(T? value, string what, TC conv) where T : struct where TC : struct, IScalar<T> =>
        value is { } v ? conv.ToItem(v) : Seq.Empty;

    public static ISequence RetOptRef<T, TC>(T? value, string what, TC conv) where T : class where TC : struct, IScalar<T> =>
        value == null ? Seq.Empty : conv.ToItem(value);

    public static ISequence RetMany<T, TC>(IEnumerable<T>? values, string what, TC conv) where TC : struct, IScalar<T>
    {
        if (values == null) throw Conv.NotConvertible(what, "the function returned null for a sequence result");
        if (values is T[] arr)
        {
            if (arr.Length == 0) return Seq.Empty;
            var items = new IItem[arr.Length];
            for (int i = 0; i < items.Length; i++) items[i] = Item<T, TC>(arr[i], what, conv);
            return Seq.Of(items);
        }
        var b = new Seq.Builder();
        foreach (var v in values) b.Add(Item<T, TC>(v, what, conv));
        return b.ToSequence();
    }

    public static ISequence RetImmutable<T, TC>(ImmutableArray<T> values, string what, TC conv) where TC : struct, IScalar<T> =>
        values.IsDefault ? throw Conv.NotConvertible(what, "the function returned a default ImmutableArray") : RetMany<T, TC>(values.AsSpan().ToArray(), what, conv);

    /// <summary>A list result declared <c>array(...)</c>: one array item with one member per element.</summary>
    public static ISequence RetArray<T, TC>(IEnumerable<T>? values, string what, TC conv) where TC : struct, IScalar<T>
    {
        if (values == null) throw Conv.NotConvertible(what, "the function returned null for an array result");
        var members = new List<ISequence>();
        foreach (var v in values) members.Add(Item<T, TC>(v, what, conv));
        return XdmArray.Of(members);
    }

    private static IItem Item<T, TC>(T value, string what, TC conv) where TC : struct, IScalar<T> =>
        value == null ? throw Conv.NotConvertible(what, "the function returned a sequence containing null") : conv.ToItem(value);

    public static ISequence RetSequence(ISequence? value, string what) =>
        value ?? throw Conv.NotConvertible(what, "the function returned null for a mandatory result");

    public static ISequence RetXdm(XdmSequence value, string what) => value;

    /// <summary>The result of a function declared with occurrence <c>+</c> must not be empty.</summary>
    public static ISequence NonEmpty(ISequence value, string what) =>
        value.Count == 0 ? throw Conv.TypeError(what, "the declared result type requires at least one item, the function returned an empty sequence") : value;

    public static readonly ISequence Empty = Seq.Empty;
}
