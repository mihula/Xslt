using Xslt.XPath.Ast;
using Xslt.XPath.Evaluation;
using Xslt.XPath.Functions;
using Xslt.XPath.Xdm;
using Xslt.XPath;

namespace Xslt.Xdm;

/// <summary>
/// A function item (XPath 3.0): a named function reference, an inline function, a partial application, a host function, and maps and
/// arrays. A function item is a single XDM item. <c>Call</c> applies the coercion rules to arguments and result; <see cref="Invoke"/> is
/// the raw body and receives arguments that already have the declared types.
/// </summary>
public abstract class XdmFunctionItem : ItemBase
{
    /// <summary>Function items cannot be derived outside the library (this constructor, and the internal abstract <see cref="Signature"/>).</summary>
    private protected XdmFunctionItem() { }

    /// <summary>The function name, or null for an anonymous function.</summary>
    public virtual QName? Name => null;

    /// <summary>The number of arguments.</summary>
    public abstract int Arity { get; }

    /// <summary>The declared types (<c>item()*</c> where undeclared).</summary>
    internal abstract FunctionSignature Signature { get; }

    /// <summary>Runs the function with arguments of the declared parameter types; the result is of the declared result type unless the item is untyped.</summary>
    public abstract ISequence Invoke(ReadOnlySpan<ISequence> args, DynamicContext ctx);

    /// <summary>A function item has no string value (FOTY0014).</summary>
    public override string StringValue => throw new XPathDynamicException("FOTY0014", "A function item has no string value");

    /// <summary>
    /// Dynamic function call: coerces each argument to the declared parameter type, invokes, and coerces the result to the declared result
    /// type (XPath 3.1 section 3.1.5.2). <paramref name="args"/> must have <see cref="Arity"/> elements.
    /// </summary>
    public ISequence Call(ReadOnlySpan<ISequence> args, DynamicContext ctx)
    {
        if (args.Length != Arity)
            throw new XPathDynamicException("XPTY0004", $"A function item of arity {Arity} was called with {args.Length} arguments");
        var sig = Signature;
        ISequence[]? converted = null;
        for (int i = 0; i < args.Length; i++)
        {
            var t = sig.ParamTypes[i];
            if (Coercion.IsTrivial(t)) continue;
            converted ??= args.ToArray();
            converted[i] = Coercion.Coerce(args[i], t, ctx, $"argument {i + 1} of the function {Describe()}");
        }
        var result = Invoke(converted ?? args, ctx);
        return Coercion.IsTrivial(sig.ReturnType) ? result : Coercion.Coerce(result, sig.ReturnType, ctx, $"the result of the function {Describe()}");
    }

    /// <summary>Convenience for hosts: <c>Call</c> with an array.</summary>
    public ISequence Call(ISequence[] args, DynamicContext ctx) => Call(args.AsSpan(), ctx);

    private string Describe() => Name is { } n ? n.ToString() : "(anonymous)";
}

