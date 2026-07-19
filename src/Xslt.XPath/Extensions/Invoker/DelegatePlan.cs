using System.Linq.Expressions;
using System.Reflection;
using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions.Signatures;
using Xslt.XPath.Xdm;

namespace Xslt.XPath.Extensions.Invoker;

/// <summary>Calls the host code with converted arguments. <c>ec</c> is null unless the function declared an <see cref="ExtensionContext"/> parameter.</summary>
internal delegate ISequence InvokerDelegate(DynamicContext c, ExtensionContext? ec, ISequence[] args);

/// <summary>How one .NET parameter or result relates to an XDM sequence.</summary>
internal enum Shape { Scalar, NullableValue, OptionalRef, Many, ManyList, RawSequence, RawXdm, Void }

/// <summary>The conversion of one parameter or of the result: the closed helper method of <see cref="ExtConv"/> that does it.</summary>
internal sealed record Conversion(Shape Shape, Type ClrType, MethodInfo? Helper, string XdmType, SequenceType? Type);

/// <summary>
/// The analysis of a delegate: for each XDM parameter its conversion, whether the first parameter is the <see cref="ExtensionContext"/>, and the
/// conversion of the result. This simple mapping (string, double, long, int, decimal, bool, <see cref="IItem"/>, <see cref="ISequence"/>,
/// <see cref="XdmSequence"/> and arrays or sequences of the scalar ones) is the table EX1' replaces with the full type mapper; the invokers
/// only need a <see cref="Conversion"/> per parameter and result.
/// </summary>
internal sealed class DelegatePlan
{
    public required Delegate Target { get; init; }
    public required bool UsesContext { get; init; }
    public required Conversion[] Parameters { get; init; }
    public required Conversion Result { get; init; }

    private static readonly Dictionary<Type, (Type Conv, string Xdm, bool IsRef)> Scalars = new()
    {
        [typeof(string)] = (typeof(StringConv), "xs:string", true),
        [typeof(long)] = (typeof(LongConv), "xs:integer", false),
        [typeof(int)] = (typeof(IntConv), "xs:integer", false),
        [typeof(double)] = (typeof(DoubleConv), "xs:double", false),
        [typeof(decimal)] = (typeof(DecimalConv), "xs:decimal", false),
        [typeof(bool)] = (typeof(BoolConv), "xs:boolean", false),
        [typeof(IItem)] = (typeof(ItemConv), "item()", true),
    };

    private static MethodInfo Helper(string name, Type t, Type conv) => typeof(ExtConv).GetMethod(name)!.MakeGenericMethod(t, conv);

    public static DelegatePlan Analyze(Delegate d, string displayName)
    {
        if (d.GetInvocationList().Length != 1) throw Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "a multicast delegate cannot be registered");
        var invoke = d.GetType().GetMethod("Invoke")!;
        var types = invoke.GetParameters();
        var method = d.Method;
        // A static method closed over its first argument (extension-method delegate) has one more parameter than the delegate.
        int offset = method.IsStatic && d.Target != null ? 1 : 0;
        var methodParams = method.GetParameters();
        var nullability = new NullabilityInfoContext();

        bool usesContext = false;
        var list = new List<Conversion>();
        for (int i = 0; i < types.Length; i++)
        {
            var pt = types[i].ParameterType;
            if (pt.IsByRef || pt.IsPointer) throw Bad(ExtensionErrorCodes.UnsupportedType, displayName, $"parameter {i + 1} is ref, out or a pointer");
            if (pt == typeof(ExtensionContext))
            {
                if (i != 0) throw Bad(ExtensionErrorCodes.InvalidRegistration, displayName, "ExtensionContext is allowed only as the first parameter");
                usesContext = true;
                continue;
            }
            if (IsAsync(pt)) throw Bad(ExtensionErrorCodes.AsyncNotSupported, displayName, $"parameter {i + 1} is asynchronous ({pt.Name})");
            bool nullable = offset + i < methodParams.Length && nullability.Create(methodParams[offset + i]).ReadState == NullabilityState.Nullable;
            list.Add(MapParameter(pt, nullable, displayName, i + 1));
        }

        var rt = invoke.ReturnType;
        if (rt.IsByRef || rt.IsPointer) throw Bad(ExtensionErrorCodes.UnsupportedType, displayName, "the return type is ref or a pointer");
        if (IsAsync(rt)) throw Bad(ExtensionErrorCodes.AsyncNotSupported, displayName, $"methods returning {rt.Name} are not supported: the engine calls host code synchronously, wrap the result with GetAwaiter().GetResult() on the host side if blocking is acceptable");
        bool retNullable = nullability.Create(method.ReturnParameter).ReadState == NullabilityState.Nullable;
        return new DelegatePlan { Target = d, UsesContext = usesContext, Parameters = [.. list], Result = MapResult(rt, retNullable, displayName) };
    }

    private static ExtensionRegistrationException Bad(string code, string function, string message) => new(code, $"Extension function {function}: {message}");

    private static bool IsAsync(Type t) =>
        t == typeof(Task) || t == typeof(ValueTask)
        || (t.IsGenericType && (t.GetGenericTypeDefinition() == typeof(Task<>) || t.GetGenericTypeDefinition() == typeof(ValueTask<>)))
        || typeof(Task).IsAssignableFrom(t);

    private static Conversion Scalar(Type clr, Type t, bool nullable, bool param)
    {
        var (conv, xdm, isRef) = Scalars[t];
        if (isRef)
        {
            if (nullable) return new(Shape.OptionalRef, clr, Helper(param ? "OneRef" : "RetOptRef", t, conv), xdm + "?", SignatureParser.Type(xdm + "?"));
            return new(Shape.Scalar, clr, Helper(param ? "One" : "Ret", t, conv), xdm, SignatureParser.Type(xdm));
        }
        return new(Shape.Scalar, clr, Helper(param ? "One" : "RetValue", t, conv), xdm, SignatureParser.Type(xdm));
    }

    private static Conversion MapParameter(Type pt, bool nullable, string fn, int index)
    {
        if (pt == typeof(ISequence)) return new(Shape.RawSequence, pt, typeof(ExtConv).GetMethod(nameof(ExtConv.RawSequence))!, "item()*", SignatureParser.Type("item()*"));
        if (pt == typeof(XdmSequence)) return new(Shape.RawXdm, pt, typeof(ExtConv).GetMethod(nameof(ExtConv.RawXdm))!, "item()*", SignatureParser.Type("item()*"));
        if (Scalars.ContainsKey(pt)) return Scalar(pt, pt, nullable, true);
        if (Nullable.GetUnderlyingType(pt) is { } u && Scalars.TryGetValue(u, out var us) && !us.IsRef)
            return new(Shape.NullableValue, pt, Helper("OneNullable", u, us.Conv), us.Xdm + "?", SignatureParser.Type(us.Xdm + "?"));
        if (ElementOf(pt, out var elem, out bool isList, forParameter: true) && Scalars.TryGetValue(elem, out var es))
        {
            var many = SignatureParser.Type(es.Xdm + "*");
            return new(isList ? Shape.ManyList : Shape.Many, pt, Helper(isList ? "ManyList" : "Many", elem, es.Conv), es.Xdm + "*", many);
        }
        throw Bad(ExtensionErrorCodes.UnsupportedType, fn, $"parameter {index} of type {pt.Name} cannot be mapped to an XDM type (supported: string, double, long, int, decimal, bool, IItem, ISequence, XdmSequence, arrays and sequences of the scalar types)");
    }

    private static Conversion MapResult(Type rt, bool nullable, string fn)
    {
        if (rt == typeof(void)) return new(Shape.Void, rt, null, "empty-sequence()", SignatureParser.Type("empty-sequence()"));
        if (rt == typeof(ISequence)) return new(Shape.RawSequence, rt, typeof(ExtConv).GetMethod(nameof(ExtConv.RetSequence))!, "item()*", SignatureParser.Type("item()*"));
        if (rt == typeof(XdmSequence)) return new(Shape.RawXdm, rt, typeof(ExtConv).GetMethod(nameof(ExtConv.RetXdm))!, "item()*", SignatureParser.Type("item()*"));
        if (Scalars.ContainsKey(rt)) return Scalar(rt, rt, nullable, false);
        if (Nullable.GetUnderlyingType(rt) is { } u && Scalars.TryGetValue(u, out var us) && !us.IsRef)
            return new(Shape.NullableValue, rt, Helper("RetNullable", u, us.Conv), us.Xdm + "?", SignatureParser.Type(us.Xdm + "?"));
        if (ElementOf(rt, out var elem, out _, forParameter: false) && Scalars.TryGetValue(elem, out var es))
            return new(Shape.Many, rt, Helper("RetMany", elem, es.Conv), es.Xdm + "*", SignatureParser.Type(es.Xdm + "*"));
        throw Bad(ExtensionErrorCodes.UnsupportedType, fn, $"the return type {rt.Name} cannot be mapped to an XDM type (supported: void, string, double, long, int, decimal, bool, IItem, ISequence, XdmSequence, nullable forms, arrays and sequences of the scalar types)");
    }

    /// <summary>The element type of a supported sequence type: arrays and the collection interfaces an array satisfies (parameters), or any IEnumerable of T (results).</summary>
    private static bool ElementOf(Type t, out Type elem, out bool isList, bool forParameter)
    {
        elem = null!; isList = false;
        if (t.IsArray) { if (t.GetArrayRank() != 1) return false; elem = t.GetElementType()!; return true; }
        if (!t.IsGenericType) return false;
        var def = t.GetGenericTypeDefinition();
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

    // ------------------------------------------------------------------ invokers

    public InvokerDelegate CompileExpressionTree(string name)
    {
        var c = Expression.Parameter(typeof(DynamicContext), "c");
        var ec = Expression.Parameter(typeof(ExtensionContext), "ec");
        var args = Expression.Parameter(typeof(ISequence[]), "args");
        var call = new List<Expression>();
        if (UsesContext) call.Add(ec);
        for (int i = 0; i < Parameters.Length; i++)
        {
            var p = Parameters[i];
            var arg = Expression.ArrayIndex(args, Expression.Constant(i));
            call.Add(Expression.Call(p.Helper!, arg, c, Expression.Constant(p.Type), Expression.Constant(What(name, i))));
        }
        Expression invoke = Expression.Invoke(Expression.Constant(Target, Target.GetType()), call);
        var what = Expression.Constant($"result of extension function {name}");
        Expression body;
        switch (Result.Shape)
        {
            case Shape.Void: body = Expression.Block(invoke, Expression.Field(null, typeof(ExtConv).GetField(nameof(ExtConv.Empty))!)); break;
            case Shape.Many:
                body = Expression.Call(Result.Helper!, Expression.Convert(invoke, Result.Helper!.GetParameters()[0].ParameterType), what); break;
            default: body = Expression.Call(Result.Helper!, invoke, what); break;
        }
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
            var values = new object?[plan.Parameters.Length + (plan.UsesContext ? 1 : 0)];
            int k = 0;
            if (plan.UsesContext) values[k++] = ec;
            for (int i = 0; i < plan.Parameters.Length; i++)
            {
                var p = plan.Parameters[i];
                values[k++] = Reflect(p.Helper!, [args[i], c, p.Type, whats[i]]);
            }
            object? result;
            try { result = plan.Target.DynamicInvoke(values); }
            catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfoThrow(e.InnerException); throw; }
            var r = plan.Result;
            switch (r.Shape)
            {
                case Shape.Void: return Seq.Empty;
                default:
                    return (ISequence)Reflect(r.Helper!, [result, resultWhat])!;
            }
        };
    }

    private static object? Reflect(MethodInfo m, object?[] args)
    {
        try { return m.Invoke(null, args); }
        catch (TargetInvocationException e) when (e.InnerException != null) { ExceptionDispatchInfoThrow(e.InnerException); throw; }
    }

    private static void ExceptionDispatchInfoThrow(Exception e) => System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();

    private static string What(string name, int index) => $"argument {index + 1} of extension function {name}";
}
