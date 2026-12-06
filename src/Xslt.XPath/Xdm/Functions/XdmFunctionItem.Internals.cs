using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;

namespace Xslt.XPath.Xdm;

/// <summary>
/// The declared parameter and result types of a function item (the XDM "signature"). Types are AST <see cref="SequenceType"/>s;
/// <see cref="Any"/> (<c>item()*</c>) stands for an undeclared type.
/// </summary>
internal sealed record FunctionSignature(SequenceType[] ParamTypes, SequenceType ReturnType)
{
    /// <summary><c>item()*</c>.</summary>
    internal static readonly SequenceType Any = new(null, null, '*', IsAnyItem: true);

    /// <summary>The signature of arity <paramref name="arity"/> with every type <c>item()*</c> (built-in functions until a signature table is registered).</summary>
    public static FunctionSignature Untyped(int arity)
    {
        var ps = new SequenceType[arity];
        Array.Fill(ps, Any);
        return new FunctionSignature(ps, Any);
    }
}

/// <summary>A function of the <see cref="FunctionLibrary"/> referenced by name (<c>fn:abs#1</c>, <c>function-lookup</c>); remembers the focus of its creation for context-dependent functions.</summary>
internal sealed class BuiltInFunctionItem : XdmFunctionItem
{
    private readonly XPathFunction _fn;
    private readonly IItem? _focusItem;
    private readonly int _position, _size;
    private readonly FunctionSignature _signature;
    private readonly StaticContext _static;

    internal BuiltInFunctionItem(QName name, int arity, XPathFunction fn, DynamicContext focus, FunctionSignature? signature = null)
    {
        Name = name; Arity = arity; _fn = fn; _static = focus.Static;
        _focusItem = focus.ContextItem; _position = focus.Position; _size = focus.Size;
        _signature = signature ?? FunctionSignature.Untyped(arity);
    }

    public override QName? Name { get; }
    private object? _nameBox;   // the name boxed once, set as InvokedThroughItem on every call
    public override int Arity { get; }
    internal override FunctionSignature Signature => _signature;

    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        // A context-dependent function (static-base-uri, function-lookup) sees the static context where the reference was made, not the caller's (differences in the base URI,
        // as when a module hands the item out); the common case, the same base URI, costs one reference comparison.
        if (!ReferenceEquals(ctx.Static.BaseUri, _static.BaseUri) && ctx.Static.BaseUri != _static.BaseUri) ctx = ctx.CloneWithStatic(_static);
        var item = ctx.ContextItem; int pos = ctx.Position, size = ctx.Size; var via = ctx.InvokedThroughBox; bool dynamic = ctx.InDynamicInvocation;
        ctx.ContextItem = _focusItem; ctx.Position = _position; ctx.Size = _size; ctx.InvokedThroughBox = _nameBox ??= Name; ctx.InDynamicInvocation = true;
        try { return _fn(ctx, args.ToArray()); }
        finally { ctx.ContextItem = item; ctx.Position = pos; ctx.Size = size; ctx.InvokedThroughBox = via; ctx.InDynamicInvocation = dynamic; }
    }
}

/// <summary>A host or user-defined function (for example an XSLT <c>xsl:function</c>) offered as a function item through <see cref="IFunctionItemResolver"/>.</summary>
internal sealed class UserFunctionItem(QName name, FunctionSignature signature, Func<ISequence[], DynamicContext, ISequence> body) : XdmFunctionItem
{
    public override QName? Name => name;
    public override int Arity => signature.ParamTypes.Length;
    internal override FunctionSignature Signature => signature;
    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx) => body(args.ToArray(), ctx);
}

/// <summary>An inline function expression evaluated: parameters, body and the variable scope it closes over. The body runs without a focus.</summary>
internal sealed class InlineFunctionItem : XdmFunctionItem
{
    private readonly FunctionParam[] _params;
    private readonly Expr _body;
    private readonly object? _closure;           // VarScope at the point of definition
    private readonly FunctionSignature _signature;

    internal InlineFunctionItem(FunctionParam[] ps, SequenceType? returnType, Expr body, VarScope? closure)
    {
        _params = ps; _body = body; _closure = closure;
        var types = new SequenceType[ps.Length];
        for (int i = 0; i < ps.Length; i++) types[i] = ps[i].Type ?? FunctionSignature.Any;
        _signature = new FunctionSignature(types, returnType ?? FunctionSignature.Any);
    }

    public override int Arity => _params.Length;
    internal override FunctionSignature Signature => _signature;

    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        // with a budget, every call of an inline function (a dynamic call or a call made by a higher-order function) is one step, polls the clock,
        // and counts towards MaxRecursionDepth; the default path is one flag test.
        var budget = ctx.Limits?.Budget;
        if (budget != null) { budget.TickAndPoll(); budget.Enter(); }
        var scope = (VarScope?)_closure;
        for (int i = 0; i < _params.Length; i++) scope = new VarScope(_params[i].Name, args[i], scope);
        var savedScope = ctx.Scope; var item = ctx.ContextItem; int pos = ctx.Position, size = ctx.Size; bool dynamic = ctx.InDynamicInvocation;
        ctx.Scope = scope; ctx.ContextItem = null; ctx.Position = 1; ctx.Size = 1; ctx.InDynamicInvocation = true;
        try { return XPathEvaluator.Eval(_body, ctx); }
        finally
        {
            budget?.Leave();
            ctx.Scope = savedScope; ctx.ContextItem = item; ctx.Position = pos; ctx.Size = size; ctx.InDynamicInvocation = dynamic;
        }
    }
}

/// <summary>Partial function application: some arguments of the target function are fixed, the others (null entries) are the parameters of the new function.</summary>
internal sealed class PartialFunctionItem : XdmFunctionItem
{
    private readonly XdmFunctionItem _target;
    private readonly ISequence?[] _bound;
    private readonly FunctionSignature _signature;

    public PartialFunctionItem(XdmFunctionItem target, ISequence?[] bound)
    {
        _target = target; _bound = bound;
        var open = new List<SequenceType>();
        for (int i = 0; i < bound.Length; i++)
            if (bound[i] == null) open.Add(target.Signature.ParamTypes[i]);
        _signature = new FunctionSignature(open.ToArray(), target.Signature.ReturnType);
    }

    public override int Arity => _signature.ParamTypes.Length;
    internal override FunctionSignature Signature => _signature;

    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        var all = new ISequence[_bound.Length];
        int k = 0;
        for (int i = 0; i < all.Length; i++) all[i] = _bound[i] ?? args[k++];
        return _target.Call(all, ctx);
    }
}

/// <summary>Function coercion (XPath 3.1 section 3.4.4): a function item given where another function type is expected, wrapping it so that arguments and result are converted.</summary>
internal sealed class CoercedFunctionItem : XdmFunctionItem
{
    private readonly XdmFunctionItem _target;
    private readonly FunctionSignature _signature;

    internal CoercedFunctionItem(XdmFunctionItem target, FunctionSignature expected) { _target = target; _signature = expected; }

    public override QName? Name => _target.Name;
    public override int Arity => _signature.ParamTypes.Length;
    internal override FunctionSignature Signature => _signature;
    public override ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx) => _target.Call(args, ctx);
}
