using System.Diagnostics.CodeAnalysis;
using System.Collections.Immutable;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Mapping;

/// <summary>The mapping of one .NET type to one XDM item type: the converter struct (boxed once, passed to the generic helpers as a constant) and the declared item type text.</summary>
internal sealed record ItemMapping(Type Clr, Type ConvType, object Conv, string ItemType);

/// <summary>The host mappers (<see cref="ExtensionTypeMapper{T}"/>) of one builder; created on the first registration, never global.</summary>
internal sealed class MapperRegistry
{
    private readonly Dictionary<Type, ItemMapping> _mappers = [];

    public void Add<T>(ExtensionTypeMapper<T> mapper)
    {
        string text = mapper.XdmItemType ?? throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"The mapper for {typeof(T).Name} declares no XDM item type");
        var (item, occ) = TypeMapper.Split(text);
        if (occ != ' ') throw new ExtensionRegistrationException(ExtensionErrorCodes.InvalidRegistration, $"The mapper for {typeof(T).Name} must declare an item type without an occurrence indicator, found '{text}'");
        TypeMapper.ParseValidated($"mapper for {typeof(T).Name}", item);
        if (_mappers.ContainsKey(typeof(T))) throw new ExtensionRegistrationException(ExtensionErrorCodes.Duplicate, $"A mapper for {typeof(T).Name} is already registered");
        _mappers[typeof(T)] = new ItemMapping(typeof(T), typeof(MapperConv<T>), new MapperConv<T>(mapper), item);
    }

    public bool TryGet(Type t, out ItemMapping mapping) => _mappers.TryGetValue(t, out mapping!);
}

/// <summary>.NET type to XDM type (design section 4): the single-item rows, validation of declared types and of <c>[XPathType]</c> overrides.</summary>
internal static class TypeMapper
{
    public static ExtensionRegistrationException Bad(string code, string function, string message) => new(code, $"Extension function {function}: {message}");

    /// <summary>Splits <c>xs:string*</c> into the item type and the occurrence indicator (' ' when none).</summary>
    public static (string Item, char Occurrence) Split(string text)
    {
        text = text.Trim();
        if (text.Length > 1 && text[^1] is '?' or '*' or '+') return (text[..^1].TrimEnd(), text[^1]);
        return (text, ' ');
    }

    public static SequenceType Parse(string item, char occurrence) => ParseValidated("", occurrence == ' ' ? item : item + occurrence);

    /// <summary>Parses a sequence type and checks every type name in it; an unknown or malformed type is XEXT0010.</summary>
    public static SequenceType ParseValidated(string function, string text)
    {
        SequenceType t;
        try { t = SignatureParser.Type(text); }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException or KeyNotFoundException or IndexOutOfRangeException)
        {
            throw Bad(ExtensionErrorCodes.UnsupportedType, function, $"unknown or invalid XDM type '{text}'");
        }
        Validate(function, text, t);
        return t;
    }

    private static void Validate(string function, string text, SequenceType? t)
    {
        if (t == null) return;
        if (t.AtomicType is { } n && !AtomicTypes.IsKnownItemType(n, allowNumeric: true))
            throw Bad(ExtensionErrorCodes.UnsupportedType, function, $"unknown XDM type '{n}' in '{text}' (only built-in types are known until schema support exists)");
        if (t.Map is { } m) { Validate(function, text, m.Key); Validate(function, text, m.Value); }
        if (t.Array is { } a) Validate(function, text, a.Member);
        if (t.Function is { } f)
        {
            Validate(function, text, f.Return);
            if (f.Params != null) foreach (var p in f.Params) Validate(function, text, p);
        }
    }

    private static ItemMapping M<T, TC>(TC conv, string item) where TC : struct, IScalar<T> => new(typeof(T), typeof(TC), conv, item);

    private static ExtensionRegistrationException BadOverride(string fn, string where, Type t, string decl, string allowed) =>
        Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: the .NET type {Pretty(t)} cannot hold the declared XDM type '{decl}' (allowed: {allowed})");

    public static string Pretty(Type t)
    {
        if (!t.IsGenericType) return t.Name;
        return t.Name[..t.Name.IndexOf('`')] + "<" + string.Join(", ", t.GetGenericArguments().Select(Pretty)) + ">";
    }

    /// <summary>
    /// The mapping of a .NET type that stands for exactly one XDM item (string, numbers, dates, binary, QName, Uri, items, nodes, maps, arrays, functions,
    /// dictionaries, host-mapped types). False when the type is not such a type (collections, nullable wrappers, raw sequences); throws for a known type with
    /// an override it cannot hold. <paramref name="decl"/> is the item type of <c>[XPathType]</c> or null.
    /// </summary>
    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    public static bool TryItem(Type t, string? decl, MapperRegistry? mappers, string fn, string where, out ItemMapping map)
    {
        if (mappers != null && mappers.TryGet(t, out var host))
        {
            map = decl == null ? host : host with { ItemType = decl };
            return true;
        }
        map = null!;
        bool Same(string def) => decl == null || Norm(decl) == def;
        ItemMapping Fixed<T, TC>(TC conv, string def) where TC : struct, IScalar<T>
        {
            if (!Same(def)) throw BadOverride(fn, where, t, decl!, def);
            return M<T, TC>(conv, def);
        }

        // string and its declared variants
        if (t == typeof(string))
        {
            if (decl == null || Norm(decl) == "xs:string") map = M<string, StringConv>(new StringConv(), "xs:string");
            else if (Norm(decl) == "xs:anyURI") map = M<string, StringAsConv>(new StringAsConv(XsType.AnyUri), "xs:anyURI");
            else if (Norm(decl) == "xs:untypedAtomic") map = M<string, StringAsConv>(new StringAsConv(XsType.UntypedAtomic), "xs:untypedAtomic");
            else throw BadOverride(fn, where, t, decl, "xs:string, xs:anyURI, xs:untypedAtomic");
            return true;
        }
        if (t == typeof(bool)) { map = Fixed<bool, BoolConv>(new BoolConv(), "xs:boolean"); return true; }
        if (t == typeof(long)) { map = Fixed<long, IntConv<long>>(new IntConv<long>(), "xs:integer"); return true; }
        if (t == typeof(int)) { map = Fixed<int, IntConv<int>>(new IntConv<int>(), "xs:integer"); return true; }
        if (t == typeof(short)) { map = Fixed<short, IntConv<short>>(new IntConv<short>(), "xs:integer"); return true; }
        if (t == typeof(byte)) { map = Fixed<byte, IntConv<byte>>(new IntConv<byte>(), "xs:integer"); return true; }
        if (t == typeof(sbyte)) { map = Fixed<sbyte, IntConv<sbyte>>(new IntConv<sbyte>(), "xs:integer"); return true; }
        if (t == typeof(uint)) { map = Fixed<uint, IntConv<uint>>(new IntConv<uint>(), "xs:integer"); return true; }
        if (t == typeof(ushort)) { map = Fixed<ushort, IntConv<ushort>>(new IntConv<ushort>(), "xs:integer"); return true; }
        if (t == typeof(ulong) || t == typeof(System.Numerics.BigInteger))
            throw Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: {t.Name} is not mapped because xs:integer values are 64-bit signed in this engine (use long, or decimal for larger values)");
        if (t == typeof(decimal)) { map = Fixed<decimal, DecimalConv>(new DecimalConv(), "xs:decimal"); return true; }
        if (t == typeof(double)) { map = Fixed<double, DoubleConv>(new DoubleConv(), "xs:double"); return true; }
        if (t == typeof(float)) { map = Fixed<float, FloatConv>(new FloatConv(), "xs:float"); return true; }
        if (t == typeof(Uri)) { map = Fixed<Uri, UriConv>(new UriConv(), "xs:anyURI"); return true; }
        if (t == typeof(QName)) { map = Fixed<QName, QNameConv>(new QNameConv(), "xs:QName"); return true; }
        if (t == typeof(DateTimeOffset)) { map = Fixed<DateTimeOffset, DateTimeOffsetConv>(new DateTimeOffsetConv(), "xs:dateTime"); return true; }
        if (t == typeof(DateOnly)) { map = Fixed<DateOnly, DateOnlyConv>(new DateOnlyConv(), "xs:date"); return true; }
        if (t == typeof(TimeOnly)) { map = Fixed<TimeOnly, TimeOnlyConv>(new TimeOnlyConv(), "xs:time"); return true; }
        if (t == typeof(TimeSpan)) { map = Fixed<TimeSpan, TimeSpanConv>(new TimeSpanConv(), "xs:dayTimeDuration"); return true; }
        if (t == typeof(byte[]) || t == typeof(ReadOnlyMemory<byte>))
        {
            bool hex;
            if (decl == null || Norm(decl) == "xs:base64Binary") hex = false;
            else if (Norm(decl) == "xs:hexBinary") hex = true;
            else throw BadOverride(fn, where, t, decl, "xs:base64Binary, xs:hexBinary");
            string item = hex ? "xs:hexBinary" : "xs:base64Binary";
            map = t == typeof(byte[]) ? M<byte[], BinaryConv>(new BinaryConv(hex), item) : M<ReadOnlyMemory<byte>, MemoryBinaryConv>(new MemoryBinaryConv(hex), item);
            return true;
        }
        if (t == typeof(object))
        {
            if (decl != null) ExpectKind(fn, where, t, decl, parsed => parsed.AtomicType != null || parsed.IsAnyItem, "an atomic type or item()");
            map = M<object, ObjectConv>(new ObjectConv(), decl ?? "xs:anyAtomicType");
            return true;
        }

        // XDM classes
        if (t == typeof(IItem)) { map = ClassItem<IItem>(decl, "item()", fn, where, p => true, "any item type"); return true; }
        if (t == typeof(IAtomicValue)) { map = ClassItem<IAtomicValue>(decl, "xs:anyAtomicType", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(INode)) { map = ClassItem<INode>(decl, "node()", fn, where, p => p.KindTest != null, "a node kind test"); return true; }
        if (t == typeof(XdmNode)) { map = ClassItem<XdmNode>(decl, "node()", fn, where, p => p.KindTest != null, "a node kind test"); return true; }
        if (t == typeof(XdmDocument))
        {
            if (decl != null) ExpectKind(fn, where, t, decl, p => p.KindTest != null, "document-node()");
            map = M<XdmDocument, XdmDocumentConv>(new XdmDocumentConv(decl == null), decl ?? "document-node()");
            return true;
        }
        if (t == typeof(XdmMap)) { map = ClassItem<XdmMap>(decl, "map(*)", fn, where, p => p.Map != null, "a map type"); return true; }
        if (t == typeof(XdmArray)) { map = ClassItem<XdmArray>(decl, "array(*)", fn, where, p => p.Array != null, "an array type"); return true; }
        if (t == typeof(XdmFunctionItem)) { map = ClassItem<XdmFunctionItem>(decl, "function(*)", fn, where, p => p.Function != null || p.Map != null || p.Array != null, "a function, map or array type"); return true; }
        if (t == typeof(XsDateTime)) { map = ClassItem<XsDateTime>(decl, "xs:dateTime", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(XsDate)) { map = ClassItem<XsDate>(decl, "xs:date", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(XsTime)) { map = ClassItem<XsTime>(decl, "xs:time", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(XsDuration)) { map = ClassItem<XsDuration>(decl, "xs:duration", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(XsYearMonthDuration)) { map = ClassItem<XsYearMonthDuration>(decl, "xs:yearMonthDuration", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }
        if (t == typeof(XsDayTimeDuration)) { map = ClassItem<XsDayTimeDuration>(decl, "xs:dayTimeDuration", fn, where, p => p.AtomicType != null, "an atomic type"); return true; }

        // dictionaries and function callbacks
        if (t.IsGenericType)
        {
            var def = t.GetGenericTypeDefinition();
            var args = t.GetGenericArguments();
            if ((def == typeof(Dictionary<,>) || def == typeof(IReadOnlyDictionary<,>)) && args[0] == typeof(string))
            {
                map = DictionaryMapping(args[1], decl, mappers, fn, where);
                return true;
            }
            if (def == typeof(Func<>) || def == typeof(Func<,>) || def == typeof(Func<,,>))
            {
                map = FuncMapping(t, args, decl, mappers, fn, where);
                return true;
            }
        }
        return false;
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    public static ItemMapping Item(Type t, string? decl, MapperRegistry? mappers, string fn, string where, string supported)
    {
        if (TryItem(t, decl, mappers, fn, where, out var m)) return m;
        throw Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: the type {Pretty(t)} cannot be mapped to an XDM type (supported: {supported}; register an ExtensionTypeMapper for host types)");
    }

    private static string Norm(string s) => s.Replace(" ", "");

    /// <summary>Builds the closed generic converter structs of this assembly (the engine's own types only; no host type is ever instantiated).</summary>
    public static class Make
    {
        public static object Dict<V, VC>(object vc, SequenceType t) where VC : struct, IScalar<V> => new DictionaryConv<V, VC>((VC)vc, t);
        public static object F0<R, RC>(object rc, SequenceType t) where RC : struct, IScalar<R> => new Func0Conv<R, RC>((RC)rc, t);
        public static object F1<A, AC, R, RC>(object ac, object rc, SequenceType t) where AC : struct, IScalar<A> where RC : struct, IScalar<R> =>
            new Func1Conv<A, AC, R, RC>((AC)ac, (RC)rc, t);
        public static object F2<A, AC, B, BC, R, RC>(object ac, object bc, object rc, SequenceType t)
            where AC : struct, IScalar<A> where BC : struct, IScalar<B> where RC : struct, IScalar<R> =>
            new Func2Conv<A, AC, B, BC, R, RC>((AC)ac, (BC)bc, (RC)rc, t);
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static object Create(string name, Type[] generic, params object[] args) => typeof(Make).GetMethod(name)!.MakeGenericMethod(generic).Invoke(null, args)!;

    private static void ExpectKind(string fn, string where, Type t, string decl, Func<SequenceType, bool> ok, string allowed)
    {
        var parsed = ParseValidated(fn, decl);
        if (parsed.Occurrence != ' ' || !ok(parsed)) throw BadOverride(fn, where, t, decl, allowed);
    }

    private static ItemMapping ClassItem<T>(string? decl, string def, string fn, string where, Func<SequenceType, bool> ok, string allowed) where T : class, IItem
    {
        if (decl != null && Norm(decl) != Norm(def)) ExpectKind(fn, where, typeof(T), decl, ok, allowed);
        return M<T, ItemClassConv<T>>(new ItemClassConv<T>(decl == null || Norm(decl) == Norm(def)), decl ?? def);
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static ItemMapping DictionaryMapping(Type valueType, string? decl, MapperRegistry? mappers, string fn, string where)
    {
        var v = Item(valueType, null, mappers, fn, where + " (map value)", "scalar types, items, nodes, maps, arrays");
        string item = decl ?? $"map(xs:string, {v.ItemType})";
        if (decl != null) ExpectKind(fn, where, typeof(Dictionary<,>), decl, p => p.Map != null, "a map type");
        var valueSeq = ParseValidated(fn, v.ItemType);
        var convType = typeof(DictionaryConv<,>).MakeGenericType(valueType, v.ConvType);
        var conv = Create(nameof(Make.Dict), [valueType, v.ConvType], v.Conv, valueSeq);
        return new ItemMapping(typeof(IReadOnlyDictionary<,>).MakeGenericType(typeof(string), valueType), convType, conv, item);
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static ItemMapping FuncMapping(Type delegateType, Type[] args, string? decl, MapperRegistry? mappers, string fn, string where)
    {
        var parts = new List<ItemMapping>();
        for (int i = 0; i < args.Length; i++)
            parts.Add(Item(args[i], null, mappers, fn, $"{where} (callback {(i == args.Length - 1 ? "result" : "argument " + (i + 1))})", "scalar types, items, nodes, maps, arrays"));
        var result = parts[^1];
        string item = decl ?? $"function({string.Join(", ", parts.Take(parts.Count - 1).Select(p => p.ItemType))}) as {result.ItemType}";
        if (decl != null) ExpectKind(fn, where, delegateType, decl, p => p.Function != null, "a function type");
        var resultType = ParseValidated(fn, result.ItemType);
        Type convType;
        object conv;
        switch (args.Length)
        {
            case 1:
                convType = typeof(Func0Conv<,>).MakeGenericType(args[0], result.ConvType);
                conv = Create(nameof(Make.F0), [args[0], result.ConvType], result.Conv, resultType);
                break;
            case 2:
                convType = typeof(Func1Conv<,,,>).MakeGenericType(args[0], parts[0].ConvType, args[1], result.ConvType);
                conv = Create(nameof(Make.F1), [args[0], parts[0].ConvType, args[1], result.ConvType], parts[0].Conv, result.Conv, resultType);
                break;
            default:
                convType = typeof(Func2Conv<,,,,,>).MakeGenericType(args[0], parts[0].ConvType, args[1], parts[1].ConvType, args[2], result.ConvType);
                conv = Create(nameof(Make.F2), [args[0], parts[0].ConvType, args[1], parts[1].ConvType, args[2], result.ConvType], parts[0].Conv, parts[1].Conv, result.Conv, resultType);
                break;
        }
        return new ItemMapping(delegateType, convType, conv, item);
    }

    /// <summary>The element type of a sequence-valued .NET type: arrays, the collection interfaces an array satisfies (parameters) or any <c>IEnumerable&lt;T&gt;</c> (results). Strings, dictionaries and XDM items are single items and never reach this.</summary>
    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    public static bool ElementOf(Type t, bool forParameter, out Type elem, out bool isList, out bool isImmutable)
    {
        elem = null!; isList = false; isImmutable = false;
        if (t.IsArray) { if (t.GetArrayRank() != 1) return false; elem = t.GetElementType()!; return true; }
        if (!t.IsGenericType) return false;
        var def = t.GetGenericTypeDefinition();
        if (def == typeof(ImmutableArray<>)) { elem = t.GetGenericArguments()[0]; isImmutable = true; return true; }
        if (forParameter)
        {
            if (def == typeof(List<>)) { elem = t.GetGenericArguments()[0]; isList = true; return true; }
            if (def == typeof(IEnumerable<>) || def == typeof(IReadOnlyList<>) || def == typeof(IReadOnlyCollection<>) || def == typeof(IList<>) || def == typeof(ICollection<>))
            { elem = t.GetGenericArguments()[0]; return true; }
            return false;
        }
        foreach (var i in t.IsInterface ? [t] : t.GetInterfaces())
            if (i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>)) { elem = i.GetGenericArguments()[0]; return true; }
        return false;
    }
}
