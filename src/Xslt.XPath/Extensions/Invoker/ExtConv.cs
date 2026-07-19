using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Invoker;

/// <summary>An XDM item type with a .NET counterpart in the EX0 mapping (the full mapper of EX1' replaces the table, not this contract).</summary>
internal interface IScalar<T>
{
    /// <summary>The argument item already has the exact type (no conversion rule needed).</summary>
    static abstract bool TryFast(IItem item, out T value);
    /// <summary>The item was coerced to the declared XDM type.</summary>
    static abstract T FromItem(IItem item, string what);
    static abstract IItem ToItem(T value);
}

internal struct StringConv : IScalar<string>
{
    public static bool TryFast(IItem item, out string value)
    {
        if (item is XsString s) { value = s.Value; return true; }
        value = null!; return false;
    }
    public static string FromItem(IItem item, string what) => item is XsString s ? s.Value : item.StringValue;
    public static IItem ToItem(string value) => XsString.Of(value);
}

internal struct LongConv : IScalar<long>
{
    public static bool TryFast(IItem item, out long value)
    {
        if (item is XsInteger i) { value = i.Value; return true; }
        value = 0; return false;
    }
    public static long FromItem(IItem item, string what) =>
        item is XsInteger i ? i.Value : throw ExtConv.Overflow(what, "xs:integer", "long");
    public static IItem ToItem(long value) => XsInteger.Of(value);
}

internal struct IntConv : IScalar<int>
{
    public static bool TryFast(IItem item, out int value)
    {
        if (item is XsInteger { Value: >= int.MinValue and <= int.MaxValue } i) { value = (int)i.Value; return true; }
        value = 0; return false;
    }
    public static int FromItem(IItem item, string what) =>
        item is XsInteger { Value: >= int.MinValue and <= int.MaxValue } i ? (int)i.Value : throw ExtConv.Overflow(what, "xs:integer", "int");
    public static IItem ToItem(int value) => XsInteger.Of(value);
}

internal struct DoubleConv : IScalar<double>
{
    public static bool TryFast(IItem item, out double value)
    {
        if (item is XsDouble d) { value = d.Value; return true; }
        value = 0; return false;
    }
    public static double FromItem(IItem item, string what) => item switch
    {
        XsDouble d => d.Value,
        XsInteger i => i.Value,
        XsDecimal m => m.ToDouble(),
        _ => throw new XPathException("XPTY0004", $"{what}: an xs:double is required"),
    };
    public static IItem ToItem(double value) => XsDouble.Of(value);
}

internal struct DecimalConv : IScalar<decimal>
{
    public static bool TryFast(IItem item, out decimal value)
    {
        if (item is XsDecimal { IsBig: false } d) { value = d.Value; return true; }
        value = 0; return false;
    }
    public static decimal FromItem(IItem item, string what) => item switch
    {
        XsDecimal { IsBig: false } d => d.Value,
        XsInteger i => i.Value,
        XsDecimal => throw ExtConv.Overflow(what, "xs:decimal", "decimal"),
        _ => throw new XPathException("XPTY0004", $"{what}: an xs:decimal is required"),
    };
    public static IItem ToItem(decimal value) => XsDecimal.Of(value);
}

internal struct BoolConv : IScalar<bool>
{
    public static bool TryFast(IItem item, out bool value)
    {
        if (item is XsBoolean b) { value = b.Value; return true; }
        value = false; return false;
    }
    public static bool FromItem(IItem item, string what) =>
        item is XsBoolean b ? b.Value : throw new XPathException("XPTY0004", $"{what}: an xs:boolean is required");
    public static IItem ToItem(bool value) => XsBoolean.Of(value);
}

internal struct ItemConv : IScalar<IItem>
{
    public static bool TryFast(IItem item, out IItem value) { value = item; return true; }
    public static IItem FromItem(IItem item, string what) => item;
    public static IItem ToItem(IItem value) => value;
}

/// <summary>
/// The conversion helpers the generated invokers call (and the reflection invoker calls through <c>MethodInfo</c>). Arguments follow the
/// function conversion rules through <see cref="Coercion.Coerce"/>; an argument that already has the exact item type skips it.
/// </summary>
internal static class ExtConv
{
    public static XPathException Overflow(string what, string xdm, string clr) =>
        new("FORG0001", $"{what}: the value does not fit the .NET type {clr} ({xdm})");

    // ---- arguments

    public static T One<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what) where TC : struct, IScalar<T>
    {
        if (a.Count == 1 && TC.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return TC.FromItem(r[0], what);
    }

    public static T? OneNullable<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what) where T : struct where TC : struct, IScalar<T>
    {
        int n = a.Count;
        if (n == 0) return null;
        if (n == 1 && TC.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return TC.FromItem(r[0], what);
    }

    public static T? OneRef<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what) where T : class where TC : struct, IScalar<T>
    {
        int n = a.Count;
        if (n == 0) return null;
        if (n == 1 && TC.TryFast(a[0], out var v)) return v;
        var r = Coercion.Coerce(a, t, c, what);
        return TC.FromItem(r[0], what);
    }

    public static T[] Many<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what) where TC : struct, IScalar<T>
    {
        var r = Coercion.Coerce(a, t, c, what);
        int n = r.Count;
        if (n == 0) return [];
        var arr = new T[n];
        for (int i = 0; i < n; i++) arr[i] = TC.FromItem(r[i], what);
        return arr;
    }

    public static List<T> ManyList<T, TC>(ISequence a, DynamicContext c, SequenceType t, string what) where TC : struct, IScalar<T> =>
        new(Many<T, TC>(a, c, t, what));

    public static ISequence RawSequence(ISequence a, DynamicContext c, SequenceType t, string what) =>
        Coercion.IsTrivial(t) ? a : Coercion.Coerce(a, t, c, what);

    public static XdmSequence RawXdm(ISequence a, DynamicContext c, SequenceType t, string what) =>
        RawSequence(a, c, t, what).ToXdm();

    // ---- results

    private static XPathException NotConvertible(string what, string why) => new(ExtensionErrorCodes.ResultNotConvertible, $"{what}: {why}");

    public static ISequence Ret<T, TC>(T value, string what) where TC : struct, IScalar<T> =>
        value == null ? throw NotConvertible(what, "the function returned null for a mandatory result") : TC.ToItem(value);

    public static ISequence RetValue<T, TC>(T value, string what) where T : struct where TC : struct, IScalar<T> => TC.ToItem(value);

    public static ISequence RetNullable<T, TC>(T? value, string what) where T : struct where TC : struct, IScalar<T> =>
        value is { } v ? TC.ToItem(v) : Seq.Empty;

    public static ISequence RetOptRef<T, TC>(T? value, string what) where T : class where TC : struct, IScalar<T> =>
        value == null ? Seq.Empty : TC.ToItem(value);

    public static ISequence RetMany<T, TC>(IEnumerable<T>? values, string what) where TC : struct, IScalar<T>
    {
        if (values == null) throw NotConvertible(what, "the function returned null for a sequence result");
        if (values is T[] arr)
        {
            if (arr.Length == 0) return Seq.Empty;
            var items = new IItem[arr.Length];
            for (int i = 0; i < items.Length; i++) items[i] = Item<T, TC>(arr[i], what);
            return Seq.Of(items);
        }
        var b = new Seq.Builder();
        foreach (var v in values) b.Add(Item<T, TC>(v, what));
        return b.ToSequence();
    }

    private static IItem Item<T, TC>(T value, string what) where TC : struct, IScalar<T> =>
        value == null ? throw NotConvertible(what, "the function returned a sequence containing null") : TC.ToItem(value);

    public static ISequence RetSequence(ISequence? value, string what) =>
        value ?? throw NotConvertible(what, "the function returned null for a mandatory result");

    public static ISequence RetXdm(XdmSequence value, string what) => value;

    public static readonly ISequence Empty = Seq.Empty;
}
