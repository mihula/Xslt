using System.Numerics;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Xdm;
using Xslt.XPath.Xdm.Nodes;

namespace Xslt.XPath.Extensions.Mapping;

/// <summary>
/// The conversion between one XDM item and one .NET value of type <typeparamref name="T"/>. Implemented by small structs so the generic
/// occurrence helpers of <c>ExtConv</c> are specialised by the JIT for every built-in mapping (no virtual call, no boxing on the fast path);
/// a struct may carry fields (the declared kind, an element converter, a host mapper).
/// </summary>
internal interface IScalar<T>
{
    /// <summary>The item already has the exact declared type: no conversion rule is needed (the fast path; false when the declared type differs from the natural one).</summary>
    bool TryFast(IItem item, out T value);
    /// <summary>The item was coerced to the declared XDM type by the function conversion rules.</summary>
    T FromItem(IItem item, DynamicContext c, string what);
    IItem ToItem(T value);
}

internal static class Conv
{
    public static XPathDynamicException Overflow(string what, string xdm, string clr) =>
        new("FORG0001", $"{what}: the value does not fit the .NET type {clr} ({xdm})");

    public static XPathDynamicException TypeError(string what, string msg) => new("XPTY0004", $"Type error in {what}: {msg}");

    public static XPathDynamicException NotConvertible(string what, string why) => new(ExtensionErrorCodes.ResultNotConvertible, $"{what}: {why}");
}

internal readonly struct StringConv : IScalar<string>
{
    public bool TryFast(IItem item, out string value)
    {
        if (item is XsString s) { value = s.Value; return true; }
        value = null!; return false;
    }
    public string FromItem(IItem item, DynamicContext c, string what) => item is XsString s ? s.Value : item.StringValue;
    public IItem ToItem(string value) => XsString.Of(value);
}

/// <summary>A .NET <c>string</c> declared <c>xs:anyURI</c> or <c>xs:untypedAtomic</c> (<c>[XPathType]</c>).</summary>
internal readonly struct StringAsConv(XsType kind) : IScalar<string>
{
    public bool TryFast(IItem item, out string value)
    {
        if (kind == XsType.AnyUri ? item is XsAnyUri : item is XsUntypedAtomic) { value = item.StringValue; return true; }
        value = null!; return false;
    }
    public string FromItem(IItem item, DynamicContext c, string what) => item.StringValue;
    public IItem ToItem(string value) => kind == XsType.AnyUri ? XsAnyUri.Of(value) : XsUntypedAtomic.Of(value);
}

internal readonly struct IntConv<T> : IScalar<T> where T : IBinaryInteger<T>, IMinMaxValue<T>
{
    private static readonly long Min = long.CreateChecked(T.MinValue);
    private static readonly long Max = long.CreateChecked(T.MaxValue);

    public bool TryFast(IItem item, out T value)
    {
        if (item is XsInteger { Value: var v } && v >= Min && v <= Max) { value = T.CreateTruncating(v); return true; }
        value = T.Zero; return false;
    }
    public T FromItem(IItem item, DynamicContext c, string what)
    {
        if (item is XsInteger i)
            return i.Value >= Min && i.Value <= Max ? T.CreateTruncating(i.Value) : throw Conv.Overflow(what, "xs:integer", typeof(T).Name);
        if (item is XsBigInteger) throw Conv.Overflow(what, "xs:integer", typeof(T).Name);
        throw Conv.TypeError(what, "an xs:integer is required");
    }
    public IItem ToItem(T value) => XsInteger.Of(long.CreateTruncating(value));
}

internal readonly struct DoubleConv : IScalar<double>
{
    public bool TryFast(IItem item, out double value)
    {
        if (item is XsDouble d) { value = d.Value; return true; }
        value = 0; return false;
    }
    public double FromItem(IItem item, DynamicContext c, string what) => item switch
    {
        XsDouble d => d.Value,
        XsFloat f => f.Value,
        XsInteger i => i.Value,
        XsDecimal m => m.ToDouble(),
        _ => throw Conv.TypeError(what, "an xs:double is required"),
    };
    public IItem ToItem(double value) => XsDouble.Of(value);
}

internal readonly struct FloatConv : IScalar<float>
{
    public bool TryFast(IItem item, out float value)
    {
        if (item is XsFloat d) { value = d.Value; return true; }
        value = 0; return false;
    }
    public float FromItem(IItem item, DynamicContext c, string what) => item switch
    {
        XsFloat f => f.Value,
        XsInteger i => i.Value,
        XsDecimal m => (float)m.ToDouble(),
        _ => throw Conv.TypeError(what, "an xs:float is required"),
    };
    public IItem ToItem(float value) => XsFloat.Of(value);
}

internal readonly struct DecimalConv : IScalar<decimal>
{
    public bool TryFast(IItem item, out decimal value)
    {
        if (item is XsDecimal { IsBig: false } d) { value = d.Value; return true; }
        value = 0; return false;
    }
    public decimal FromItem(IItem item, DynamicContext c, string what) => item switch
    {
        XsDecimal { IsBig: false } d => d.Value,
        XsInteger i => i.Value,
        XsDecimal => throw Conv.Overflow(what, "xs:decimal", "decimal"),
        _ => throw Conv.TypeError(what, "an xs:decimal is required"),
    };
    public IItem ToItem(decimal value) => XsDecimal.Of(value);
}

internal readonly struct BoolConv : IScalar<bool>
{
    public bool TryFast(IItem item, out bool value)
    {
        if (item is XsBoolean b) { value = b.Value; return true; }
        value = false; return false;
    }
    public bool FromItem(IItem item, DynamicContext c, string what) =>
        item is XsBoolean b ? b.Value : throw Conv.TypeError(what, "an xs:boolean is required");
    public IItem ToItem(bool value) => XsBoolean.Of(value);
}

internal readonly struct UriConv : IScalar<Uri>
{
    public bool TryFast(IItem item, out Uri value)
    {
        if (item is XsAnyUri u && Uri.TryCreate(u.Value, UriKind.RelativeOrAbsolute, out var r)) { value = r; return true; }
        value = null!; return false;
    }
    public Uri FromItem(IItem item, DynamicContext c, string what) =>
        Uri.TryCreate(item.StringValue, UriKind.RelativeOrAbsolute, out var r) ? r : throw new XPathDynamicException("FORG0001", $"{what}: '{item.StringValue}' is not a valid URI");
    public IItem ToItem(Uri value) => XsAnyUri.Of(value.OriginalString);
}

internal readonly struct QNameConv : IScalar<QName>
{
    public bool TryFast(IItem item, out QName value)
    {
        if (item is XsQName q) { value = q.Value; return true; }
        value = default; return false;
    }
    public QName FromItem(IItem item, DynamicContext c, string what) =>
        item is XsQName q ? q.Value : throw Conv.TypeError(what, "an xs:QName is required");
    public IItem ToItem(QName value) => XsQName.Of(value);
}

/// <summary><c>byte[]</c> as <c>xs:base64Binary</c> (default) or <c>xs:hexBinary</c>. Bytes are copied in both directions (XDM values are immutable).</summary>
internal readonly struct BinaryConv(bool hex) : IScalar<byte[]>
{
    private XsType Kind => hex ? XsType.HexBinary : XsType.Base64Binary;
    public bool TryFast(IItem item, out byte[] value)
    {
        if (item is XsBinary b && b.Type == Kind) { value = b.Bytes.ToArray(); return true; }
        value = null!; return false;
    }
    public byte[] FromItem(IItem item, DynamicContext c, string what) =>
        item is XsBinary b ? b.Bytes.ToArray() : throw Conv.TypeError(what, "a binary value is required");
    public IItem ToItem(byte[] value) => new XsBinary((byte[])value.Clone(), Kind);
}

internal readonly struct MemoryBinaryConv(bool hex) : IScalar<ReadOnlyMemory<byte>>
{
    private XsType Kind => hex ? XsType.HexBinary : XsType.Base64Binary;
    public bool TryFast(IItem item, out ReadOnlyMemory<byte> value)
    {
        if (item is XsBinary b && b.Type == Kind) { value = b.Bytes.ToArray(); return true; }
        value = default; return false;
    }
    public ReadOnlyMemory<byte> FromItem(IItem item, DynamicContext c, string what) =>
        item is XsBinary b ? b.Bytes.ToArray() : throw Conv.TypeError(what, "a binary value is required");
    public IItem ToItem(ReadOnlyMemory<byte> value) => new XsBinary(value.ToArray(), Kind);
}

internal readonly struct DateTimeOffsetConv : IScalar<DateTimeOffset>
{
    public bool TryFast(IItem item, out DateTimeOffset value)
    {
        if (item is XsDateTime { HasTimezone: true } d && TryConvert(d, d.TimezoneMinutes!.Value, out value)) return true;
        value = default; return false;
    }

    private static bool TryConvert(XsDateTime d, int tzMinutes, out DateTimeOffset value)
    {
        value = default;
        if (d.Year < 1 || d.Year > 9999) return false;
        try
        {
            decimal sec = d.Second;
            int whole = (int)decimal.Truncate(sec);
            long ticks = (long)((sec - whole) * TimeSpan.TicksPerSecond);
            value = new DateTimeOffset((int)d.Year, d.Month, d.Day, d.Hour, d.Minute, whole, TimeSpan.FromMinutes(tzMinutes)).AddTicks(ticks);
            return true;
        }
        catch (ArgumentException) { return false; }
    }

    public DateTimeOffset FromItem(IItem item, DynamicContext c, string what)
    {
        if (item is not XsDateTime d) throw Conv.TypeError(what, "an xs:dateTime is required");
        return TryConvert(d, d.TimezoneMinutes ?? c.ImplicitTimezoneMinutes, out var v) ? v : throw Conv.Overflow(what, "xs:dateTime", "DateTimeOffset");
    }

    public IItem ToItem(DateTimeOffset value)
    {
        decimal sec = value.Second + (value.Ticks % TimeSpan.TicksPerSecond) / (decimal)TimeSpan.TicksPerSecond;
        return new XsDateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, sec, (int)value.Offset.TotalMinutes);
    }
}

/// <summary>A <c>DateOnly</c> keeps no timezone: the zone of an <c>xs:date</c> is dropped (documented loss).</summary>
internal readonly struct DateOnlyConv : IScalar<DateOnly>
{
    public bool TryFast(IItem item, out DateOnly value)
    {
        if (item is XsDate { Year: >= 1 and <= 9999 } d) { value = new DateOnly((int)d.Year, d.Month, d.Day); return true; }
        value = default; return false;
    }
    public DateOnly FromItem(IItem item, DynamicContext c, string what) =>
        item is XsDate { Year: >= 1 and <= 9999 } d ? new DateOnly((int)d.Year, d.Month, d.Day)
        : item is XsDate ? throw Conv.Overflow(what, "xs:date", "DateOnly") : throw Conv.TypeError(what, "an xs:date is required");
    public IItem ToItem(DateOnly value) => new XsDate(value.Year, value.Month, value.Day);
}

internal readonly struct TimeOnlyConv : IScalar<TimeOnly>
{
    public bool TryFast(IItem item, out TimeOnly value)
    {
        if (item is XsTime t && Make(t, out value)) return true;
        value = default; return false;
    }

    private static bool Make(XsTime t, out TimeOnly value)
    {
        value = default;
        if (t.Hour > 23) return false;
        decimal sec = t.Second;
        int whole = (int)decimal.Truncate(sec);
        if (whole > 59) return false;
        value = new TimeOnly(t.Hour, t.Minute, whole).Add(TimeSpan.FromTicks((long)((sec - whole) * TimeSpan.TicksPerSecond)));
        return true;
    }

    public TimeOnly FromItem(IItem item, DynamicContext c, string what) =>
        item is XsTime t ? (Make(t, out var v) ? v : throw Conv.Overflow(what, "xs:time", "TimeOnly")) : throw Conv.TypeError(what, "an xs:time is required");

    public IItem ToItem(TimeOnly value) =>
        new XsTime(value.Hour, value.Minute, value.Second + (value.Ticks % TimeSpan.TicksPerSecond) / (decimal)TimeSpan.TicksPerSecond);
}

internal readonly struct TimeSpanConv : IScalar<TimeSpan>
{
    public bool TryFast(IItem item, out TimeSpan value)
    {
        if (item is XsDayTimeDuration d && Make(d, out value)) return true;
        value = default; return false;
    }

    private static bool Make(XsDayTimeDuration d, out TimeSpan value)
    {
        decimal ticks = d.Seconds * TimeSpan.TicksPerSecond;
        if (ticks < long.MinValue || ticks > long.MaxValue) { value = default; return false; }
        value = TimeSpan.FromTicks((long)ticks);
        return true;
    }

    public TimeSpan FromItem(IItem item, DynamicContext c, string what) =>
        item is XsDayTimeDuration d ? (Make(d, out var v) ? v : throw Conv.Overflow(what, "xs:dayTimeDuration", "TimeSpan")) : throw Conv.TypeError(what, "an xs:dayTimeDuration is required");

    public IItem ToItem(TimeSpan value) => new XsDayTimeDuration(value.Ticks / (decimal)TimeSpan.TicksPerSecond);
}

/// <summary>An XDM class passed through unchanged: items, atomic values, nodes, maps, arrays, function items and the raw temporal and duration classes.</summary>
internal readonly struct ItemClassConv<T>(bool fast) : IScalar<T> where T : class, IItem
{
    public bool TryFast(IItem item, out T value)
    {
        if (fast && item is T t) { value = t; return true; }
        value = null!; return false;
    }
    public T FromItem(IItem item, DynamicContext c, string what) =>
        item as T ?? throw Conv.TypeError(what, $"the item is not a {typeof(T).Name}" + (item is INode ? " (a node of another implementation, for example a streamed node, cannot be passed here)" : ""));
    public IItem ToItem(T value) => value;
}

/// <summary><c>XdmDocument</c> is the tree of a document node: a parameter takes the root of a document node, a result becomes its root node.</summary>
internal readonly struct XdmDocumentConv(bool fast) : IScalar<XdmDocument>
{
    public bool TryFast(IItem item, out XdmDocument value)
    {
        if (fast && item is XdmNode { Index: 0, Kind: NodeKind.Document } n) { value = n.Document; return true; }
        value = null!; return false;
    }
    public XdmDocument FromItem(IItem item, DynamicContext c, string what) =>
        item is XdmNode { Index: 0, Kind: NodeKind.Document } n ? n.Document : throw Conv.TypeError(what, "the root of a document node is required");
    public IItem ToItem(XdmDocument value) => value.Root;
}

/// <summary>
/// <c>object</c>: atomic values map dynamically (string, bool, long, decimal, double, float, QName, DateTimeOffset, DateOnly, TimeOnly, TimeSpan,
/// byte[]; other types stay the XDM value); with a declared <c>item()</c> nodes and other items pass through as the XDM item.
/// </summary>
internal readonly struct ObjectConv : IScalar<object>
{
    public bool TryFast(IItem item, out object value) { value = null!; return false; }

    public object FromItem(IItem item, DynamicContext c, string what)
    {
        if (item is not IAtomicValue a) return item;
        switch (a)
        {
            case XsString s: return s.Value;
            case XsAnyUri u: return u.Value;
            case XsUntypedAtomic u: return u.Value;
            case XsBoolean b: return b.Value;
            case XsInteger i: return i.Value;
            case XsDecimal { IsBig: false } d: return d.Value;
            case XsDouble d: return d.Value;
            case XsFloat f: return f.Value;
            case XsQName q: return q.Value;
            case XsDateTime: return new DateTimeOffsetConv().FromItem(a, c, what);
            case XsDate: return new DateOnlyConv().FromItem(a, c, what);
            case XsTime: return new TimeOnlyConv().FromItem(a, c, what);
            case XsDayTimeDuration d: return new TimeSpanConv().FromItem(d, c, what);
            case XsBinary b: return b.Bytes.ToArray();
            default: return a;
        }
    }

    public IItem ToItem(object value) => value switch
    {
        IItem i => i,
        string s => XsString.Of(s),
        bool b => XsBoolean.Of(b),
        long l => XsInteger.Of(l),
        int i => XsInteger.Of(i),
        short i => XsInteger.Of(i),
        sbyte i => XsInteger.Of(i),
        byte i => XsInteger.Of(i),
        ushort i => XsInteger.Of(i),
        uint i => XsInteger.Of(i),
        decimal d => XsDecimal.Of(d),
        double d => XsDouble.Of(d),
        float f => XsFloat.Of(f),
        Uri u => XsAnyUri.Of(u.OriginalString),
        QName q => XsQName.Of(q),
        DateTimeOffset d => new DateTimeOffsetConv().ToItem(d),
        DateOnly d => new DateOnlyConv().ToItem(d),
        TimeOnly t => new TimeOnlyConv().ToItem(t),
        TimeSpan t => new TimeSpanConv().ToItem(t),
        byte[] b => new BinaryConv(false).ToItem(b),
        XdmDocument d => d.Root,
        _ => throw Conv.NotConvertible("result of an extension function", $"a value of type {value.GetType().Name} has no XDM mapping (return an XDM item, or register an ExtensionTypeMapper)"),
    };
}

/// <summary>
/// <c>Dictionary&lt;string, V&gt;</c> / <c>IReadOnlyDictionary&lt;string, V&gt;</c> as <c>map(xs:string, V)</c>. Each value must be exactly one item: it is
/// converted by the converter of <typeparamref name="V"/> after the function conversion rules for <paramref name="valueType"/>.
/// </summary>
internal readonly struct DictionaryConv<V, VC>(VC value, SequenceType valueType) : IScalar<IReadOnlyDictionary<string, V>> where VC : struct, IScalar<V>
{
    public bool TryFast(IItem item, out IReadOnlyDictionary<string, V> result) { result = null!; return false; }

    public IReadOnlyDictionary<string, V> FromItem(IItem item, DynamicContext c, string what)
    {
        if (item is not XdmMap map) throw Conv.TypeError(what, "a map is required");
        var dict = new Dictionary<string, V>(map.Size, StringComparer.Ordinal);
        foreach (var e in map.Entries)
        {
            var seq = e.Value;
            if (seq.Count != 1) throw Conv.TypeError(what, $"the value of map entry '{e.Key.StringValue}' must be exactly one item, found {seq.Count}");
            V v;
            if (!value.TryFast(seq[0], out v!))
            {
                var coerced = Coercion.Coerce(seq, valueType, c, what);
                v = value.FromItem(coerced[0], c, what);
            }
            dict[e.Key.StringValue] = v;
        }
        return dict;
    }

    public IItem ToItem(IReadOnlyDictionary<string, V> values)
    {
        var b = new XdmMap.Builder();
        foreach (var kv in values)
            b.Set(XsString.Of(kv.Key), kv.Value == null ? throw Conv.NotConvertible("result of an extension function", $"the map value of key '{kv.Key}' is null") : value.ToItem(kv.Value));
        return b.ToMap();
    }
}

/// <summary>A host <see cref="ExtensionTypeMapper{T}"/> for a .NET type of the host. Never on the fast path: the declared item type is checked by the conversion rules first.</summary>
internal readonly struct MapperConv<T>(ExtensionTypeMapper<T> mapper) : IScalar<T>
{
    public bool TryFast(IItem item, out T value) { value = default!; return false; }
    public T FromItem(IItem item, DynamicContext c, string what) => mapper.FromItem(item);
    public IItem ToItem(T value) => mapper.ToItem(value);
}

/// <summary>
/// A function item passed to a host delegate: <c>Func&lt;TResult&gt;</c>. The callback runs on the calling thread inside the same evaluation;
/// arguments and result use the converters of their .NET types (the result must be exactly one item).
/// </summary>
internal readonly struct Func0Conv<R, RC>(RC result, SequenceType resultType) : IScalar<Func<R>> where RC : struct, IScalar<R>
{
    public bool TryFast(IItem item, out Func<R> value) { value = null!; return false; }
    public Func<R> FromItem(IItem item, DynamicContext c, string what)
    {
        var f = item as XdmFunctionItem ?? throw Conv.TypeError(what, "a function item is required");
        var rc = result; var rt = resultType;
        return () => FuncCall.Result<R, RC>(f.Call([], c), rc, rt, c, what);
    }
    public IItem ToItem(Func<R> value) => throw Conv.NotConvertible("result of an extension function", "a delegate cannot be returned as an XDM function item");
}

internal readonly struct Func1Conv<A, AC, R, RC>(AC arg, RC result, SequenceType resultType) : IScalar<Func<A, R>> where AC : struct, IScalar<A> where RC : struct, IScalar<R>
{
    public bool TryFast(IItem item, out Func<A, R> value) { value = null!; return false; }
    public Func<A, R> FromItem(IItem item, DynamicContext c, string what)
    {
        var f = item as XdmFunctionItem ?? throw Conv.TypeError(what, "a function item is required");
        var ac = arg; var rc = result; var rt = resultType;
        return a => FuncCall.Result<R, RC>(f.Call([ac.ToItem(a)], c), rc, rt, c, what);
    }
    public IItem ToItem(Func<A, R> value) => throw Conv.NotConvertible("result of an extension function", "a delegate cannot be returned as an XDM function item");
}

internal readonly struct Func2Conv<A, AC, B, BC, R, RC>(AC arg1, BC arg2, RC result, SequenceType resultType) : IScalar<Func<A, B, R>>
    where AC : struct, IScalar<A> where BC : struct, IScalar<B> where RC : struct, IScalar<R>
{
    public bool TryFast(IItem item, out Func<A, B, R> value) { value = null!; return false; }
    public Func<A, B, R> FromItem(IItem item, DynamicContext c, string what)
    {
        var f = item as XdmFunctionItem ?? throw Conv.TypeError(what, "a function item is required");
        var ac = arg1; var bc = arg2; var rc = result; var rt = resultType;
        return (a, b) => FuncCall.Result<R, RC>(f.Call([ac.ToItem(a), bc.ToItem(b)], c), rc, rt, c, what);
    }
    public IItem ToItem(Func<A, B, R> value) => throw Conv.NotConvertible("result of an extension function", "a delegate cannot be returned as an XDM function item");
}

internal static class FuncCall
{
    public static R Result<R, RC>(ISequence r, RC conv, SequenceType type, DynamicContext c, string what) where RC : struct, IScalar<R>
    {
        if (r.Count == 1 && conv.TryFast(r[0], out var v)) return v;
        var coerced = Coercion.Coerce(r, type, c, what + " (callback result)");
        return conv.FromItem(coerced[0], c, what);
    }
}
