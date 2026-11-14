using System.Diagnostics.CodeAnalysis;
using System.Collections.Immutable;
using System.Linq.Expressions;
using System.Reflection;
using Xslt.XPath.Ast;
using Xslt.XPath.Extensions.Mapping;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Invoker;

/// <summary>Calls the host code with converted arguments. <c>ec</c> is null unless the function declared an <see cref="ExtensionContext"/> parameter.</summary>
internal delegate ISequence InvokerDelegate(DynamicContext c, ExtensionContext? ec, ISequence[] args);

/// <summary>How one .NET parameter or result relates to an XDM sequence.</summary>
internal enum Shape { Scalar, NullableValue, OptionalRef, Many, ManyList, ManyImmutable, ArrayMembers, ArrayMembersList, Params, RawSequence, RawXdm, Void }

/// <summary>The conversion of one parameter or of the result: the closed helper method of <see cref="ExtConv"/> that does it and the converter struct it receives.</summary>
internal sealed record Conversion(Shape Shape, Type ClrType, MethodInfo? Helper, string XdmType, SequenceType? Type, object? Conv = null, Type? ConvType = null)
{
    /// <summary>The parameter has a default value: the arity without it exists.</summary>
    public bool HasDefault { get; init; }
    public object? DefaultValue { get; init; }
    /// <summary>The result is declared with occurrence <c>+</c>: an empty result is an error.</summary>
    public bool NonEmpty { get; init; }
}

/// <summary>
/// The analysis of a delegate: for each XDM parameter its conversion (type table in <c>Mapping/TypeMapper</c>), whether the first parameter is the
/// <see cref="ExtensionContext"/>, optional (default-valued) and <c>params</c> parameters (which give a range of arities), and the conversion of
/// the result. The compiled and the reflection invoker are both generated from this one plan.
/// </summary>
internal sealed class DelegatePlan
{
    public required Delegate Target { get; init; }
    /// <summary>EX2: for an instance method not bound to an object, the host-supplied instance at call time; <see cref="Target"/> is then an open instance delegate whose first parameter is the instance.</summary>
    public Func<ExtensionContext, object>? InstanceSource { get; init; }
    /// <summary>The adapter must create an <see cref="ExtensionContext"/>: the method asks for it or the instance is resolved through it.</summary>
    public bool NeedsContext => UsesContext || InstanceSource != null;
    public required bool UsesContext { get; init; }
    /// <summary>One conversion per XDM parameter; a <c>params</c> parameter is the last one and stands for any number of arguments.</summary>
    public required Conversion[] Parameters { get; init; }
    public required Conversion Result { get; init; }
    /// <summary>A result type declared with <c>[return: XPathType]</c> on an <see cref="ISequence"/> or <see cref="XdmSequence"/> result: checked against the returned value.</summary>
    public SequenceType? ResultCheck { get; init; }

    public bool HasParams => Parameters.Length > 0 && Parameters[^1].Shape == Shape.Params;
    /// <summary>Number of leading parameters that are not <c>params</c>.</summary>
    public int FixedCount => HasParams ? Parameters.Length - 1 : Parameters.Length;
    /// <summary>The fewest arguments: parameters before the first default-valued one.</summary>
    public int MinArity { get; private init; }
    /// <summary>The most arguments, or -1 when the function has a <c>params</c> parameter.</summary>
    public int MaxArity => HasParams ? -1 : Parameters.Length;

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static MethodInfo Helper(string name, Type t, Type conv) => typeof(ExtConv).GetMethod(name)!.MakeGenericMethod(t, conv);
    private static MethodInfo Raw(string name) => typeof(ExtConv).GetMethod(name)!;

    private static readonly SequenceType AnyItems = TypeMapper.ParseValidated("", "item()*");

    /// <param name="d">The host delegate (a lambda, a method group bound to a host instance, or a static method).</param>
    /// <param name="displayName">The function name for error messages.</param>
    /// <param name="mappers">The host mappers registered so far, or null.</param>
    /// <param name="returnsOverride">The text of <c>Returns(...)</c>: overrides <c>[return: XPathType]</c>.</param>
    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    public static DelegatePlan Analyze(Delegate d, string displayName, MapperRegistry? mappers = null, string? returnsOverride = null) =>
        Analyze(d, displayName, mappers, returnsOverride, null);

    /// <summary>
    /// Analyzes a method (EX2). A static method needs no <paramref name="target"/>; an instance method is bound to <paramref name="target"/>, or, with a
    /// <paramref name="source"/>, to the instance the host supplies at call time. Generic, ref/out and unmappable methods are rejected.
    /// </summary>
    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    public static DelegatePlan Analyze(MethodInfo method, object? target, Func<ExtensionContext, object>? source, string displayName, MapperRegistry? mappers = null, string? returnsOverride = null)
    {
        if (method.IsGenericMethodDefinition || method.ContainsGenericParameters) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, "an open generic method cannot be registered");
        var ps = method.GetParameters();
        foreach (var p in ps)
            if (p.ParameterType.IsByRef || p.ParameterType.IsPointer) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, $"parameter {p.Position + 1} is ref, out or a pointer");
        if (method.ReturnType.IsByRef || method.ReturnType.IsPointer) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, "the return type is ref or a pointer");
        if (IsAsync(method.ReturnType)) throw TypeMapper.Bad(ExtensionErrorCodes.AsyncNotSupported, displayName, $"methods returning {method.ReturnType.Name} are not supported: the engine calls host code synchronously, wrap the result with GetAwaiter().GetResult() on the host side if blocking is acceptable");
        bool open = false;
        if (method.IsStatic)
        {
            if (target != null || source != null) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "a static method takes no instance");
        }
        else if (target != null)
        {
            if (!method.DeclaringType!.IsInstanceOfType(target)) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, $"the instance is not a {method.DeclaringType.FullName}");
        }
        else if (source != null) open = true;
        else throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "an instance method needs an instance (pass one, or register the type with an instance, a factory or a service provider)");
        var types = new List<Type>();
        if (open) types.Add(method.DeclaringType!);
        foreach (var p in ps) types.Add(p.ParameterType);
        types.Add(method.ReturnType);
        Delegate d;
        try
        {
            var dt = System.Linq.Expressions.Expression.GetDelegateType([.. types]);
            d = open ? Delegate.CreateDelegate(dt, method) : Delegate.CreateDelegate(dt, target, method);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or InvalidOperationException)
        {
            throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, $"the method signature cannot be called by the engine ({e.Message})");
        }
        return Analyze(d, displayName, mappers, returnsOverride, open ? source : null, open);
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static DelegatePlan Analyze(Delegate d, string displayName, MapperRegistry? mappers, string? returnsOverride, Func<ExtensionContext, object>? source, bool openInstance = false)
    {
        if (d.GetInvocationList().Length != 1) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "a multicast delegate cannot be registered");
        var invoke = d.GetType().GetMethod("Invoke")!;
        var types = invoke.GetParameters();
        var method = d.Method;
        // A static method closed over its first argument (extension-method delegate) has one more parameter than the delegate; an open instance delegate has the instance first.
        int offset = openInstance ? -1 : method.IsStatic && d.Target != null ? 1 : 0;
        int skip = openInstance ? 1 : 0;
        var methodParams = method.GetParameters();
        var nullability = new NullabilityInfoContext();

        bool usesContext = false;
        var list = new List<Conversion>();
        int firstOptional = -1;
        for (int i = skip; i < types.Length; i++)
        {
            var pt = types[i].ParameterType;
            if (pt.IsByRef || pt.IsPointer) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, $"parameter {i + 1 - skip} is ref, out or a pointer");
            if (pt == typeof(ExtensionContext))
            {
                if (i != skip) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "ExtensionContext is allowed only as the first parameter");
                usesContext = true;
                continue;
            }
            if (IsAsync(pt)) throw TypeMapper.Bad(ExtensionErrorCodes.AsyncNotSupported, displayName, $"parameter {i + 1 - skip} is asynchronous ({pt.Name})");
            ParameterInfo? mp = offset + i < methodParams.Length ? methodParams[offset + i] : null;
            bool nullable = mp != null && nullability.Create(mp).ReadState == NullabilityState.Nullable;
            string? declared = mp?.GetCustomAttribute<XPathTypeAttribute>()?.Type;
            bool isParams = mp != null && mp.IsDefined(typeof(ParamArrayAttribute), false) && pt.IsArray;
            var conv = isParams
                ? MapParams(pt, declared, displayName, i + 1 - skip, mappers)
                : MapParameter(pt, nullable, declared, displayName, i + 1 - skip, mappers);
            bool optionalAttr = mp != null && mp.IsDefined(typeof(XPathOptionalAttribute), false);
            if (optionalAttr && isParams) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, $"parameter {i + 1 - skip}: [XPathOptional] cannot be applied to a params parameter");
            if (optionalAttr && !mp!.HasDefaultValue && conv.Shape is not (Shape.OptionalRef or Shape.NullableValue))
                throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, $"parameter {i + 1 - skip}: [XPathOptional] needs a nullable parameter (string?, Nullable<T>) or a C# default value");
            if (mp != null && !isParams && (mp.HasDefaultValue || optionalAttr))
            {
                if (firstOptional < 0) firstOptional = list.Count;
                conv = conv with { HasDefault = true, DefaultValue = !mp.HasDefaultValue || mp.DefaultValue is DBNull or System.Reflection.Missing ? null : mp.DefaultValue };
            }
            else if (firstOptional >= 0 && !isParams)
                throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, $"parameter {i + 1 - skip} follows an optional parameter and has no default value");
            list.Add(conv);
        }
        if (firstOptional >= 0 && list.Count > 0 && list[^1].Shape == Shape.Params)
            throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "a function cannot have both optional (default-valued) parameters and a params parameter");

        var rt = invoke.ReturnType;
        if (rt.IsByRef || rt.IsPointer) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, displayName, "the return type is ref or a pointer");
        if (IsAsync(rt)) throw TypeMapper.Bad(ExtensionErrorCodes.AsyncNotSupported, displayName, $"methods returning {rt.Name} are not supported: the engine calls host code synchronously, wrap the result with GetAwaiter().GetResult() on the host side if blocking is acceptable");
        bool retNullable = nullability.Create(method.ReturnParameter).ReadState == NullabilityState.Nullable;
        string? retDeclared = returnsOverride ?? method.ReturnParameter.GetCustomAttribute<XPathTypeAttribute>()?.Type;
        var result = MapResult(rt, retNullable, retDeclared, displayName, mappers);
        SequenceType? check = result.Shape is Shape.RawSequence or Shape.RawXdm && retDeclared != null ? result.Type : null;
        return new DelegatePlan
        {
            Target = d, InstanceSource = source, UsesContext = usesContext, Parameters = [.. list], Result = result, ResultCheck = check,
            MinArity = firstOptional >= 0 ? firstOptional : list.Count > 0 && list[^1].Shape == Shape.Params ? list.Count - 1 : list.Count,
        };
    }

    private static bool IsAsync(Type t) =>
        t == typeof(Task) || t == typeof(ValueTask)
        || (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Task<>) || t.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        || typeof(Task).IsAssignableFrom(t);

    private const string SupportedParams = "string, bool, integer types, decimal, double, float, Uri, QName, DateTimeOffset, DateOnly, TimeOnly, TimeSpan, byte[], object, IItem, IAtomicValue, INode, XdmNode, XdmDocument, XdmMap, XdmArray, XdmFunctionItem, ISequence, XdmSequence, string-keyed dictionaries, Func callbacks, Nullable<T>, arrays and sequences of these";

    private static Conversion RawParameter(Shape shape, Type pt, string? declared, string fn)
    {
        var type = declared != null ? TypeMapper.ParseValidated(fn, declared) : AnyItems;
        return new Conversion(shape, pt, Raw(shape == Shape.RawSequence ? nameof(ExtConv.RawSequence) : nameof(ExtConv.RawXdm)), declared ?? "item()*", type);
    }

    private static ExtensionRegistrationException OccurrenceError(string fn, string where, Type t, char occ, string hint) =>
        TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: the occurrence indicator '{occ}' does not suit the .NET type {TypeMapper.Pretty(t)} ({hint})");

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static Conversion MapParams(Type pt, string? declared, string fn, int index, MapperRegistry? mappers)
    {
        string where = $"parameter {index} (params)";
        string? itemDecl = null;
        if (declared != null)
        {
            var (item, occ) = TypeMapper.Split(declared);
            if (occ != ' ') throw OccurrenceError(fn, where, pt, occ, "each argument of a params parameter is exactly one item");
            itemDecl = item;
        }
        var elem = pt.GetElementType()!;
        var map = TypeMapper.Item(elem, itemDecl, mappers, fn, where, SupportedParams);
        if (map.Clr != elem) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: use {TypeMapper.Pretty(map.Clr)} as the element type");
        return new Conversion(Shape.Params, pt, Helper(nameof(ExtConv.ParamsArray), map.Clr, map.ConvType), map.ItemType, TypeMapper.Parse(map.ItemType, ' '), map.Conv, map.ConvType);
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static Conversion MapParameter(Type pt, bool nullable, string? declared, string fn, int index, MapperRegistry? mappers)
    {
        string where = $"parameter {index}";
        if (pt == typeof(ISequence)) return RawParameter(Shape.RawSequence, pt, declared, fn);
        if (pt == typeof(XdmSequence)) return RawParameter(Shape.RawXdm, pt, declared, fn);
        string? itemDecl = null; char occ = ' ';
        if (declared != null)
        {
            TypeMapper.ParseValidated(fn, declared);
            (itemDecl, occ) = TypeMapper.Split(declared);
        }

        if (Nullable.GetUnderlyingType(pt) is { } u)
        {
            var nm = TypeMapper.Item(u, itemDecl, mappers, fn, where, SupportedParams);
            if (occ is not (' ' or '?')) throw OccurrenceError(fn, where, pt, occ, "a Nullable<T> is an optional single item");
            return new Conversion(Shape.NullableValue, pt, Helper(nameof(ExtConv.OneNullable), nm.Clr, nm.ConvType), nm.ItemType + "?", TypeMapper.Parse(nm.ItemType, '?'), nm.Conv, nm.ConvType);
        }

        if (TypeMapper.TryItem(pt, itemDecl, mappers, fn, where, out var map))
        {
            if (occ is '*' or '+') throw OccurrenceError(fn, where, pt, occ, "use a sequence type such as an array or IEnumerable<T>");
            if (map.Clr.IsValueType)
            {
                if (occ == '?') throw OccurrenceError(fn, where, pt, occ, "use Nullable<T> for an optional value");
                return new Conversion(Shape.Scalar, pt, Helper(nameof(ExtConv.One), map.Clr, map.ConvType), map.ItemType, TypeMapper.Parse(map.ItemType, ' '), map.Conv, map.ConvType);
            }
            bool optional = nullable || occ == '?';
            return optional
                ? new Conversion(Shape.OptionalRef, pt, Helper(nameof(ExtConv.OneRef), map.Clr, map.ConvType), map.ItemType + "?", TypeMapper.Parse(map.ItemType, '?'), map.Conv, map.ConvType)
                : new Conversion(Shape.Scalar, pt, Helper(nameof(ExtConv.One), map.Clr, map.ConvType), map.ItemType, TypeMapper.Parse(map.ItemType, ' '), map.Conv, map.ConvType);
        }

        if (TypeMapper.ElementOf(pt, true, out var elem, out bool isList, out bool isImmutable))
        {
            if (itemDecl != null && TypeMapper.ParseValidated(fn, itemDecl) is { Array: not null } arrayType)
            {
                if (occ != ' ') throw OccurrenceError(fn, where, pt, occ, "an array(...) is exactly one item");
                var member = TypeMapper.Item(elem, null, mappers, fn, where + " (array member)", SupportedParams);
                if (isImmutable) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: ImmutableArray<T> cannot be declared as an array(...); use T[], List<T> or IReadOnlyList<T>");
                return new Conversion(isList ? Shape.ArrayMembersList : Shape.ArrayMembers, pt, Helper(isList ? nameof(ExtConv.ArrayMembersList) : nameof(ExtConv.ArrayMembers), member.Clr, member.ConvType),
                    itemDecl, arrayType, member.Conv, member.ConvType);
            }
            var em = TypeMapper.Item(elem, itemDecl, mappers, fn, where, SupportedParams);
            if (em.Clr != elem) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: use {TypeMapper.Pretty(em.Clr)} as the element type");
            if (occ is not (' ' or '*' or '+')) throw OccurrenceError(fn, where, pt, occ, "a sequence type allows * and +");
            char o = occ == ' ' ? '*' : occ;
            string helper = isImmutable ? nameof(ExtConv.ManyImmutable) : isList ? nameof(ExtConv.ManyList) : nameof(ExtConv.Many);
            return new Conversion(isImmutable ? Shape.ManyImmutable : isList ? Shape.ManyList : Shape.Many, pt, Helper(helper, em.Clr, em.ConvType), em.ItemType + o, TypeMapper.Parse(em.ItemType, o), em.Conv, em.ConvType);
        }
        throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: the type {TypeMapper.Pretty(pt)} cannot be mapped to an XDM type (supported: {SupportedParams}; register an ExtensionTypeMapper for host types)");
    }

    [RequiresDynamicCode("Maps host types by reflection and closes generic converters over them at run time.")]
    [RequiresUnreferencedCode("Maps host types by reflection; trimming can remove the members and interfaces it inspects.")]
    private static Conversion MapResult(Type rt, bool nullable, string? declared, string fn, MapperRegistry? mappers)
    {
        const string where = "the return type";
        if (rt == typeof(void))
        {
            if (declared != null) throw TypeMapper.Bad(ExtensionErrorCodes.InvalidRegistration, fn, "[XPathType] cannot be applied to a void result");
            return new Conversion(Shape.Void, rt, null, "empty-sequence()", TypeMapper.ParseValidated(fn, "empty-sequence()"));
        }
        if (rt == typeof(ISequence))
        {
            var t = declared != null ? TypeMapper.ParseValidated(fn, declared) : AnyItems;
            return new Conversion(Shape.RawSequence, rt, Raw(nameof(ExtConv.RetSequence)), declared ?? "item()*", t);
        }
        if (rt == typeof(XdmSequence))
        {
            var t = declared != null ? TypeMapper.ParseValidated(fn, declared) : AnyItems;
            return new Conversion(Shape.RawXdm, rt, Raw(nameof(ExtConv.RetXdm)), declared ?? "item()*", t);
        }
        string? itemDecl = null; char occ = ' ';
        if (declared != null)
        {
            TypeMapper.ParseValidated(fn, declared);
            (itemDecl, occ) = TypeMapper.Split(declared);
        }

        if (Nullable.GetUnderlyingType(rt) is { } u)
        {
            var nm = TypeMapper.Item(u, itemDecl, mappers, fn, where, SupportedParams);
            if (occ is not (' ' or '?')) throw OccurrenceError(fn, where, rt, occ, "a Nullable<T> is an optional single item");
            return new Conversion(Shape.NullableValue, rt, Helper(nameof(ExtConv.RetNullable), nm.Clr, nm.ConvType), nm.ItemType + "?", TypeMapper.Parse(nm.ItemType, '?'), nm.Conv, nm.ConvType);
        }

        if (TypeMapper.TryItem(rt, itemDecl, mappers, fn, where, out var map))
        {
            if (occ is '*' or '+') throw OccurrenceError(fn, where, rt, occ, "use a sequence type such as an array or IEnumerable<T>");
            if (map.Clr.IsValueType)
            {
                if (occ == '?') throw OccurrenceError(fn, where, rt, occ, "use Nullable<T> for an optional value");
                return new Conversion(Shape.Scalar, rt, Helper(nameof(ExtConv.RetValue), map.Clr, map.ConvType), map.ItemType, TypeMapper.Parse(map.ItemType, ' '), map.Conv, map.ConvType);
            }
            bool optional = nullable || occ == '?';
            return optional
                ? new Conversion(Shape.OptionalRef, rt, Helper(nameof(ExtConv.RetOptRef), map.Clr, map.ConvType), map.ItemType + "?", TypeMapper.Parse(map.ItemType, '?'), map.Conv, map.ConvType)
                : new Conversion(Shape.Scalar, rt, Helper(nameof(ExtConv.Ret), map.Clr, map.ConvType), map.ItemType, TypeMapper.Parse(map.ItemType, ' '), map.Conv, map.ConvType);
        }

        if (TypeMapper.ElementOf(rt, false, out var elem, out _, out bool isImmutable))
        {
            if (itemDecl != null && TypeMapper.ParseValidated(fn, itemDecl) is { Array: not null } arrayType)
            {
                if (occ != ' ') throw OccurrenceError(fn, where, rt, occ, "an array(...) is exactly one item");
                var member = TypeMapper.Item(elem, null, mappers, fn, where + " (array member)", SupportedParams);
                if (isImmutable) throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"{where}: ImmutableArray<T> cannot be declared as an array(...)");
                return new Conversion(Shape.ArrayMembers, rt, Helper(nameof(ExtConv.RetArray), member.Clr, member.ConvType), itemDecl, arrayType, member.Conv, member.ConvType);
            }
            var em = TypeMapper.Item(elem, itemDecl, mappers, fn, where, SupportedParams);
            if (occ is not (' ' or '*' or '+')) throw OccurrenceError(fn, where, rt, occ, "a sequence type allows * and +");
            char o = occ == ' ' ? '*' : occ;
            return new Conversion(isImmutable ? Shape.ManyImmutable : Shape.Many, rt, Helper(isImmutable ? nameof(ExtConv.RetImmutable) : nameof(ExtConv.RetMany), em.Clr, em.ConvType),
                em.ItemType + o, TypeMapper.Parse(em.ItemType, o), em.Conv, em.ConvType) { NonEmpty = o == '+' };
        }
        throw TypeMapper.Bad(ExtensionErrorCodes.UnsupportedType, fn, $"the return type {TypeMapper.Pretty(rt)} cannot be mapped to an XDM type (supported: void, {SupportedParams}; register an ExtensionTypeMapper for host types)");
    }

    // ------------------------------------------------------------------ signatures

    /// <summary>The XDM signature for one arity: the leading parameter types, a <c>params</c> parameter repeated, optional parameters cut off.</summary>
    public FunctionSignature SignatureFor(int arity, SequenceType? resultOverride)
    {
        var types = new SequenceType[arity];
        for (int i = 0; i < arity; i++) types[i] = Parameters[Math.Min(i, Parameters.Length - 1)].Type!;
        return new FunctionSignature(types, resultOverride ?? Result.Type!);
    }

    // ------------------------------------------------------------------ invokers

    private static string What(string name, int index) => $"argument {index + 1} of extension function {name}";

    private Expression ParameterValue(int i, string name, ParameterExpression c, ParameterExpression args)
    {
        var p = Parameters[i];
        var what = Expression.Constant(What(name, i));
        var type = Expression.Constant(p.Type);
        Expression conv;
        if (p.Shape == Shape.Params)
            conv = Expression.Call(p.Helper!, args, Expression.Constant(i), c, type, what, Expression.Constant(p.Conv, p.ConvType!));
        else
        {
            var arg = Expression.ArrayIndex(args, Expression.Constant(i));
            conv = p.Conv == null
                ? Expression.Call(p.Helper!, arg, c, type, what)
                : Expression.Call(p.Helper!, arg, c, type, what, Expression.Constant(p.Conv, p.ConvType!));
        }
        if (conv.Type != p.ClrType) conv = Expression.Convert(conv, p.ClrType);
        if (p.HasDefault)
        {
            Expression def = p.DefaultValue == null ? Expression.Default(p.ClrType) : Expression.Constant(p.DefaultValue, p.ClrType);
            conv = Expression.Condition(Expression.GreaterThan(Expression.ArrayLength(args), Expression.Constant(i)), conv, def);
        }
        return conv;
    }

    public InvokerDelegate CompileExpressionTree(string name)
    {
        var c = Expression.Parameter(typeof(DynamicContext), "c");
        var ec = Expression.Parameter(typeof(ExtensionContext), "ec");
        var args = Expression.Parameter(typeof(ISequence[]), "args");
        var call = new List<Expression>();
        if (InstanceSource != null)
        {
            var inst = Expression.Invoke(Expression.Constant(InstanceSource), ec);
            call.Add(Expression.Convert(inst, Target.GetType().GetMethod("Invoke")!.GetParameters()[0].ParameterType));
        }
        if (UsesContext) call.Add(ec);
        for (int i = 0; i < Parameters.Length; i++) call.Add(ParameterValue(i, name, c, args));
        Expression invoke = Expression.Invoke(Expression.Constant(Target, Target.GetType()), call);
        var what = Expression.Constant($"result of extension function {name}");
        var r = Result;
        Expression body;
        switch (r.Shape)
        {
            case Shape.Void: body = Expression.Block(invoke, Expression.Field(null, typeof(ExtConv).GetField(nameof(ExtConv.Empty))!)); break;
            default:
            {
                var first = r.Helper!.GetParameters()[0].ParameterType;
                if (invoke.Type != first) invoke = Expression.Convert(invoke, first);
                body = r.Conv == null
                    ? Expression.Call(r.Helper!, invoke, what)
                    : Expression.Call(r.Helper!, invoke, what, Expression.Constant(r.Conv, r.ConvType!));
                break;
            }
        }
        if (r.NonEmpty) body = Expression.Call(typeof(ExtConv).GetMethod(nameof(ExtConv.NonEmpty))!, body, what);
        return Expression.Lambda<InvokerDelegate>(body, c, ec, args).Compile();
    }

    public InvokerDelegate CreateReflectionInvoker(string name)
    {
        var plan = this;
        var resultWhat = $"result of extension function {name}";
        var whats = new string[Parameters.Length];
        for (int i = 0; i < whats.Length; i++) whats[i] = What(name, i);
        return (c, ec, args) =>
        {
            var values = new object?[plan.Parameters.Length + (plan.UsesContext ? 1 : 0) + (plan.InstanceSource != null ? 1 : 0)];
            int k = 0;
            if (plan.InstanceSource != null) values[k++] = plan.InstanceSource(ec!);
            if (plan.UsesContext) values[k++] = ec;
            for (int i = 0; i < plan.Parameters.Length; i++)
            {
                var p = plan.Parameters[i];
                if (p.HasDefault && args.Length <= i) { values[k++] = p.DefaultValue; continue; }
                if (p.Shape == Shape.Params) values[k++] = Reflect(p.Helper!, [args, i, c, p.Type, whats[i], p.Conv]);
                else values[k++] = p.Conv == null ? Reflect(p.Helper!, [args[i], c, p.Type, whats[i]]) : Reflect(p.Helper!, [args[i], c, p.Type, whats[i], p.Conv]);
            }
            object? result;
            try { result = plan.Target.DynamicInvoke(values); }
            catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfoThrow(e.InnerException); throw; }
            var r = plan.Result;
            if (r.Shape == Shape.Void) return Seq.Empty;
            var seq = (ISequence)(r.Conv == null ? Reflect(r.Helper!, [result, resultWhat]) : Reflect(r.Helper!, [result, resultWhat, r.Conv]))!;
            return r.NonEmpty ? ExtConv.NonEmpty(seq, resultWhat) : seq;
        };
    }

    private static object? Reflect(MethodInfo m, object?[] args)
    {
        try { return m.Invoke(null, args); }
        catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfoThrow(e.InnerException); throw; }
    }

    private static void ExceptionDispatchInfoThrow(Exception e) => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
}
